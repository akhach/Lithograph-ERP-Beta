import { fireEvent, render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import { ThemeProvider } from '@mui/material/styles';
import { MemoryRouter } from 'react-router';
import { ApiRequestError, type CurrentUser } from '../api/client';
import { theme } from '../../theme/theme';
import { viewAccountsPermission, type Account } from './accountClient';
import { viewEmployeeMoneyPermission } from './expenseAdvanceClient';
import { CashBankPage } from './CashBankPage';
import {
  canRecordReimbursementPayout,
  recordReimbursementPayoutsPermission,
  type ReimbursementOption,
  type ReimbursementPayoutClient,
} from './reimbursementPayoutClient';
import {
  checkReimbursementPayoutLabel,
  recordReimbursementPayoutLabel,
  refreshReimbursementPayoutFiguresLabel,
  reimbursementPayoutFiguresUnreadableMessage,
  reimbursementPayoutForbiddenMessage,
  reimbursementPayoutLockedMessage,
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
) {
  return render(
    <ThemeProvider theme={theme}>
      <MemoryRouter>
        <ReimbursementPayoutForm
          accounts={accounts}
          client={client}
          user={user}
          canRecord={canRecord}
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

  it('treats a forbidden 403 response as a distinct outcome rather than uncertain', async () => {
    const user = userEvent.setup();
    const client = createMockClient({
      record: vi.fn(async () => {
        throw new ApiRequestError(403, 'FORBIDDEN', 'Forbidden.');
      }),
    });

    renderForm(client);

    const reimbSelect = await screen.findByLabelText('Approved reimbursement');
    await user.selectOptions(reimbSelect, reimbursement1.reimbursementId);
    await user.selectOptions(screen.getByLabelText('Paying account'), 'account-1');
    await user.type(screen.getByLabelText('Amount paid'), '1000');
    fireEvent.change(screen.getByLabelText('Business date'), { target: { value: '2026-11-28' } });

    await user.click(screen.getByRole('button', { name: recordReimbursementPayoutLabel }));

    expect(await screen.findByRole('alert')).toHaveTextContent(reimbursementPayoutForbiddenMessage);
    // Submit button is NOT locked in uncertain state
    expect(screen.getByRole('button', { name: recordReimbursementPayoutLabel })).toBeEnabled();
    expect(screen.queryByRole('button', { name: checkReimbursementPayoutLabel })).not.toBeInTheDocument();
  });

  it('recovers a lost response with the original request key without sending a second post', async () => {
    const user = userEvent.setup();
    let postCallCount = 0;
    let recordedKey = '';

    const client = createMockClient({
      record: vi.fn(async (_body, key) => {
        postCallCount += 1;
        recordedKey = key;
        throw new ApiRequestError(500, 'INTERNAL_ERROR', 'Connection timed out.');
      }),
      resolve: vi.fn(async (key) => {
        expect(key).toBe(recordedKey);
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

    expect(postCallCount).toBe(1);
    expect(await screen.findByRole('alert')).toHaveTextContent(uncertainReimbursementPayoutMessage);
    expect(screen.getByRole('status')).toHaveTextContent(reimbursementPayoutLockedMessage);

    const checkBtn = await screen.findByRole('button', { name: checkReimbursementPayoutLabel });
    expect(checkBtn).toBeEnabled();

    // Click check to recover
    await user.click(checkBtn);

    expect(client.resolve).toHaveBeenCalledWith(recordedKey);
    // client.record was NOT called again!
    expect(postCallCount).toBe(1);

    const receipt = await screen.findByRole('region', { name: 'Recorded payout receipt' });
    expect(receipt).toHaveTextContent('Amount paid: 10,000 AMD');
    expect(receipt).toHaveTextContent('Remaining due on this reimbursement: 0 AMD');
  });

  it('treats a committed payout followed by a failed refresh as a distinct outcome', async () => {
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

    // But refresh failed: shows unreadable message and offers refresh button
    expect(screen.getByRole('alert')).toHaveTextContent(reimbursementPayoutFiguresUnreadableMessage);
    const refreshBtn = screen.getByRole('button', { name: refreshReimbursementPayoutFiguresLabel });
    expect(refreshBtn).toBeInTheDocument();

    // Clicking refresh re-attempts the list without sending another POST
    await user.click(refreshBtn);
    expect(client.record).toHaveBeenCalledTimes(1);
  });

  it('CashBankPage offers Record reimbursement already paid on Employees tab only with all three grants', async () => {
    const user = userEvent.setup();
    const payoutClient = createMockClient();

    // Render CashBankPage with recorderUser (has all three grants)
    const { unmount } = render(
      <ThemeProvider theme={theme}>
        <MemoryRouter>
          <CashBankPage
            user={recorderUser}
            reimbursementPayouts={payoutClient}
            loadEmployees={async () => []}
          />
        </MemoryRouter>
      </ThemeProvider>,
    );

    const employeesTab = screen.getByRole('tab', { name: 'Employees' });
    expect(employeesTab).toBeEnabled();
    await user.click(employeesTab);

    expect(await screen.findByRole('heading', { name: recordReimbursementPayoutLabel })).toBeInTheDocument();
    unmount();

    // Render CashBankPage with employeeViewerOnly (lacks payout grant and accounts grant)
    render(
      <ThemeProvider theme={theme}>
        <MemoryRouter>
          <CashBankPage
            user={employeeViewerOnly}
            reimbursementPayouts={payoutClient}
            loadEmployees={async () => []}
          />
        </MemoryRouter>
      </ThemeProvider>,
    );

    const viewerEmployeesTab = screen.getByRole('tab', { name: 'Employees' });
    expect(viewerEmployeesTab).toBeEnabled();
    await user.click(viewerEmployeesTab);

    // Form is NOT offered
    expect(screen.queryByRole('heading', { name: recordReimbursementPayoutLabel })).not.toBeInTheDocument();
  });
});
