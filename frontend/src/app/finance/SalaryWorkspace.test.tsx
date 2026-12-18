import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { MemoryRouter } from 'react-router';
import { describe, expect, it, vi } from 'vitest';
import { ApiRequestError, type CurrentUser } from '../api/client';
import { viewAccountsPermission } from './accountClient';
import { SalaryWorkspace } from './SalaryWorkspace';
import { salaryRecordPaymentPermission } from './salaryPaymentClient';
import {
  salaryApprovePermission, salaryPreparePermission, salaryViewPermission,
  type SalaryClient, type SalaryDetail, type SalaryPage,
} from './salaryClient';

const draft: SalaryDetail = {
  id: 'period', employeeId: 'employee', employeeName: 'Nareh', month: '2026-10', status: 'draft', version: 1,
  components: { basePay: '250000', overtimeHours: '2.5', overtimeRate: '8000', jobPay: '25000', bonus: '10000', deductions: '5000' },
  net: '300000', currency: 'AMD', approval: null,
};
const approved: SalaryDetail = { ...draft, version: 2, status: 'approved', approval: { reviewedVersion: 1, approvedAt: '2026-11-01T08:00:00Z' } };
const viewer = [salaryViewPermission];
const preparer = [...viewer, salaryPreparePermission];
const approver = [...viewer, salaryApprovePermission];
const error = (status: number, code = 'TEST') => new ApiRequestError(status, code, 'Request denied or incomplete.');
const pageOf = <T,>(...items: T[]): SalaryPage<T> => ({ items, total: items.length, page: 1, pageSize: 50 });

function workspace(permissions: string[]) {
  const client = {
    employees: vi.fn<SalaryClient['employees']>().mockResolvedValue(pageOf({ employeeId: draft.employeeId, employeeName: draft.employeeName })),
    periods: vi.fn<SalaryClient['periods']>().mockResolvedValue(pageOf(draft)),
    detail: vi.fn<SalaryClient['detail']>().mockResolvedValue(draft),
    submit: vi.fn<SalaryClient['submit']>(),
    recover: vi.fn<SalaryClient['recover']>(),
    edit: vi.fn<SalaryClient['edit']>(),
  };
  const user: CurrentUser = { id: 'signed-in', roles: [], username: 'tester', permissions };
  const element = (next: CurrentUser) => <MemoryRouter><SalaryWorkspace user={next} client={client} /></MemoryRouter>;
  const rendered = render(element(user));
  return { client, setGrants: (grants: string[]) => rendered.rerender(element({ ...user, permissions: grants })),
    switchUser: (id: string) => rendered.rerender(element({ ...user, id })) };
}

const button = (name: string | RegExp) => screen.getByRole('button', { name });
const click = (name: string | RegExp) => fireEvent.click(button(name));
const change = (name: string | RegExp, value: string) => fireEvent.change(screen.getByLabelText(name), { target: { value } });

async function openDraft() {
  change('Employee name', 'nar');
  change('Filter by month', '2026-10');
  click('Find periods');
  fireEvent.click(await screen.findByRole('button', { name: /Nareh · 2026-10 · Draft/ }));
  await screen.findByText(/Net: 300,000 AMD/);
}

async function fillDraft() {
  click('New salary draft');
  change('Find an active employee', 'nare');
  click('Search employees');
  fireEvent.click(await screen.findByRole('button', { name: /Nareh Employee reference/ }));
  change(/Salary month/, '2026-10');
  change(/Base pay/, '300000');
}

function approve(version: number) {
  fireEvent.click(screen.getByRole('checkbox', { name: new RegExp(`reviewed version ${version}`) }));
  click('Approve reviewed draft');
}

describe('Salary workspace', () => {
  it('shows original arrears and effective net without payroll components', async () => {
    const { client } = workspace([...approver, salaryPreparePermission]);
    client.detail.mockResolvedValue({ ...approved, components: null, openingArrears: true,
      approval: { ...approved.approval!, amount: '350000' } });
    await openDraft();
    expect(screen.getByText(/Opening arrears.*350,000 AMD/)).toBeVisible();
    expect(screen.queryByText('Base pay')).toBeNull();
    expect(screen.queryByText('Edit draft')).toBeNull();
    expect(button('View employee settlement')).toBeEnabled();
  });

  it('issues no requests without salary visibility and hides loaded data on access loss', async () => {
    const { client, setGrants } = workspace([salaryPreparePermission, salaryApprovePermission, 'finance.view_accounts', 'people.view_employees']);
    expect(screen.getByRole('alert')).toHaveTextContent('Salary access is unavailable');
    expect(screen.queryByRole('button', { name: 'Find periods' })).not.toBeInTheDocument();
    expect(client.periods).not.toHaveBeenCalled();
    expect(client.employees).not.toHaveBeenCalled();
    setGrants(viewer);
    await openDraft();
    expect(client.periods).toHaveBeenCalledWith('nar', '2026-10', 1);
    expect(client.detail).toHaveBeenCalledWith('period');
    for (const action of ['New salary draft', 'Edit draft', 'Approve reviewed draft']) {
      expect(screen.queryByRole('button', { name: action })).not.toBeInTheDocument();
    }
    setGrants([]);
    expect(screen.queryByText(/Nareh|300,000 AMD/)).not.toBeInTheDocument();
    expect(client.periods).toHaveBeenCalledTimes(1);
  });

  it('recovers a dropped create only via explicit same-key retry after 404', async () => {
    const { client } = workspace(preparer);
    client.submit.mockRejectedValueOnce(error(0)).mockResolvedValueOnce(draft);
    client.recover.mockRejectedValueOnce(error(404));
    await fillDraft();
    click('Save draft');
    await screen.findByText(/result is uncertain/);
    expect(screen.queryByRole('button', { name: 'Retry identical request' })).not.toBeInTheDocument();
    click('Check original receipt');
    await screen.findByText(/No receipt was found/);
    expect(screen.queryByRole('button', { name: 'Save draft' })).not.toBeInTheDocument();
    click('Retry identical request');
    await screen.findByText(/Net: 300,000 AMD/);
    const intent = client.submit.mock.calls[0][0];
    expect(intent).toEqual({ kind: 'create', body: { employeeId: 'employee', month: '2026-10',
      components: { basePay: '300000', overtimeHours: '0', overtimeRate: '0', jobPay: '0', bonus: '0', deductions: '0' },
      idempotencyKey: expect.any(String) } });
    expect(client.recover).toHaveBeenCalledExactlyOnceWith({ kind: 'create', idempotencyKey: intent.body.idempotencyKey });
    expect(client.submit.mock.calls).toEqual([[intent], [intent]]);
    expect(screen.queryByRole('button', { name: 'Approve reviewed draft' })).not.toBeInTheDocument();
  });

  it('an approver without prepare must explicitly reread and review a stale draft', async () => {
    const { client } = workspace(approver);
    client.detail.mockResolvedValueOnce(draft).mockResolvedValueOnce({ ...draft, version: 2, net: '310000' });
    client.submit.mockRejectedValueOnce(error(409, 'CONCURRENCY_CONFLICT')).mockResolvedValueOnce(approved);
    await openDraft();
    expect(screen.queryByRole('button', { name: 'New salary draft' })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Edit draft' })).not.toBeInTheDocument();
    expect(button('Approve reviewed draft')).toBeDisabled();
    approve(1);
    await screen.findByText(/could not be approved as reviewed/);
    expect(client.detail).toHaveBeenCalledTimes(1);
    expect(screen.queryByRole('button', { name: 'Approve reviewed draft' })).not.toBeInTheDocument();
    click('Read current version');
    await screen.findByText(/Net: 310,000 AMD/);
    expect(button('Approve reviewed draft')).toBeDisabled();
    expect(client.submit).toHaveBeenCalledTimes(1);
    approve(2);
    await screen.findByText(/Salary approved/);
    expect(client.submit.mock.calls.map(([intent]) => intent.kind === 'approve' ? intent.body.expectedVersion : null)).toEqual([1, 2]);
    expect(client.employees).not.toHaveBeenCalled();
    expect(screen.queryByRole('button', { name: 'Approve reviewed draft' })).not.toBeInTheDocument();
  });

  it('recovers an approval whose response was lost and refreshes only by GET', async () => {
    const { client } = workspace(approver);
    client.submit.mockRejectedValueOnce(error(0));
    client.recover.mockResolvedValueOnce(approved);
    client.detail.mockResolvedValueOnce(draft).mockRejectedValueOnce(error(503)).mockResolvedValueOnce(approved);
    await openDraft();
    approve(1);
    await screen.findByText(/result is uncertain/);
    click('Check original receipt');
    await screen.findByText(/Approved · Version 2/);
    expect(client.recover).toHaveBeenCalledExactlyOnceWith({ kind: 'approve', idempotencyKey: client.submit.mock.calls[0][0].body.idempotencyKey });
    click('Refresh period');
    await screen.findByRole('button', { name: 'Read current version' });
    click('Read current version');
    await screen.findByText(/Approved · Version 2/);
    expect(client.submit).toHaveBeenCalledTimes(1);
    expect(client.detail).toHaveBeenCalledTimes(3);
  });

  it.each([
    ['approve', salaryRecordPaymentPermission, false],
    ['approve', viewAccountsPermission, true],
    ['create', viewAccountsPermission, false],
    ['create', salaryRecordPaymentPermission, true],
  ] as const)('keeps an uncertain %s locked and recoverable when %s changes (grant added: %s)', async (kind, permission, gain) => {
    const salaryGrants = kind === 'approve' ? approver : preparer;
    const full = [...salaryGrants, salaryRecordPaymentPermission, viewAccountsPermission];
    const partial = full.filter((grant) => grant !== permission);
    const { client, setGrants } = workspace(gain ? partial : full);
    client.submit.mockRejectedValueOnce(error(0));
    client.recover.mockResolvedValueOnce(kind === 'approve' ? approved : draft);
    if (kind === 'approve') {
      await openDraft();
      approve(1);
    } else {
      await fillDraft();
      click('Save draft');
    }
    await screen.findByText(/result is uncertain/);
    const original = client.submit.mock.calls[0][0];

    setGrants(gain ? full : partial);
    expect(screen.queryByRole('button', { name: /Approve reviewed draft|Save draft|New salary draft|Retry identical request|Find periods/ })).not.toBeInTheDocument();
    click('Check original receipt');
    await screen.findByText(kind === 'approve' ? /Salary approved/ : /Draft creation confirmed/);
    expect(client.recover).toHaveBeenCalledExactlyOnceWith({ kind, idempotencyKey: original.body.idempotencyKey });
    expect(client.submit).toHaveBeenCalledExactlyOnceWith(original);
  });

  it('a forbidden approval recovery removes facts and resubmission but keeps read-only recovery for the same user', async () => {
    const { client, setGrants } = workspace(approver);
    client.submit.mockRejectedValueOnce(error(0));
    client.recover.mockRejectedValueOnce(error(404)).mockRejectedValueOnce(error(403))
      .mockRejectedValueOnce(error(404)).mockResolvedValueOnce(approved);
    await openDraft();
    approve(1);
    await screen.findByText(/result is uncertain/);
    click('Check original receipt');
    await screen.findByRole('button', { name: 'Retry identical request' });
    click('Check original receipt');
    await screen.findByText(/Salary access is unavailable/);
    expect(screen.queryByText(/300,000 AMD|Nareh/)).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /Retry|Approve reviewed draft|Find periods/ })).not.toBeInTheDocument();
    expect(screen.queryByDisplayValue('nar')).not.toBeInTheDocument();
    setGrants([]);
    expect(screen.queryByRole('button', { name: 'Check original receipt' })).not.toBeInTheDocument();
    setGrants(approver);
    click('Check original receipt');
    await screen.findByText(/cannot be resubmitted here/);
    expect(screen.queryByRole('button', { name: /Retry|Approve reviewed draft|Find periods/ })).not.toBeInTheDocument();
    click('Check original receipt');
    await screen.findByText(/Approved · Version 2/);
    const receipt = { kind: 'approve', idempotencyKey: client.submit.mock.calls[0][0].body.idempotencyKey };
    expect(client.recover.mock.calls).toEqual([[receipt], [receipt], [receipt], [receipt]]);
    expect(client.submit).toHaveBeenCalledTimes(1);
  });

  it('recovers a create after a denied check, using only the same original receipt key', async () => {
    const { client } = workspace(preparer);
    client.submit.mockRejectedValueOnce(error(0));
    client.recover.mockRejectedValueOnce(error(403)).mockResolvedValueOnce(draft);
    await fillDraft();
    click('Save draft');
    await screen.findByText(/result is uncertain/);
    click('Check original receipt');
    await screen.findByText(/after access is restored/);
    expect(screen.queryByText(/Nareh|Employee reference/)).not.toBeInTheDocument();
    expect(screen.queryByDisplayValue('300000')).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /Retry|Save draft|New salary draft/ })).not.toBeInTheDocument();
    click('Check original receipt');
    await screen.findByText(/Draft creation confirmed/);
    const receipt = { kind: 'create', idempotencyKey: client.submit.mock.calls[0][0].body.idempotencyKey };
    expect(client.recover.mock.calls).toEqual([[receipt], [receipt]]);
    expect(client.submit).toHaveBeenCalledTimes(1);
  });

  it('does not infer identity from a name; a denied approval may only be checked, not resubmitted or checked by a different user', async () => {
    const { client, switchUser } = workspace(approver);
    client.submit.mockRejectedValueOnce(error(403));
    await openDraft();
    approve(1);
    await screen.findByText(/server may have denied approval/);
    expect(screen.queryByText(/Nareh/)).not.toBeInTheDocument();
    expect(button('Check original receipt')).toBeEnabled();
    expect(screen.queryByRole('button', { name: 'Approve reviewed draft' })).not.toBeInTheDocument();
    switchUser('someone-else');
    expect(screen.queryByRole('button', { name: 'Check original receipt' })).not.toBeInTheDocument();
    expect(client.recover).not.toHaveBeenCalled();
  });

  it('carries the full reference for same-name employees with matching ID prefixes and suffixes', async () => {
    const { client } = workspace([...preparer, salaryApprovePermission]);
    const first = { ...draft, id: 'first-period', employeeId: '01234567-89ab-4abc-8def-0123456789ab' };
    const second = { ...draft, id: 'second-period', employeeId: '01234567-89ab-4cab-8dfe-0123456789ab' };
    client.employees.mockResolvedValue(pageOf(first, second));
    client.periods.mockResolvedValue(pageOf(first, second));
    client.detail.mockResolvedValue(second);
    client.submit.mockResolvedValueOnce(second).mockResolvedValueOnce({ ...approved, id: second.id, employeeId: second.employeeId });
    click('New salary draft');
    click('Search employees');
    expect(await screen.findByRole('button', { name: new RegExp(first.employeeId) })).toBeEnabled();
    click(new RegExp(second.employeeId));
    expect(screen.getByText('Selected employee: Nareh')).toBeInTheDocument();
    expect(screen.getByText(second.employeeId)).toBeInTheDocument();
    expect(screen.queryByText(first.employeeId)).not.toBeInTheDocument();
    change(/Salary month/, '2026-10');
    change(/Base pay/, '300000');
    click('Save draft');
    await screen.findByText(/Draft creation confirmed/);
    expect(client.submit).toHaveBeenLastCalledWith(expect.objectContaining({ body: expect.objectContaining({ employeeId: second.employeeId }) }));
    click('Find periods');
    expect(await screen.findByRole('button', { name: new RegExp(`Draft.*${first.employeeId}`) })).toBeEnabled();
    click(new RegExp(`Draft.*${second.employeeId}`));
    expect(client.detail).toHaveBeenCalledExactlyOnceWith(second.id);
    fireEvent.click(await screen.findByRole('button', { name: 'Edit draft' }));
    expect(screen.getByRole('heading', { name: /Edit draft · version 1/ })).toBeInTheDocument();
    expect(screen.getAllByText(second.employeeId)).toHaveLength(2);
    click('Cancel');
    const detail = screen.getByRole('region', { name: 'Salary period detail' });
    expect(detail).toHaveTextContent(second.employeeId);
    expect(detail).not.toHaveTextContent(first.employeeId);
    approve(1);
    await screen.findByText(/Salary approved/);
    expect(client.submit).toHaveBeenLastCalledWith(expect.objectContaining({ kind: 'approve', id: second.id }));
  });

  it('rereads after an uncertain edit without retransmitting or editing an approved period', async () => {
    const { client } = workspace(preparer);
    client.detail.mockResolvedValueOnce(draft).mockResolvedValueOnce(approved);
    client.edit.mockRejectedValueOnce(error(0));
    await openDraft();
    click('Edit draft');
    change(/Base pay/, '275000');
    click('Save draft');
    await screen.findByText(/The edit was not confirmed/);
    expect(client.edit).toHaveBeenCalledExactlyOnceWith('period', 1, { ...draft.components, basePay: '275000' });
    expect(client.detail).toHaveBeenCalledTimes(2);
    await waitFor(() => expect(screen.queryByRole('button', { name: 'Edit draft' })).not.toBeInTheDocument());
  });
});
