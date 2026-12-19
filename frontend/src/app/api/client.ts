export type CurrentUser = {
  officeView?: 'employee' | 'director';
  localFinancialOpening?: boolean;
  id: string;
  username: string;
  roles: string[];
  permissions: string[];
  employee?: {
    initials: string;
    avatarColor: string;
    fullName: string;
  } | null;
};

export class ApiRequestError extends Error {
  readonly status: number;
  readonly code: string;
  readonly errors?: Record<string, string[]>;

  constructor(status: number, code: string, message: string, errors?: Record<string, string[]>) {
    super(message);
    this.name = 'ApiRequestError';
    this.status = status;
    this.code = code;
    this.errors = errors;
  }
}

const csrfHeader = 'X-CSRF-Token';

// The session token stays in the HttpOnly cookie. This request token lives in memory only.
let csrfToken: string | null = null;

function rememberCsrf(response: Response) {
  const next = response.headers.get(csrfHeader);
  if (next) {
    csrfToken = next;
  }
}

export async function send(path: string, method: string, body?: unknown, extra?: Record<string, string>): Promise<Response> {
  const headers = new Headers();
  if (body !== undefined) {
    headers.set('Content-Type', 'application/json');
  }
  if (extra) {
    for (const [name, value] of Object.entries(extra)) {
      headers.set(name, value);
    }
  }
  if (method !== 'GET' && method !== 'HEAD') {
    if (!csrfToken) {
      const bootstrap = await fetch('/api/auth/csrf', { method: 'GET', credentials: 'include' });
      rememberCsrf(bootstrap);
    }
    if (csrfToken) {
      headers.set(csrfHeader, csrfToken);
    }
  }

  let response: Response;
  try {
    response = await fetch(path, {
      method,
      credentials: 'include',
      headers,
      body: body === undefined ? undefined : JSON.stringify(body),
    });
  } catch {
    throw new ApiRequestError(0, 'UNAVAILABLE', 'The server could not be reached.');
  }

  rememberCsrf(response);
  return response;
}

async function parse<T>(response: Response): Promise<T> {
  if (!response.ok) {
    let code = 'HTTP_ERROR';
    let message = 'The request could not be completed.';
    let errors: Record<string, string[]> | undefined;
    try {
      const body = (await response.json()) as { code?: string; message?: string; errors?: Record<string, string[]> };
      code = body.code ?? code;
      message = body.message ?? message;
      errors = body.errors;
    } catch {
      // The status is still reported when the body is not JSON.
    }
    throw new ApiRequestError(response.status, code, message, errors);
  }

  if (response.status === 204) {
    return undefined as T;
  }
  return (await response.json()) as T;
}

export async function apiRequest<T>(path: string, method: string, body?: unknown, headers?: Record<string, string>): Promise<T> {
  return parse<T>(await send(path, method, body, headers));
}

export async function apiFormRequest<T>(path: string, form: FormData): Promise<T> {
  const headers = new Headers();
  if (!csrfToken) {
    const bootstrap = await fetch('/api/auth/csrf', { method: 'GET', credentials: 'include' });
    rememberCsrf(bootstrap);
  }
  if (csrfToken) {
    headers.set(csrfHeader, csrfToken);
  }

  let response: Response;
  try {
    response = await fetch(path, { method: 'POST', credentials: 'include', headers, body: form });
  } catch {
    throw new ApiRequestError(0, 'UNAVAILABLE', 'The server could not be reached.');
  }

  rememberCsrf(response);
  return parse<T>(response);
}

async function sessionUser(response: Response): Promise<CurrentUser> {
  const user = await parse<CurrentUser>(response);
  const view = response.headers.get('X-Office-View');
  if (view === 'employee' || view === 'director') {
    return { ...user, officeView: view };
  }
  return user;
}

export const sessionClient = {
  async restore(): Promise<{ requiresSetup: boolean; user: CurrentUser | null }> {
    await parse<void>(await send('/api/auth/csrf', 'GET'));
    const status = await parse<{ requiresSetup: boolean }>(await send('/api/auth/setup-status', 'GET'));
    if (status.requiresSetup) {
      return { requiresSetup: true, user: null };
    }
    try {
      const user = await sessionUser(await send('/api/auth/me', 'GET'));
      return { requiresSetup: false, user };
    } catch (error) {
      if (error instanceof ApiRequestError && error.status === 401) {
        return { requiresSetup: false, user: null };
      }
      throw error;
    }
  },

  async setup(password: string) {
    await parse<void>(await send('/api/auth/setup', 'POST', { password }));
  },

  async login(username: string, password: string) {
    return sessionUser(await send('/api/auth/login', 'POST', { username, password }));
  },

  async logout() {
    await parse<void>(await send('/api/auth/logout', 'POST', {}));
  },

  async changePassword(currentPassword: string, newPassword: string) {
    await parse<void>(await send('/api/auth/change-password', 'POST', { currentPassword, newPassword }));
  },
};

export type SessionClient = typeof sessionClient;

export function fieldError(error: unknown, field: string): string | null {
  if (!(error instanceof ApiRequestError)) {
    return null;
  }
  return error.errors?.[field]?.[0] ?? null;
}

export function isSessionLoss(error: unknown): error is ApiRequestError {
  return error instanceof ApiRequestError && error.status === 401 && error.code !== 'INVALID_CREDENTIALS';
}

export function isUnreachable(error: unknown): boolean {
  return error instanceof ApiRequestError && (error.status === 0 || error.status === 502 || error.status === 503 || error.status === 504);
}

export function failureMessage(error: unknown): string {
  if (!(error instanceof ApiRequestError)) {
    return 'The request could not be completed.';
  }
  if (isUnreachable(error)) {
    return 'The server could not be reached.';
  }
  if (error.status === 403 && error.code === 'CSRF_VALIDATION_FAILED') {
    return 'The request could not be verified. Try again.';
  }
  if (error.status === 403) {
    return 'You do not have permission to do that.';
  }
  return error.message;
}
