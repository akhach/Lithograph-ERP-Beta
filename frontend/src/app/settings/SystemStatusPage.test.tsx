import { act, fireEvent, render, screen } from '@testing-library/react';
import { MemoryRouter } from 'react-router';
import { afterEach, expect, it, vi } from 'vitest';
import { AppRoutes } from '../AppRoutes';
import type { CurrentUser } from '../api/client';

const stamp = '2026-10-01T12:30:00Z';
const incident = {
  occurrenceId: '11111111-1111-4111-8111-111111111111', revision: 1,
  domain: 'Expiration', category: 'CertificateExpiry', guidance: 'ReviewExpiration',
  severity: 'Warning', evidence: 'Confirmed', firstDetectedUtc: stamp, lastObservedUtc: stamp,
  acknowledgedUtc: null, recoveredUtc: null,
};
const report = {
  availability: 'Warning',
  active: [incident, { ...incident, occurrenceId: 'second', category: 'Renewal', acknowledgedUtc: stamp }],
  recent: [{ ...incident, occurrenceId: 'past', evidence: 'Recovered', recoveredUtc: stamp }],
};

function open(officeView?: CurrentUser['officeView'], path = '/settings/system-status') {
  const user = { id: 'synthetic', username: 'synthetic', roles: ['Director'], permissions: ['work.create_work'], officeView };
  render(
    <MemoryRouter initialEntries={[path]}>
      <AppRoutes user={user} onLogout={async () => {}} onChangePassword={async () => {}} />
    </MemoryRouter>,
  );
}

afterEach(() => {
  vi.useRealTimers();
  vi.unstubAllGlobals();
  sessionStorage.clear();
});

it.each([undefined, 'employee'] as const)('does not infer access from a Director label (%s)', async view => {
  const fetch = vi.fn(async () => new Response('ready'));
  vi.stubGlobal('fetch', fetch);
  await act(async () => open(view));
  expect(screen.queryByText('System Status')).not.toBeInTheDocument();
  expect(fetch).toHaveBeenCalledTimes(view ? 1 : 0);
  if (view) expect(fetch).toHaveBeenCalledWith('/health/ready', expect.objectContaining({ credentials: 'omit', cache: 'no-store' }));
});

it('refreshes a conflict without replay, acknowledges only the selected revision and uses server seen time', async () => {
  const posts: RequestInit[] = [];
  vi.stubGlobal('fetch', async (url: string, request: RequestInit) => {
    if (url === '/health/ready') return new Response('ready');
    if (url === '/api/system-status/acknowledge') {
      posts.push(request);
      return new Response(null, { status: posts.length === 1 ? 409 : 204 });
    }
    if (url !== '/api/system-status') throw new Error();
    const first = posts.length === 0 ? incident : {
      ...incident, revision: 2, severity: 'Urgent', acknowledgedUtc: posts.length === 2 ? stamp : null,
    };
    return Response.json({ ...report, active: [first, report.active[1]] }, { headers: { 'X-CSRF-Token': 'synthetic' } });
  });
  open('director');
  expect(await screen.findByText('Active incidents (2)')).toBeInTheDocument();
  expect(screen.getByText('Recent recoveries (1)')).toBeInTheDocument();
  fireEvent.click(screen.getByText('Mark as seen'));
  expect(await screen.findByText('Urgent')).toBeInTheDocument();
  expect(screen.getByText(/incident changed/)).toBeInTheDocument();
  expect(posts).toHaveLength(1);
  fireEvent.click(screen.getByText('Mark as seen'));
  expect(await screen.findAllByText(/Seen:/)).toHaveLength(2);
  expect(posts).toHaveLength(2);
  posts.forEach((request, i) => {
    expect(request.method).toBe('POST');
    expect(new Headers(request.headers).get('X-CSRF-Token')).toBe('synthetic');
    expect(JSON.parse(String(request.body))).toEqual({ occurrenceId: incident.occurrenceId, revision: i + 1 });
  });
});

it.each([401, 403, 503])('clears details after %s and never renders provider text', async status => {
  vi.stubGlobal('fetch', async (url: string) => {
    if (url === '/health/ready') return new Response('ready');
    return url === '/api/system-status' ? Response.json(report) : Response.json({ message: 'sentinel' }, { status });
  });
  open('director');
  fireEvent.click(await screen.findByText('Mark as seen'));
  expect(await screen.findByRole('alert')).not.toHaveTextContent('sentinel');
  expect(screen.queryByText(/Certificate Expiry/)).not.toBeInTheDocument();
  expect(screen.queryByText('Recovered')).not.toBeInTheDocument();
});

it('discards late diagnostics on interruption and requires a new authorized read on recovery', async () => {
  vi.useFakeTimers();
  let finish!: (response: Response) => void;
  const initial = new Promise<Response>(resolve => { finish = resolve; });
  let ready = true;
  let reads = 0;
  vi.stubGlobal('fetch', async (url: string) => {
    if (url === '/health/ready') return new Response(ready ? 'ready' : 'unexpected');
    return ++reads === 1 ? initial : new Response(null, { status: 403 });
  });
  await act(async () => open('director'));
  ready = false;
  await act(() => vi.advanceTimersByTimeAsync(15000));
  await act(async () => finish(Response.json(report)));
  expect(screen.getByText('System status is unavailable.')).toBeInTheDocument();
  expect(screen.queryByText(/Certificate Expiry/)).not.toBeInTheDocument();
  ready = true;
  await act(() => vi.advanceTimersByTimeAsync(5000));
  expect(reads).toBe(2);
  expect(screen.getByText(/Access could not be verified/)).toBeInTheDocument();
  expect(screen.queryByText(/Certificate Expiry/)).not.toBeInTheDocument();
});

it('preserves the pending project, later edits and manual retry key across interruption and recovery', async () => {
  vi.useFakeTimers();
  sessionStorage.setItem('project-create-draft', JSON.stringify({
    customer: { kind: 'company', id: 'company', name: 'Sample' }, draft: { title: 'Original' },
  }));
  let finish!: (response: Response) => void;
  const pending = new Promise<Response>(resolve => { finish = resolve; });
  const posts: RequestInit[] = [];
  let ready = true;
  vi.stubGlobal('fetch', async (url: string, request: RequestInit) => {
    if (url === '/health/ready') return new Response(ready ? 'ready' : 'unavailable', { status: ready ? 200 : 503 });
    if (url === '/api/work/creation-clock') return Response.json({ timeZone: 'UTC', defaultDeadlineTime: '17:00' });
    if (url === '/api/work/projects') {
      posts.push(request);
      return pending;
    }
    return Response.json([], { headers: { 'X-CSRF-Token': 'synthetic' } });
  });
  await act(async () => open('employee', '/projects/new'));
  const title = screen.getByLabelText('Project title');
  expect(screen.queryByRole('alert')).not.toBeInTheDocument();
  await act(async () => { fireEvent.click(screen.getByText('Create project')); });
  ready = false;
  await act(() => vi.advanceTimersByTimeAsync(15000));
  expect(screen.getByText(/Keep this page open/)).toBeInTheDocument();
  expect(screen.getByText(/Creating project/)).toBeDisabled();
  await act(async () => finish(new Response(null, { status: 503 })));
  fireEvent.change(title, { target: { value: 'Later edits' } });
  ready = true;
  await act(() => vi.advanceTimersByTimeAsync(5000));
  expect(screen.getByText(/does not confirm any save/)).toBeInTheDocument();
  expect(screen.getByText(/project may still be saving/)).toBeInTheDocument();
  expect(screen.getByLabelText('Project title')).toBe(title);
  expect(title).toHaveValue('Later edits');
  expect(posts).toHaveLength(1);
  await act(async () => { fireEvent.click(screen.getByText('Retry the original save')); });
  expect(posts).toHaveLength(2);
  expect(posts[1].body).toEqual(posts[0].body);
  const keys = posts.map(request => new Headers(request.headers).get('Idempotency-Key'));
  expect(keys[0]).toBeTruthy();
  expect(keys[1]).toEqual(keys[0]);
});
