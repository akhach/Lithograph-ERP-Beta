import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router';
import { describe, expect, it, vi } from 'vitest';
import CssBaseline from '@mui/material/CssBaseline';
import { ThemeProvider } from '@mui/material/styles';
import { theme } from '../../theme/theme';
import { ApiRequestError, type CurrentUser } from '../api/client';
import { CashBankPage } from './CashBankPage';
import {
  manageAccountsPermission,
  viewAccountsPermission,
  type Account,
  type AccountsClient,
} from './accountClient';
import { viewEmployeesPermission } from '../people/employeesClient';

const account: Account = {
  id: 'account-1',
  name: 'Desk cash',
  kind: 'cash',
  currency: 'AMD',
  openingAmount: '0',
  openingOn: '2026-10-16',
  balance: '0',
  recordedAt: '2026-10-16T12:00:00Z',
  responsibleEmployee: { id: 'employee-1', fullName: 'Nareh Petrosyan', initials: 'NP', avatarColor: 'blue', isActive: true },
};

const viewer: CurrentUser = {
  id: 'user-1',
  username: 'viewer',
  roles: ['Viewer'],
  permissions: [viewAccountsPermission],
};

const keeper: CurrentUser = {
  id: 'user-2',
  username: 'keeper',
  roles: ['Keeper'],
  permissions: [viewAccountsPermission, manageAccountsPermission, viewEmployeesPermission],
};

function renderPage(user: CurrentUser, client: AccountsClient) {
  return render(
    <ThemeProvider theme={theme}>
      <CssBaseline />
      <MemoryRouter>
        <CashBankPage user={user} client={client} loadEmployees={async () => []} />
      </MemoryRouter>
    </ThemeProvider>,
  );
}

describe('cash and bank accounts', () => {
  it('shows accounts to a viewer and keeps posting unavailable', async () => {
    const client = clientOf([account]);
    renderPage(viewer, client);

    expect(await screen.findByText('Desk cash')).toBeInTheDocument();
    expect(screen.getByLabelText('Cash')).toBeInTheDocument();
    expect(screen.getByText('0 AMD')).toBeInTheDocument();
    expect(screen.getByText('2026-10-16 · 0 AMD')).toBeInTheDocument();
    expect(screen.queryByText('Nareh Petrosyan')).not.toBeInTheDocument();
    expect(screen.getByRole('tab', { name: 'Transactions' })).toBeDisabled();
    expect(screen.getByRole('tab', { name: 'Employees' })).toBeDisabled();
    expect(screen.getByText('Transactions and employee settlements are not available.')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Add account' })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Record payment' })).not.toBeInTheDocument();

    await userEvent.setup().click(screen.getByRole('button', { name: 'Open' }));
    expect(screen.getByRole('heading', { name: 'Desk cash' })).toBeInTheDocument();
    expect(screen.getByText('The opening amount is the balance at the start of this date. It is not a payment or revenue.')).toBeInTheDocument();
    expect(screen.getByText('Responsible employee is hidden.')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Close' })).toHaveClass('MuiButton-outlined');
  });

  it('keeps the create panel inside a scrolling workspace', async () => {
    const user = userEvent.setup();
    renderPage(keeper, clientOf([]));

    await user.click(await screen.findByRole('button', { name: 'Add account' }));
    await user.click(screen.getByRole('button', { name: 'Create account' }));
    expect(screen.getByText('Choose cash or bank.')).toBeInTheDocument();

    const workspace = screen.getByTestId('account-workspace');
    const panel = screen.getByTestId('account-panel');
    expect(workspace).toHaveStyle({ overflow: 'hidden', height: `${window.innerHeight - 52}px` });
    expect(panel).toHaveStyle({ overflow: 'auto', minHeight: '0px' });
    expect(screen.getByRole('button', { name: 'Create account' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Cancel' })).toHaveClass('MuiButton-outlined');
  });

  it('validates a draft, keeps the original key, and protects unsaved edits', async () => {
    const user = userEvent.setup();
    const create = vi.fn();
    const client = clientOf([], create);
    renderPage(keeper, client);

    await user.click(await screen.findByRole('button', { name: 'Add account' }));
    await user.click(screen.getByRole('button', { name: 'Create account' }));
    expect(screen.getByText('Enter an account name up to 200 characters.')).toBeInTheDocument();
    expect(screen.getByText('Choose cash or bank.')).toBeInTheDocument();
    expect(screen.getByText('Enter a whole AMD opening amount from 0 through 999,999,999,999. Fractions are not rounded.')).toBeInTheDocument();
    expect(create).not.toHaveBeenCalled();

    await user.type(screen.getByLabelText('Account name'), 'Desk cash');
    await user.click(screen.getByLabelText('Kind'));
    await user.click(screen.getByRole('option', { name: 'Cash' }));
    await user.type(screen.getByLabelText('Opening amount'), '1.5');
    await user.type(screen.getByLabelText('Opening date'), '2026-10-16');
    await user.click(screen.getByRole('button', { name: 'Create account' }));
    expect(create).not.toHaveBeenCalled();

    expect(screen.getByRole('button', { name: 'Cancel' })).toHaveClass('MuiButton-outlined');
    await user.click(screen.getByRole('button', { name: 'Cancel' }));
    await user.click(screen.getByRole('button', { name: 'Stay' }));
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    expect(screen.getByLabelText('Account name')).toHaveValue('Desk cash');

    await user.clear(screen.getByLabelText('Opening amount'));
    await user.type(screen.getByLabelText('Opening amount'), '25');
    create.mockRejectedValueOnce(new ApiRequestError(500, 'INTERNAL_ERROR', 'failed'));
    create.mockRejectedValueOnce(new ApiRequestError(500, 'INTERNAL_ERROR', 'failed'));
    await user.click(screen.getByRole('button', { name: 'Create account' }));
    expect(await screen.findByText(/may still be saving/)).toBeInTheDocument();
    expect(create).toHaveBeenCalledTimes(1);
    const firstKey = create.mock.calls[0][1] as string;

    await user.click(screen.getByRole('button', { name: 'Retry the original save' }));
    await waitFor(() => expect(create).toHaveBeenCalledTimes(2));
    expect(create.mock.calls[1][1]).toBe(firstKey);
    expect(create.mock.calls[1][0]).toMatchObject({ openingAmount: '25', currency: 'AMD', kind: 'cash' });
  });
});

function clientOf(accounts: Account[], create = vi.fn()): AccountsClient {
  return {
    list: vi.fn(async () => ({ accounts, currency: 'AMD', balanceTotal: '0', page: 1, pageSize: 50, totalCount: accounts.length })),
    read: vi.fn(async () => accounts[0]),
    create,
    resolve: vi.fn(),
  };
}
