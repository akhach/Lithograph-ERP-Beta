import { ApiRequestError, apiRequest, send } from '../api/client';

export const viewPartnersPermission = 'partners.view_partners';
export const createPartnersPermission = 'partners.create_partners';
export const editPartnersPermission = 'partners.edit_partners';
export const deactivatePartnersPermission = 'partners.deactivate_partners';

export const partnerPageSize = 50;

export const clientSelectionPageSize = 20;

export const invalidPartnerEmailMessage = 'Enter a valid email address.';

export function partnerEmailError(value: string): string | undefined {
  const trimmed = value.trim();
  if (trimmed.length === 0) {
    return undefined;
  }
  if ([...trimmed].some((character) => character.charCodeAt(0) < 32 || character.charCodeAt(0) === 127)) {
    return 'The email cannot contain control characters.';
  }
  if (trimmed.length > 200) {
    return 'Use 200 characters or fewer.';
  }
  const at = trimmed.indexOf('@');
  const domain = at >= 0 ? trimmed.slice(at + 1) : '';
  const shaped = at > 0
    && at === trimmed.lastIndexOf('@')
    && domain.startsWith('.') === false
    && domain.endsWith('.') === false
    && domain.includes('.')
    && domain.includes('..') === false
    && trimmed.includes(' ') === false;
  return shaped ? undefined : invalidPartnerEmailMessage;
}

export type PartnerStage = 'potential' | 'established';

export type PartnerCompany = {
  id: string;
  name: string;
  phone: string | null;
  email: string | null;
  isClient: boolean;
  isSupplier: boolean;
  stage: PartnerStage;
  isActive: boolean;
  version: number;
  mainContactName: string | null;
};

export type PartnerContact = {
  id: string;
  name: string;
  phone: string | null;
  email: string | null;
  companyId: string | null;
  companyName: string | null;
  companyIsActive: boolean | null;
  isRepresentative: boolean;
  isClient: boolean;
  isSupplier: boolean;
  stage: PartnerStage;
  isActive: boolean;
  version: number;
};

export type PartnerPage<T> = {
  items: T[];
  page: number;
  pageSize: number;
  total: number;
};

export type CompanyWrite = {
  name: string;
  phone: string | null;
  email: string | null;
  isClient: boolean;
  isSupplier: boolean;
  stage: PartnerStage;
  isActive: boolean;
  version?: number;
};

export type ContactWrite = CompanyWrite & {
  companyId: string | null;
  isRepresentative: boolean;
};

export type PartnerQuery = {
  search: string;
  role: 'all' | 'client' | 'supplier';
  stage: 'all' | 'potential' | 'established';
  active: 'active' | 'inactive' | 'all';
  page: number;
  pageSize?: number;
  companyId?: string;
  independent?: boolean;
};

export type PartnersClient = {
  listCompanies: (query: PartnerQuery) => Promise<PartnerPage<PartnerCompany>>;
  getCompany: (id: string) => Promise<PartnerCompany>;
  createCompany: (body: CompanyWrite, idempotencyKey: string) => Promise<PartnerCompany>;
  updateCompany: (id: string, body: CompanyWrite) => Promise<PartnerCompany>;
  listContacts: (query: PartnerQuery) => Promise<PartnerPage<PartnerContact>>;
  getContact: (id: string) => Promise<PartnerContact>;
  createContact: (body: ContactWrite, idempotencyKey: string) => Promise<PartnerContact>;
  updateContact: (id: string, body: ContactWrite) => Promise<PartnerContact>;
};

function queryString(query: PartnerQuery): string {
  const params = new URLSearchParams();
  if (query.search.trim().length > 0) {
    params.set('search', query.search.trim());
  }
  params.set('role', query.role);
  params.set('stage', query.stage);
  params.set('active', query.active);
  params.set('page', String(query.page));
  params.set('pageSize', String(query.pageSize ?? partnerPageSize));
  if (query.independent) {
    params.set('independent', 'true');
  } else if (query.companyId) {
    params.set('companyId', query.companyId);
  }
  return params.toString();
}

export type ClientSelectionItem = {
  kind: 'company' | 'contact';
  id: string;
  name: string;
  isActive: boolean;
};

export type QuickClientParty = ClientSelectionItem;

export type QuickClientMatch = {
  matchKind: 'company' | 'representative' | 'individual' | 'contact';
  matchedName: string;
  partyKind: 'company' | 'contact';
  partyId: string;
  partyName: string;
  context: string;
  phone: string | null;
  email: string | null;
  isClient: boolean;
  isSupplier: boolean;
  isActive: boolean;
  stage: PartnerStage;
  selectable: boolean;
};

export type QuickClientWrite = {
  kind: 'company' | 'individual';
  name: string;
  phone: string | null;
  email: string | null;
  stage: PartnerStage;
  representativeName: string | null;
  representativePhone: string | null;
  representativeEmail: string | null;
  confirmSeparate: boolean;
};

export type QuickClientOutcome =
  | { outcome: 'created'; party: QuickClientParty; representative: QuickClientParty | null }
  | { outcome: 'confirmation'; message: string; matches: QuickClientMatch[]; truncated: boolean };

export type QuickClientApi = {
  create: (body: QuickClientWrite, idempotencyKey: string) => Promise<QuickClientOutcome>;
  searchClients: (search: string, eligible: 'new' | 'inactive', page: number) => Promise<PartnerPage<ClientSelectionItem>>;
};

export async function createQuickClient(body: QuickClientWrite, idempotencyKey: string): Promise<QuickClientOutcome> {
  const response = await send('/api/partners/quick-clients', 'POST', body, { 'Idempotency-Key': idempotencyKey });
  if (response.status === 409) {
    const payload = (await response.json()) as { code?: string; message?: string; matches?: QuickClientMatch[]; truncated?: boolean };
    if (payload.code === 'DUPLICATE_CONFIRMATION_REQUIRED') {
      return {
        outcome: 'confirmation',
        message: payload.message ?? 'A similar partner already exists. Select an eligible client or confirm a separate record.',
        matches: payload.matches ?? [],
        truncated: Boolean(payload.truncated),
      };
    }
    throw new ApiRequestError(response.status, payload.code ?? 'HTTP_ERROR', payload.message ?? 'The request could not be completed.');
  }
  if (!response.ok) {
    throw await quickClientError(response);
  }
  const created = (await response.json()) as { party: QuickClientParty; representative?: QuickClientParty | null };
  return { outcome: 'created', party: created.party, representative: created.representative ?? null };
}

export function searchClients(search: string, eligible: 'new' | 'inactive', page: number): Promise<PartnerPage<ClientSelectionItem>> {
  const params = new URLSearchParams();
  params.set('eligible', eligible);
  params.set('page', String(page));
  params.set('pageSize', String(clientSelectionPageSize));
  if (search.trim().length > 0) {
    params.set('search', search.trim());
  }
  return apiRequest<PartnerPage<ClientSelectionItem>>(`/api/partners/client-selection?${params.toString()}`, 'GET');
}

export const quickClientApi: QuickClientApi = {
  create: createQuickClient,
  searchClients,
};

async function quickClientError(response: Response): Promise<ApiRequestError> {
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
  return new ApiRequestError(response.status, code, message, errors);
}

export const partnersClient: PartnersClient = {
  listCompanies: (query) => apiRequest<PartnerPage<PartnerCompany>>(`/api/partners/companies?${queryString(query)}`, 'GET'),
  getCompany: (id) => apiRequest<PartnerCompany>(`/api/partners/companies/${id}`, 'GET'),
  createCompany: (body, idempotencyKey) =>
    apiRequest<PartnerCompany>('/api/partners/companies', 'POST', body, { 'Idempotency-Key': idempotencyKey }),
  updateCompany: (id, body) => apiRequest<PartnerCompany>(`/api/partners/companies/${id}`, 'PUT', body),
  listContacts: (query) => apiRequest<PartnerPage<PartnerContact>>(`/api/partners/contacts?${queryString(query)}`, 'GET'),
  getContact: (id) => apiRequest<PartnerContact>(`/api/partners/contacts/${id}`, 'GET'),
  createContact: (body, idempotencyKey) =>
    apiRequest<PartnerContact>('/api/partners/contacts', 'POST', body, { 'Idempotency-Key': idempotencyKey }),
  updateContact: (id, body) => apiRequest<PartnerContact>(`/api/partners/contacts/${id}`, 'PUT', body),
};
