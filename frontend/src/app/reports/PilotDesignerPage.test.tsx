import { fireEvent, render, screen } from '@testing-library/react';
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
