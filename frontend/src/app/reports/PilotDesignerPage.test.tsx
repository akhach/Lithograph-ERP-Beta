import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { afterEach, expect, it, vi } from 'vitest';
import { PilotDesignerPage } from './PilotDesignerPage';

afterEach(() => vi.unstubAllGlobals());

const settings = { title: 'Original', constraints: { projectId: 'project', supplierId: 'supplier', orderId: 'old' },
  enabledInputs: ['supplierId'], replaceableDefaults: { supplierId: 'default' } };
const design = { id: 'known', revision: 3, publishedVersion: 1, draft: { settings }, recipients: ['recipient'] };

async function open() {
  fireEvent.change(screen.getByLabelText('Template ID'), { target: { value: 'known' } });
  fireEvent.click(screen.getByRole('button', { name: 'Open template' }));
  await screen.findByText('Draft revision 3 · Latest published version 1');
}

it('preserves all other settings, saves before an explicit publish, and uses the returned revision', async () => {
  const requests: { method: string; body: unknown }[] = [];
  vi.stubGlobal('fetch', vi.fn(async (url: string, options: RequestInit) => {
    if (url === '/api/auth/csrf') return new Response(null, { status: 204, headers: { 'X-CSRF-Token': 'test' } });
    if (options.method === 'GET') return Response.json(design);
    requests.push({ method: options.method!, body: JSON.parse(options.body as string) });
    return Response.json({ ...design, revision: requests.length + 3, publishedVersion: requests.length === 2 ? 2 : 1,
      draft: { settings: { ...settings, title: 'Changed', constraints: { projectId: 'project', supplierId: 'supplier' } } } });
  }));
  render(<PilotDesignerPage />);
  await open();
  fireEvent.change(screen.getByLabelText('Draft title'), { target: { value: 'Changed' } });
  fireEvent.change(screen.getByLabelText('Order constraint ID (optional)'), { target: { value: '' } });
  expect(screen.getByRole('button', { name: 'Publish draft' })).toBeDisabled();
  fireEvent.click(screen.getByRole('button', { name: 'Save draft' }));
  await screen.findByText('Draft saved; it is not published.');
  expect(requests).toEqual([{ method: 'PUT', body: { expectedRevision: 3, settings: {
    ...settings, title: 'Changed', constraints: { projectId: 'project', supplierId: 'supplier' },
  } } }]);
  fireEvent.click(screen.getByRole('button', { name: 'Publish draft' }));
  await screen.findByText('Draft published.');
  expect(requests[1]).toEqual({ method: 'POST', body: { expectedRevision: 4 } });
});

it('retains edits and blocks further writes after a stale revision until reopened', async () => {
  const fetcher = vi.fn(async (_url: string, options: RequestInit) => options.method === 'GET'
    ? Response.json(design) : Response.json({ code: 'CONCURRENCY_CONFLICT' }, { status: 409 }));
  vi.stubGlobal('fetch', fetcher);
  render(<PilotDesignerPage />);
  await open();
  fireEvent.change(screen.getByLabelText('Draft title'), { target: { value: 'My edit' } });
  fireEvent.click(screen.getByRole('button', { name: 'Save draft' }));
  await screen.findByText(/Stale revision/);
  expect(screen.getByLabelText('Draft title')).toHaveValue('My edit');
  expect(screen.getByRole('button', { name: 'Save draft' })).toBeDisabled();
  expect(screen.getByRole('button', { name: 'Publish draft' })).toBeDisabled();
  expect(fetcher).toHaveBeenCalledTimes(2);
});

it('clears the draft on a design access denial', async () => {
  vi.stubGlobal('fetch', vi.fn(async (_url: string, options: RequestInit) => options.method === 'GET'
    ? Response.json(design) : new Response('', { status: 403 })));
  render(<PilotDesignerPage />);
  await open();
  fireEvent.click(screen.getByRole('button', { name: 'Publish draft' }));
  await screen.findByText('Template is unavailable or access was denied.');
  expect(screen.queryByLabelText('Draft title')).not.toBeInTheDocument();
  expect(screen.queryByText(/Draft revision/)).not.toBeInTheDocument();
});

it('cannot write the loaded template after changing the lookup, and writes the newly opened template', async () => {
  const requests: { url: string; method: string; body: unknown }[] = [];
  vi.stubGlobal('fetch', vi.fn(async (url: string, options: RequestInit) => {
    if (url === '/api/auth/csrf') return new Response(null, { status: 204, headers: { 'X-CSRF-Token': 'test' } });
    if (options.method === 'GET') return Response.json(url.endsWith('/B')
      ? { ...design, id: 'B', revision: 9 } : { ...design, id: 'A' });
    requests.push({ url, method: options.method!, body: JSON.parse(options.body as string) });
    return Response.json({ ...design, id: 'B', revision: 10, draft: { settings: { ...settings, title: 'B edit' } } });
  }));
  render(<PilotDesignerPage />);
  fireEvent.change(screen.getByLabelText('Template ID'), { target: { value: 'A' } });
  fireEvent.click(screen.getByRole('button', { name: 'Open template' }));
  await screen.findByText('Loaded template ID: A');
  fireEvent.change(screen.getByLabelText('Draft title'), { target: { value: 'A edit' } });
  fireEvent.change(screen.getByLabelText('Template ID'), { target: { value: 'B' } });
  expect(screen.getByRole('button', { name: 'Save draft' })).toBeDisabled();
  expect(screen.getByRole('button', { name: 'Publish draft' })).toBeDisabled();
  fireEvent.click(screen.getByRole('button', { name: 'Save draft' }));
  fireEvent.click(screen.getByRole('button', { name: 'Publish draft' }));
  expect(requests).toEqual([]);
  fireEvent.click(screen.getByRole('button', { name: 'Open template' }));
  await screen.findByText('Loaded template ID: B');
  fireEvent.change(screen.getByLabelText('Draft title'), { target: { value: 'B edit' } });
  fireEvent.click(screen.getByRole('button', { name: 'Save draft' }));
  await screen.findByText('Draft saved; it is not published.');
  expect(requests[0]).toEqual({ url: '/api/reports/allocated-cost-templates/design/B', method: 'PUT',
    body: { expectedRevision: 9, settings: { ...settings, title: 'B edit' } } });
  fireEvent.click(screen.getByRole('button', { name: 'Publish draft' }));
  await screen.findByText('Draft published.');
  expect(requests[1]).toEqual({ url: '/api/reports/allocated-cost-templates/design/B/publish', method: 'POST',
    body: { expectedRevision: 10 } });
});

it('requires both creation inputs and replaces A with the returned B, without implicit writes', async () => {
  const requests: { url: string; method: string; body: unknown }[] = [];
  let resolveCreate!: (response: Response) => void;
  const pending = new Promise<Response>((resolve) => { resolveCreate = resolve; });
  const createdSettings = { title: 'New project', constraints: { projectId: 'project-b' }, enabledInputs: [], replaceableDefaults: {} };
  vi.stubGlobal('fetch', vi.fn(async (url: string, options: RequestInit) => {
    if (url === '/api/auth/csrf') return new Response(null, { status: 204, headers: { 'X-CSRF-Token': 'test' } });
    if (options.method === 'GET') return Response.json({ ...design, id: 'A' });
    requests.push({ url, method: options.method!, body: JSON.parse(options.body as string) });
    if (url.endsWith('/design')) return pending;
    return Response.json({ id: 'B', revision: 2, publishedVersion: 0,
      draft: { settings: { ...createdSettings, title: 'Edited B' } }, recipients: [] });
  }));
  render(<PilotDesignerPage />);
  const create = screen.getByRole('button', { name: 'Create draft' });
  expect(create).toBeDisabled();
  fireEvent.change(screen.getByLabelText('New draft title'), { target: { value: '   ' } });
  fireEvent.change(screen.getByLabelText('Project ID'), { target: { value: 'project-b' } });
  expect(create).toBeDisabled();
  fireEvent.change(screen.getByLabelText('New draft title'), { target: { value: ' New project ' } });
  fireEvent.change(screen.getByLabelText('Project ID'), { target: { value: ' ' } });
  expect(create).toBeDisabled();
  fireEvent.change(screen.getByLabelText('Project ID'), { target: { value: ' project-b ' } });
  fireEvent.change(screen.getByLabelText('Template ID'), { target: { value: 'A' } });
  fireEvent.click(screen.getByRole('button', { name: 'Open template' }));
  await screen.findByText('Loaded template ID: A');
  fireEvent.click(create);
  expect(create).toBeDisabled();
  fireEvent.click(create);
  expect(requests).toEqual([{ url: '/api/reports/allocated-cost-templates/design', method: 'POST', body: createdSettings }]);
  resolveCreate(Response.json({ id: 'B', revision: 1, publishedVersion: 0, draft: { settings: createdSettings }, recipients: [] }));
  await screen.findByText('Loaded template ID: B');
  expect(screen.getByLabelText('Template ID')).toHaveValue('B');
  expect(screen.getByText('Draft revision 1 · Latest published version none')).toBeInTheDocument();
  fireEvent.change(screen.getByLabelText('Draft title'), { target: { value: 'Edited B' } });
  fireEvent.click(screen.getByRole('button', { name: 'Save draft' }));
  await screen.findByText('Draft saved; it is not published.');
  expect(requests[1]).toEqual({ url: '/api/reports/allocated-cost-templates/design/B', method: 'PUT',
    body: { expectedRevision: 1, settings: { ...createdSettings, title: 'Edited B' } } });
  expect(requests).toHaveLength(2);
});

it('does not report a created draft when creation fails', async () => {
  vi.stubGlobal('fetch', vi.fn(async (url: string) => url === '/api/auth/csrf'
    ? new Response(null, { status: 204, headers: { 'X-CSRF-Token': 'test' } })
    : new Response('', { status: 400 })));
  render(<PilotDesignerPage />);
  fireEvent.change(screen.getByLabelText('New draft title'), { target: { value: 'Title' } });
  fireEvent.change(screen.getByLabelText('Project ID'), { target: { value: 'invalid' } });
  fireEvent.click(screen.getByRole('button', { name: 'Create draft' }));
  await screen.findByText(/Draft creation could not be confirmed/);
  expect(screen.queryByText('Project-scoped draft created; it is not published.')).not.toBeInTheDocument();
  expect(screen.queryByText(/Loaded template ID/)).not.toBeInTheDocument();
});

it('adds and removes one recipient using server-confirmed sets and revisions', async () => {
  const writes: { url: string; body: unknown }[] = [];
  let finish!: (response: Response) => void;
  const pending = new Promise<Response>((resolve) => { finish = resolve; });
  vi.stubGlobal('fetch', vi.fn(async (url: string, options: RequestInit) => {
    if (url === '/api/auth/csrf') return new Response(null, { status: 204, headers: { 'X-CSRF-Token': 'test' } });
    if (options.method === 'GET') return Response.json(design);
    writes.push({ url, body: JSON.parse(options.body as string) });
    if (writes.length === 1) return pending;
    return Response.json({ ...design, revision: 5, recipients: ['recipient'] });
  }));
  render(<PilotDesignerPage />);
  await open();
  fireEvent.change(screen.getByLabelText('Recipient user ID'), { target: { value: 'second' } });
  fireEvent.change(screen.getByLabelText('Draft title'), { target: { value: 'Unsaved' } });
  expect(screen.getByRole('button', { name: 'Add recipient' })).toBeDisabled();
  expect(screen.getByRole('button', { name: 'Remove recipient recipient' })).toBeDisabled();
  fireEvent.change(screen.getByLabelText('Draft title'), { target: { value: 'Original' } });
  fireEvent.change(screen.getByLabelText('Template ID'), { target: { value: 'other' } });
  expect(screen.getByRole('button', { name: 'Add recipient' })).toBeDisabled();
  fireEvent.change(screen.getByLabelText('Template ID'), { target: { value: 'known' } });
  fireEvent.click(screen.getByRole('button', { name: 'Add recipient' }));
  expect(screen.getByRole('button', { name: 'Add recipient' })).toBeDisabled();
  fireEvent.click(screen.getByRole('button', { name: 'Add recipient' }));
  expect(writes).toEqual([{ url: '/api/reports/allocated-cost-templates/design/known/recipients',
    body: { expectedRevision: 3, recipients: ['recipient', 'second'] } }]);
  finish(Response.json({ ...design, revision: 4, recipients: ['recipient', 'second'] }));
  await screen.findByText('Recipient added.');
  fireEvent.click(screen.getByRole('button', { name: 'Remove recipient second' }));
  await screen.findByText('Recipient removed.');
  expect(writes[1]).toEqual({ url: '/api/reports/allocated-cost-templates/design/known/recipients',
    body: { expectedRevision: 4, recipients: ['recipient'] } });
  expect(screen.getByText('recipient')).toBeInTheDocument();
});

it('blocks sharing after conflict without claiming success, and clears recipients on denial', async () => {
  let status = 409;
  const writes = vi.fn();
  vi.stubGlobal('fetch', vi.fn(async (_url: string, options: RequestInit) => {
    if (options.method === 'GET') return Response.json(design);
    writes();
    return new Response('', { status });
  }));
  render(<PilotDesignerPage />);
  await open();
  fireEvent.click(screen.getByRole('button', { name: 'Remove recipient recipient' }));
  await screen.findByText(/Stale revision/);
  expect(screen.queryByText('Recipient removed.')).not.toBeInTheDocument();
  expect(screen.getByRole('button', { name: 'Remove recipient recipient' })).toBeDisabled();
  fireEvent.click(screen.getByRole('button', { name: 'Open template' }));
  await waitFor(() => expect(screen.getByRole('button', { name: 'Remove recipient recipient' })).toBeEnabled());
  status = 403;
  fireEvent.click(screen.getByRole('button', { name: 'Remove recipient recipient' }));
  await screen.findByText('Template is unavailable or access was denied.');
  expect(screen.queryByText('recipient')).not.toBeInTheDocument();
  expect(screen.queryByText('Recipient removed.')).not.toBeInTheDocument();
  expect(writes).toHaveBeenCalledTimes(2);
});

it('clears an unsubmitted recipient when opening a different published template', async () => {
  const writes: { url: string; body: unknown }[] = [];
  const a = { ...design, id: 'A', recipients: ['a-confirmed'] };
  const b = { ...design, id: 'B', revision: 12, recipients: ['b-confirmed'] };
  vi.stubGlobal('fetch', vi.fn(async (url: string, options: RequestInit) => {
    if (url === '/api/auth/csrf') return new Response(null, { status: 204, headers: { 'X-CSRF-Token': 'test' } });
    if (options.method === 'GET') return Response.json(url.endsWith('/A') ? a : b);
    writes.push({ url, body: JSON.parse(options.body as string) });
    return Response.json({ ...b, revision: 13, recipients: ['b-confirmed', 'b-new'] });
  }));
  render(<PilotDesignerPage />);
  fireEvent.change(screen.getByLabelText('Template ID'), { target: { value: 'A' } });
  fireEvent.click(screen.getByRole('button', { name: 'Open template' }));
  await screen.findByText('Loaded template ID: A');
  fireEvent.change(screen.getByLabelText('Recipient user ID'), { target: { value: 'a-pending' } });
  fireEvent.change(screen.getByLabelText('Template ID'), { target: { value: 'B' } });
  fireEvent.click(screen.getByRole('button', { name: 'Open template' }));
  await screen.findByText('Loaded template ID: B');
  expect(screen.getByText('b-confirmed')).toBeInTheDocument();
  expect(screen.queryByText('a-confirmed')).not.toBeInTheDocument();
  expect(screen.getByLabelText('Recipient user ID')).toHaveValue('');
  expect(screen.getByRole('button', { name: 'Add recipient' })).toBeDisabled();
  expect(writes).toEqual([]);
  fireEvent.change(screen.getByLabelText('Recipient user ID'), { target: { value: 'b-new' } });
  fireEvent.click(screen.getByRole('button', { name: 'Add recipient' }));
  await screen.findByText('Recipient added.');
  expect(writes).toEqual([{ url: '/api/reports/allocated-cost-templates/design/B/recipients',
    body: { expectedRevision: 12, recipients: ['b-confirmed', 'b-new'] } }]);
});

it('clears a pending recipient when a design is discarded or a new draft is created', async () => {
  let failOpen = false;
  const created = { ...design, id: 'B', revision: 1, publishedVersion: 0, recipients: [] };
  vi.stubGlobal('fetch', vi.fn(async (url: string, options: RequestInit) => {
    if (url === '/api/auth/csrf') return new Response(null, { status: 204, headers: { 'X-CSRF-Token': 'test' } });
    if (options.method === 'GET') return failOpen ? new Response('', { status: 403 }) : Response.json(design);
    if (url.endsWith('/publish')) return Response.json({ ...created, revision: 2, publishedVersion: 1 });
    return Response.json(created);
  }));
  render(<PilotDesignerPage />);
  await open();
  fireEvent.change(screen.getByLabelText('Recipient user ID'), { target: { value: 'discarded' } });
  failOpen = true;
  fireEvent.click(screen.getByRole('button', { name: 'Open template' }));
  await screen.findByText(/Template could not be opened/);
  failOpen = false;
  fireEvent.click(screen.getByRole('button', { name: 'Open template' }));
  await screen.findByText('Loaded template ID: known');
  expect(screen.getByLabelText('Recipient user ID')).toHaveValue('');
  fireEvent.change(screen.getByLabelText('Recipient user ID'), { target: { value: 'old-template' } });
  fireEvent.change(screen.getByLabelText('New draft title'), { target: { value: 'New' } });
  fireEvent.change(screen.getByLabelText('Project ID'), { target: { value: 'project' } });
  fireEvent.click(screen.getByRole('button', { name: 'Create draft' }));
  await screen.findByText('Loaded template ID: B');
  fireEvent.click(screen.getByRole('button', { name: 'Publish draft' }));
  await screen.findByText('Draft published.');
  expect(screen.getByLabelText('Recipient user ID')).toHaveValue('');
  expect(screen.getByRole('button', { name: 'Add recipient' })).toBeDisabled();
});
