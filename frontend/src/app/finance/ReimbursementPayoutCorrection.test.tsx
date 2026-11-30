import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { ThemeProvider } from '@mui/material/styles';
import { MemoryRouter } from 'react-router';
import { describe, expect, it, vi } from 'vitest';
import { theme } from '../../theme/theme';
import { ApiRequestError, type CurrentUser } from '../api/client';
import { CashBankPage } from './CashBankPage';
import { viewAccountsPermission, type Account, type AccountsClient } from './accountClient';
import { viewEmployeeMoneyPermission, type ExpenseAdvanceClient } from './expenseAdvanceClient';
import { recordReimbursementPayoutsPermission } from './reimbursementPayoutClient';
import type {
  ReimbursementCorrectionList,
  ReimbursementCorrectionReceipt,
  ReimbursementCorrectionRequest,
} from './reimbursementPayoutCorrectionClient';

const title = 'Correct a recorded reimbursement payout';
const declaration = 'This corrects a recording mistake. It does not mean the money moved again.';
const reason = 'Only 4,000 AMD was paid.';
const date = '2026-11-28';
const account: Account = {
  id: 'cash', name: 'Desk cash', kind: 'cash', currency: 'AMD', openingAmount: '30000',
  openingOn: '2026-10-01', balance: '24000', recordedAt: date, responsibleEmployee: null,
};
const director: CurrentUser = {
  id: 'director', username: 'director', roles: ['Director'], permissions: [viewAccountsPermission, viewEmployeeMoneyPermission],
};

function scenario({ user = director, full = false }: { user?: CurrentUser; full?: boolean } = {}) {
  let current: ReimbursementCorrectionList = {
    reimbursementId: 'approval', approvedAmount: '10000', paidAmount: full ? '10000' : '6000',
    remainingAmount: full ? '0' : '4000', currency: 'AMD',
    entries: [{
      payoutId: 'payout', targetPayoutId: 'payout', targetCorrectionId: null, voided: false,
      accountId: 'cash', accountName: 'Desk cash', amount: full ? '10000' : '6000', businessOn: date,
    }],
  };
  let recorded: ReimbursementCorrectionReceipt | null = null;
  let recordedKey: string | null = null;
  const commit = vi.fn((body: ReimbursementCorrectionRequest) => {
    const replacement = body.action === 'replace' ? body : null;
    current = {
      ...current, paidAmount: replacement?.amount ?? '0',
      remainingAmount: String(10_000 - Number(replacement?.amount ?? '0')),
      entries: [{
        ...current.entries[0], targetPayoutId: null, targetCorrectionId: replacement ? 'correction' : null,
        voided: !replacement, amount: replacement?.amount ?? null,
      }],
    };
    recorded = {
      ...current, id: 'correction', payoutId: 'payout', action: body.action,
      targetPayoutId: 'targetPayoutId' in body ? body.targetPayoutId : null,
      targetCorrectionId: 'targetCorrectionId' in body ? body.targetCorrectionId : null,
      reason: body.reason, declaration, recordedAt: date,
      accountId: replacement?.accountId ?? null, amount: replacement?.amount ?? null, businessOn: replacement?.businessOn ?? null,
    };
    recordedKey = body.idempotencyKey;
    return recorded;
  });
  const correct = vi.fn(async (body: ReimbursementCorrectionRequest) => commit(body));
  const read = vi.fn(async () => current);
  const resolve = vi.fn(async (key: string) => {
    if (!recorded || key !== recordedKey) throw new ApiRequestError(404, 'NOT_FOUND', 'not found');
    return recorded;
  });
  const list = vi.fn(async ({ outstandingOnly = true } = {}) => {
    const items = outstandingOnly && current.remainingAmount === '0' ? [] : [{
      reimbursementId: 'approval', employeeId: 'employee', employeeName: 'Nareh Buyer',
      approvedAt: date, approved: current.approvedAmount, paid: current.paidAmount, remaining: current.remainingAmount, currency: 'AMD',
    }];
    return { items, page: 1, pageSize: 50, total: items.length };
  });
  const record = vi.fn();
  const listing: AccountsClient['list'] = async (search) => ({
    accounts: search === 'not on this page' ? [] : [
      { ...account, balance: String(30_000 - Number(current.paidAmount)) },
      { ...account, id: 'foreign', currency: 'USD', name: 'USD bank' },
    ],
    currency: 'AMD', balanceTotal: String(30_000 - Number(current.paidAmount)), page: 1, pageSize: 50, totalCount: 2,
  });
  const history: AccountsClient['history'] = async (id) => ({
    ...account, accountId: id, balance: String(30_000 - Number(current.paidAmount)), page: 1, pageSize: 50, totalCount: 1,
    entries: [{
      id: 'movement', direction: 'out', transferId: null, label: 'Outgoing payment', amount: current.paidAmount,
      currency: 'AMD', businessOn: date, postingSequence: 2, counterpartyAccountId: null,
      counterpartyAccountName: null, balanceAfter: String(30_000 - Number(current.paidAmount)),
    }],
  });
  const accounts: AccountsClient = { list: vi.fn(listing), history: vi.fn(history), read: vi.fn(), create: vi.fn(), resolve: vi.fn() };
  const expense: ExpenseAdvanceClient = {
    list: vi.fn(async () => ({ items: [], page: 1, pageSize: 50, total: 0 })),
    listEmployees: vi.fn(), issue: vi.fn(), resolveIssue: vi.fn(), returnCash: vi.fn(),
    resolveReturn: vi.fn(), apply: vi.fn(), resolveApplication: vi.fn(),
  };
  render(
    <ThemeProvider theme={theme}><MemoryRouter>
      <CashBankPage user={user} client={accounts} expenseAdvances={expense}
        reimbursementPayouts={{ list, record, resolve: vi.fn() }} reimbursementCorrections={{ read, correct, resolve }} />
    </MemoryRouter></ThemeProvider>,
  );
  return { correct, read, resolve, list, record, accounts, commit };
}

async function openCorrection(actor: ReturnType<typeof userEvent.setup>) {
  await actor.click(screen.getByRole('tab', { name: 'Employees' }));
  await actor.click(screen.getByRole('button', { name: title }));
  return within(screen.getByRole('region', { name: title }));
}

async function selectPayout(actor: ReturnType<typeof userEvent.setup>, panel: ReturnType<typeof within>) {
  await panel.findByRole('option', { name: /Nareh Buyer/ });
  await actor.selectOptions(panel.getByLabelText('Reimbursement to correct'), 'approval');
  await panel.findByRole('option', { name: /Desk cash/ });
  await actor.selectOptions(panel.getByLabelText('Current payout entry'), 'payout');
}

async function draftAction(actor: ReturnType<typeof userEvent.setup>, panel: ReturnType<typeof within>, action: 'replace' | 'void') {
  await actor.selectOptions(panel.getByLabelText('Correction action'), action);
  if (action === 'replace') {
    const funding = within(panel.getByLabelText('Replacement account'));
    await funding.findByRole('option', { name: 'Desk cash' });
    expect(funding.queryByRole('option', { name: 'USD bank' })).not.toBeInTheDocument();
    await actor.selectOptions(panel.getByLabelText('Replacement account'), 'cash');
    fireEvent.change(panel.getByLabelText('Replacement amount (AMD)'), { target: { value: '4000' } });
    fireEvent.change(panel.getByLabelText('Replacement business date'), { target: { value: date } });
  }
  fireEvent.change(panel.getByLabelText('Correction reason'), { target: { value: reason } });
  expect(panel.getByRole('checkbox', { name: declaration })).not.toBeChecked();
  await actor.click(panel.getByRole('checkbox', { name: declaration }));
}

describe('Director reimbursement payout correction', () => {
  it.each([
    { ...director, roles: ['Clerk'], permissions: [...director.permissions, recordReimbursementPayoutsPermission] },
    { ...director, permissions: [viewEmployeeMoneyPermission] },
    { ...director, permissions: [viewAccountsPermission] },
  ])('does not expose correction or its reads to an ineligible user (%o)', async (user) => {
    const { list, read } = scenario({ user });
    const employees = screen.getByRole('tab', { name: 'Employees' });
    if (user.permissions.includes(viewEmployeeMoneyPermission)) await userEvent.click(employees);
    else expect(employees).toBeDisabled();
    expect(screen.queryByRole('button', { name: title })).not.toBeInTheDocument();
    expect(list.mock.calls.every(([params]) => params?.outstandingOnly === true)).toBe(true);
    expect(read).not.toHaveBeenCalled();
  });

  it('lets a Director without the recorder grant find a fully paid approval and void its payout without replacement facts', async () => {
    const { list, correct, record } = scenario({ full: true });
    const actor = userEvent.setup();
    const panel = await openCorrection(actor);
    await actor.type(panel.getByLabelText('Find employee for correction'), 'Buyer');
    await selectPayout(actor, panel);
    expect(list).toHaveBeenCalledWith({ search: 'Buyer', page: 1, outstandingOnly: false });
    expect(panel.getByText('Remaining due: 0 AMD')).toBeVisible();
    expect(screen.queryByRole('button', { name: 'Record reimbursement already paid' })).not.toBeInTheDocument();
    await draftAction(actor, panel, 'void');
    await actor.click(panel.getByRole('button', { name: 'Record correction' }));
    expect(await panel.findByText('Payout voided')).toBeVisible();
    expect(await panel.findByText('No current payout to correct.')).toBeVisible();
    expect(correct.mock.calls).toEqual([[{
      idempotencyKey: expect.any(String), action: 'void', targetPayoutId: 'payout', reason, correctionDeclared: true,
    }]]);
    expect(record).not.toHaveBeenCalled();
  });

  it('requires eligible funding, whole positive amount, explicit date, reason and renewed confirmation after edits', async () => {
    const { correct } = scenario();
    const actor = userEvent.setup();
    const panel = await openCorrection(actor);
    await selectPayout(actor, panel);
    await draftAction(actor, panel, 'replace');
    const submit = panel.getByRole('button', { name: 'Record correction' });
    const confirm = panel.getByRole('checkbox', { name: declaration });
    const amount = panel.getByLabelText('Replacement amount (AMD)');
    fireEvent.change(amount, { target: { value: '4.5' } });
    expect(confirm).not.toBeChecked();
    expect(submit).toBeDisabled();
    await actor.click(confirm);
    await actor.click(submit);
    expect(panel.getByRole('alert')).toHaveTextContent('positive whole AMD');
    fireEvent.change(amount, { target: { value: '4000' } });
    fireEvent.change(panel.getByLabelText('Replacement business date'), { target: { value: '' } });
    await actor.click(confirm);
    await actor.click(submit);
    expect(panel.getByRole('alert')).toHaveTextContent('explicit business date');
    fireEvent.change(panel.getByLabelText('Replacement business date'), { target: { value: date } });
    fireEvent.change(panel.getByLabelText('Correction reason'), { target: { value: ' ' } });
    await actor.click(confirm);
    await actor.click(submit);
    expect(panel.getByRole('alert')).toHaveTextContent('Enter a reason');
    expect(correct).not.toHaveBeenCalled();
  });

  it.each(['before submit', 'during submit'])('requires a fresh draft when the tip changes %s', async (when) => {
    const { correct, commit, read } = scenario();
    const actor = userEvent.setup();
    const panel = await openCorrection(actor);
    await selectPayout(actor, panel);
    await draftAction(actor, panel, 'void');
    const change = () => commit({
      idempotencyKey: 'other', targetPayoutId: 'payout', action: 'replace', accountId: 'cash', amount: '5000',
      businessOn: date, reason, correctionDeclared: true,
    });
    if (when === 'before submit') {
      change();
    } else {
      correct.mockImplementationOnce(async () => {
        change();
        throw new ApiRequestError(400, 'VALIDATION_FAILED', 'stale', { targetPayoutId: ['Already corrected'] });
      });
    }
    await actor.click(panel.getByRole('button', { name: 'Record correction' }));
    expect(await panel.findByRole('alert')).toHaveTextContent('selected payout record changed');
    expect(read).toHaveBeenCalledTimes(when === 'before submit' ? 2 : 3);
    expect(correct).toHaveBeenCalledTimes(when === 'before submit' ? 0 : 1);
    expect(panel.getByLabelText('Current payout entry')).toHaveValue('');
    expect(panel.queryByLabelText('Correction reason')).not.toBeInTheDocument();
    await actor.selectOptions(panel.getByLabelText('Current payout entry'), 'payout');
    await draftAction(actor, panel, 'void');
    await actor.click(panel.getByRole('button', { name: 'Record correction' }));
    expect(await panel.findByText('Payout voided')).toBeVisible();
    expect(correct.mock.lastCall?.[0]).toHaveProperty('targetCorrectionId', 'correction');
    expect(correct.mock.lastCall?.[0]).not.toHaveProperty('targetPayoutId');
  });

  it.each([new TypeError('response lost'), new ApiRequestError(403, 'FORBIDDEN', 'private details')])(
    'retains the submitted correction and recovers the exact key after %s',
    async (failure) => {
      const { correct, resolve, commit, record } = scenario();
      const actor = userEvent.setup();
      const panel = await openCorrection(actor);
      await selectPayout(actor, panel);
      await draftAction(actor, panel, 'replace');
      correct.mockImplementationOnce(async (body) => { commit(body); throw failure; });
      resolve.mockRejectedValueOnce(new ApiRequestError(404, 'NOT_FOUND', 'not found'));
      resolve.mockRejectedValueOnce(new ApiRequestError(403, 'FORBIDDEN', 'private details'));
      await actor.click(panel.getByRole('button', { name: 'Record correction' }));
      const check = () => panel.getByRole('button', { name: 'Check whether the correction was recorded' });
      expect(panel.getByLabelText('Correction reason')).toHaveValue(reason);
      expect(panel.getByLabelText('Correction reason')).toBeDisabled();
      expect(panel.getByRole('button', { name: 'Record correction' })).toBeDisabled();
      await actor.click(screen.getByRole('tab', { name: 'Accounts' }));
      expect(await screen.findByRole('dialog')).toHaveTextContent('correction is unresolved');
      expect(screen.queryByRole('button', { name: 'Leave' })).not.toBeInTheDocument();
      await actor.click(screen.getByRole('button', { name: 'Stay' }));
      await actor.click(check());
      expect(await panel.findByRole('alert')).toHaveTextContent('No receipt was found yet.');
      expect(panel.getByRole('button', { name: 'Retry same correction' })).toBeEnabled();
      await actor.click(panel.getByRole('button', { name: 'Check again' }));
      expect(await panel.findByRole('alert')).toHaveTextContent('could not yet be confirmed');
      expect(panel.queryByText('private details')).not.toBeInTheDocument();
      expect(panel.queryByRole('button', { name: 'Retry same correction' })).not.toBeInTheDocument();
      expect(panel.getByRole('button', { name: 'Record correction' })).toBeDisabled();
      await actor.click(check());
      expect(await panel.findByText('Payout replaced')).toBeVisible();
      const body = correct.mock.calls[0][0];
      expect(body).toEqual({ action: 'replace', targetPayoutId: 'payout', accountId: 'cash',
        amount: '4000', businessOn: date, reason, correctionDeclared: true, idempotencyKey: expect.any(String) });
      expect(resolve.mock.calls).toEqual(Array.from({ length: 3 }, () => [body.idempotencyKey]));
      expect(correct).toHaveBeenCalledTimes(1);
      expect(commit).toHaveBeenCalledTimes(1);
      expect(record).not.toHaveBeenCalled();
    },
  );

  it('explicitly retries the exact held correction after a dropped POST and a recovery 404', async () => {
    const { correct, resolve, commit, record } = scenario({
      user: { ...director, permissions: [...director.permissions, recordReimbursementPayoutsPermission] },
    });
    const actor = userEvent.setup();
    const panel = await openCorrection(actor);
    await selectPayout(actor, panel);
    await draftAction(actor, panel, 'replace');
    correct.mockRejectedValueOnce(new TypeError('request did not reach the API'));
    await actor.click(panel.getByRole('button', { name: 'Record correction' }));
    expect(panel.queryByRole('button', { name: 'Retry same correction' })).not.toBeInTheDocument();
    const body = { ...correct.mock.calls[0][0] };
    await actor.click(panel.getByRole('button', { name: 'Check whether the correction was recorded' }));
    expect(await panel.findByRole('alert')).toHaveTextContent('No receipt was found yet. Check again or retry the same correction.');
    expect(resolve.mock.calls).toEqual([[body.idempotencyKey]]);
    expect(panel.getByRole('button', { name: 'Check again' })).toBeEnabled();
    expect(panel.getByLabelText('Replacement amount (AMD)')).toBeDisabled();
    expect(panel.getByLabelText('Correction reason')).toBeDisabled();
    expect(panel.getByRole('button', { name: 'Record correction' })).toBeDisabled();
    expect(correct).toHaveBeenCalledTimes(1);
    expect(commit).not.toHaveBeenCalled();

    await actor.click(panel.getByRole('button', { name: 'Retry same correction' }));
    const receipt = await panel.findByRole('region', { name: 'Recorded correction receipt' });
    expect(within(receipt).getByText('Remaining due: 6,000 AMD')).toBeVisible();
    expect(correct.mock.calls).toEqual([[body], [body]]);
    expect(commit.mock.calls).toEqual([[body]]);
    expect(record).not.toHaveBeenCalled();
    expect(panel.queryByRole('button', { name: 'Retry same correction' })).not.toBeInTheDocument();
  });

  it.each(['balances', 'history'])('retains the receipt on failed %s refresh and retries reads only', async (failure) => {
    const { correct, accounts, record } = scenario({
      user: { ...director, permissions: [...director.permissions, recordReimbursementPayoutsPermission] },
    });
    const actor = userEvent.setup();
    await actor.click(within(await screen.findByRole('row', { name: /Desk cash/ })).getByRole('button', { name: 'Open' }));
    expect(await screen.findByText(/Outgoing payment · 6,000 AMD/)).toBeVisible();
    if (failure === 'history') {
      fireEvent.change(screen.getByLabelText('Search accounts'), { target: { value: 'not on this page' } });
      await actor.click(screen.getByRole('button', { name: 'Search' }));
      expect(await screen.findByText('No accounts yet.')).toBeVisible();
    }
    const panel = await openCorrection(actor);
    const recorder = within(screen.getByRole('region', { name: 'Record reimbursement already paid' }));
    await actor.selectOptions(recorder.getByLabelText('Approved reimbursement'), 'approval');
    await selectPayout(actor, panel);
    await draftAction(actor, panel, 'replace');
    if (failure === 'balances') vi.mocked(accounts.list).mockRejectedValueOnce(new Error('list unavailable'));
    else vi.mocked(accounts.history).mockRejectedValueOnce(new Error('history unavailable'));
    await actor.click(panel.getByRole('button', { name: 'Record correction' }));
    expect(await panel.findByRole('alert')).toHaveTextContent('could not be refreshed');
    expect(within(panel.getByRole('region', { name: 'Recorded correction receipt' })).getByText('Remaining due: 6,000 AMD')).toBeVisible();
    expect(panel.queryByRole('button', { name: 'Record correction' })).not.toBeInTheDocument();
    await actor.click(panel.getByRole('button', { name: 'Refresh correction figures' }));
    await waitFor(() => expect(panel.queryByText('Correction recorded;', { exact: false })).not.toBeInTheDocument());
    expect(recorder.getByText('Remaining due on this reimbursement: 6,000 AMD')).toBeVisible();
    // Clear the separate recorder selection before switching tabs; no payout was sent.
    await actor.selectOptions(recorder.getByLabelText('Approved reimbursement'), '');
    await actor.click(screen.getByRole('tab', { name: 'Accounts' }));
    expect(await screen.findByText('Balance 26,000 AMD')).toBeVisible();
    expect(await screen.findByText(/Outgoing payment · 4,000 AMD/)).toBeVisible();
    expect(screen.queryByText(/Outgoing payment · 6,000 AMD/)).not.toBeInTheDocument();
    expect(accounts.history).toHaveBeenCalledWith('cash');
    expect(correct).toHaveBeenCalledTimes(1);
    expect(record).not.toHaveBeenCalled();
  });
});
