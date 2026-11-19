import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import { ThemeProvider } from '@mui/material/styles';
import { MemoryRouter } from 'react-router';
import { ApiRequestError } from '../api/client';
import type { Account } from '../finance/accountClient';
import { theme } from '../../theme/theme';
import type { PurchaseClient, PurchaseDetail, PurchasePriceClient } from './purchaseClient';
import { PurchaseDetails } from './PurchasesPage';
import { SupplierPaymentSection } from './SupplierPaymentDraft';
import { checkSupplierPaymentLabel, recordSupplierPaymentLabel, refreshPurchaseDetailsLabel } from './supplierPaymentRecovery';

const detail: PurchaseDetail = {
  id: 'purchase-1',
  supplierId: 'supplier-1',
  supplierName: 'Board mill',
  supplierActive: true,
  purchasedOn: '2026-10-15',
  currency: 'AMD',
  supplierTotal: '100000',
  taxState: 'unconfirmed',
  recoverableAmount: null,
  actualCost: '100000',
  unallocatedAmount: '0',
  lines: [],
  recordedAt: '2026-10-15T12:00:00Z',
  payable: { obligationId: 'payable-1', amount: '100000', currency: 'AMD' },
  appliedAmount: '30000',
  remainingAmount: '70000',
  payments: [{ id: 'payment-1', amount: '30000', businessOn: '2026-11-01', accountId: null, accountName: null }],
  allocationSequence: 1,
  allocatedAmount: '100000',
  allocations: [],
  correctionSequence: 0,
  originalSupplierTotal: '100000',
  originalTaxState: 'unconfirmed',
  originalRecoverableAmount: null,
  originalActualCost: '100000',
  corrections: [],
};

const cash: Account = {
  id: 'account-1',
  name: 'Petty cash',
  kind: 'cash',
  currency: 'AMD',
  openingAmount: '60000',
  openingOn: '2026-10-01',
  balance: '60000',
  recordedAt: '2026-10-01T00:00:00Z',
  responsibleEmployee: null,
};

function client(record = vi.fn(), resolve = vi.fn(), next: PurchaseDetail = detail): PurchaseClient {
  return {
    list: vi.fn(),
    get: vi.fn(async () => next),
    create: vi.fn(),
    resolve: vi.fn(),
    listSuppliers: vi.fn(),
    allocate: vi.fn(),
    resolveAllocation: vi.fn(),
    correct: vi.fn(),
    resolveCorrection: vi.fn(),
    recordSupplierPayment: record,
    resolveSupplierPayment: resolve,
    correctSupplierPayment: vi.fn(),
    resolveSupplierPaymentCorrection: vi.fn(),
    searchTargets: vi.fn(),
  };
}

const prices: PurchasePriceClient = { getByLine: vi.fn(), save: vi.fn(), resolve: vi.fn() };

function renderSection(api: PurchaseClient, canPay = true) {
  return render(
    <ThemeProvider theme={theme}>
      <SupplierPaymentSection
        client={api}
        detail={detail}
        canPay={canPay}
        accounts={[cash]}
        onDirtyChange={() => undefined}
        onPaid={() => undefined}
      />
    </ThemeProvider>,
  );
}

describe('Supplier payment', () => {
  it('shows the payable position and records an explicit payment', async () => {
    const user = userEvent.setup();
    const record = vi.fn(async () => ({
      id: 'payment-2',
      purchaseId: detail.id,
      amount: '30000',
      currency: 'AMD',
      businessOn: '2026-11-18',
      accountId: cash.id,
      accountName: cash.name,
      appliedAmount: '60000',
      remainingAmount: '40000',
    }));
    renderSection(client(record));
    expect(screen.getByText('This records money already paid. It does not instruct a bank to send money.')).toBeInTheDocument();
    expect(screen.getByText('Supplier: Board mill')).toBeInTheDocument();
    expect(screen.getByText('Remaining: 70,000 AMD')).toBeInTheDocument();
    expect(screen.queryByText('60,000 AMD')).not.toBeInTheDocument();
    const submit = screen.getByRole('button', { name: recordSupplierPaymentLabel });
    expect(submit).toBeDisabled();
    await user.selectOptions(screen.getByRole('combobox', { name: 'Funding account' }), cash.id);
    await user.type(screen.getByRole('textbox', { name: 'Amount' }), '30000');
    await user.type(screen.getByLabelText('Business date'), '2026-11-18');
    expect(submit).toBeEnabled();
    await user.click(submit);
    expect(record).toHaveBeenCalledWith(detail.id, {
      accountId: cash.id,
      amount: '30000',
      businessOn: '2026-11-18',
    }, expect.any(String));
  });

  it('keeps the original payment for a lost response and a failed check', async () => {
    const user = userEvent.setup();
    const record = vi.fn(async () => {
      throw new ApiRequestError(0, 'NETWORK', 'The server could not be reached.');
    });
    const resolve = vi.fn(async () => {
      throw new ApiRequestError(404, 'NOT_FOUND', 'This supplier payment could not be matched.');
    });
    renderSection(client(record, resolve));
    await user.selectOptions(screen.getByRole('combobox', { name: 'Funding account' }), cash.id);
    await user.type(screen.getByRole('textbox', { name: 'Amount' }), '30000');
    await user.type(screen.getByLabelText('Business date'), '2026-11-18');
    await user.click(screen.getByRole('button', { name: recordSupplierPaymentLabel }));
    expect(screen.getByRole('button', { name: recordSupplierPaymentLabel })).toBeDisabled();
    expect(screen.getByRole('button', { name: checkSupplierPaymentLabel })).toBeEnabled();
    await user.click(screen.getByRole('button', { name: checkSupplierPaymentLabel }));
    expect(resolve).toHaveBeenCalledTimes(1);
    expect(screen.getByRole('button', { name: recordSupplierPaymentLabel })).toBeDisabled();
    expect(record).toHaveBeenCalledTimes(1);
  });

  it('keeps the same payment when the check cannot confirm it or names another purchase', async () => {
    const user = userEvent.setup();
    const onPaid = vi.fn();
    const record = vi.fn(async () => {
      throw new ApiRequestError(0, 'NETWORK', 'The server could not be reached.');
    });
    const resolve = vi.fn()
      .mockRejectedValueOnce(new ApiRequestError(403, 'FORBIDDEN', 'Secret mill owes 90000'))
      .mockResolvedValueOnce({
        id: 'payment-2',
        purchaseId: 'purchase-2',
        amount: '30000',
        currency: 'AMD',
        businessOn: '2026-11-18',
        accountId: 'account-9',
        accountName: 'Hidden bank',
        appliedAmount: '30000',
        remainingAmount: '70000',
      });
    render(
      <ThemeProvider theme={theme}>
        <SupplierPaymentSection
          client={client(record, resolve)}
          detail={detail}
          canPay
          accounts={[cash]}
          onDirtyChange={() => undefined}
          onPaid={onPaid}
        />
      </ThemeProvider>,
    );
    await user.selectOptions(screen.getByRole('combobox', { name: 'Funding account' }), cash.id);
    await user.type(screen.getByRole('textbox', { name: 'Amount' }), '30000');
    await user.type(screen.getByLabelText('Business date'), '2026-11-18');
    await user.click(screen.getByRole('button', { name: recordSupplierPaymentLabel }));
    await user.click(screen.getByRole('button', { name: checkSupplierPaymentLabel }));
    expect(screen.getByRole('alert')).toHaveTextContent('could not be checked with the current permissions');
    expect(screen.getByRole('alert')).not.toHaveTextContent('Secret mill');
    expect(screen.getByRole('alert')).not.toHaveTextContent('90000');
    await user.click(screen.getByRole('button', { name: checkSupplierPaymentLabel }));
    expect(screen.getByRole('alert')).toHaveTextContent('We couldn\'t confirm whether this payment was recorded.');
    expect(screen.queryByText('Hidden bank')).not.toBeInTheDocument();
    expect(screen.getByRole('button', { name: recordSupplierPaymentLabel })).toBeDisabled();
    expect(screen.getByRole('button', { name: checkSupplierPaymentLabel })).toBeEnabled();
    expect(record).toHaveBeenCalledTimes(1);
    expect(resolve).toHaveBeenCalledTimes(2);
    expect(onPaid).not.toHaveBeenCalled();
  });

  it('offers a read-only refresh when the payment is recorded and the details cannot load', async () => {
    const user = userEvent.setup();
    const onPaid = vi.fn();
    const record = vi.fn(async () => ({
      id: 'payment-2',
      purchaseId: detail.id,
      amount: '30000',
      currency: 'AMD',
      businessOn: '2026-11-18',
      accountId: cash.id,
      accountName: cash.name,
      appliedAmount: '60000',
      remainingAmount: '40000',
    }));
    const get = vi.fn()
      .mockRejectedValueOnce(new ApiRequestError(500, 'INTERNAL_ERROR', 'Secret mill 90000'))
      .mockResolvedValueOnce({ ...detail, appliedAmount: '60000', remainingAmount: '40000' });
    const api = client(record);
    api.get = get;
    render(
      <ThemeProvider theme={theme}>
        <SupplierPaymentSection client={api} detail={detail} canPay accounts={[cash]} onDirtyChange={() => undefined} onPaid={onPaid} />
      </ThemeProvider>,
    );
    await user.selectOptions(screen.getByRole('combobox', { name: 'Funding account' }), cash.id);
    await user.type(screen.getByRole('textbox', { name: 'Amount' }), '30000');
    await user.type(screen.getByLabelText('Business date'), '2026-11-18');
    await user.click(screen.getByRole('button', { name: recordSupplierPaymentLabel }));
    expect(await screen.findByRole('alert')).toHaveTextContent('Payment recorded; purchase details could not be refreshed.');
    expect(screen.getByRole('alert')).not.toHaveTextContent('Secret mill');
    expect(screen.getByRole('button', { name: recordSupplierPaymentLabel })).toBeDisabled();
    expect(screen.queryByRole('button', { name: checkSupplierPaymentLabel })).not.toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: refreshPurchaseDetailsLabel }));
    expect(onPaid).toHaveBeenCalledWith(expect.objectContaining({ id: detail.id, remainingAmount: '40000' }));
    expect(record).toHaveBeenCalledTimes(1);
    expect(api.resolveSupplierPayment).not.toHaveBeenCalled();
    expect(get).toHaveBeenCalledTimes(2);
  });

  it('leaves a rejected amount editable and hides the account from a purchase-only reader', async () => {
    const user = userEvent.setup();
    const record = vi.fn(async () => {
      throw new ApiRequestError(400, 'VALIDATION_FAILED', 'This payment is more than the amount still owed.');
    });
    renderSection(client(record));
    await user.selectOptions(screen.getByRole('combobox', { name: 'Funding account' }), cash.id);
    await user.type(screen.getByRole('textbox', { name: 'Amount' }), '90000');
    await user.type(screen.getByLabelText('Business date'), '2026-11-18');
    await user.click(screen.getByRole('button', { name: recordSupplierPaymentLabel }));
    expect(screen.getByRole('alert')).toHaveTextContent('more than the amount still owed');
    expect(screen.getByRole('button', { name: recordSupplierPaymentLabel })).toBeEnabled();
    expect(screen.queryByRole('button', { name: checkSupplierPaymentLabel })).not.toBeInTheDocument();
  });

  it('shows applied and remaining to a purchase reader without the funding account', () => {
    render(
      <ThemeProvider theme={theme}>
        <MemoryRouter>
        <PurchaseDetails
          client={client()}
          priceClient={prices}
          detail={detail}
          canAllocate={false}
          canCorrect={false}
          canPay={false}
          canSavePrice={false}
          onDirtyChange={() => undefined}
          onClose={() => undefined}
          onAllocated={() => undefined}
        />
        </MemoryRouter>
      </ThemeProvider>,
    );
    expect(screen.getByText('Already paid: 30,000 AMD')).toBeInTheDocument();
    expect(screen.getByText('Remaining: 70,000 AMD')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: recordSupplierPaymentLabel })).not.toBeInTheDocument();
    expect(screen.queryByText('Petty cash')).not.toBeInTheDocument();
    expect(screen.queryByText(/60,000/)).not.toBeInTheDocument();
  });
});
