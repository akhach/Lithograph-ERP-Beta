import { fireEvent, render, screen } from '@testing-library/react';
import { MemoryRouter } from 'react-router';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { ApiRequestError } from '../api/client';
import { LocalFinanceProfile } from '../finance/financeProfile';
import { BusinessInitialization } from './BusinessInitialization';
import { blank, openingClient, prepare, type Review } from './openingClient';
import { canOpen } from './openingAccess';

const saved: Review = {
  revision: 3, stage: 'draft', totals: { cash: 300000 }, documents: [], positions: [], history: [],
  draft: prepare({ ...blank, startingOn: '2026-10-15', accounts: [
    { reference: 'Drawer count', name: 'Desk', kind: 'cash', amount: 300000 },
  ] }),
};
const confirmed: Review = {
  ...saved, revision: 4, stage: 'completed',
  positions: [{ factId: 'tip', sourceId: 'source', kind: 'account', reference: 'Drawer count',
    amount: 300000, remaining: null, previousId: null }],
  documents: [{ reference: 'Project A', total: 800000, remaining: 100000 }],
};
function start(permissions = ['finance.view_loan_details', 'finance.record_loan_event']) {
  return render(<MemoryRouter><BusinessInitialization permissions={permissions} /></MemoryRouter>);
}
const click = (name: string | RegExp) => fireEvent.click(screen.getByRole('button', { name }));
const fill = (label: string, value: string) => fireEvent.change(screen.getByLabelText(label), { target: { value } });
async function choose(name: string, option: string) {
  fireEvent.mouseDown(await screen.findByRole('combobox', { name }));
  fireEvent.click(await screen.findByRole('option', { name: option }));
}
afterEach(() => { vi.restoreAllMocks(); vi.unstubAllGlobals(); });

describe('Business initialization', () => {
  it.each([false, undefined, true])('local draft with no employee or loan rows: confirmation indication %s', async allowed => {
    vi.spyOn(openingClient, 'read').mockResolvedValue({ ...saved, localConfirmationAllowed: allowed });
    const post = vi.spyOn(openingClient, 'post').mockResolvedValue(confirmed);
    render(<MemoryRouter><LocalFinanceProfile value={true}>
      <BusinessInitialization permissions={['finance.view_salary', 'finance.view_loan_details']} />
    </LocalFinanceProfile></MemoryRouter>);
    await screen.findByDisplayValue('Desk');
    expect(screen.queryByText(/Synthetic testing only/)).toBeNull();
    expect(screen.getByText(/Ordinary financial postings are blocked until/)).toBeVisible();
    click('6. Review');
    expect(screen.getByText('300,000 AMD')).toBeVisible();
    if (!allowed) {
      expect(screen.getByText(/Only the initial Director/)).toBeVisible();
      expect(screen.queryByText('Confirm opening once')).toBeNull();
      expect(post).not.toHaveBeenCalled();
      return;
    }
    expect(screen.getByText('Confirm opening once')).toBeDisabled();
    fireEvent.click(screen.getByRole('checkbox'));
    click('Confirm opening once');
    await screen.findByText('Current document balances');
    expect(post).toHaveBeenCalledTimes(1);
  });

  it('requires the server profile, Director role and opening permissions in the package', () => {
    const director = { id: 'a', roles: ['Director'], username: 'a', localFinancialOpening: true, permissions: [
      'finance.view_accounts', 'finance.manage_accounts', 'work.view_work', 'sales.agree_price',
      'sales.view_selling_price', 'finance.view_customer_money', 'finance.record_customer_receipts',
      'finance.allocate_customer_receipts', 'purchasing.record_purchases', 'costs.view_actual',
      'purchasing.allocate_purchase_costs', 'finance.record_supplier_payments',
      'finance.record_supplier_advances', 'finance.apply_supplier_advances',
    ] };
    expect(canOpen(director)).toBe(true);
    expect(canOpen({ ...director, localFinancialOpening: false })).toBe(false);
    expect(canOpen({ ...director, roles: [] })).toBe(false);
    expect(canOpen({ ...director, permissions: director.permissions.slice(1) })).toBe(false);
  });
  it('starts only on the no-draft response, preserves step edits and saves numeric AMD with CSRF', async () => {
    const fetch = vi.fn(async (url: string, init: RequestInit) => {
      if (url.endsWith('csrf')) return new Response('{}', { headers: { 'X-CSRF-Token': 'synthetic' } });
      if (init.method === 'GET') return new Response(JSON.stringify({ message: 'No opening draft.' }), { status: 404 });
      return new Response(JSON.stringify(saved));
    });
    vi.stubGlobal('fetch', fetch);
    start();
    await screen.findByLabelText('Starting date');
    expect(screen.getByText(/Synthetic testing only · Draft/)).toBeVisible();
    fill('Starting date', '2026-10-15');
    click('+ Add account');
    fill('Account name', 'Desk');
    fill('Statement / count reference', 'Drawer count');
    fill('Opening balance (AMD)', '300000');
    click('5. Loans'); click('+ Add loan');
    fill('Lender', 'Same lender'); fill('Reference', 'Loan 1'); fill('Historical date', '2026-10-10');
    fill('Opening principal (AMD)', '700000');
    click('1. Cash & bank');
    expect(screen.getByLabelText('Account name')).toHaveValue('Desk');
    click('6. Review');
    expect(screen.queryByText('Confirm opening once')).toBeNull();
    click('Save draft');
    await screen.findByText('300,000 AMD');
    const [url, init] = fetch.mock.calls.find(([, init]) => init.method === 'POST')!;
    expect(url).toBe('/api/finance/opening/draft');
    expect((init.headers as Headers).get('X-CSRF-Token')).toBe('synthetic');
    expect(JSON.parse(String(init.body))).toMatchObject({ expectedRevision: 0, draft: {
      accounts: saved.draft.accounts, loans: [{ principal: 700000, lender: 'Same lender' }], employees: [],
    } });
  });
  it('selects a project and employee, keeping the Work revision, customer, prior payment and original salary month', async () => {
    vi.spyOn(openingClient, 'read').mockResolvedValue(saved);
    const post = vi.spyOn(openingClient, 'post').mockResolvedValue({ ...saved, revision: 4 });
    const project = { id: 'project-id', referenceNumber: 'P41', title: 'Launch', version: 7,
      customer: { kind: 'company', id: 'company-id', name: 'Acme' } };
    vi.stubGlobal('fetch', vi.fn(async (url: string) => {
      if (url.endsWith('/projects/project-id')) return Response.json(project);
      const item = url.includes('allocation-targets') ? project : { employeeId: 'employee-id', employeeName: 'Nareh' };
      return Response.json({ items: [item], page: 1, pageSize: 50, total: 1 });
    }));
    start(['finance.view_salary', 'finance.prepare_salary', 'finance.approve_salary']);
    await screen.findByDisplayValue('Desk');
    click('2. Customers'); click('+ Add sale');
    await choose('Work type', 'Project');
    click('Choose project');
    fireEvent.click(await screen.findByRole('button', { name: /P41 · Launch/ }));
    await screen.findByText(/P41 · Launch · Acme/);
    fill('Reference', 'Launch price'); fill('Historical date', '2026-10-05'); fill('Agreed price (AMD)', '800000');
    await choose('Tax treatment', 'Includes tax');
    click('+ Add prior customer payment');
    fireEvent.change(screen.getAllByLabelText('Reference')[1], { target: { value: 'Launch deposit' } });
    fireEvent.change(screen.getAllByLabelText('Historical date')[1], { target: { value: '2026-10-10' } });
    fill('Previously paid (AMD)', '500000');
    click('4. Employees'); click('+ Add employee position'); click('Choose employee');
    fireEvent.click(await screen.findByRole('button', { name: /Nareh/ }));
    await screen.findByRole('button', { name: 'Change employee' });
    fill('Original month', '2026-09'); fill('Reference', 'Sep unpaid'); fill('Historical date', '2026-10-10');
    fill('Outstanding at start (AMD)', '180000');
    click('Save draft');
    await screen.findByText(/Revision 4/);
    expect(post.mock.calls[0][0]).toMatchObject({ draft: {
      sales: [{ ownerId: 'project-id', project: true, customerId: 'company-id', expectedVersion: 7,
        taxTreatment: 'includes_tax', price: 800000, payments: [{ amount: 500000, reference: 'Launch deposit' }] }],
      employees: [{ employeeId: 'employee-id', month: '2026-09', kind: 'salaryArrears', amount: 180000 }],
    } });
  });
  it('submits a historical purchase, allocation and prior supplier payment without Paid now', async () => {
    vi.spyOn(openingClient, 'read').mockResolvedValue(saved);
    const post = vi.spyOn(openingClient, 'post').mockResolvedValue({ ...saved, revision: 4 });
    vi.stubGlobal('fetch', vi.fn(async () => Response.json({
      items: [{ id: 'supplier-id', name: 'Board Mill', active: true }], page: 1, pageSize: 50, total: 1,
    })));
    start();
    await screen.findByDisplayValue('Desk');
    click('3. Suppliers'); click('+ Add purchase'); click('Choose supplier');
    fireEvent.click(await screen.findByRole('button', { name: /Board Mill/ }));
    await screen.findByText(/Change supplier/);
    fill('Invoice reference', 'Board invoice'); fill('Purchase date', '2026-10-10');
    await choose('Recoverable tax', 'Confirmed'); fill('Recoverable (AMD)', '40000');
    fill('Specifications', 'Board'); fill('Quantity', '100'); fill('Quantity unit', 'sheet');
    fill('Price basis', 'per sheet'); fill('Unit price (AMD)', '2400'); fill('Line total (AMD)', '240000');
    click('+ Add cost allocation'); await choose('Allocate to', 'Overhead'); fill('Allocated cost (AMD)', '200000');
    click('+ Add prior supplier payment'); fill('Reference', 'Board paid'); fill('Historical date', '2026-10-11');
    fill('Previously paid (AMD)', '150000'); click('Save draft');
    await screen.findByText(/Revision 4/);
    const request = post.mock.calls[0][0];
    expect(request).toMatchObject({ draft: { purchases: [{
      purchase: { supplierId: 'supplier-id', recoverableAmount: '40000', lines: [{ lineTotal: '240000' }] },
      allocations: [{ targetKind: 'overhead', amount: '200000' }], payments: [{ amount: 150000 }],
    }] } });
    expect(request).not.toHaveProperty('draft.purchases.0.purchase.payment');
  });
  it('keeps independent customer debt separate from an available supplier advance', async () => {
    vi.spyOn(openingClient, 'read').mockResolvedValue(saved);
    const post = vi.spyOn(openingClient, 'post').mockResolvedValue({ ...saved, revision: 4 });
    vi.stubGlobal('fetch', vi.fn(async (url: string) => {
      const party = url.includes('client-selection') || url.includes('/contacts/')
        ? { id: 'customer-id', kind: 'contact', name: 'Sample client', isActive: true }
        : { id: 'supplier-id', name: 'Board Mill', active: true };
      return Response.json(url.includes('?') ? { items: [party], page: 1, pageSize: 50, total: 1 } : party);
    }));
    start(['partners.view_partners']);
    await screen.findByDisplayValue('Desk');
    click('2. Customers'); click('+ Add customer balance'); click('Choose customer');
    fireEvent.click(await screen.findByRole('button', { name: /Select contact Sample client/ }));
    await screen.findByRole('button', { name: 'Change customer' });
    fill('Reference', 'Prior invoice'); fill('Historical date', '2026-10-04'); fill('Opening amount (AMD)', '90000');
    click('3. Suppliers'); click('+ Add supplier balance');
    await choose('Balance type', 'Advance paid'); click('Choose supplier');
    fireEvent.click(await screen.findByRole('button', { name: /Board Mill/ }));
    await screen.findByRole('button', { name: 'Change supplier' });
    fill('Reference', 'Deposit'); fill('Historical date', '2026-10-11'); fill('Opening amount (AMD)', '20000');
    click('Save draft');
    await screen.findByText(/Revision 4/);
    expect(post.mock.calls[0][0]).toMatchObject({ draft: { balances: [
      { kind: 'customerDebt', partyKind: 'contact', partyId: 'customer-id', amount: 90000 },
      { kind: 'supplierAdvance', partyKind: 'company', partyId: 'supplier-id', amount: 20000 },
    ] } });
  });
  it('resumes, explicitly confirms once and corrects the current fact with linked history', async () => {
    vi.spyOn(openingClient, 'read').mockResolvedValue(saved);
    const post = vi.spyOn(openingClient, 'post').mockResolvedValueOnce(confirmed).mockResolvedValueOnce({
      ...confirmed, revision: 5, history: [{ revision: 5, action: 'correction', actorUserId: 'director',
        reason: 'Updated count', recordedAt: '2026-10-16', draft: saved.draft, entries: [] }],
    });
    start();
    await screen.findByDisplayValue('Desk');
    click('6. Review');
    expect(screen.getByText('Confirm opening once')).toBeDisabled();
    fireEvent.click(screen.getByRole('checkbox'));
    click('Confirm opening once');
    await screen.findByText(/Outstanding 100,000 AMD/);
    expect(post).toHaveBeenCalledWith(expect.objectContaining({ path: 'confirm', confirm: true, expectedRevision: 3 }));
    expect(screen.queryByText('Confirm opening once')).toBeNull();
    click('Correct Drawer count');
    fill('Replacement amount (AMD)', '290000'); fill('Correction reason', 'Updated count');
    click('Confirm audited correction');
    await screen.findByText('Updated count');
    expect(post).toHaveBeenLastCalledWith(expect.objectContaining({
      path: 'corrections', factId: 'tip', expectedRevision: 4, amount: 290000, reason: 'Updated count', confirm: true,
    }));
  });
  it('holds the original request after response loss and even a rejected retry, then clears on denial', async () => {
    vi.spyOn(openingClient, 'read').mockResolvedValue(saved);
    const post = vi.spyOn(openingClient, 'post').mockRejectedValueOnce(new Error())
      .mockRejectedValueOnce(new ApiRequestError(409, 'STALE', 'Stale'))
      .mockRejectedValueOnce(new ApiRequestError(403, 'DENIED', 'Denied'));
    start();
    await screen.findByDisplayValue('Desk');
    fill('Account name', 'Private'); click('Save draft');
    await screen.findByText('Retry identical request');
    expect(post).toHaveBeenCalledTimes(1);
    click('Retry identical request');
    await screen.findByText('Retry identical request');
    click('Retry identical request');
    await screen.findByText(/Access lost/);
    expect(post.mock.calls[0]).toEqual(post.mock.calls[1]);
    expect(post.mock.calls[0]).toEqual(post.mock.calls[2]);
    expect(screen.queryByDisplayValue('Private')).toBeNull();
  });
  it('inspects changed history after a stale retry without attributing a newer revision to this save', async () => {
    const latest = { ...confirmed, history: [{ revision: 4, action: 'confirm', actorUserId: 'other-director',
      recordedAt: '2026-10-16', draft: saved.draft, entries: [], reason: null }] };
    const read = vi.spyOn(openingClient, 'read').mockResolvedValueOnce(saved).mockResolvedValueOnce(latest);
    const post = vi.spyOn(openingClient, 'post').mockRejectedValueOnce(new Error())
      .mockRejectedValueOnce(new ApiRequestError(409, 'STALE', 'Stale revision'));
    start();
    await screen.findByDisplayValue('Desk');
    fill('Account name', 'Pending drawer'); click('Save draft');
    await screen.findByText('Retry identical request');
    click('Retry identical request');
    await screen.findByText(/Retry rejected: Stale revision/);
    click('Inspect server review and history');
    await screen.findByText(/Read only · Server revision 4/);
    click(/#4 · confirm/);
    expect(screen.getByText(/Actor: other-director/)).toBeVisible();
    expect(screen.getByText(/Pending drawer/)).toBeInTheDocument();
    expect(screen.queryByText('Correct Drawer count')).toBeNull();
    expect(screen.queryByText('Save draft')).toBeNull();
    expect(screen.getByText('Stop recovery and use inspected state')).toBeDisabled();
    fireEvent.click(screen.getByRole('checkbox'));
    click('Stop recovery and use inspected state');
    expect(screen.getByText(/outcome remains unverified/)).toBeVisible();
    expect(screen.getByText('Correct Drawer count')).toBeEnabled();
    expect(read).toHaveBeenCalledTimes(2);
    expect(post).toHaveBeenCalledTimes(2);
    expect(post.mock.calls[1]).toEqual(post.mock.calls[0]);
  });
  it('allows deliberate exit after validation rejection and unchanged history, never after a failed read', async () => {
    vi.spyOn(openingClient, 'read').mockResolvedValueOnce(saved).mockRejectedValueOnce(new Error()).mockResolvedValue(saved);
    const post = vi.spyOn(openingClient, 'post').mockRejectedValueOnce(new Error())
      .mockRejectedValueOnce(new ApiRequestError(400, 'INVALID', 'Invalid opening'));
    start();
    await screen.findByDisplayValue('Desk');
    fill('Account name', 'Unverified'); click('Save draft');
    await screen.findByText('Retry identical request');
    click('Retry identical request');
    await screen.findByText(/Retry rejected: Invalid opening/);
    click('Inspect server review and history');
    await screen.findByText('The request could not be completed.');
    expect(screen.queryByText('Stop recovery and use inspected state')).toBeNull();
    click('Inspect server review and history');
    await screen.findByText(/original request could still commit/);
    expect(screen.queryByText('Confirm opening once')).toBeNull();
    fireEvent.click(screen.getByRole('checkbox'));
    click('Inspect server review and history');
    await screen.findByText(/original request could still commit/);
    expect(screen.getByText('Stop recovery and use inspected state')).toBeDisabled();
    fireEvent.click(screen.getByRole('checkbox'));
    click('Stop recovery and use inspected state');
    expect(screen.getByLabelText('Account name')).toHaveValue('Desk');
    expect(screen.getByText('Save draft')).toBeDisabled();
    expect(post).toHaveBeenCalledTimes(2);
  });
  it('keeps the exact confirmation after inspection and accepts an explicit successful retry', async () => {
    vi.spyOn(openingClient, 'read').mockResolvedValueOnce(saved).mockResolvedValue(confirmed);
    const post = vi.spyOn(openingClient, 'post').mockRejectedValueOnce(new Error()).mockResolvedValueOnce(confirmed);
    start();
    await screen.findByDisplayValue('Desk');
    click('6. Review'); fireEvent.click(screen.getByRole('checkbox')); click('Confirm opening once');
    await screen.findByText('Retry identical request');
    click('Inspect server review and history');
    await screen.findByText(/Read only · Server revision 4/);
    expect(post).toHaveBeenCalledTimes(1);
    click('Retry identical request');
    await screen.findByText('Correct Drawer count');
    expect(post).toHaveBeenCalledTimes(2);
    expect(post.mock.calls[1][0]).toBe(post.mock.calls[0][0]);
    expect(screen.queryByText('Retry identical request')).toBeNull();
  });
  it('clears protected recovery data when inspection loses authorization', async () => {
    vi.spyOn(openingClient, 'read').mockResolvedValueOnce(saved).mockResolvedValueOnce(confirmed)
      .mockRejectedValueOnce(new ApiRequestError(401, 'DENIED', 'Denied'));
    const post = vi.spyOn(openingClient, 'post').mockRejectedValueOnce(new Error());
    start();
    await screen.findByDisplayValue('Desk');
    fill('Account name', 'Private'); click('Save draft');
    await screen.findByText('Retry identical request');
    click('Inspect server review and history');
    await screen.findByText(/Read only · Server revision 4/);
    click('Inspect server review and history');
    await screen.findByText(/Access lost/);
    expect(screen.queryByText(/Private|Drawer count|Retry identical request/)).toBeNull();
    expect(post).toHaveBeenCalledTimes(1);
  });
  it('retains edits on a stale first attempt and never confirms unsaved changes', async () => {
    vi.spyOn(openingClient, 'read').mockResolvedValue(saved);
    const post = vi.spyOn(openingClient, 'post').mockRejectedValue(new ApiRequestError(409, 'STALE', 'Stale'));
    start();
    await screen.findByDisplayValue('Desk');
    fill('Account name', 'Other'); click('Save draft');
    await screen.findByText('Stale');
    expect(screen.getByLabelText('Account name')).toHaveValue('Other');
    click('6. Review');
    expect(screen.queryByText('Confirm opening once')).toBeNull();
    expect(post).toHaveBeenCalledTimes(1);
  });
});
