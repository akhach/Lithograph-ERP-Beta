import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { afterEach, expect, it, vi } from 'vitest';
import { PilotReportsPage } from './PilotReportsPage';

afterEach(() => vi.unstubAllGlobals());

it('uses the open receipt for each page and clears the report on access loss', async () => {
  let runs = 0;
  const fetchMock = vi.fn(async (url: string, options: RequestInit) => {
    if (url === '/api/reports/allocated-cost-templates') return Response.json([{ id: 'a', version: 1, title: 'Pilot' }]);
    if (url.endsWith('/a')) return Response.json({
      id: 'a', version: 1, openReceipt: 'receipt', definition: { settings: { title: 'Pilot', enabledInputs: ['orderId'], replaceableDefaults: {} } },
    });
    expect(new Headers(options.headers).get('X-Report-Open-Receipt')).toBe('receipt');
    runs += 1;
    if (runs === 3) return new Response('', { status: 404 });
    return Response.json({ id: 'a', version: 1, report: {
      totalCount: 51, total: '123', currency: 'AMD', page: runs, pageSize: 50, rows: [],
    } });
  });
  vi.stubGlobal('fetch', fetchMock);
  render(<PilotReportsPage />);
  fireEvent.mouseDown(await screen.findByRole('combobox', { name: 'Shared template' }));
  fireEvent.click(await screen.findByRole('option', { name: 'Pilot (v1)' }));
  expect(await screen.findByText('Pilot — version 1')).toBeInTheDocument();
  expect(screen.getByLabelText('Order ID')).toBeInTheDocument();
  expect(screen.queryByLabelText('Supplier ID')).not.toBeInTheDocument();
  fireEvent.click(screen.getByRole('button', { name: 'Run report' }));
  expect(await screen.findByText(/123 AMD · 51 allocations/)).toBeInTheDocument();
  fireEvent.click(screen.getByRole('button', { name: 'Next' }));
  expect(await screen.findByText('Page 2')).toBeInTheDocument();
  fireEvent.click(screen.getByRole('button', { name: 'Previous' }));
  expect(await screen.findByText('This template is unavailable. The report has been cleared.')).toBeInTheDocument();
  expect(screen.queryByText(/123 AMD/)).not.toBeInTheDocument();
  expect(screen.queryByText('Pilot — version 1')).not.toBeInTheDocument();
  await waitFor(() => expect(fetchMock).toHaveBeenCalledTimes(5));
});

it('shows the server zero for an authorized empty result', async () => {
  vi.stubGlobal('fetch', vi.fn(async (url: string) => {
    if (url === '/api/reports/allocated-cost-templates') return Response.json([{ id: 'a', version: 2, title: 'Empty' }]);
    if (url.endsWith('/a')) return Response.json({
      id: 'a', version: 2, openReceipt: 'receipt', definition: { settings: { title: 'Empty', enabledInputs: [], replaceableDefaults: {} } },
    });
    return Response.json({ id: 'a', version: 2, report: { totalCount: 0, total: '0', currency: 'AMD', page: 1, pageSize: 50, rows: [] } });
  }));
  render(<PilotReportsPage />);
  fireEvent.mouseDown(await screen.findByRole('combobox', { name: 'Shared template' }));
  fireEvent.click(await screen.findByRole('option', { name: 'Empty (v2)' }));
  fireEvent.click(await screen.findByRole('button', { name: 'Run report' }));
  expect(await screen.findByText(/0 AMD · 0 allocations/)).toBeInTheDocument();
  expect(screen.getByText('No allocations on this page.')).toBeInTheDocument();
});
