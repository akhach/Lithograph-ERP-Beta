import { useState } from 'react';
import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import { ThemeProvider } from '@mui/material/styles';
import { MemoryRouter } from 'react-router';
import { ApiRequestError } from '../api/client';
import type { Account } from '../finance/accountClient';
import { viewAccountsPermission } from '../finance/accountClient';
import { theme } from '../../theme/theme';
import type { PurchaseClient, PurchaseDetail, PurchasePriceClient, SupplierPaymentCorrectionInput } from './purchaseClient';
import { recordPurchasesPermission, viewActualCostPermission } from './purchaseClient';
import { PurchaseDetails } from './PurchasesPage';
import {
  canCorrectSupplierPayment,
  checkSupplierPaymentCorrectionLabel,
  postSupplierPaymentCorrectionLabel,
  supplierPaymentCorrectionDeclaration,
} from './supplierPaymentCorrectionRecovery';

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
  unallocatedAmount: '100000',
  lines: [],
  recordedAt: '2026-10-15T12:00:00Z',
  payable: { obligationId: 'payable-1', amount: '100000', currency: 'AMD' },
  appliedAmount: '60000',
  remainingAmount: '40000',
  payments: [{
    id: 'payment-1',
    amount: '60000',
    businessOn: '2026-11-18',
    accountId: 'account-1',
    accountName: 'Petty cash',
    state: 'current',
    corrections: [],
  }],
  allocationSequence: 0,
  allocatedAmount: '0',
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
  openingAmount: '100000',
  openingOn: '2026-10-01',
  balance: '40000',
  recordedAt: '2026-10-01T00:00:00Z',
  responsibleEmployee: null,
};

const bank: Account = {
  ...cash,
  id: 'account-2',
  name: 'Operating bank',
  kind: 'bank',
  balance: '100000',
};

const voided: PurchaseDetail = {
  ...detail,
  appliedAmount: '0',
  remainingAmount: '100000',
  payments: [{
    ...detail.payments[0],
    state: 'voided',
    corrections: [{
      id: 'correction-1',
      action: 'void',
      reason: 'The recorded payment was not the payment that was made.',
      amount: null,
      businessOn: null,
      accountId: null,
      accountName: null,
      current: true,
    }],
  }],
};

const prices: PurchasePriceClient = { getByLine: vi.fn(), save: vi.fn(), resolve: vi.fn() };

function client(): PurchaseClient {
  return {
    list: vi.fn(),
    get: vi.fn(async () => voided),
    create: vi.fn(),
    resolve: vi.fn(),
    listSuppliers: vi.fn(),
    allocate: vi.fn(),
    resolveAllocation: vi.fn(),
    correct: vi.fn(),
    resolveCorrection: vi.fn(),
    recordSupplierPayment: vi.fn(),
    resolveSupplierPayment: vi.fn(),
    correctSupplierPayment: vi.fn(),
    resolveSupplierPaymentCorrection: vi.fn(),
    searchTargets: vi.fn(),
  };
}

function Harness({ api }: { api: PurchaseClient }) {
  const [current, setCurrent] = useState(detail);
  return (
    <ThemeProvider theme={theme}>
      <MemoryRouter>
        <PurchaseDetails
          client={api}
          priceClient={prices}
          detail={current}
          canAllocate={false}
          canCorrect={false}
          canCorrectPayment
          canPay={false}
          accounts={[cash, bank]}
          canSavePrice={false}
          onDirtyChange={() => undefined}
          onClose={() => undefined}
          onAllocated={setCurrent}
        />
      </MemoryRouter>
    </ThemeProvider>
  );
}

describe('supplier payment correction', () => {
  it('starts unchecked and retries a void with the original key', async () => {
    const user = userEvent.setup();
    const api = client();
    const keys: string[] = [];
    api.correctSupplierPayment = vi.fn(async (body: SupplierPaymentCorrectionInput, key: string) => {
      keys.push(key);
      expect(body).toEqual({
        targetPaymentId: 'payment-1',
        targetCorrectionId: null,
        action: 'void',
        accountId: null,
        amount: null,
        businessOn: null,
        reason: 'The recorded payment was not the payment that was made.',
        correctionDeclared: true,
      });
      throw new ApiRequestError(0, 'UNAVAILABLE', 'The server could not be reached.');
    });
    api.resolveSupplierPaymentCorrection = vi.fn(async (key: string) => {
      keys.push(key);
      return {
        id: 'correction-1',
        action: 'void',
        paymentId: 'payment-1',
        purchaseId: detail.id,
        effect: 'voided',
      };
    });
    render(<Harness api={api} />);
    expect(screen.getByRole('checkbox', { name: supplierPaymentCorrectionDeclaration })).not.toBeChecked();
    expect(screen.queryByRole('button', { name: 'Record supplier payment' })).not.toBeInTheDocument();
    await user.click(screen.getByRole('radio', { name: 'Void this incorrect record' }));
    await user.type(screen.getByRole('textbox', { name: 'Supplier payment correction reason' }), 'The recorded payment was not the payment that was made.');
    await user.click(screen.getByRole('checkbox', { name: supplierPaymentCorrectionDeclaration }));
    await user.click(screen.getByRole('button', { name: postSupplierPaymentCorrectionLabel }));
    expect(await screen.findByRole('alert')).toHaveTextContent('may still be saving');
    await user.click(screen.getByRole('button', { name: checkSupplierPaymentCorrectionLabel }));
    expect(await screen.findByText('Voided. The recorded payment was not the payment that was made.')).toBeInTheDocument();
    expect(keys).toHaveLength(2);
    expect(keys[0]).toBe(keys[1]);
    expect(api.correctSupplierPayment).toHaveBeenCalledTimes(1);
    expect(screen.queryByRole('radio', { name: 'Void this incorrect record' })).not.toBeInTheDocument();
  });

  it('posts one cash-to-bank replacement and does not treat the payment grant as authority', async () => {
    const user = userEvent.setup();
    const api = client();
    api.correctSupplierPayment = vi.fn(async () => ({
      id: 'correction-2',
      action: 'replace',
      paymentId: 'payment-1',
      purchaseId: detail.id,
      effect: 'replaced',
    }));
    api.get = vi.fn(async () => ({
      ...detail,
      payments: [{
        ...detail.payments[0],
        state: 'superseded' as const,
        corrections: [{
          id: 'correction-2',
          action: 'replace',
          reason: 'The money left the bank.',
          amount: '60000',
          businessOn: '2026-11-18',
          accountId: bank.id,
          accountName: bank.name,
          current: true,
        }],
      }],
    }));
    render(<Harness api={api} />);
    await user.click(screen.getByRole('radio', { name: 'Replace the account, amount, and date' }));
    await user.selectOptions(screen.getByRole('combobox', { name: 'Replacement account' }), bank.id);
    await user.type(screen.getByRole('textbox', { name: 'Replacement amount' }), '60000');
    await user.type(screen.getByLabelText('Replacement date'), '2026-11-18');
    await user.type(screen.getByRole('textbox', { name: 'Supplier payment correction reason' }), 'The money left the bank.');
    await user.click(screen.getByRole('checkbox', { name: supplierPaymentCorrectionDeclaration }));
    await user.click(screen.getByRole('button', { name: postSupplierPaymentCorrectionLabel }));
    expect(await screen.findByText('Replaced with 2026-11-18 · 60,000 AMD · Operating bank. The money left the bank.')).toBeInTheDocument();
    expect(api.correctSupplierPayment).toHaveBeenCalledWith(expect.objectContaining({
      action: 'replace',
      accountId: bank.id,
      amount: '60000',
      businessOn: '2026-11-18',
      correctionDeclared: true,
    }), expect.any(String));
    expect(canCorrectSupplierPayment({
      roles: ['Director'],
      permissions: [viewAccountsPermission, viewActualCostPermission],
    })).toBe(true);
    expect(canCorrectSupplierPayment({
      roles: ['Director'],
      permissions: ['finance.record_supplier_payments'],
    })).toBe(false);
    expect(canCorrectSupplierPayment({
      roles: ['Clerk'],
      permissions: [viewAccountsPermission, viewActualCostPermission, recordPurchasesPermission, 'finance.record_supplier_payments'],
    })).toBe(false);
  });
});
