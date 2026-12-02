import { act, fireEvent, render, screen, within } from '@testing-library/react';
import { MemoryRouter } from 'react-router';
import { describe, expect, it, vi } from 'vitest';
import { ApiRequestError, type CurrentUser } from '../api/client';
import { viewAccountsPermission, type Account, type AccountHistory } from './accountClient';
import { SalaryWorkspace } from './SalaryWorkspace';
import { salaryViewPermission, type SalaryClient, type SalaryDetail } from './salaryClient';
import { salaryRecordPaymentPermission, type SalaryPaymentClient, type SalaryPaymentReceipt, type SalarySettlement } from './salaryPaymentClient';

const refA = '01234567-89ab-4abc-8def-0123456789ab';
const refB = '01234567-89ab-4cab-8dfe-0123456789ab';
const period: SalaryDetail = {
  id: 'october', employeeId: refB, employeeName: 'Synthetic Nareh', month: '2026-10', status: 'approved', version: 2,
  components: { basePay: '50000', overtimeHours: '0', overtimeRate: '0', jobPay: '0', bonus: '0', deductions: '0' },
  net: '50000', currency: 'AMD', approval: { reviewedVersion: 1, approvedAt: '2026-11-01T08:00:00Z' },
};
const account: Account = {
  id: 'funding-account', name: 'Desk cash', kind: 'cash', currency: 'AMD', openingAmount: '300000', openingOn: '2026-10-01',
  recordedAt: '2026-10-01', balance: '300000', responsibleEmployee: null,
};
const history: AccountHistory = {
  accountId: account.id, openingOn: account.openingOn, openingAmount: account.openingAmount, balance: '150000', currency: 'AMD',
  page: 1, pageSize: 50, totalCount: 1,
  entries: [{ id: 'recorded', transferId: null, direction: 'out', label: 'Outgoing payment',
    amount: '150000', currency: 'AMD', businessOn: '2026-11-28', postingSequence: 1,
    counterpartyAccountId: null, counterpartyAccountName: null, balanceAfter: '150000' }],
};
const grants = [salaryViewPermission, viewAccountsPermission, salaryRecordPaymentPermission];
const recordLabel = 'Record salary payment already made';
const recoverLabel = 'Check original receipt';
const refreshLabel = 'Refresh salary dues and account history';
const rejected = (status: number, errors?: Record<string, string[]>) => new ApiRequestError(status, 'TEST', 'Unexpected result', errors);
const dues: SalarySettlement = { employeeId: refB, periods: [
  { periodId: 'october', month: '2026-10', approved: '50000', remaining: '50000', payments: [] },
  { periodId: 'november', month: '2026-11', approved: '200000', remaining: '200000', payments: [] },
] };
const body = { employeeId: refB, accountId: account.id, amount: '150000', businessOn: '2026-11-28' };
const receipt: SalaryPaymentReceipt = { ...body, paymentId: 'recorded', allocations: [
  { periodId: 'october', amount: '50000', remaining: '0' },
  { periodId: 'november', amount: '100000', remaining: '100000' },
] };
function settled(from = receipt): SalarySettlement {
  return { employeeId: refB, periods: dues.periods.map((p, i) => ({
    ...p, remaining: from.allocations[i].remaining,
    payments: [{ businessOn: from.businessOn, allocated: from.allocations[i].amount, paymentAmount: from.amount }],
  })) };
}

function workspace(permissions = grants) {
  const client = {
    periods: vi.fn<SalaryClient['periods']>().mockResolvedValue({
      items: [{ ...period, id: 'someone-else', employeeId: refA }, period], total: 2, page: 1, pageSize: 50,
    }),
    detail: vi.fn<SalaryClient['detail']>().mockResolvedValue(period),
    employees: vi.fn<SalaryClient['employees']>(),
    submit: vi.fn<SalaryClient['submit']>(),
    recover: vi.fn<SalaryClient['recover']>(),
    edit: vi.fn<SalaryClient['edit']>(),
  };
  const payment = {
    settlement: vi.fn<SalaryPaymentClient['settlement']>().mockResolvedValueOnce(dues).mockResolvedValue(settled()),
    accounts: vi.fn<SalaryPaymentClient['accounts']>().mockResolvedValue({
      accounts: [account, { ...account, id: 'foreign', currency: 'EUR', name: 'Foreign cash' }],
      balanceTotal: account.balance, currency: 'AMD', totalCount: 2, page: 1, pageSize: 50,
    }),
    account: vi.fn<SalaryPaymentClient['account']>().mockResolvedValue({ ...account, balance: '150000' }),
    history: vi.fn<SalaryPaymentClient['history']>().mockResolvedValue(history),
    record: vi.fn<SalaryPaymentClient['record']>().mockResolvedValue(receipt),
    recover: vi.fn<SalaryPaymentClient['recover']>().mockResolvedValue(receipt),
  };
  const user: CurrentUser = {
    id: 'tester', roles: [], username: 'tester', permissions,
    employee: { fullName: period.employeeName, initials: 'SN', avatarColor: 'teal' },
  };
  const component = (u: CurrentUser) => <MemoryRouter><SalaryWorkspace user={u} client={client} paymentClient={payment} /></MemoryRouter>;
  const view = render(component(user));
  return { client, payment, setGrants: (next: string[]) => view.rerender(component({ ...user, permissions: next })),
    switchUser: () => view.rerender(component({ ...user, id: 'different-user' })) };
}

const button = (name: string | RegExp) => screen.getByRole('button', { name });
const click = (name: string | RegExp) => fireEvent.click(button(name));
const change = (label: string, value: string) => fireEvent.change(screen.getByLabelText(label), { target: { value } });
const region = (name: string) => within(screen.getByRole('region', { name }));

async function selectEmployee() {
  change('Employee name', 'Synthetic Nareh');
  click('Find periods');
  expect(await screen.findByRole('button', { name: new RegExp(refA) })).toBeVisible();
  click(new RegExp(refB));
  fireEvent.click(await screen.findByRole('button', { name: 'View employee settlement' }));
  await screen.findByRole('region', { name: 'Salary settlement' });
}

async function openPayment(amount = '150000') {
  await selectEmployee();
  click(recordLabel);
  const accountSelect = await screen.findByRole('combobox', { name: 'Funding account' });
  fireEvent.mouseDown(accountSelect);
  expect(screen.queryByRole('option', { name: /Foreign cash/ })).not.toBeInTheDocument();
  fireEvent.click(await screen.findByRole('option', { name: /Desk cash/ }));
  change('Payment amount (AMD)', amount);
  expect(button('Review payment')).toBeDisabled();
  change('Business date', '2026-11-28');
}

function editSplit(first: string, second: string) {
  click('Edit the split');
  change('Allocate to 2026-10 (AMD)', first);
  change('Allocate to 2026-11 (AMD)', second);
}

function submit() {
  click('Review payment');
  click('Record reviewed payment');
}

describe('Salary payment staff UI', () => {
  it('keeps account-only users out and only requests salary data for a salary-only viewer', async () => {
    const { client, payment, setGrants } = workspace([viewAccountsPermission, salaryRecordPaymentPermission]);
    expect(screen.getByRole('alert')).toHaveTextContent('Salary access is unavailable');
    expect(screen.queryByRole('button', { name: 'Find periods' })).not.toBeInTheDocument();
    expect(client.periods).not.toHaveBeenCalled();
    expect(payment.settlement).not.toHaveBeenCalled();
    payment.settlement.mockReset().mockResolvedValue(settled());
    setGrants([salaryViewPermission, salaryRecordPaymentPermission]); // No account view.
    await selectEmployee();
    expect(client.detail).toHaveBeenCalledExactlyOnceWith(period.id);
    expect(payment.settlement).toHaveBeenCalledExactlyOnceWith(refB);
    expect(region('Salary settlement').getByText(refB)).toBeVisible();
    expect(region('Salary settlement').queryByText(refA)).not.toBeInTheDocument();
    expect(region('Salary due for 2026-10').getByText(/Approved: 50,000 AMD · Remaining due: 0 AMD/)).toBeVisible();
    expect(region('Salary due for 2026-11').getByText(/2026-11-28 · Payment: 150,000 AMD · Allocated to this period: 100,000 AMD/)).toBeVisible();
    expect(screen.queryByRole('button', { name: recordLabel })).not.toBeInTheDocument();
    for (const noFunding of [payment.accounts, payment.account, payment.history, payment.record, payment.recover]) {
      expect(noFunding).not.toHaveBeenCalled();
    }
    setGrants([salaryViewPermission, viewAccountsPermission]); // No recorder grant, even with both views.
    await selectEmployee();
    expect(screen.queryByRole('button', { name: recordLabel })).not.toBeInTheDocument();
    expect(payment.accounts).not.toHaveBeenCalled();
    expect(client.employees).not.toHaveBeenCalled();
  });

  it('reviews oldest first without requiring prepare/approve and shows the server receipt and refreshed reads', async () => {
    const { client, payment } = workspace();
    await openPayment();
    expect(client.employees).not.toHaveBeenCalled();
    expect(region('Oldest-first preview').getByText(/2026-10: 50,000 AMD/)).toBeVisible();
    expect(region('Oldest-first preview').getByText(/2026-11: 100,000 AMD/)).toBeVisible();
    expect(screen.queryByRole('heading', { name: 'Confirmed allocation' })).not.toBeInTheDocument();
    click('Review payment');
    expect(region('Record salary payment').getByText(refB)).toBeVisible();
    expect(region('Record salary payment').queryByText(refA)).not.toBeInTheDocument();
    expect(screen.getByText(/using current dues when recording/)).toBeVisible();
    expect(screen.getByText(/does not send money or create salary expense/)).toBeVisible();
    expect(payment.record).not.toHaveBeenCalled();
    click('Record reviewed payment');
    await screen.findByRole('heading', { name: 'Confirmed allocation' });
    expect(payment.record).toHaveBeenCalledExactlyOnceWith({ ...body, idempotencyKey: expect.any(String) });
    expect(region('Confirmed salary payment').getByText(/2026-10 · Allocated 50,000 AMD · Remaining due at receipt: 0 AMD/)).toBeVisible();
    expect(region('Confirmed salary payment').getByText(/2026-11 · Allocated 100,000 AMD · Remaining due at receipt: 100,000 AMD/)).toBeVisible();
    expect(screen.queryByRole('region', { name: 'Oldest-first preview' })).not.toBeInTheDocument();
    expect(await screen.findByText('Current balance: 150,000 AMD')).toBeVisible();
    expect(region('Funding account history').getByText('2026-11-28 · Outgoing payment · 150,000 AMD')).toBeVisible();
    expect(payment.settlement.mock.calls).toEqual([[refB], [refB]]);
    expect(payment.account).toHaveBeenCalledExactlyOnceWith(account.id);
    expect(payment.history).toHaveBeenCalledExactlyOnceWith(account.id);
  });

  it('posts exactly the reviewed period IDs and amounts for an edited split', async () => {
    const { payment } = workspace();
    const explicit = { ...receipt, allocations: [
      { periodId: 'october', amount: '30000', remaining: '20000' },
      { periodId: 'november', amount: '120000', remaining: '80000' },
    ] };
    payment.record.mockResolvedValueOnce(explicit);
    payment.settlement.mockResolvedValue(settled(explicit));
    await openPayment();
    editSplit('60000', '90000');
    expect(button('Review payment')).toBeDisabled(); // An individually excessive line, despite a matching total.
    change('Allocate to 2026-10 (AMD)', '30000');
    expect(button('Review payment')).toBeDisabled(); // Wrong total.
    change('Allocate to 2026-11 (AMD)', '120000');
    click('Review payment');
    expect(region('Exact split to record').getByText('2026-10: 30,000 AMD')).toBeVisible();
    expect(region('Exact split to record').getByText('2026-11: 120,000 AMD')).toBeVisible();
    click('Record reviewed payment');
    await screen.findByRole('heading', { name: 'Confirmed allocation' });
    expect(payment.record).toHaveBeenCalledExactlyOnceWith({ ...body, idempotencyKey: expect.any(String), allocations: [
      { periodId: 'october', amount: '30000' }, { periodId: 'november', amount: '120000' },
    ] });
    expect(region('Confirmed salary payment').getByText(/Allocated 30,000 AMD · Remaining due at receipt: 20,000 AMD/)).toBeVisible();
    expect(region('Confirmed salary payment').getByText(/Allocated 120,000 AMD · Remaining due at receipt: 80,000 AMD/)).toBeVisible();
  });

  it('does not round, clamp or submit 260,000 against 250,000 due', async () => {
    const { payment } = workspace();
    await openPayment('260000');
    expect(screen.getByText(/The whole entry is unrecorded/)).toBeVisible();
    expect(button('Review payment')).toBeDisabled();
    expect(screen.queryByRole('region', { name: 'Oldest-first preview' })).not.toBeInTheDocument();
    expect(screen.getByLabelText('Payment amount (AMD)')).toHaveValue('260000');
    change('Payment amount (AMD)', '1.5');
    expect(button('Review payment')).toBeDisabled();
    expect(payment.record).not.toHaveBeenCalled();
  });

  it('does not reallocate a stale edited split or record a smaller payment after a rejection', async () => {
    const { payment } = workspace();
    payment.record.mockRejectedValueOnce(rejected(400, { allocations: ['Allocate within the unpaid approved periods.'] }));
    await openPayment();
    editSplit('30000', '120000');
    submit();
    await screen.findByText(/Payment was not recorded.*Allocate within the unpaid/);
    expect(screen.queryByRole('heading', { name: 'Confirmed allocation' })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: recordLabel })).not.toBeInTheDocument();
    click('View employee settlement');
    await screen.findByRole('region', { name: 'Salary settlement' });
    expect(payment.record).toHaveBeenCalledTimes(1);
    expect(payment.recover).not.toHaveBeenCalled();
    expect(payment.account).not.toHaveBeenCalled();
  });

  it('confirms the returned allocation when current dues differ from the oldest-first preview', async () => {
    const { payment } = workspace();
    payment.record.mockResolvedValueOnce({ ...receipt, allocations: [{ periodId: 'november', amount: '150000', remaining: '50000' }] });
    await openPayment();
    submit();
    await screen.findByRole('heading', { name: 'Confirmed allocation' });
    expect(region('Confirmed salary payment').getByText(/2026-11 · Allocated 150,000 AMD/)).toBeVisible();
    expect(region('Confirmed salary payment').queryByText(/Allocated 50,000 AMD/)).not.toBeInTheDocument();
  });

  it('requires recovery first and allows only an explicit identical replay after 404, even for an edited split', async () => {
    const { payment } = workspace();
    payment.record.mockRejectedValueOnce(rejected(409));
    payment.recover.mockRejectedValueOnce(rejected(404));
    await openPayment();
    editSplit('30000', '120000');
    click('Review payment');
    const submitButton = button('Record reviewed payment');
    fireEvent.click(submitButton);
    fireEvent.click(submitButton);
    await screen.findByText(/The result is uncertain/);
    expect(screen.queryByRole('button', { name: 'Retry identical request' })).not.toBeInTheDocument();
    expect(payment.record).toHaveBeenCalledTimes(1);
    click(recoverLabel);
    await screen.findByText(/No receipt was found yet/);
    expect(payment.record).toHaveBeenCalledTimes(1);
    expect(payment.recover).toHaveBeenCalledExactlyOnceWith(payment.record.mock.calls[0][0].idempotencyKey);
    click('Retry identical request');
    await screen.findByRole('heading', { name: 'Confirmed allocation' });
    expect(payment.record.mock.calls).toEqual([payment.record.mock.calls[0], payment.record.mock.calls[0]]);
  });

  it('recovers a committed response that was lost and preserves the receipt through a refresh failure with read-only retry', async () => {
    const { payment } = workspace();
    payment.record.mockRejectedValueOnce(rejected(0));
    payment.history.mockRejectedValueOnce(rejected(503));
    await openPayment();
    submit();
    await screen.findByText(/The result is uncertain/);
    click(recoverLabel);
    await screen.findByText(/the latest salary dues or account figures could not be refreshed/);
    expect(region('Confirmed salary payment').getByText(/Salary payment recorded/)).toBeVisible();
    expect(screen.queryByRole('button', { name: /Retry identical|Record reviewed/ })).not.toBeInTheDocument();
    click(refreshLabel);
    expect(await screen.findByText('Current balance: 150,000 AMD')).toBeVisible();
    expect(payment.record).toHaveBeenCalledTimes(1);
    expect(payment.recover).toHaveBeenCalledExactlyOnceWith(payment.record.mock.calls[0][0].idempotencyKey);
    expect(payment.history).toHaveBeenCalledTimes(2);
    expect(payment.account).toHaveBeenCalledTimes(2);
    expect(payment.settlement).toHaveBeenCalledTimes(3);
  });

  it('checks one history page per action and retries a failed page 2 without reposting, matching the exact receipt ID', async () => {
    const { payment } = workspace();
    const [backdated] = history.entries;
    // Same amount, date and label are deliberately not sufficient to match.
    const unrelated = Array.from({ length: 50 }, (_, i) => ({ ...backdated, id: `unrelated-${i + 1}` }));
    payment.history.mockResolvedValueOnce({ ...history, entries: unrelated, totalCount: 52 })
      .mockRejectedValueOnce(rejected(503))
      .mockResolvedValueOnce({ ...history, entries: [{ ...backdated, id: 'same-page-unrelated' }, backdated], page: 2, totalCount: 52 });
    await openPayment();
    submit();
    await screen.findByText(/No movement matching the receipt.*through page 1/);
    expect(payment.history.mock.calls).toEqual([[account.id]]);
    expect(region('Funding account history').queryByText(/Outgoing payment/)).not.toBeInTheDocument();
    click('Check next history page');
    await screen.findByText('History page 2 could not be read.');
    expect(region('Confirmed salary payment').getByText(/Salary payment recorded/)).toBeVisible();
    expect(region('Funding account history').queryByText(/Outgoing payment/)).not.toBeInTheDocument();
    click('Retry history page 2');
    await screen.findByText('Movement reference: recorded · History page 2');
    expect(region('Funding account history').getByText('2026-11-28 · Outgoing payment · 150,000 AMD')).toBeVisible();
    expect(region('Funding account history').queryByText(/same-page-unrelated|Check next history page/)).not.toBeInTheDocument();
    expect(payment.history.mock.calls).toEqual([[account.id], [account.id, 2], [account.id, 2]]);
    expect(payment.account).toHaveBeenCalledTimes(1);
    expect(payment.settlement).toHaveBeenCalledTimes(2);
    expect(payment.record).toHaveBeenCalledTimes(1);
  });

  it('keeps the receipt if all examined history pages miss and can restart the lookup', async () => {
    const { payment } = workspace();
    payment.history.mockResolvedValueOnce({ ...history, pageSize: 1, totalCount: 2, entries: [{ ...history.entries[0], id: 'not-this' }] })
      .mockResolvedValueOnce({ ...history, page: 2, pageSize: 1, totalCount: 2, entries: [{ ...history.entries[0], id: 'not-this-either' }] });
    await openPayment();
    submit();
    fireEvent.click(await screen.findByRole('button', { name: 'Check next history page' }));
    await screen.findByText(/No movement matching the receipt.*through page 2.*The payment is confirmed/);
    expect(region('Confirmed salary payment').getByText(/Salary payment recorded/)).toBeVisible();
    expect(screen.queryByRole('button', { name: 'Check next history page' })).not.toBeInTheDocument();
    click('Recheck history from page 1');
    await screen.findByText('Movement reference: recorded · History page 1');
    expect(payment.history.mock.calls).toEqual([[account.id], [account.id, 2], [account.id, 1]]);
    expect(payment.record).toHaveBeenCalledTimes(1);
  });

  it.each(['POST', 'recovery'] as const)('clears sensitive data and discards resubmission after forbidden %s', async (denial) => {
    const { payment, setGrants } = workspace();
    payment.record.mockRejectedValueOnce(rejected(denial === 'POST' ? 403 : 0));
    if (denial === 'recovery') payment.recover.mockRejectedValueOnce(rejected(404)).mockRejectedValueOnce(rejected(403));
    payment.recover.mockRejectedValueOnce(rejected(404));
    await openPayment();
    submit();
    if (denial === 'recovery') {
      await screen.findByText(/The result is uncertain/);
      click(recoverLabel);
      fireEvent.click(await screen.findByRole('button', { name: recoverLabel }));
    }
    await screen.findByText(/Only a read-only check/);
    expect(screen.queryByText(/Synthetic Nareh|Desk cash|Employee reference|150,000 AMD/)).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /Retry identical|Record reviewed|Find periods/ })).not.toBeInTheDocument();
    setGrants([salaryViewPermission]);
    expect(button(recoverLabel)).toBeDisabled();
    setGrants([]);
    expect(screen.queryByRole('button', { name: recoverLabel })).not.toBeInTheDocument();
    setGrants(grants);
    click(recoverLabel);
    await screen.findByText(/cannot be resubmitted here/);
    expect(screen.queryByRole('button', { name: 'Retry identical request' })).not.toBeInTheDocument();
    click(recoverLabel);
    await screen.findByRole('heading', { name: 'Confirmed allocation' });
    expect(payment.recover.mock.calls.flat()).toEqual(Array(denial === 'POST' ? 2 : 4).fill(payment.record.mock.calls[0][0].idempotencyKey));
    expect(payment.record).toHaveBeenCalledTimes(1);
  });

  it('drops the key and does not request follow-up reads for another user after an in-flight POST', async () => {
    const { payment, switchUser } = workspace();
    let complete!: (value: SalaryPaymentReceipt) => void;
    payment.record.mockReturnValueOnce(new Promise((resolve) => { complete = resolve; }));
    await openPayment();
    submit();
    switchUser();
    complete(receipt);
    await Promise.resolve();
    expect(button('Find periods')).toBeEnabled();
    expect(screen.queryByRole('button', { name: recoverLabel })).not.toBeInTheDocument();
    expect(screen.queryByText(/Synthetic Nareh|Salary payment recorded/)).not.toBeInTheDocument();
    expect(payment.history).not.toHaveBeenCalled();
    expect(payment.account).not.toHaveBeenCalled();
    expect(payment.recover).not.toHaveBeenCalled();
  });

  it('discards a payment draft when account visibility is lost and does not restore it with authority', async () => {
    const { payment, setGrants } = workspace();
    await openPayment();
    setGrants([salaryViewPermission, salaryRecordPaymentPermission]);
    expect(screen.queryByRole('combobox', { name: 'Funding account' })).not.toBeInTheDocument();
    expect(screen.queryByText(/Desk cash/)).not.toBeInTheDocument();
    expect(region('Salary settlement').getByText(refB)).toBeVisible();
    setGrants(grants);
    click(recordLabel);
    expect(screen.getByLabelText('Payment amount (AMD)')).toHaveValue('');
    expect(screen.getByLabelText('Business date')).toHaveValue('');
    expect(payment.record).not.toHaveBeenCalled();
    await screen.findByRole('combobox', { name: 'Funding account' });
  });

  it('keeps only the original read-only key after a recording grant changes during a POST', async () => {
    const { payment, setGrants } = workspace();
    let complete!: (value: SalaryPaymentReceipt) => void;
    payment.record.mockReturnValueOnce(new Promise((resolve) => { complete = resolve; }));
    payment.recover.mockRejectedValueOnce(rejected(404));
    await openPayment();
    submit();
    setGrants([salaryViewPermission, viewAccountsPermission]);
    expect(button(recoverLabel)).toBeDisabled();
    expect(screen.queryByText(/Desk cash|Salary payment recorded/)).not.toBeInTheDocument();
    setGrants(grants);
    await act(async () => { complete(receipt); });
    expect(payment.history).not.toHaveBeenCalled();
    expect(payment.account).not.toHaveBeenCalled();
    click(recoverLabel);
    await screen.findByText(/cannot be resubmitted here/);
    expect(screen.queryByRole('button', { name: 'Retry identical request' })).not.toBeInTheDocument();
    expect(payment.recover).toHaveBeenCalledExactlyOnceWith(payment.record.mock.calls[0][0].idempotencyKey);
    expect(payment.record).toHaveBeenCalledTimes(1);
  });

  it('clears a confirmed receipt when a refresh denies access, even if another read fails transiently', async () => {
    const { payment } = workspace();
    payment.account.mockRejectedValueOnce(rejected(503));
    payment.history.mockRejectedValueOnce(rejected(403));
    await openPayment();
    submit();
    await screen.findByText(/Only a read-only check/);
    expect(screen.queryByRole('region', { name: 'Confirmed salary payment' })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: refreshLabel })).not.toBeInTheDocument();
    expect(payment.record).toHaveBeenCalledTimes(1);
  });
});
