import { render, screen, waitFor, within } from '@testing-library/react';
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
import { correctionDeclaration, type CorrectionDraft, type CorrectionsClient, type TransferCorrection } from './correctionClient';
import { transferBetweenAccountsPermission, transferDeclaration, type AccountTransfer, type TransfersClient } from './transferClient';
import { allocateCustomerReceiptsPermission, receiptCorrectionDeclaration, recordCustomerReceiptsPermission, viewCustomerMoneyPermission, type CustomerReceipt, type ReceiptsClient } from './receiptClient';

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

function receiptsOf(receipts: CustomerReceipt[] = []): ReceiptsClient {
  return {
    list: async () => ({ receipts, page: 1, pageSize: 50, totalCount: receipts.length }),
    read: async (id) => receipts.find((receipt) => receipt.id === id) ?? receipts[0],
    create: async () => receipts[0],
    resolve: async () => receipts[0],
    searchCustomers: async () => ({ customers: [], page: 1, pageSize: 50, totalCount: 0 }),
    obligations: async () => [],
    customerObligations: async () => [],
    allocate: async () => receipts[0],
    resolveAllocation: async () => receipts[0],
    correct: async () => {
      throw new Error('not used');
    },
    resolveCorrection: async () => {
      throw new Error('not used');
    },
  };
}

function renderPage(
  user: CurrentUser,
  client: AccountsClient,
  transfers: TransfersClient = transfersOf(),
  corrections: CorrectionsClient = correctionsOf(),
  receipts: ReceiptsClient = receiptsOf(),
) {
  return render(
    <ThemeProvider theme={theme}>
      <CssBaseline />
      <MemoryRouter>
        <CashBankPage user={user} client={client} transferClient={transfers} correctionClient={corrections} receiptClient={receipts} loadEmployees={async () => []} />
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
    expect(screen.getByRole('tab', { name: 'Transactions' })).toBeEnabled();
    expect(screen.getByRole('tab', { name: 'Employees' })).toBeDisabled();
    expect(screen.getByText('A supplier payment is recorded on the posted purchase. History shows it as Supplier payment, without the supplier or the purchase. A mistaken payment cannot be corrected here. Refunds, fees, and employee settlements are not available. A customer receipt can stay unapplied or be allocated to that customer’s obligations. Allocation does not move account money or mark work paid. A Director can correct an incorrect transfer or receipt. That does not move money again.')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Add account' })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Record payment' })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Record transfer' })).not.toBeInTheDocument();

    await userEvent.setup().click(screen.getByRole('tab', { name: 'Transactions' }));
    expect(await screen.findByText('No transfers yet.')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Record transfer' })).not.toBeInTheDocument();
    await userEvent.setup().click(screen.getByRole('tab', { name: 'Accounts' }));

    await userEvent.setup().click(screen.getByRole('button', { name: 'Open' }));
    expect(screen.getByRole('heading', { name: 'Desk cash' })).toBeInTheDocument();
    expect(screen.getByText('The opening amount is the balance at the start of this date. It is counted once and is not a movement, a payment, or revenue.')).toBeInTheDocument();
    expect(screen.getByText(/Each page is one snapshot/)).toBeInTheDocument();
    expect(screen.getByText(/not part of this running balance/)).toBeInTheDocument();
    expect(await screen.findByText('No posted movements.')).toBeInTheDocument();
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

  it('records one transfer and keeps the original key while the outcome is uncertain', async () => {
    const user = userEvent.setup();
    const bank: Account = { ...account, id: 'account-2', name: 'City bank', kind: 'bank', balance: '0' };
    const create = vi.fn();
    const resolve = vi.fn();
    const transfers = transfersOf([], create, resolve);
    const mover: CurrentUser = {
      id: 'user-3',
      username: 'mover',
      roles: ['Mover'],
      permissions: [viewAccountsPermission, transferBetweenAccountsPermission],
    };
    renderPage(mover, clientOf([account, bank]), transfers);

    await user.click(await screen.findByRole('tab', { name: 'Transactions' }));
    await user.click(screen.getByRole('button', { name: 'Record transfer' }));
    const panel = screen.getByTestId('transfer-panel');
    await user.click(within(panel).getByRole('button', { name: 'Record transfer' }));
    expect(screen.getAllByText('Choose an existing account.')).toHaveLength(2);
    expect(screen.getByText('Enter a whole AMD amount from 1 through 999,999,999,999. Fractions are not rounded.')).toBeInTheDocument();
    expect(screen.getByText('Enter the business date.')).toBeInTheDocument();
    expect(screen.getByText(/Confirm that the money left the source account/)).toBeInTheDocument();
    expect(create).not.toHaveBeenCalled();

    await user.click(screen.getByLabelText('Source account'));
    await user.click(screen.getByRole('option', { name: 'Desk cash' }));
    await user.click(screen.getByLabelText('Destination account'));
    await user.click(screen.getByRole('option', { name: 'City bank' }));
    await user.type(screen.getByLabelText('Amount'), '1.5');
    await user.type(screen.getByLabelText('Business date'), '2026-10-16');
    await user.click(screen.getByRole('checkbox', { name: transferDeclaration }));
    await user.click(within(panel).getByRole('button', { name: 'Record transfer' }));
    expect(create).not.toHaveBeenCalled();
    expect(screen.getByText('Enter a whole AMD amount from 1 through 999,999,999,999. Fractions are not rounded.')).toBeInTheDocument();

    await user.clear(screen.getByLabelText('Amount'));
    await user.type(screen.getByLabelText('Amount'), '1000');
    await user.type(screen.getByLabelText('Note'), 'Petty cash');
    expect(screen.getByRole('button', { name: 'Cancel' })).toHaveClass('MuiButton-outlined');
    await user.click(screen.getByRole('button', { name: 'Cancel' }));
    await user.click(screen.getByRole('button', { name: 'Stay' }));
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    expect(screen.getByLabelText('Amount')).toHaveValue('1000');
    expect(screen.getByRole('checkbox', { name: transferDeclaration })).toBeChecked();

    create.mockRejectedValueOnce(new ApiRequestError(500, 'INTERNAL_ERROR', 'failed'));
    create.mockRejectedValueOnce(new ApiRequestError(500, 'INTERNAL_ERROR', 'failed'));
    await user.click(within(panel).getByRole('button', { name: 'Record transfer' }));
    expect(await screen.findByText(/may still be saving/)).toBeInTheDocument();
    expect(create).toHaveBeenCalledTimes(1);
    const firstKey = create.mock.calls[0][1] as string;
    expect(create.mock.calls[0][0]).toMatchObject({
      sourceAccountId: 'account-1',
      destinationAccountId: 'account-2',
      amount: '1000',
      currency: 'AMD',
      businessOn: '2026-10-16',
      note: 'Petty cash',
      completionDeclared: true,
    });
    expect(screen.getByLabelText('Amount')).toBeDisabled();

    await user.click(screen.getByRole('button', { name: 'Retry the original transfer' }));
    await waitFor(() => expect(create).toHaveBeenCalledTimes(2));
    expect(create.mock.calls[1][1]).toBe(firstKey);
    expect(create.mock.calls[1][0]).toMatchObject({ amount: '1000', note: 'Petty cash' });

    create.mockResolvedValueOnce(recordedTransfer);
    await user.click(screen.getByRole('button', { name: 'Retry the original transfer' }));
    expect(await screen.findByRole('heading', { name: 'Transfer' })).toBeInTheDocument();
    expect(screen.getByText(transferDeclaration)).toBeInTheDocument();
    expect(screen.getByText(/not a bank confirmation/)).toBeInTheDocument();
    expect(screen.queryByText(/responsible employee/i)).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Void this incorrect record' })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Replace with corrected facts' })).not.toBeInTheDocument();
    expect(resolve).not.toHaveBeenCalled();
  });

  it('lets a director correct the current record and keeps the original key', async () => {
    const user = userEvent.setup();
    const create = vi.fn();
    const resolve = vi.fn();
    const read = vi.fn();
    const bank: Account = { ...account, id: 'account-2', name: 'City bank', kind: 'bank', balance: '0' };
    const transfers = transfersOf([recordedTransfer], vi.fn(), vi.fn(), read);
    const corrections = correctionsOf(create, resolve);
    const director: CurrentUser = {
      id: 'user-4',
      username: 'director',
      roles: ['Director'],
      permissions: [viewAccountsPermission, transferBetweenAccountsPermission],
    };
    renderPage(director, clientOf([account, bank]), transfers, corrections);

    await user.click(await screen.findByRole('tab', { name: 'Transactions' }));
    await user.click(screen.getByRole('button', { name: 'Open' }));
    expect(screen.getByText(/Original record 2026-10-16/)).toBeInTheDocument();
    expect(screen.getByText('This record is current.')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /refund/i })).not.toBeInTheDocument();
    const voidButton = screen.getByRole('button', { name: 'Void this incorrect record' });
    expect(screen.getByRole('button', { name: 'Replace with corrected facts' })).toBeInTheDocument();
    expect(screen.getByTestId('transfer-panel')).toHaveStyle({ overflow: 'auto' });
    voidButton.focus();
    await user.keyboard('{Enter}');
    expect(screen.getByText('Effective business date 2026-10-16. Removing the record uses that date.')).toBeInTheDocument();
    expect(screen.getByText(/Money that actually moved back is recorded with Record transfer/)).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Cancel' })).toHaveClass('MuiButton-outlined');
    expect(screen.getByRole('button', { name: 'Close' })).toHaveClass('MuiButton-outlined');

    await user.click(screen.getByRole('button', { name: 'Void this incorrect record' }));
    expect(screen.getByText('Enter a reason up to 500 characters.')).toBeInTheDocument();
    expect(screen.getByText('Confirm that this corrects a recording mistake and does not mean the money moved again.')).toBeInTheDocument();
    expect(create).not.toHaveBeenCalled();

    await user.type(screen.getByLabelText('Reason'), 'Recorded on the wrong day');
    await user.click(screen.getByRole('checkbox', { name: correctionDeclaration }));
    expect(screen.getByRole('button', { name: 'Cancel' })).toHaveClass('MuiButton-outlined');
    await user.click(screen.getByRole('button', { name: 'Cancel' }));
    await user.click(screen.getByRole('button', { name: 'Stay' }));
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    expect(screen.getByLabelText('Reason')).toHaveValue('Recorded on the wrong day');

    create.mockRejectedValueOnce(new ApiRequestError(500, 'INTERNAL_ERROR', 'failed'));
    create.mockRejectedValueOnce(new ApiRequestError(500, 'INTERNAL_ERROR', 'failed'));
    await user.click(screen.getByRole('button', { name: 'Void this incorrect record' }));
    expect(await screen.findByText(/may still be saving/)).toBeInTheDocument();
    expect(create).toHaveBeenCalledTimes(1);
    const firstKey = create.mock.calls[0][1] as string;
    expect(create.mock.calls[0][0]).toMatchObject({
      action: 'void',
      targetTransferId: 'transfer-1',
      targetCorrectionId: null,
      reason: 'Recorded on the wrong day',
      correctionDeclared: true,
    } satisfies Partial<CorrectionDraft>);
    expect(screen.getByLabelText('Reason')).toBeDisabled();

    await user.click(screen.getByRole('button', { name: 'Retry the original correction' }));
    await waitFor(() => expect(create).toHaveBeenCalledTimes(2));
    expect(create.mock.calls[1][1]).toBe(firstKey);
    expect(create.mock.calls[1][0]).toMatchObject({ reason: 'Recorded on the wrong day', action: 'void' });

    create.mockRejectedValueOnce(new ApiRequestError(422, 'IDEMPOTENCY_KEY_REUSED', 'reused'));
    resolve.mockResolvedValueOnce(savedCorrection);
    read.mockResolvedValueOnce(voidedTransfer);
    await user.click(screen.getByRole('button', { name: 'Retry the original correction' }));
    expect(await screen.findByText('This record is voided. Earlier records in the chain are not restored.')).toBeInTheDocument();
    expect(screen.getByText(/Void superseded/)).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Void this incorrect record' })).not.toBeInTheDocument();
    expect(resolve).toHaveBeenCalledWith(firstKey);
    expect(create).toHaveBeenCalledTimes(3);
  });

  it('asks before leaving a replacement draft and does not default the date', async () => {
    const user = userEvent.setup();
    const create = vi.fn();
    const bank: Account = { ...account, id: 'account-2', name: 'City bank', kind: 'bank', balance: '0' };
    const director: CurrentUser = {
      id: 'user-4',
      username: 'director',
      roles: ['Director'],
      permissions: [viewAccountsPermission],
    };
    renderPage(director, clientOf([account, bank]), transfersOf([recordedTransfer]), correctionsOf(create));

    await user.click(await screen.findByRole('tab', { name: 'Transactions' }));
    await user.click(screen.getByRole('button', { name: 'Open' }));
    await user.click(screen.getByRole('button', { name: 'Replace with corrected facts' }));
    expect(screen.getByLabelText('Replacement business date')).toHaveValue('');
    await user.click(screen.getByLabelText('Replacement source'));
    await user.click(await screen.findByRole('option', { name: 'Desk cash' }));
    await user.click(screen.getByLabelText('Replacement destination'));
    await user.click(await screen.findByRole('option', { name: 'City bank' }));
    await user.type(screen.getByLabelText('Replacement amount'), '4000');
    await user.type(screen.getByLabelText('Replacement business date'), '2026-10-02');
    expect(screen.getByText('Proposed replacement: 4000 AMD from Desk cash to City bank on 2026-10-02.')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Cancel' })).toHaveClass('MuiButton-outlined');
    await user.click(screen.getByRole('button', { name: 'Cancel' }));
    await user.click(screen.getByRole('button', { name: 'Stay' }));
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    expect(screen.getByLabelText('Replacement amount')).toHaveValue('4000');
    await user.click(screen.getByRole('button', { name: 'Cancel' }));
    await user.click(screen.getByRole('button', { name: 'Leave' }));
    expect(screen.queryByLabelText('Replacement amount')).not.toBeInTheDocument();
    expect(create).not.toHaveBeenCalled();
    expect(screen.getByRole('button', { name: 'Replace with corrected facts' })).toBeInTheDocument();
  });

  it('does not carry a correction draft onto the next transfer', async () => {
    const user = userEvent.setup();
    const bank: Account = { ...account, id: 'account-2', name: 'City bank', kind: 'bank', balance: '0' };
    const otherTransfer: AccountTransfer = {
      ...recordedTransfer,
      id: 'transfer-2',
      amount: '2500',
      note: 'Bank top-up',
      correctionTargetId: 'transfer-2',
    };
    const director: CurrentUser = {
      id: 'user-4',
      username: 'director',
      roles: ['Director'],
      permissions: [viewAccountsPermission],
    };
    renderPage(director, clientOf([account, bank]), transfersOf([recordedTransfer, otherTransfer]));

    await user.click(await screen.findByRole('tab', { name: 'Transactions' }));
    const openButtons = screen.getAllByRole('button', { name: 'Open' });
    await user.click(openButtons[0]);
    const panel = screen.getByTestId('transfer-panel');
    expect(within(panel).getByText('Note Petty cash')).toBeInTheDocument();
    await user.click(within(panel).getByRole('button', { name: 'Replace with corrected facts' }));
    await user.type(within(panel).getByLabelText('Reason'), 'Wrong cash box');
    await user.click(within(panel).getByLabelText('Replacement source'));
    await user.click(await screen.findByRole('option', { name: 'Desk cash' }));
    await user.click(within(panel).getByLabelText('Replacement destination'));
    await user.click(await screen.findByRole('option', { name: 'City bank' }));
    await user.type(within(panel).getByLabelText('Replacement amount'), '4000');
    await user.type(within(panel).getByLabelText('Replacement business date'), '2026-10-02');
    await user.click(within(panel).getByRole('checkbox', { name: correctionDeclaration }));
    expect(within(panel).getByText('Proposed replacement: 4000 AMD from Desk cash to City bank on 2026-10-02.')).toBeInTheDocument();

    await user.click(within(panel).getByRole('button', { name: 'Cancel' }));
    await user.click(screen.getByRole('button', { name: 'Stay' }));
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    expect(within(panel).getByLabelText('Reason')).toHaveValue('Wrong cash box');
    expect(within(panel).getByLabelText('Replacement amount')).toHaveValue('4000');
    expect(within(panel).getByRole('checkbox', { name: correctionDeclaration })).toBeChecked();

    await user.click(within(panel).getByRole('button', { name: 'Close' }));
    await user.click(screen.getByRole('button', { name: 'Leave' }));
    expect(within(panel).queryByLabelText('Reason')).not.toBeInTheDocument();

    await user.click(screen.getAllByRole('button', { name: 'Open' })[1]);
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    expect(within(panel).getByText('Note Bank top-up')).toBeInTheDocument();
    expect(within(panel).getByText((_, element) => element?.tagName === 'P' && (element.textContent ?? '').includes('2,500 AMD'))).toBeInTheDocument();
    await user.click(within(panel).getByRole('button', { name: 'Replace with corrected facts' }));
    expect(within(panel).getByLabelText('Reason')).toHaveValue('');
    expect(within(panel).getByLabelText('Replacement source')).not.toHaveTextContent('Desk cash');
    expect(within(panel).getByLabelText('Replacement source')).not.toHaveTextContent('City bank');
    expect(within(panel).getByLabelText('Replacement destination')).not.toHaveTextContent('Desk cash');
    expect(within(panel).getByLabelText('Replacement destination')).not.toHaveTextContent('City bank');
    expect(within(panel).getByLabelText('Replacement amount')).toHaveValue('');
    expect(within(panel).getByLabelText('Replacement business date')).toHaveValue('');
    expect(within(panel).getByRole('checkbox', { name: correctionDeclaration })).not.toBeChecked();
    expect(within(panel).queryByText(/Proposed replacement: 4000 AMD/)).not.toBeInTheDocument();

    await user.type(within(panel).getByLabelText('Reason'), 'Should not follow');
    await user.click(screen.getAllByRole('button', { name: 'Open' })[0]);
    expect(screen.getByRole('dialog')).toHaveTextContent('Leave this draft? Unsaved edits will be discarded.');
    await user.click(screen.getByRole('button', { name: 'Stay' }));
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    expect(within(panel).getByText('Note Bank top-up')).toBeInTheDocument();
    expect(within(panel).getByLabelText('Reason')).toHaveValue('Should not follow');
    await user.click(screen.getAllByRole('button', { name: 'Open' })[0]);
    await user.click(screen.getByRole('button', { name: 'Leave' }));
    expect(within(panel).getByText('Note Petty cash')).toBeInTheDocument();
    expect(within(panel).queryByLabelText('Reason')).not.toBeInTheDocument();
    expect(within(panel).queryByText('Should not follow')).not.toBeInTheDocument();
  });

  it('asks before a correction draft is replaced by another record or a new transfer', async () => {
    const user = userEvent.setup();
    const bank: Account = { ...account, id: 'account-2', name: 'City bank', kind: 'bank', balance: '0' };
    const otherTransfer: AccountTransfer = {
      ...recordedTransfer,
      id: 'transfer-2',
      amount: '2500',
      note: 'Bank top-up',
      correctionTargetId: 'transfer-2',
    };
    const director: CurrentUser = {
      id: 'user-4',
      username: 'director',
      roles: ['Director'],
      permissions: [viewAccountsPermission, transferBetweenAccountsPermission],
    };
    renderPage(director, clientOf([account, bank]), transfersOf([recordedTransfer, otherTransfer]));

    await user.click(await screen.findByRole('tab', { name: 'Transactions' }));
    await user.click(screen.getAllByRole('button', { name: 'Open' })[0]);
    const panel = screen.getByTestId('transfer-panel');
    await user.click(within(panel).getByRole('button', { name: 'Replace with corrected facts' }));
    await user.click(screen.getAllByRole('button', { name: 'Open' })[1]);
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    expect(within(panel).getByText('Note Bank top-up')).toBeInTheDocument();

    await user.click(within(panel).getByRole('button', { name: 'Replace with corrected facts' }));
    await user.type(within(panel).getByLabelText('Reason'), 'Wrong cash box');
    await user.type(within(panel).getByLabelText('Replacement amount'), '4000');
    await user.click(screen.getByRole('button', { name: 'Record transfer' }));
    expect(screen.getByRole('dialog')).toHaveTextContent('Leave this draft? Unsaved edits will be discarded.');
    await user.click(screen.getByRole('button', { name: 'Stay' }));
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    expect(within(panel).getByText('Note Bank top-up')).toBeInTheDocument();
    expect(within(panel).getByLabelText('Reason')).toHaveValue('Wrong cash box');
    expect(within(panel).getByLabelText('Replacement amount')).toHaveValue('4000');
    expect(screen.queryByRole('heading', { name: 'Record transfer' })).not.toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'Record transfer' }));
    await user.click(screen.getByRole('button', { name: 'Leave' }));
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    expect(screen.getByRole('heading', { name: 'Record transfer' })).toBeInTheDocument();
    expect(within(panel).getByLabelText('Amount')).toHaveValue('');
    expect(within(panel).queryByLabelText('Reason')).not.toBeInTheDocument();
  });

  it('asks before a new transfer draft is left and keeps an unresolved transfer in place', async () => {
    const user = userEvent.setup();
    const create = vi.fn();
    const bank: Account = { ...account, id: 'account-2', name: 'City bank', kind: 'bank', balance: '0' };
    const mover: CurrentUser = {
      id: 'user-3',
      username: 'mover',
      roles: ['Mover'],
      permissions: [viewAccountsPermission, transferBetweenAccountsPermission],
    };
    renderPage(mover, clientOf([account, bank]), transfersOf([recordedTransfer], create));

    await user.click(await screen.findByRole('tab', { name: 'Transactions' }));
    await user.click(screen.getByRole('button', { name: 'Record transfer' }));
    const panel = screen.getByTestId('transfer-panel');
    await user.click(screen.getByRole('button', { name: 'Open' }));
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'Transfer' })).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'Record transfer' }));
    await user.type(within(panel).getByLabelText('Amount'), '1000');
    await user.type(within(panel).getByLabelText('Note'), 'Petty cash');
    await user.click(screen.getByRole('button', { name: 'Open' }));
    expect(screen.getByRole('dialog')).toHaveTextContent('Leave this draft? Unsaved edits will be discarded.');
    await user.click(screen.getByRole('button', { name: 'Stay' }));
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    expect(within(panel).getByLabelText('Amount')).toHaveValue('1000');
    expect(within(panel).getByLabelText('Note')).toHaveValue('Petty cash');
    expect(screen.queryByRole('heading', { name: 'Transfer' })).not.toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'Open' }));
    await user.click(screen.getByRole('button', { name: 'Leave' }));
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    expect(within(panel).getByText('Note Petty cash')).toBeInTheDocument();
    expect(within(panel).queryByLabelText('Amount')).not.toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'Record transfer' }));
    await user.click(within(panel).getByLabelText('Source account'));
    await user.click(await screen.findByRole('option', { name: 'Desk cash' }));
    await user.click(within(panel).getByLabelText('Destination account'));
    await user.click(await screen.findByRole('option', { name: 'City bank' }));
    await user.type(within(panel).getByLabelText('Amount'), '1000');
    await user.type(within(panel).getByLabelText('Business date'), '2026-10-16');
    await user.click(within(panel).getByRole('checkbox', { name: transferDeclaration }));
    create.mockRejectedValueOnce(new ApiRequestError(500, 'INTERNAL_ERROR', 'failed'));
    await user.click(within(panel).getByRole('button', { name: 'Record transfer' }));
    expect(await screen.findByText(/may still be saving/)).toBeInTheDocument();
    const firstKey = create.mock.calls[0][1] as string;
    expect(screen.getByRole('button', { name: 'Open' })).toBeDisabled();
    expect(screen.getAllByRole('button', { name: 'Record transfer' })[0]).toBeDisabled();
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    create.mockRejectedValueOnce(new ApiRequestError(500, 'INTERNAL_ERROR', 'failed'));
    await user.click(screen.getByRole('button', { name: 'Retry the original transfer' }));
    await waitFor(() => expect(create).toHaveBeenCalledTimes(2));
    expect(create.mock.calls[1][1]).toBe(firstKey);
  });

  it('asks before a receipt draft is left and keeps an uncertain receipt key', async () => {
    const user = userEvent.setup();
    const create = vi.fn();
    const cashier: CurrentUser = {
      id: 'user-5',
      username: 'cashier',
      roles: ['Cashier'],
      permissions: [viewAccountsPermission, viewCustomerMoneyPermission, recordCustomerReceiptsPermission, transferBetweenAccountsPermission],
    };
    const receipts = receiptsOf();
    receipts.searchCustomers = async () => ({
      customers: [{ kind: 'company', id: 'company-1', name: 'North Print', isActive: true }],
      page: 1,
      pageSize: 50,
      totalCount: 1,
    });
    receipts.create = create;
    renderPage(cashier, clientOf([account]), transfersOf(), correctionsOf(), receipts);

    await user.click(await screen.findByRole('tab', { name: 'Transactions' }));
    await user.click(screen.getByRole('button', { name: 'Record receipt' }));
    await user.click(screen.getByRole('button', { name: 'North Print' }));
    await user.type(screen.getByLabelText('Amount'), '250');
    await user.click(screen.getByRole('button', { name: 'Record transfer' }));
    expect(screen.getByRole('dialog')).toHaveTextContent('Leave this draft? Unsaved edits will be discarded.');
    await user.click(screen.getByRole('button', { name: 'Stay' }));
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    expect(screen.getByLabelText('Amount')).toHaveValue('250');
    expect(screen.getByText('Selected customer North Print')).toBeInTheDocument();

    await user.type(screen.getByLabelText('Business date'), '2026-10-16');
    await user.click(screen.getByRole('checkbox', { name: 'The money was received into this account on this date.' }));
    await user.click(screen.getByLabelText('Account'));
    await user.click(await screen.findByRole('option', { name: 'Desk cash' }));
    create.mockRejectedValueOnce(new ApiRequestError(500, 'INTERNAL_ERROR', 'failed'));
    await user.click(screen.getAllByRole('button', { name: 'Record receipt' })[1]);
    expect(await screen.findByText(/may still be saving/)).toBeInTheDocument();
    const firstKey = create.mock.calls[0][1] as string;
    expect(screen.getByRole('button', { name: 'Record transfer' })).toBeDisabled();
    create.mockResolvedValueOnce({
      id: 'receipt-1',
      accountId: account.id,
      accountName: 'Desk cash',
      customerKind: 'company',
      customerId: 'company-1',
      customerName: 'North Print',
      customerIsActive: true,
      amount: '250',
      currency: 'AMD',
      businessOn: '2026-10-16',
      note: null,
      effect: 'Unapplied',
      unappliedAmount: '250',
      declaration: 'The money was received into this account on this date.',
      isCurrent: true,
      state: 'current',
      postingSequence: 1,
      recordedAt: '2026-10-16T12:00:00Z',
      chain: [],
    });
    await user.click(screen.getByRole('button', { name: 'Retry the original receipt' }));
    expect(await screen.findByText(/Unapplied/)).toBeInTheDocument();
    expect(create.mock.calls[1][1]).toBe(firstKey);
    expect(screen.queryByText('Paid')).not.toBeInTheDocument();
    expect(screen.queryByText('Settled')).not.toBeInTheDocument();
    expect(screen.queryByText('Completed')).not.toBeInTheDocument();
  });

  it('allocates and releases without showing an account to an allocation-only user', async () => {
    const user = userEvent.setup();
    const receipt: CustomerReceipt = {
      id: 'receipt-1',
      accountId: null,
      accountName: null,
      customerKind: 'company',
      customerId: 'company-1',
      customerName: 'North Press',
      customerIsActive: true,
      amount: '250',
      currency: 'AMD',
      businessOn: '2026-10-16',
      note: null,
      effect: 'Unapplied',
      unappliedAmount: '250',
      allocatedAmount: '0',
      allocationVersion: 1,
      declaration: 'The money was received into this account on this date.',
      isCurrent: true,
      state: 'current',
      postingSequence: null,
      recordedAt: '2026-10-16T12:00:00Z',
      chain: [],
    };
    const allocate = vi.fn(async () => ({
      ...receipt,
      allocatedAmount: '40',
      unappliedAmount: '210',
      allocationVersion: 2,
    }));
    const receipts = receiptsOf([receipt]);
    receipts.obligations = async () => [{
      obligationId: 'obligation-1',
      obligationAmount: '100',
      allocatedAmount: '0',
      remainingAmount: '100',
      allocatedHere: '0',
      cancellationTreatment: 'none',
      canAllocate: true,
    }];
    receipts.allocate = allocate;
    const allocator: CurrentUser = {
      id: 'user-9',
      username: 'allocator',
      roles: ['Allocator'],
      permissions: [viewCustomerMoneyPermission, allocateCustomerReceiptsPermission],
    };
    renderPage(allocator, clientOf([]), transfersOf(), correctionsOf(), receipts);

    expect(screen.getByText('You do not have permission to view accounts.')).toBeInTheDocument();
    expect(screen.queryByRole('columnheader', { name: 'Account' })).not.toBeInTheDocument();
    expect(screen.queryByText('Desk cash')).not.toBeInTheDocument();
    await user.click(await screen.findByRole('button', { name: 'Open' }));
    expect(await screen.findByText('Allocated 0 AMD')).toBeInTheDocument();
    expect(screen.getByText('Unapplied 250 AMD')).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: /Remaining 100 AMD/ }));
    await user.type(screen.getByLabelText('Allocation amount'), '40');
    await user.click(screen.getByRole('button', { name: 'Close' }));
    expect(screen.getByRole('dialog')).toHaveTextContent('Leave this draft? Unsaved edits will be discarded.');
    await user.click(screen.getByRole('button', { name: 'Stay' }));
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    await user.click(screen.getByRole('button', { name: 'Allocate' }));
    expect(allocate).toHaveBeenCalledWith('receipt-1', 'allocate', 'obligation-1', '40', expect.any(String));
    expect(await screen.findByText('Allocated 40 AMD')).toBeInTheDocument();
    expect(screen.getByText('Unapplied 210 AMD')).toBeInTheDocument();

    allocate.mockRejectedValueOnce(new ApiRequestError(400, 'VALIDATION', 'The allocation is more than this receipt.'));
    await user.type(screen.getByLabelText('Allocation amount'), '999');
    await user.click(screen.getByRole('button', { name: 'Release' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('The allocation is more than this receipt.');
    expect(screen.queryByText('Paid')).not.toBeInTheDocument();
    expect(screen.queryByText('Completed')).not.toBeInTheDocument();
  });

  it('shows an account-only reader the receipt label without an unapplied amount', async () => {
    const user = userEvent.setup();
    const receipt: CustomerReceipt = {
      id: 'receipt-1',
      accountId: account.id,
      accountName: 'Desk cash',
      customerKind: null,
      customerId: null,
      customerName: null,
      customerIsActive: null,
      amount: '30000',
      currency: 'AMD',
      businessOn: '2026-10-16',
      note: null,
      effect: 'Customer receipt',
      unappliedAmount: null,
      allocatedAmount: null,
      declaration: 'The money was received into this account on this date.',
      isCurrent: true,
      state: 'current',
      postingSequence: 1,
      recordedAt: '2026-10-16T12:00:00Z',
      chain: [],
    };
    renderPage(viewer, clientOf([account]), transfersOf(), correctionsOf(), receiptsOf([receipt]));

    await user.click(await screen.findByRole('tab', { name: 'Transactions' }));
    const receiptList = await screen.findByTestId('receipt-list');
    expect(within(receiptList).getByRole('columnheader', { name: 'Effect' })).toBeInTheDocument();
    expect(within(receiptList).getAllByText('Customer receipt').length).toBeGreaterThan(0);
    expect(within(receiptList).queryByText(/Unapplied/)).not.toBeInTheDocument();
    await user.click(within(receiptList).getByRole('button', { name: 'Open' }));
    const summary = await screen.findByText('2026-10-16 · 30,000 AMD · Desk cash');
    const details = summary.parentElement as HTMLElement;
    expect(within(details).getByText('Customer receipt')).toBeInTheDocument();
    expect(within(details).queryByText(/Unapplied/)).not.toBeInTheDocument();
    expect(within(details).queryByText(/Allocated/)).not.toBeInTheDocument();
  });

  it('clears a finished-work confirmation when the correction reason changes', async () => {
    const user = userEvent.setup();
    const correct = vi.fn();
    const receipt: CustomerReceipt = {
      id: 'receipt-1',
      accountId: account.id,
      accountName: 'Desk cash',
      customerKind: 'company',
      customerId: 'company-1',
      customerName: 'North Press',
      customerIsActive: true,
      amount: '30000',
      currency: 'AMD',
      businessOn: '2026-10-16',
      note: null,
      effect: 'Allocated',
      unappliedAmount: '0',
      allocatedAmount: '30000',
      declaration: 'The money was received into this account on this date.',
      isCurrent: true,
      state: 'current',
      postingSequence: 1,
      recordedAt: '2026-10-16T12:00:00Z',
      chain: [],
    };
    const receipts = receiptsOf([receipt]);
    receipts.correct = correct;
    const director: CurrentUser = {
      id: 'user-3',
      username: 'director',
      roles: ['Director'],
      permissions: [viewAccountsPermission, viewCustomerMoneyPermission],
    };
    renderPage(director, clientOf([account]), transfersOf(), correctionsOf(), receipts);

    await user.click(await screen.findByRole('tab', { name: 'Transactions' }));
    await user.click(await screen.findByRole('button', { name: 'Open' }));
    await user.click(screen.getByRole('button', { name: 'Void this incorrect receipt' }));
    await user.type(screen.getByLabelText('Reason'), 'Wrong drawer');
    await user.click(screen.getByRole('checkbox', { name: receiptCorrectionDeclaration }));
    correct.mockRejectedValueOnce(new ApiRequestError(400, 'VALIDATION_FAILED', 'Confirm the finished work.', {
      outstandingConfirmed: ['Confirm that finished work would be left outstanding. This does not mark the work unpaid or reopen production.'],
    }));
    await user.click(screen.getByRole('button', { name: 'Void this incorrect receipt' }));
    const confirmation = await screen.findByRole('checkbox', { name: /finished work would be left outstanding/ });
    await user.click(confirmation);
    expect(confirmation).toBeChecked();
    await user.type(screen.getByLabelText('Reason'), ' again');
    expect(screen.queryByRole('checkbox', { name: /finished work would be left outstanding/ })).not.toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Void this incorrect receipt' }));
    await waitFor(() => expect(correct).toHaveBeenCalledTimes(2));
    expect(correct.mock.calls[1][0]).toMatchObject({ reason: 'Wrong drawer again', outstandingConfirmed: false });
  });

  it('shows the cancellation-pending rejection on a receipt correction', async () => {
    const user = userEvent.setup();
    const correct = vi.fn().mockRejectedValue(new ApiRequestError(400, 'VALIDATION_FAILED', 'One or more fields are invalid.', {
      keptAllocations: ['This obligation is waiting for cancellation treatment.'],
    }));
    const receipt: CustomerReceipt = {
      id: 'receipt-1',
      accountId: account.id,
      accountName: 'Desk cash',
      customerKind: 'company',
      customerId: 'company-1',
      customerName: 'North Press',
      customerIsActive: true,
      amount: '10000',
      currency: 'AMD',
      businessOn: '2026-10-16',
      note: null,
      effect: 'Allocated',
      unappliedAmount: '0',
      allocatedAmount: '10000',
      declaration: 'The money was received into this account on this date.',
      isCurrent: true,
      state: 'current',
      postingSequence: 1,
      recordedAt: '2026-10-16T12:00:00Z',
      chain: [],
    };
    const receipts = receiptsOf([receipt]);
    receipts.correct = correct;
    const director: CurrentUser = {
      id: 'user-3',
      username: 'director',
      roles: ['Director'],
      permissions: [viewAccountsPermission, viewCustomerMoneyPermission],
    };
    renderPage(director, clientOf([account]), transfersOf(), correctionsOf(), receipts);

    await user.click(await screen.findByRole('tab', { name: 'Transactions' }));
    await user.click(await screen.findByRole('button', { name: 'Open' }));
    await user.click(screen.getByRole('button', { name: 'Void this incorrect receipt' }));
    await user.type(screen.getByLabelText('Reason'), 'Wrong account');
    await user.click(screen.getByRole('checkbox', { name: receiptCorrectionDeclaration }));
    await user.click(screen.getByRole('button', { name: 'Void this incorrect receipt' }));

    expect(await screen.findByText('This obligation is waiting for cancellation treatment.')).toBeInTheDocument();
  });

  it('catches account search errors without unhandled promise rejections and displays error state', async () => {
    const user = userEvent.setup();
    let shouldFail = false;
    const client: AccountsClient = {
      list: vi.fn(async () => {
        if (shouldFail) {
          throw new ApiRequestError(500, 'INTERNAL_ERROR', 'Network failure during search');
        }
        return {
          accounts: [account],
          currency: 'AMD',
          balanceTotal: '0',
          page: 1,
          pageSize: 50,
          totalCount: 1,
        };
      }),
      read: vi.fn(async () => account),
      history: vi.fn(async (id: string) => ({
        accountId: id,
        openingAmount: '0',
        openingOn: '2026-10-16',
        balance: '0',
        currency: 'AMD',
        entries: [],
        page: 1,
        pageSize: 50,
        totalCount: 0,
      })),
      create: vi.fn(),
      resolve: vi.fn(),
    };
    renderPage(keeper, client);

    expect(await screen.findByText('Desk cash')).toBeInTheDocument();

    shouldFail = true;
    const searchInput = screen.getByLabelText('Search accounts');
    await user.type(searchInput, 'cash');
    const searchBtn = screen.getByRole('button', { name: 'Search' });
    await user.click(searchBtn);

    expect(await screen.findByText('Accounts could not be loaded')).toBeInTheDocument();
    expect(screen.getByText('Network failure during search')).toBeInTheDocument();
  });
});

const recordedTransfer: AccountTransfer = {
  id: 'transfer-1',
  sourceAccountId: 'account-1',
  sourceAccountName: 'Desk cash',
  sourceAccountKind: 'cash',
  destinationAccountId: 'account-2',
  destinationAccountName: 'City bank',
  destinationAccountKind: 'bank',
  amount: '1000',
  currency: 'AMD',
  businessOn: '2026-10-16',
  note: 'Petty cash',
  declaration: transferDeclaration,
  sourcePostingSequence: 1,
  destinationPostingSequence: 1,
  recordedAt: '2026-10-16T12:00:00Z',
  effect: 'recorded',
  correctionTargetId: 'transfer-1',
  correctionTargetKind: 'transfer',
  chain: [],
};

const voidedTransfer: AccountTransfer = {
  ...recordedTransfer,
  effect: 'voided',
  correctionTargetId: null,
  correctionTargetKind: null,
  chain: [{
    id: 'correction-1',
    action: 'void',
    reason: 'Recorded on the wrong day',
    declaration: correctionDeclaration,
    recordedAt: '2026-10-16T12:05:00Z',
    sourceAccountId: null,
    sourceAccountName: null,
    destinationAccountId: null,
    destinationAccountName: null,
    amount: null,
    businessOn: null,
    current: false,
  }],
};

const savedCorrection: TransferCorrection = {
  id: 'correction-1',
  action: 'void',
  rootTransferId: 'transfer-1',
  reason: 'Recorded on the wrong day',
  declaration: correctionDeclaration,
  effect: 'voided',
};

function clientOf(accounts: Account[], create = vi.fn()): AccountsClient {
  return {
    list: vi.fn(async () => ({ accounts, currency: 'AMD', balanceTotal: '0', page: 1, pageSize: 50, totalCount: accounts.length })),
    read: vi.fn(async () => accounts[0]),
    history: vi.fn(async (id: string) => ({
      accountId: id,
      openingAmount: '0',
      openingOn: '2026-10-16',
      balance: '0',
      currency: 'AMD',
      entries: [],
      page: 1,
      pageSize: 50,
      totalCount: 0,
    })),
    create,
    resolve: vi.fn(),
  };
}

function transfersOf(rows: AccountTransfer[] = [], create = vi.fn(), resolve = vi.fn(), read = vi.fn(async () => rows[0])): TransfersClient {
  return {
    list: vi.fn(async () => ({ transfers: rows, page: 1, pageSize: 50, totalCount: rows.length })),
    read,
    create,
    resolve,
  };
}

function correctionsOf(create = vi.fn(), resolve = vi.fn()): CorrectionsClient {
  return { create, resolve };
}
