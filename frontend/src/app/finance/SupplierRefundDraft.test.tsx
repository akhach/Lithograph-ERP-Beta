import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { Link, MemoryRouter } from 'react-router';
import { describe, expect, it, vi } from 'vitest';
import CssBaseline from '@mui/material/CssBaseline';
import { ThemeProvider } from '@mui/material/styles';
import { ApiRequestError, type CurrentUser } from '../api/client';
import { theme } from '../../theme/theme';
import { recordPurchasesPermission } from '../purchasing/purchaseClient';
import { supplierPaymentCorrectionDeclaration } from '../purchasing/supplierPaymentCorrectionRecovery';
import {
  viewAccountsPermission,
  type Account,
  type AccountsClient,
} from './accountClient';
import { CashBankPage } from './CashBankPage';
import { SupplierDepositDetail } from './SupplierAdvanceDeposit';
import type { CorrectionsClient } from './correctionClient';
import type { ReceiptsClient } from './receiptClient';
import type { TransfersClient } from './transferClient';
import {
  canRecordSupplierRefund,
  recordSupplierRefundsPermission,
  type SupplierAdvanceClient,
  type SupplierAdvanceDetail,
  type SupplierRefundClient,
  type SupplierRefundResult,
} from './supplierAdvanceClient';
import {
  checkSupplierRefundCorrectionLabel,
  checkSupplierRefundLabel,
  postSupplierRefundCorrectionLabel,
  recordSupplierRefundLabel,
  supplierRefundCorrectionNotSavedMessage,
  supplierRefundLockedMessage,
  supplierRefundMeaning,
  supplierRefundNotRecordedMessage,
  supplierRefundRefreshMessage,
} from './supplierAdvanceRecovery';

const cash: Account = {
  id: 'account-1',
  name: 'Desk cash',
  kind: 'cash',
  currency: 'AMD',
  openingAmount: '987654',
  openingOn: '2026-10-01',
  balance: '987654',
  recordedAt: '2026-10-01T00:00:00Z',
  responsibleEmployee: null,
};

const bank: Account = {
  id: 'account-2',
  name: 'Receiving bank',
  kind: 'bank',
  currency: 'AMD',
  openingAmount: '100000',
  openingOn: '2026-10-01',
  balance: '100000',
  recordedAt: '2026-10-01T00:00:00Z',
  responsibleEmployee: null,
};

const detail: SupplierAdvanceDetail = {
  id: 'advance-1',
  supplierId: 'supplier-1',
  supplierName: 'Paper mill',
  supplierActive: true,
  amount: '50000',
  businessOn: '2026-10-10',
  available: '30000',
  applied: '20000',
  voided: false,
  targetAdvanceId: 'advance-1',
  targetCorrectionId: null,
  accountId: cash.id,
  accountName: cash.name,
  applications: [],
  applicationPage: 1,
  applicationPageSize: 50,
  applicationTotal: 0,
  corrections: [],
  refunds: [],
};

const recordedRefund: SupplierRefundResult = {
  id: 'refund-1',
  advanceId: detail.id,
  amount: '15000',
  businessOn: '2026-11-18',
  available: '15000',
  applied: '20000',
  accountId: bank.id,
  accountName: bank.name,
};

const recorder: CurrentUser = {
  id: 'user-1',
  username: 'recorder',
  roles: ['Clerk'],
  permissions: [recordSupplierRefundsPermission, viewAccountsPermission, recordPurchasesPermission],
};

function advances(overrides: Partial<SupplierAdvanceClient> = {}): SupplierAdvanceClient {
  return {
    listSuppliers: vi.fn(),
    list: vi.fn(async () => ({
      items: [{
        id: detail.id,
        supplierId: detail.supplierId,
        supplierName: detail.supplierName,
        supplierActive: true,
        amount: detail.amount,
        businessOn: detail.businessOn,
        available: detail.available,
        applied: detail.applied,
        accountName: cash.name,
      }],
      page: 1,
      pageSize: 50,
      total: 1,
    })),
    read: vi.fn(async () => detail),
    record: vi.fn(),
    resolve: vi.fn(),
    apply: vi.fn(),
    resolveApplication: vi.fn(),
    release: vi.fn(),
    resolveRelease: vi.fn(),
    correct: vi.fn(),
    resolveCorrection: vi.fn(),
    ...overrides,
  };
}

function refunds(overrides: Partial<SupplierRefundClient> = {}): SupplierRefundClient {
  return {
    record: vi.fn(async () => recordedRefund),
    resolve: vi.fn(async () => recordedRefund),
    correct: vi.fn(),
    resolveCorrection: vi.fn(),
    ...overrides,
  };
}

function renderDetail(advanceClient: SupplierAdvanceClient, refundClient: SupplierRefundClient, canCorrectRefund = false) {
  return render(
    <ThemeProvider theme={theme}>
      <CssBaseline />
      <MemoryRouter>
        <Link to="/purchasing">Purchases</Link>
        <SupplierDepositDetail
          client={advanceClient}
          advanceId={detail.id}
          accounts={[cash, bank]}
          canCorrect={false}
          canRecordRefund
          canCorrectRefund={canCorrectRefund}
          refunds={refundClient}
          onClose={() => undefined}
          onStay={() => undefined}
          onChanged={() => undefined}
        />
      </MemoryRouter>
    </ThemeProvider>,
  );
}

async function fill(user: ReturnType<typeof userEvent.setup>) {
  await user.selectOptions(screen.getByRole('combobox', { name: 'Receiving account' }), bank.id);
  await user.type(screen.getByRole('textbox', { name: 'Refund amount' }), '15000');
  await user.type(screen.getByLabelText('Refund date'), '2026-11-18');
}

describe('supplier refund recording', () => {
  it('records money already returned and keeps one request when the response is lost', async () => {
    const user = userEvent.setup();
    const record = vi.fn(async (
      _body: { advanceId: string; accountId: string; amount: string; businessOn: string },
      _key: string,
    ) => {
      void _body;
      void _key;
      throw new ApiRequestError(0, 'UNAVAILABLE', 'The server could not be reached.');
    });
    const resolve = vi.fn(async () => recordedRefund);
    const advanceClient = advances();
    const refundClient = refunds({ record, resolve });
    renderDetail(advanceClient, refundClient);
    expect(canRecordSupplierRefund(recorder)).toBe(true);
    expect(await screen.findByText(supplierRefundMeaning)).toBeInTheDocument();
    expect(screen.getAllByText('Supplier: Paper mill')).toHaveLength(2);
    expect(screen.getByText('Available: 30,000 AMD')).toBeInTheDocument();
    expect(screen.getByRole('option', { name: 'Receiving bank (bank)' })).toBeInTheDocument();
    expect(screen.queryByRole('option', { name: /987654/ })).not.toBeInTheDocument();
    expect(screen.queryByText('987654')).not.toBeInTheDocument();
    expect(screen.queryByLabelText(/idempotency/i)).not.toBeInTheDocument();
    expect(screen.queryByLabelText('Find a supplier')).not.toBeInTheDocument();
    await user.type(screen.getByRole('textbox', { name: 'Refund amount' }), '1');
    await user.click(screen.getByRole('link', { name: 'Purchases' }));
    expect(await screen.findByRole('dialog', { name: 'You have unsaved changes' })).toHaveTextContent('Leave');
    await user.click(screen.getByRole('button', { name: 'Stay' }));
    await user.clear(screen.getByRole('textbox', { name: 'Refund amount' }));
    await fill(user);
    await user.click(screen.getByRole('button', { name: recordSupplierRefundLabel }));
    expect(await screen.findByRole('alert')).toHaveTextContent('A second refund was not sent.');
    expect(screen.getByRole('button', { name: checkSupplierRefundLabel })).toBeEnabled();
    expect(screen.getByRole('button', { name: recordSupplierRefundLabel })).toBeDisabled();
    await user.click(screen.getByRole('link', { name: 'Purchases' }));
    const held = await screen.findByRole('dialog', { name: 'Stay with this supplier deposit' });
    expect(held).toHaveTextContent(supplierRefundLockedMessage);
    expect(screen.queryByRole('button', { name: 'Leave' })).not.toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Stay' }));
    await user.click(screen.getByRole('button', { name: checkSupplierRefundLabel }));
    await waitFor(() => expect(resolve).toHaveBeenCalledTimes(1));
    expect(record).toHaveBeenCalledTimes(1);
    expect(resolve).toHaveBeenCalledWith(record.mock.calls[0][1]);
    expect(record.mock.calls[0][0]).toEqual({
      advanceId: detail.id,
      accountId: bank.id,
      amount: '15000',
      businessOn: '2026-11-18',
    });
    expect(screen.queryByText(String(record.mock.calls[0][1]))).not.toBeInTheDocument();
    expect(advanceClient.apply).not.toHaveBeenCalled();
    expect(advanceClient.record).not.toHaveBeenCalled();
  });

  it('refreshes a recorded refund without posting it again', async () => {
    const user = userEvent.setup();
    const record = vi.fn(async () => recordedRefund);
    const resolve = vi.fn();
    const read = vi.fn()
      .mockResolvedValueOnce(detail)
      .mockRejectedValueOnce(new ApiRequestError(503, 'HTTP_ERROR', 'down'))
      .mockResolvedValueOnce({ ...detail, available: '15000' });
    renderDetail(advances({ read }), refunds({ record, resolve }));
    expect(await screen.findByText(supplierRefundMeaning)).toBeInTheDocument();
    await fill(user);
    await user.click(screen.getByRole('button', { name: recordSupplierRefundLabel }));
    expect(await screen.findByRole('alert')).toHaveTextContent(supplierRefundRefreshMessage);
    expect(screen.getByRole('button', { name: 'Refresh supplier refund' })).toBeEnabled();
    await user.click(screen.getByRole('button', { name: 'Refresh supplier refund' }));
    await waitFor(() => expect(read).toHaveBeenCalledTimes(3));
    expect(record).toHaveBeenCalledTimes(1);
    expect(resolve).not.toHaveBeenCalled();
    expect(await screen.findByText('Available: 15,000 AMD')).toBeInTheDocument();
  });

  it('starts the refund correction unchecked and opens only one editor', async () => {
    const user = userEvent.setup();
    const correct = vi.fn();
    const withRefunds: SupplierAdvanceDetail = {
      ...detail,
      available: '15000',
      refunds: [
        {
          id: 'refund-1',
          amount: '15000',
          effective: '15000',
          businessOn: '2026-11-18',
          voided: false,
          targetRefundId: 'refund-1',
          accountName: bank.name,
        },
        {
          id: 'refund-2',
          amount: '1000',
          effective: '1000',
          businessOn: '2026-11-17',
          voided: false,
          targetRefundId: 'refund-2',
          accountName: cash.name,
        },
      ],
    };
    renderDetail(advances({ read: vi.fn(async () => withRefunds) }), refunds({ correct }), true);
    const buttons = await screen.findAllByRole('button', { name: 'Correct this refund' });
    expect(screen.queryByText('Amount still in effect: 15,000 AMD')).not.toBeInTheDocument();
    await user.click(buttons[0]);
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    expect(screen.getByText('Amount still in effect: 15,000 AMD')).toBeInTheDocument();
    const confirmation = screen.getByRole('checkbox', { name: supplierPaymentCorrectionDeclaration });
    expect(confirmation).not.toBeChecked();
    expect(screen.getByRole('button', { name: 'Correct this refund' })).toBeDisabled();
    await user.click(screen.getByRole('radio', { name: 'Void this incorrect record' }));
    await user.type(screen.getByRole('textbox', { name: 'Supplier refund correction reason' }), 'Wrong amount');
    await user.click(screen.getByRole('button', { name: 'Post this refund correction' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('Confirm that this corrects a recording mistake');
    expect(correct).not.toHaveBeenCalled();
  });

  it('keeps a dirty refund draft until the user leaves it for a correction', async () => {
    const user = userEvent.setup();
    const withRefund: SupplierAdvanceDetail = {
      ...detail,
      available: '15000',
      refunds: [{
        id: 'refund-1',
        amount: '15000',
        effective: '15000',
        businessOn: '2026-11-18',
        voided: false,
        targetRefundId: 'refund-1',
        accountName: bank.name,
      }],
    };
    renderDetail(advances({ read: vi.fn(async () => withRefund) }), refunds(), true);
    expect(await screen.findByRole('button', { name: 'Correct this refund' })).toBeEnabled();
    await fill(user);
    await user.click(screen.getByRole('button', { name: 'Correct this refund' }));
    expect(await screen.findByRole('dialog', { name: 'You have unsaved changes' })).toHaveTextContent('Leave');
    await user.click(screen.getByRole('button', { name: 'Stay' }));
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    expect(screen.queryByText('Amount still in effect: 15,000 AMD')).not.toBeInTheDocument();
    expect(screen.getByRole('combobox', { name: 'Receiving account' })).toHaveValue(bank.id);
    expect(screen.getByRole('textbox', { name: 'Refund amount' })).toHaveValue('15000');
    expect(screen.getByLabelText('Refund date')).toHaveValue('2026-11-18');
    await user.click(screen.getByRole('button', { name: 'Correct this refund' }));
    await user.click(await screen.findByRole('button', { name: 'Leave' }));
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    expect(screen.getByText('Amount still in effect: 15,000 AMD')).toBeInTheDocument();
    expect(screen.queryByRole('textbox', { name: 'Refund amount' })).not.toBeInTheDocument();
    expect(screen.queryByLabelText('Refund date')).not.toBeInTheDocument();
  });

  it('keeps an unresolved refund on its original key when recovery is not found yet', async () => {
    const user = userEvent.setup();
    const record = vi.fn(async (
      _body: { advanceId: string; accountId: string; amount: string; businessOn: string },
      _key: string,
    ) => {
      void _body;
      void _key;
      throw new ApiRequestError(0, 'UNAVAILABLE', 'The server could not be reached.');
    });
    const resolve = vi.fn()
      .mockRejectedValueOnce(new ApiRequestError(404, 'NOT_FOUND', 'No matching request was found.'))
      .mockResolvedValueOnce(recordedRefund);
    const withRefund: SupplierAdvanceDetail = {
      ...detail,
      refunds: [{
        id: 'refund-1',
        amount: '15000',
        effective: '15000',
        businessOn: '2026-11-18',
        voided: false,
        targetRefundId: 'refund-1',
        accountName: bank.name,
      }],
    };
    renderDetail(advances({ read: vi.fn(async () => withRefund) }), refunds({ record, resolve }), true);
    expect(await screen.findByText(supplierRefundMeaning)).toBeInTheDocument();
    await fill(user);
    await user.click(screen.getByRole('button', { name: recordSupplierRefundLabel }));
    expect(await screen.findByRole('alert')).toHaveTextContent('A second refund was not sent.');
    expect(screen.getByRole('button', { name: 'Correct this refund' })).toBeDisabled();
    await user.click(screen.getByRole('button', { name: checkSupplierRefundLabel }));
    await waitFor(() => expect(screen.getByRole('alert')).toHaveTextContent('could not yet be confirmed'));
    const missing = screen.getByRole('alert');
    expect(missing).toHaveTextContent(supplierRefundNotRecordedMessage);
    expect(missing).toHaveTextContent('could not yet be confirmed');
    expect(missing).not.toHaveTextContent('was not recorded');
    expect(screen.getByRole('button', { name: checkSupplierRefundLabel })).toBeEnabled();
    expect(screen.getByRole('button', { name: recordSupplierRefundLabel })).toBeDisabled();
    expect(screen.getByRole('button', { name: 'Correct this refund' })).toBeDisabled();
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: checkSupplierRefundLabel }));
    await waitFor(() => expect(resolve).toHaveBeenCalledTimes(2));
    expect(record).toHaveBeenCalledTimes(1);
    expect(resolve.mock.calls[0][0]).toBe(record.mock.calls[0][1]);
    expect(resolve.mock.calls[1][0]).toBe(record.mock.calls[0][1]);
  });

  it('leaves a rejected refund editable on the same key', async () => {
    const user = userEvent.setup();
    const record = vi.fn()
      .mockRejectedValueOnce(new ApiRequestError(400, 'VALIDATION_FAILED', 'The request is invalid.', {
        amount: ['This refund is more than the advance still available.'],
      }))
      .mockResolvedValueOnce(recordedRefund);
    renderDetail(advances(), refunds({ record }));
    expect(await screen.findByText(supplierRefundMeaning)).toBeInTheDocument();
    await fill(user);
    await user.click(screen.getByRole('button', { name: recordSupplierRefundLabel }));
    expect(await screen.findByRole('alert')).toHaveTextContent('This refund is more than the advance still available.');
    const amount = screen.getByRole('textbox', { name: 'Refund amount' });
    expect(amount).toBeEnabled();
    expect(screen.getByRole('button', { name: recordSupplierRefundLabel })).toBeEnabled();
    expect(screen.queryByRole('button', { name: checkSupplierRefundLabel })).not.toBeInTheDocument();
    await user.clear(amount);
    await user.type(amount, '10000');
    await user.click(screen.getByRole('button', { name: recordSupplierRefundLabel }));
    await waitFor(() => expect(record).toHaveBeenCalledTimes(2));
    expect(record.mock.calls[0][1]).toBe(record.mock.calls[1][1]);
    expect(record.mock.calls[1][0].amount).toBe('10000');
  });

  it('keeps an unresolved refund correction on its original key when recovery is not found yet', async () => {
    const user = userEvent.setup();
    const correct = vi.fn(async (
      _body: { reason: string },
      _key: string,
    ) => {
      void _body;
      void _key;
      throw new ApiRequestError(0, 'UNAVAILABLE', 'The server could not be reached.');
    });
    const saved = {
      id: 'correction-1',
      action: 'void',
      advanceId: detail.id,
      available: '30000',
      applied: '20000',
      declaration: supplierPaymentCorrectionDeclaration,
    };
    const resolveCorrection = vi.fn()
      .mockRejectedValueOnce(new ApiRequestError(404, 'NOT_FOUND', 'No matching request was found.'))
      .mockResolvedValueOnce(saved);
    const withRefund: SupplierAdvanceDetail = {
      ...detail,
      refunds: [{
        id: 'refund-1',
        amount: '15000',
        effective: '15000',
        businessOn: '2026-11-18',
        voided: false,
        targetRefundId: 'refund-1',
        accountName: bank.name,
      }],
    };
    renderDetail(advances({ read: vi.fn(async () => withRefund) }), refunds({ correct, resolveCorrection }), true);
    await user.click(await screen.findByRole('button', { name: 'Correct this refund' }));
    await user.click(screen.getByRole('radio', { name: 'Void this incorrect record' }));
    await user.type(screen.getByRole('textbox', { name: 'Supplier refund correction reason' }), 'Wrong amount');
    await user.click(screen.getByRole('checkbox', { name: supplierPaymentCorrectionDeclaration }));
    await user.click(screen.getByRole('button', { name: postSupplierRefundCorrectionLabel }));
    expect(await screen.findByRole('alert')).toHaveTextContent('A second correction was not sent.');
    await user.click(screen.getByRole('button', { name: checkSupplierRefundCorrectionLabel }));
    await waitFor(() => expect(screen.getByRole('alert')).toHaveTextContent('could not yet be confirmed'));
    const missing = screen.getByRole('alert');
    expect(missing).toHaveTextContent(supplierRefundCorrectionNotSavedMessage);
    expect(missing).toHaveTextContent('could not yet be confirmed');
    expect(missing).not.toHaveTextContent('was not saved');
    expect(screen.getByRole('button', { name: checkSupplierRefundCorrectionLabel })).toBeEnabled();
    await user.click(screen.getByRole('button', { name: checkSupplierRefundCorrectionLabel }));
    await waitFor(() => expect(resolveCorrection).toHaveBeenCalledTimes(2));
    expect(correct).toHaveBeenCalledTimes(1);
    expect(resolveCorrection.mock.calls[0][0]).toBe(correct.mock.calls[0][1]);
    expect(resolveCorrection.mock.calls[1][0]).toBe(correct.mock.calls[0][1]);
  });

  it('leaves a rejected refund correction editable on the same key', async () => {
    const user = userEvent.setup();
    const correct = vi.fn()
      .mockRejectedValueOnce(new ApiRequestError(400, 'VALIDATION_FAILED', 'The request is invalid.', {
        reason: ['Enter the reason for this correction.'],
      }))
      .mockResolvedValueOnce({
        id: 'correction-1',
        action: 'void',
        advanceId: detail.id,
        available: '30000',
        applied: '20000',
        declaration: supplierPaymentCorrectionDeclaration,
      });
    const withRefund: SupplierAdvanceDetail = {
      ...detail,
      refunds: [{
        id: 'refund-1',
        amount: '15000',
        effective: '15000',
        businessOn: '2026-11-18',
        voided: false,
        targetRefundId: 'refund-1',
        accountName: bank.name,
      }],
    };
    renderDetail(advances({ read: vi.fn(async () => withRefund) }), refunds({ correct }), true);
    await user.click(await screen.findByRole('button', { name: 'Correct this refund' }));
    await user.click(screen.getByRole('radio', { name: 'Void this incorrect record' }));
    await user.type(screen.getByRole('textbox', { name: 'Supplier refund correction reason' }), 'Wrong amount');
    await user.click(screen.getByRole('checkbox', { name: supplierPaymentCorrectionDeclaration }));
    await user.click(screen.getByRole('button', { name: postSupplierRefundCorrectionLabel }));
    expect(await screen.findByRole('alert')).toHaveTextContent('Enter the reason for this correction.');
    const reason = screen.getByRole('textbox', { name: 'Supplier refund correction reason' });
    expect(reason).toBeEnabled();
    expect(screen.getByRole('button', { name: postSupplierRefundCorrectionLabel })).toBeEnabled();
    expect(screen.queryByRole('button', { name: checkSupplierRefundCorrectionLabel })).not.toBeInTheDocument();
    await user.clear(reason);
    await user.type(reason, 'Recorded on the wrong date');
    await user.click(screen.getByRole('button', { name: postSupplierRefundCorrectionLabel }));
    await waitFor(() => expect(correct).toHaveBeenCalledTimes(2));
    expect(correct.mock.calls[0][1]).toBe(correct.mock.calls[1][1]);
    expect(correct.mock.calls[1][0].reason).toBe('Recorded on the wrong date');
  });
});

describe('supplier refund access on cash and bank', () => {
  it('lets a refund recorder open an existing deposit and does not offer a new deposit', async () => {
    const user = userEvent.setup();
    const advanceClient = advances();
    render(
      <ThemeProvider theme={theme}>
        <CssBaseline />
        <MemoryRouter>
          <CashBankPage
            user={recorder}
            client={accountsClient()}
            transferClient={transferClient()}
            correctionClient={correctionClient()}
            receiptClient={receiptClient()}
            advances={advanceClient}
            refunds={refunds()}
            loadEmployees={async () => []}
          />
        </MemoryRouter>
      </ThemeProvider>,
    );

    expect(await screen.findByRole('button', { name: 'Open deposit' })).toBeInTheDocument();
    expect(screen.getByText(/A supplier refund records money a supplier has already sent back/)).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Record supplier deposit' })).not.toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Open deposit' }));
    expect(await screen.findByText(supplierRefundMeaning)).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Correct this refund' })).not.toBeInTheDocument();
  });
});

function accountsClient(): AccountsClient {
  return {
    list: vi.fn(async () => ({ accounts: [cash, bank], currency: 'AMD', balanceTotal: '0', page: 1, pageSize: 50, totalCount: 2 })),
    read: vi.fn(async () => cash),
    history: vi.fn(async () => ({
      accountId: cash.id,
      openingAmount: '0',
      openingOn: '2026-10-01',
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
}

function transferClient(): TransfersClient {
  return {
    list: vi.fn(async () => ({ transfers: [], page: 1, pageSize: 50, totalCount: 0 })),
    read: vi.fn(),
    create: vi.fn(),
    resolve: vi.fn(),
  };
}

function correctionClient(): CorrectionsClient {
  return { create: vi.fn(), resolve: vi.fn() };
}

function receiptClient(): ReceiptsClient {
  return {
    list: vi.fn(async () => ({ receipts: [], page: 1, pageSize: 50, totalCount: 0 })),
    read: vi.fn(),
    create: vi.fn(),
    resolve: vi.fn(),
    searchCustomers: vi.fn(async () => ({ customers: [], page: 1, pageSize: 50, totalCount: 0 })),
    obligations: vi.fn(async () => []),
    customerObligations: vi.fn(async () => []),
    allocate: vi.fn(),
    resolveAllocation: vi.fn(),
    correct: vi.fn(),
    resolveCorrection: vi.fn(),
  };
}
