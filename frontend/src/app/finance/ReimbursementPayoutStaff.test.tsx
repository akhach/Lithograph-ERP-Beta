import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import { ThemeProvider } from '@mui/material/styles';
import { MemoryRouter } from 'react-router';
import { ApiRequestError, type CurrentUser } from '../api/client';
import { theme } from '../../theme/theme';
import { viewAccountsPermission, type Account, type AccountsClient } from './accountClient';
import { viewEmployeeMoneyPermission } from './expenseAdvanceClient';
import { CashBankPage } from './CashBankPage';
import {
  canRecordReimbursementPayout,
  recordReimbursementPayoutsPermission,
  type ReimbursementOption,
  type ReimbursementPayoutClient,
  type ReimbursementPayoutRequest,
} from './reimbursementPayoutClient';
import {
  checkReimbursementPayoutLabel,
  recordReimbursementPayoutLabel,
  refreshReimbursementPayoutFiguresLabel,
  reimbursementPayoutFiguresUnreadableMessage,
  reimbursementPayoutForbiddenMessage,
  reimbursementPayoutLockedMessage,
  reimbursementPayoutNotRecordedMessage,
  retryReimbursementPayoutLabel,
  uncertainReimbursementPayoutMessage,
} from './reimbursementPayoutRecovery';
import { ReimbursementPayoutForm } from './ReimbursementPayoutStaff';

const accounts: Account[] = [
  {
    id: 'account-1',
    name: 'Desk cash',
    kind: 'cash',
    currency: 'AMD',
    openingAmount: '30000',
    openingOn: '2026-10-01',
    balance: '30000',
    recordedAt: '2026-10-01T00:00:00Z',
    responsibleEmployee: null,
  },
  {
    id: 'account-2',
    name: 'City bank',
    kind: 'bank',
    currency: 'AMD',
    openingAmount: '100000',
    openingOn: '2026-10-01',
    balance: '100000',
    recordedAt: '2026-10-01T00:00:00Z',
    responsibleEmployee: null,
  },
];

const reimbursement1: ReimbursementOption = {
  reimbursementId: 'reimb-00000000-0000-0000-0000-000000000001',
  employeeId: 'emp-1',
  employeeName: 'Nareh Buyer',
  approvedAt: '2026-11-20T10:00:00Z',
  approved: '10000',
  paid: '0',
  remaining: '10000',
  currency: 'AMD',
};

const reimbursement2: ReimbursementOption = {
  reimbursementId: 'reimb-00000000-0000-0000-0000-000000000002',
  employeeId: 'emp-1',
  employeeName: 'Nareh Buyer',
  approvedAt: '2026-11-25T14:30:00Z',
  approved: '7000',
  paid: '0',
  remaining: '7000',
  currency: 'AMD',
};

const recorderUser: CurrentUser = {
  id: 'user-clerk',
  username: 'payout-clerk',
  roles: ['Clerk'],
  permissions: [
    recordReimbursementPayoutsPermission,
    viewEmployeeMoneyPermission,
    viewAccountsPermission,
  ],
};

const employeeViewerOnly: CurrentUser = {
  id: 'user-employee-viewer',
  username: 'employee-viewer',
  roles: ['Viewer'],
  permissions: [viewEmployeeMoneyPermission],
};

const missingAccountsUser: CurrentUser = {
  id: 'user-no-accounts',
  username: 'no-accounts',
  roles: ['Director'],
  permissions: [
    recordReimbursementPayoutsPermission,
    viewEmployeeMoneyPermission,
  ],
};

function createMockClient(overrides: Partial<ReimbursementPayoutClient> = {}): ReimbursementPayoutClient {
  return {
    list: vi.fn(async () => ({
      items: [reimbursement1],
      page: 1,
      pageSize: 50,
      total: 1,
    })),
    record: vi.fn(async (body) => ({
      payoutId: 'payout-1',
      accountId: body.accountId,
      amount: body.amount,
      businessOn: body.businessOn,
      reimbursement: {
        ...reimbursement1,
        paid: body.amount,
        remaining: String(Number(reimbursement1.remaining) - Number(body.amount)),
      },
    })),
    resolve: vi.fn(async () => ({
      payoutId: 'payout-1',
      accountId: 'account-1',
      amount: '10000',
      businessOn: '2026-11-28',
      reimbursement: {
        ...reimbursement1,
        paid: '10000',
        remaining: '0',
      },
    })),
    ...overrides,
  };
}

function renderForm(
  client: ReimbursementPayoutClient,
  user: CurrentUser = recorderUser,
  canRecord = true,
  onRecorded?: () => void | Promise<void>,
) {
  return render(
    <ThemeProvider theme={theme}>
      <MemoryRouter>
        <ReimbursementPayoutForm
          accounts={accounts}
          client={client}
          user={user}
          canRecord={canRecord}
          onRecorded={onRecorded}
        />
      </MemoryRouter>
    </ThemeProvider>,
  );
}

describe('ReimbursementPayoutStaff', () => {
  it('for 10,000 AMD due, recording 4,000 shows 6,000 remaining; a subsequent 7,000 is not shown as paid', async () => {
    const user = userEvent.setup();
    let currentRemaining = '10000';
    let currentPaid = '0';

    const client = createMockClient({
      list: vi.fn(async () => ({
        items: [
          {
            ...reimbursement1,
            paid: currentPaid,
            remaining: currentRemaining,
          },
        ],
        page: 1,
        pageSize: 50,
        total: 1,
      })),
      record: vi.fn(async (body) => {
        if (Number(body.amount) > Number(currentRemaining)) {
          throw new ApiRequestError(400, 'VALIDATION_FAILED', 'Validation failed.', {
            amount: ['This payout exceeds the unpaid reimbursement.'],
          });
        }
        currentPaid = String(Number(currentPaid) + Number(body.amount));
        currentRemaining = String(Number(currentRemaining) - Number(body.amount));
        return {
          payoutId: 'payout-4000',
          accountId: body.accountId,
          amount: body.amount,
          businessOn: body.businessOn,
          reimbursement: {
            ...reimbursement1,
            paid: currentPaid,
            remaining: currentRemaining,
          },
        };
      }),
    });

    renderForm(client);

    expect(await screen.findByRole('heading', { name: recordReimbursementPayoutLabel })).toBeInTheDocument();

    const reimbSelect = screen.getByLabelText('Approved reimbursement');
    await user.selectOptions(reimbSelect, reimbursement1.reimbursementId);

    expect(screen.getByText('Remaining due on this reimbursement: 10,000 AMD')).toBeInTheDocument();

    const accountSelect = screen.getByLabelText('Paying account');
    await user.selectOptions(accountSelect, 'account-1');

    const amountInput = screen.getByLabelText('Amount paid');
    await user.type(amountInput, '4000');

    const dateInput = screen.getByLabelText('Business date');
    fireEvent.change(dateInput, { target: { value: '2026-11-28' } });

    const submitBtn = screen.getByRole('button', { name: recordReimbursementPayoutLabel });
    await user.click(submitBtn);

    expect(client.record).toHaveBeenCalledWith(
      {
        reimbursementId: reimbursement1.reimbursementId,
        accountId: 'account-1',
        amount: '4000',
        businessOn: '2026-11-28',
      },
      expect.any(String),
    );

    const receipt = await screen.findByRole('region', { name: 'Recorded payout receipt' });
    expect(receipt).toHaveTextContent('Amount paid: 4,000 AMD');
    expect(receipt).toHaveTextContent('Remaining due on this reimbursement: 6,000 AMD');
    expect(receipt).toHaveTextContent('Total paid: 4,000 AMD');

    // Subsequent 7,000 attempt
    await user.selectOptions(reimbSelect, reimbursement1.reimbursementId);
    expect(screen.getAllByText('Remaining due on this reimbursement: 6,000 AMD')).toHaveLength(2);

    await user.selectOptions(accountSelect, 'account-1');
    await user.clear(amountInput);
    await user.type(amountInput, '7000');
    fireEvent.change(dateInput, { target: { value: '2026-11-28' } });

    await user.click(submitBtn);

    expect(await screen.findByRole('alert')).toHaveTextContent('This payout exceeds the unpaid reimbursement.');

    // 7,000 is NOT shown as paid; remaining stays 6,000 AMD
    expect(receipt).not.toHaveTextContent('Amount paid: 7,000 AMD');
    expect(receipt).toHaveTextContent('Remaining due on this reimbursement: 6,000 AMD');
    expect(amountInput).toBeEnabled();
  });

  it('distinguishes two similar approvals for one employee and does not substitute employee total due', async () => {
    const user = userEvent.setup();
    const client = createMockClient({
      list: vi.fn(async () => ({
        items: [reimbursement1, reimbursement2],
        page: 1,
        pageSize: 50,
        total: 2,
      })),
    });

    renderForm(client);

    expect(await screen.findByRole('heading', { name: recordReimbursementPayoutLabel })).toBeInTheDocument();

    const reimbSelect = screen.getByLabelText('Approved reimbursement');

    // Both options appear and are distinguishable by date, remaining amount, and reference
    expect(reimbSelect).toHaveTextContent('2026-11-20');
    expect(reimbSelect).toHaveTextContent('2026-11-25');
    expect(reimbSelect).toHaveTextContent(reimbursement1.reimbursementId);
    expect(reimbSelect).toHaveTextContent(reimbursement2.reimbursementId);

    // Select the second reimbursement (7,000 AMD)
    await user.selectOptions(reimbSelect, reimbursement2.reimbursementId);

    // Shows 7,000 AMD remaining on this reimbursement, NOT 17,000 AMD total due
    expect(screen.getByText('Remaining due on this reimbursement: 7,000 AMD')).toBeInTheDocument();
    expect(screen.queryByText(/17,000 AMD/)).not.toBeInTheDocument();
    expect(screen.getByText(`Reference: ${reimbursement2.reimbursementId}`)).toBeInTheDocument();
  });

  it('requires all three grants and treats missing permissions as not offered', () => {
    expect(canRecordReimbursementPayout(recorderUser)).toBe(true);
    expect(canRecordReimbursementPayout(employeeViewerOnly)).toBe(false);
    expect(canRecordReimbursementPayout(missingAccountsUser)).toBe(false);

    const client = createMockClient();

    // Renders null when missing record permission
    const { container: c1 } = renderForm(client, employeeViewerOnly, false);
    expect(c1).toBeEmptyDOMElement();

    // Renders null when missing accounts permission
    const { container: c2 } = renderForm(client, missingAccountsUser, false);
    expect(c2).toBeEmptyDOMElement();

    // Renders when all three grants are present (even without Director role)
    const { container: c3 } = renderForm(client, recorderUser, true);
    expect(c3).not.toBeEmptyDOMElement();
  });

  it('recovers a committed payout whose result read returned 403 after authority returns without another POST', async () => {
    const user = userEvent.setup();
    let resolveAllowed = false;
    let postCount = 0;
    let savedKey = '';

    const client = createMockClient({
      record: vi.fn(async (_body, key) => {
        postCount += 1;
        savedKey = key;
        throw new ApiRequestError(403, 'FORBIDDEN', 'Permission check on committed receipt failed.');
      }),
      resolve: vi.fn(async (key) => {
        expect(key).toBe(savedKey);
        if (!resolveAllowed) {
          throw new ApiRequestError(403, 'FORBIDDEN', 'Still forbidden.');
        }
        return {
          payoutId: 'payout-committed',
          accountId: 'account-1',
          amount: '1000',
          businessOn: '2026-11-28',
          reimbursement: {
            ...reimbursement1,
            paid: '1000',
            remaining: '9000',
          },
        };
      }),
    });

    renderForm(client);

    const reimbSelect = await screen.findByLabelText('Approved reimbursement');
    await user.selectOptions(reimbSelect, reimbursement1.reimbursementId);
    await user.selectOptions(screen.getByLabelText('Paying account'), 'account-1');
    await user.type(screen.getByLabelText('Amount paid'), '1000');
    fireEvent.change(screen.getByLabelText('Business date'), { target: { value: '2026-11-28' } });

    await user.click(screen.getByRole('button', { name: recordReimbursementPayoutLabel }));

    // Shows permission error, but retains exact request and key. Does not unlock fresh submission!
    expect(await screen.findByRole('alert')).toHaveTextContent(reimbursementPayoutForbiddenMessage);
    expect(screen.getByRole('button', { name: recordReimbursementPayoutLabel })).toBeDisabled();
    expect(screen.getByLabelText('Amount paid')).toBeDisabled();
    expect(screen.getByLabelText('Paying account')).toBeDisabled();
    expect(screen.getByRole('button', { name: checkReimbursementPayoutLabel })).toBeEnabled();

    // Check while still forbidden
    await user.click(screen.getByRole('button', { name: checkReimbursementPayoutLabel }));
    expect(await screen.findByRole('alert')).toHaveTextContent(reimbursementPayoutForbiddenMessage);
    expect(screen.getByRole('button', { name: recordReimbursementPayoutLabel })).toBeDisabled();
    expect(postCount).toBe(1);

    // Authority returns
    resolveAllowed = true;
    await user.click(screen.getByRole('button', { name: checkReimbursementPayoutLabel }));

    // Receipt is recovered without another POST!
    expect(postCount).toBe(1);
    const receipt = await screen.findByRole('region', { name: 'Recorded payout receipt' });
    expect(receipt).toHaveTextContent('Amount paid: 1,000 AMD');
    expect(receipt).toHaveTextContent('Remaining due on this reimbursement: 9,000 AMD');
  });

  it('handles first POST never arrived: recovery 404 offers explicit retry with identical payload and original key while blocking edits', async () => {
    const user = userEvent.setup();
    const postCalls: { body: ReimbursementPayoutRequest; key: string }[] = [];

    const client = createMockClient({
      record: vi.fn(async (body, key) => {
        postCalls.push({ body, key });
        if (postCalls.length === 1) {
          throw new ApiRequestError(0, 'UNAVAILABLE', 'Network failure; first POST never arrived.');
        }
        return {
          payoutId: 'payout-retried',
          accountId: body.accountId,
          amount: body.amount,
          businessOn: body.businessOn,
          reimbursement: {
            ...reimbursement1,
            paid: body.amount,
            remaining: String(Number(reimbursement1.remaining) - Number(body.amount)),
          },
        };
      }),
      resolve: vi.fn(async () => {
        throw new ApiRequestError(404, 'NOT_FOUND', 'Not found.');
      }),
    });

    renderForm(client);

    const reimbSelect = await screen.findByLabelText('Approved reimbursement');
    await user.selectOptions(reimbSelect, reimbursement1.reimbursementId);
    await user.selectOptions(screen.getByLabelText('Paying account'), 'account-1');
    const amountInput = screen.getByLabelText('Amount paid');
    await user.type(amountInput, '10000');
    const dateInput = screen.getByLabelText('Business date');
    fireEvent.change(dateInput, { target: { value: '2026-11-28' } });

    await user.click(screen.getByRole('button', { name: recordReimbursementPayoutLabel }));

    expect(postCalls).toHaveLength(1);
    expect(await screen.findByRole('alert')).toHaveTextContent(uncertainReimbursementPayoutMessage);

    // Click check to recover
    const checkBtn = await screen.findByRole('button', { name: checkReimbursementPayoutLabel });
    await user.click(checkBtn);

    // Recovery returned 404: does not claim payout definitely failed, explains unconfirmed status
    expect(await screen.findByRole('alert')).toHaveTextContent(reimbursementPayoutNotRecordedMessage);

    // Form fields are locked: edits and fresh-key submissions are blocked while unresolved!
    expect(amountInput).toBeDisabled();
    expect(dateInput).toBeDisabled();
    expect(reimbSelect).toBeDisabled();

    // Offers explicit retry button AND check button
    const retryBtn = screen.getByRole('button', { name: retryReimbursementPayoutLabel });
    expect(retryBtn).toBeEnabled();
    expect(screen.getByRole('button', { name: checkReimbursementPayoutLabel })).toBeEnabled();

    // Click retry payout
    await user.click(retryBtn);

    expect(postCalls).toHaveLength(2);
    // Identical payload asserted
    expect(postCalls[1].body).toEqual(postCalls[0].body);
    // Original key asserted
    expect(postCalls[1].key).toBe(postCalls[0].key);

    const receipt = await screen.findByRole('region', { name: 'Recorded payout receipt' });
    expect(receipt).toHaveTextContent('Amount paid: 10,000 AMD');
    expect(receipt).toHaveTextContent('Remaining due on this reimbursement: 0 AMD');
  });

  it('handles first POST committed but response was lost: recovery restores receipt with original key without second POST', async () => {
    const user = userEvent.setup();
    const postCalls: { body: ReimbursementPayoutRequest; key: string }[] = [];

    const client = createMockClient({
      record: vi.fn(async (body, key) => {
        postCalls.push({ body, key });
        throw new ApiRequestError(500, 'INTERNAL_ERROR', 'Committed on server but HTTP response dropped.');
      }),
      resolve: vi.fn(async (key) => {
        expect(key).toBe(postCalls[0].key);
        return {
          payoutId: 'payout-recovered',
          accountId: 'account-1',
          amount: '10000',
          businessOn: '2026-11-28',
          reimbursement: {
            ...reimbursement1,
            paid: '10000',
            remaining: '0',
          },
        };
      }),
    });

    renderForm(client);

    const reimbSelect = await screen.findByLabelText('Approved reimbursement');
    await user.selectOptions(reimbSelect, reimbursement1.reimbursementId);
    await user.selectOptions(screen.getByLabelText('Paying account'), 'account-1');
    await user.type(screen.getByLabelText('Amount paid'), '10000');
    fireEvent.change(screen.getByLabelText('Business date'), { target: { value: '2026-11-28' } });

    await user.click(screen.getByRole('button', { name: recordReimbursementPayoutLabel }));

    expect(postCalls).toHaveLength(1);
    expect(await screen.findByRole('alert')).toHaveTextContent(uncertainReimbursementPayoutMessage);
    expect(screen.getByRole('status')).toHaveTextContent(reimbursementPayoutLockedMessage);

    const checkBtn = await screen.findByRole('button', { name: checkReimbursementPayoutLabel });
    await user.click(checkBtn);

    expect(client.resolve).toHaveBeenCalledWith(postCalls[0].key);
    // client.record was NOT called again
    expect(postCalls).toHaveLength(1);

    const receipt = await screen.findByRole('region', { name: 'Recorded payout receipt' });
    expect(receipt).toHaveTextContent('Amount paid: 10,000 AMD');
    expect(receipt).toHaveTextContent('Remaining due on this reimbursement: 0 AMD');
  });

  it('refresh failure after commit does not erase the receipt or offer to post again', async () => {
    const user = userEvent.setup();
    let listCallCount = 0;

    const client = createMockClient({
      list: vi.fn(async () => {
        listCallCount += 1;
        if (listCallCount === 2) {
          throw new Error('Failed to refresh list.');
        }
        return {
          items: [reimbursement1],
          page: 1,
          pageSize: 50,
          total: 1,
        };
      }),
      record: vi.fn(async (body) => ({
        payoutId: 'payout-1',
        accountId: body.accountId,
        amount: body.amount,
        businessOn: body.businessOn,
        reimbursement: {
          ...reimbursement1,
          paid: '5000',
          remaining: '5000',
        },
      })),
    });

    renderForm(client);

    const reimbSelect = await screen.findByLabelText('Approved reimbursement');
    await user.selectOptions(reimbSelect, reimbursement1.reimbursementId);
    await user.selectOptions(screen.getByLabelText('Paying account'), 'account-1');
    await user.type(screen.getByLabelText('Amount paid'), '5000');
    fireEvent.change(screen.getByLabelText('Business date'), { target: { value: '2026-11-28' } });

    await user.click(screen.getByRole('button', { name: recordReimbursementPayoutLabel }));

    // The payout committed! Receipt is shown.
    const receipt = await screen.findByRole('region', { name: 'Recorded payout receipt' });
    expect(receipt).toHaveTextContent('Amount paid: 5,000 AMD');
    expect(receipt).toHaveTextContent('Remaining due on this reimbursement: 5,000 AMD');

    // But refresh failed: shows unreadable message
    expect(screen.getByRole('alert')).toHaveTextContent(reimbursementPayoutFiguresUnreadableMessage);
    // Post button is NOT offered
    expect(screen.queryByRole('button', { name: recordReimbursementPayoutLabel })).not.toBeInTheDocument();
    // Only refresh button is offered
    const refreshBtn = screen.getByRole('button', { name: refreshReimbursementPayoutFiguresLabel });
    expect(refreshBtn).toBeInTheDocument();

    // Clicking refresh re-attempts the list without erasing receipt or sending another POST
    await user.click(refreshBtn);
    expect(client.record).toHaveBeenCalledTimes(1);
    expect(receipt).toHaveTextContent('Amount paid: 5,000 AMD');
  });

  it('CashBankPage integration: 30,000 cash and 10,000 due, record 4,000 once; switching to Accounts shows 26,000 and 1 outgoing movement while reimbursement shows 6,000 due', async () => {
    const user = userEvent.setup();
    let currentBalance = '30000';
    let currentRemaining = '10000';
    let currentPaid = '0';
    const historyEntries: {
      id: string;
      transferId: string | null;
      businessOn: string;
      label: string;
      amount: string;
      currency: string;
      postingSequence: number;
      balanceAfter: string;
      counterpartyAccountName: null;
      counterpartyAccountId: null;
      direction: 'in' | 'out';
      rootId: null;
    }[] = [];

    const mockAccountsClient: AccountsClient = {
      list: vi.fn(async () => ({
        accounts: [
          {
            ...accounts[0],
            balance: currentBalance,
          },
        ],
        currency: 'AMD',
        balanceTotal: currentBalance,
        page: 1,
        pageSize: 50,
        totalCount: 1,
      })),
      history: vi.fn(async () => ({
        accountId: 'account-1',
        openingAmount: '30000',
        openingOn: '2026-10-01',
        balance: currentBalance,
        currency: 'AMD',
        entries: [...historyEntries],
        page: 1,
        pageSize: 50,
        totalCount: historyEntries.length,
      })),
      read: vi.fn(async (id) => ({
        ...accounts[0],
        id,
        balance: currentBalance,
      })),
      create: vi.fn(),
      resolve: vi.fn(),
    };

    const mockPayoutClient = createMockClient({
      list: vi.fn(async () => ({
        items: [
          {
            ...reimbursement1,
            paid: currentPaid,
            remaining: currentRemaining,
          },
        ],
        page: 1,
        pageSize: 50,
        total: 1,
      })),
      record: vi.fn(async (body) => {
        currentPaid = '4000';
        currentRemaining = '6000';
        currentBalance = '26000';
        historyEntries.push({
          id: 'mov-payout-1',
          transferId: null,
          businessOn: body.businessOn,
          label: 'Outgoing payment',
          amount: body.amount,
          currency: 'AMD',
          postingSequence: 1,
          balanceAfter: '26000',
          counterpartyAccountName: null,
          counterpartyAccountId: null,
          direction: 'out',
          rootId: null,
        });
        return {
          payoutId: 'payout-4000',
          accountId: body.accountId,
          amount: body.amount,
          businessOn: body.businessOn,
          reimbursement: {
            ...reimbursement1,
            paid: '4000',
            remaining: '6000',
          },
        };
      }),
    });

    render(
      <ThemeProvider theme={theme}>
        <MemoryRouter>
          <CashBankPage
            user={recorderUser}
            client={mockAccountsClient}
            reimbursementPayouts={mockPayoutClient}
            loadEmployees={async () => []}
          />
        </MemoryRouter>
      </ThemeProvider>,
    );

    // Initial on Accounts tab: Desk cash shows 30,000 AMD
    expect(await screen.findByText('Desk cash')).toBeInTheDocument();
    expect(screen.getByText('30,000 AMD')).toBeInTheDocument();

    // Switch to Employees tab
    const employeesTab = screen.getByRole('tab', { name: 'Employees' });
    await user.click(employeesTab);

    // "Record reimbursement already paid" section is shown
    expect(await screen.findByRole('heading', { name: recordReimbursementPayoutLabel })).toBeInTheDocument();

    // Select reimbursement
    const reimbSelect = screen.getByLabelText('Approved reimbursement');
    await user.selectOptions(reimbSelect, reimbursement1.reimbursementId);
    expect(screen.getByText('Remaining due on this reimbursement: 10,000 AMD')).toBeInTheDocument();

    // Select account, enter 4000, enter date
    await user.selectOptions(screen.getByLabelText('Paying account'), 'account-1');
    await user.type(screen.getByLabelText('Amount paid'), '4000');
    fireEvent.change(screen.getByLabelText('Business date'), { target: { value: '2026-11-28' } });

    // Record payout
    await user.click(screen.getByRole('button', { name: recordReimbursementPayoutLabel }));

    // Receipt appears
    const receipt = await screen.findByRole('region', { name: 'Recorded payout receipt' });
    expect(receipt).toHaveTextContent('Amount paid: 4,000 AMD');
    expect(receipt).toHaveTextContent('Remaining due on this reimbursement: 6,000 AMD');

    // Reimbursement choice now shows 6,000 AMD remaining
    await waitFor(() => {
      expect(reimbSelect).toHaveTextContent('remaining 6,000 AMD');
    });

    // Switch back to Accounts tab without reloading the page
    const accountsTab = screen.getByRole('tab', { name: 'Accounts' });
    await user.click(accountsTab);

    // Accounts tab shows 26,000 AMD
    expect(await screen.findByText('26,000 AMD')).toBeInTheDocument();

    // Open Desk cash details
    await user.click(screen.getByRole('button', { name: 'Open' }));

    // Details show balance 26,000 AMD and the outgoing movement
    expect(await screen.findByText('Balance 26,000 AMD')).toBeInTheDocument();
    expect(screen.getByText(/2026-11-28 · Outgoing payment · 4,000 AMD · sequence 1 · balance 26,000 AMD/)).toBeInTheDocument();

    // Switch back to Employees tab
    await user.click(employeesTab);
    expect(reimbSelect).toHaveTextContent('remaining 6,000 AMD');
  });

  it('CashBankPage integration regression: failed post-commit account-list GET preserves receipt, blocks new payout, and recovers on refresh without duplicate POST', async () => {
    const user = userEvent.setup();
    let currentBalance = '30000';
    let currentRemaining = '10000';
    let currentPaid = '0';
    let failAccountList = false;
    const historyEntries: {
      id: string;
      transferId: string | null;
      businessOn: string;
      label: string;
      amount: string;
      currency: string;
      postingSequence: number;
      balanceAfter: string;
      counterpartyAccountName: null;
      counterpartyAccountId: null;
      direction: 'in' | 'out';
      rootId: null;
    }[] = [];

    const mockAccountsClient: AccountsClient = {
      list: vi.fn(async () => {
        if (failAccountList) {
          throw new ApiRequestError(500, 'INTERNAL_ERROR', 'Account balances failed to refresh.');
        }
        return {
          accounts: [
            {
              ...accounts[0],
              balance: currentBalance,
            },
          ],
          currency: 'AMD',
          balanceTotal: currentBalance,
          page: 1,
          pageSize: 50,
          totalCount: 1,
        };
      }),
      history: vi.fn(async () => ({
        accountId: 'account-1',
        openingAmount: '30000',
        openingOn: '2026-10-01',
        balance: currentBalance,
        currency: 'AMD',
        entries: [...historyEntries],
        page: 1,
        pageSize: 50,
        totalCount: historyEntries.length,
      })),
      read: vi.fn(async (id) => ({
        ...accounts[0],
        id,
        balance: currentBalance,
      })),
      create: vi.fn(),
      resolve: vi.fn(),
    };

    const mockPayoutClient = createMockClient({
      list: vi.fn(async () => ({
        items: [
          {
            ...reimbursement1,
            paid: currentPaid,
            remaining: currentRemaining,
          },
        ],
        page: 1,
        pageSize: 50,
        total: 1,
      })),
      record: vi.fn(async (body) => {
        currentPaid = '4000';
        currentRemaining = '6000';
        currentBalance = '26000';
        failAccountList = true;
        historyEntries.push({
          id: 'mov-payout-1',
          transferId: null,
          businessOn: body.businessOn,
          label: 'Outgoing payment',
          amount: body.amount,
          currency: 'AMD',
          postingSequence: 1,
          balanceAfter: '26000',
          counterpartyAccountName: null,
          counterpartyAccountId: null,
          direction: 'out',
          rootId: null,
        });
        return {
          payoutId: 'payout-4000',
          accountId: body.accountId,
          amount: body.amount,
          businessOn: body.businessOn,
          reimbursement: {
            ...reimbursement1,
            paid: '4000',
            remaining: '6000',
          },
        };
      }),
    });

    render(
      <ThemeProvider theme={theme}>
        <MemoryRouter>
          <CashBankPage
            user={recorderUser}
            client={mockAccountsClient}
            reimbursementPayouts={mockPayoutClient}
            loadEmployees={async () => []}
          />
        </MemoryRouter>
      </ThemeProvider>,
    );

    // Initial on Accounts tab: Desk cash shows 30,000 AMD
    expect(await screen.findByText('Desk cash')).toBeInTheDocument();
    expect(screen.getByText('30,000 AMD')).toBeInTheDocument();

    // Switch to Employees tab
    const employeesTab = screen.getByRole('tab', { name: 'Employees' });
    await user.click(employeesTab);

    // Section is shown
    expect(await screen.findByRole('heading', { name: recordReimbursementPayoutLabel })).toBeInTheDocument();

    // Select reimbursement
    const reimbSelect = screen.getByLabelText('Approved reimbursement');
    await user.selectOptions(reimbSelect, reimbursement1.reimbursementId);
    expect(screen.getByText('Remaining due on this reimbursement: 10,000 AMD')).toBeInTheDocument();

    // Select account, enter 4000, enter date
    await user.selectOptions(screen.getByLabelText('Paying account'), 'account-1');
    const amountInput = screen.getByLabelText('Amount paid');
    await user.type(amountInput, '4000');
    const dateInput = screen.getByLabelText('Business date');
    fireEvent.change(dateInput, { target: { value: '2026-11-28' } });

    // Confirm 4,000
    await user.click(screen.getByRole('button', { name: recordReimbursementPayoutLabel }));

    // Post-commit account list failed:
    // Assert the receipt still shows 4,000 paid and 6,000 due
    const receipt = await screen.findByRole('region', { name: 'Recorded payout receipt' });
    expect(receipt).toHaveTextContent('Amount paid: 4,000 AMD');
    expect(receipt).toHaveTextContent('Total paid: 4,000 AMD');
    expect(receipt).toHaveTextContent('Remaining due on this reimbursement: 6,000 AMD');

    // Alert shows unreadable figures message
    expect(await screen.findByText(reimbursementPayoutFiguresUnreadableMessage)).toBeInTheDocument();

    // Assert no new payout can be submitted
    expect(screen.queryByRole('button', { name: recordReimbursementPayoutLabel })).not.toBeInTheDocument();
    expect(amountInput).toBeDisabled();
    expect(dateInput).toBeDisabled();
    expect(reimbSelect).toBeDisabled();
    expect(screen.getByLabelText('Paying account')).toBeDisabled();

    // Restore the GET and click Refresh payout figures
    failAccountList = false;
    const refreshBtn = screen.getByRole('button', { name: refreshReimbursementPayoutFiguresLabel });
    expect(refreshBtn).toBeEnabled();
    await user.click(refreshBtn);

    // Wait for figures refresh to complete
    await waitFor(() => {
      expect(screen.queryByText(reimbursementPayoutFiguresUnreadableMessage)).not.toBeInTheDocument();
    });

    // Switch to Accounts tab
    const accountsTab = screen.getByRole('tab', { name: 'Accounts' });
    await user.click(accountsTab);

    // Assert Accounts shows 26,000 AMD and exactly one outgoing payout
    expect(await screen.findByText('26,000 AMD')).toBeInTheDocument();

    // Open Desk cash details
    await user.click(screen.getByRole('button', { name: 'Open' }));
    expect(await screen.findByText('Balance 26,000 AMD')).toBeInTheDocument();
    expect(screen.getByText(/2026-11-28 · Outgoing payment · 4,000 AMD · sequence 1 · balance 26,000 AMD/)).toBeInTheDocument();
    expect(historyEntries).toHaveLength(1);

    // Total payout POST count stays one
    expect(mockPayoutClient.record).toHaveBeenCalledTimes(1);
  });
});
