import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { Link, MemoryRouter } from 'react-router';
import { describe, expect, it, vi } from 'vitest';
import CssBaseline from '@mui/material/CssBaseline';
import { ThemeProvider } from '@mui/material/styles';
import { ApiRequestError, type CurrentUser } from '../api/client';
import { theme } from '../../theme/theme';
import type { AccountsClient } from '../finance/accountClient';
import {
  applySupplierAdvancesPermission,
  type SupplierAdvanceClient,
  type SupplierAdvanceSelection,
} from '../finance/supplierAdvanceClient';
import { checkSupplierAdvanceApplicationLabel } from '../finance/supplierAdvanceRecovery';
import { PurchaseDetails, PurchasesPage } from './PurchasesPage';
import {
  recordPurchasesPermission,
  recordSupplierPaymentsPermission,
  type PurchaseClient,
  type PurchaseDetail,
  type PurchasePriceClient,
} from './purchaseClient';
import { refreshPurchaseDetailsLabel } from './supplierPaymentRecovery';
import { supplierPaymentCorrectionDeclaration } from './supplierPaymentCorrectionRecovery';

const detail: PurchaseDetail = {
  id: 'purchase-1',
  supplierId: 'supplier-1',
  supplierName: 'Paper mill',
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
  appliedAmount: '30000',
  remainingAmount: '70000',
  payments: [],
  advanceApplications: [{
    id: 'application-1',
    advanceId: 'advance-1',
    amount: '30000',
    released: '0',
    releasable: '30000',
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

const selection: SupplierAdvanceSelection = {
  items: [{
    id: 'advance-1',
    supplierId: 'supplier-1',
    supplierName: 'Paper mill',
    supplierActive: true,
    amount: '50000',
    businessOn: '2026-10-10',
    available: '20000',
    applied: '30000',
  }],
  page: 1,
  pageSize: 50,
  total: 1,
  purchaseApplied: '30000',
  purchaseRemaining: '70000',
  purchaseActualCost: '100000',
};

const applier: CurrentUser = {
  id: 'user-1',
  username: 'applier',
  roles: ['Clerk'],
  permissions: [recordPurchasesPermission, applySupplierAdvancesPermission],
};

function advanceClient(overrides: Partial<SupplierAdvanceClient> = {}): SupplierAdvanceClient {
  return {
    listSuppliers: vi.fn(),
    list: vi.fn(async () => selection),
    read: vi.fn(),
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

function purchaseClient(get: PurchaseClient['get'] = vi.fn(async () => detail)): PurchaseClient {
  return {
    list: vi.fn(async () => ({ items: [], page: 1, pageSize: 50, total: 0 })),
    get,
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

const prices: PurchasePriceClient = { getByLine: vi.fn(), save: vi.fn(), resolve: vi.fn() };

function renderDetails(advances: SupplierAdvanceClient, purchases: PurchaseClient, canRelease = false) {
  return render(
    <ThemeProvider theme={theme}>
      <CssBaseline />
      <MemoryRouter>
        <Link to="/orders">Orders</Link>
        <PurchaseDetails
          client={purchases}
          priceClient={prices}
          detail={detail}
          canAllocate={false}
          canCorrect={false}
          canApplyAdvance
          canReleaseAdvance={canRelease}
          advances={advances}
          canSavePrice={false}
          onDirtyChange={() => undefined}
          onClose={() => undefined}
          onAllocated={() => undefined}
        />
      </MemoryRouter>
    </ThemeProvider>,
  );
}

describe('supplier advance application', () => {
  it('shows the shared figures and does not ask for an id or send a payment', async () => {
    const user = userEvent.setup();
    const advances = advanceClient();
    const purchases = purchaseClient();
    renderDetails(advances, purchases);
    expect(await screen.findByText('Advance available: 20,000 AMD')).toBeInTheDocument();
    expect(screen.getByText('Purchase remainder: 70,000 AMD')).toBeInTheDocument();
    expect(screen.getByText('Net amount applied: 30,000 AMD')).toBeInTheDocument();
    expect(screen.getByText('Direct payments')).toBeInTheDocument();
    expect(screen.getByText('Advance applications')).toBeInTheDocument();
    expect(screen.queryByLabelText(/idempotency/i)).not.toBeInTheDocument();
    expect(screen.queryByLabelText('Funding account')).not.toBeInTheDocument();
    expect(screen.queryByRole('textbox', { name: /advance id/i })).not.toBeInTheDocument();
    await user.type(screen.getByRole('textbox', { name: 'Amount to apply' }), '10000');
    await user.click(screen.getByRole('button', { name: 'Apply supplier advance' }));
    expect(advances.apply).toHaveBeenCalledTimes(1);
    expect(purchases.recordSupplierPayment).not.toHaveBeenCalled();
    const body = vi.mocked(advances.apply).mock.calls[0][0];
    expect(body).toEqual({ advanceId: 'advance-1', purchaseId: 'purchase-1', amount: '10000' });
  });

  it('keeps the original application and checks it without a second post', async () => {
    const user = userEvent.setup();
    const apply = vi.fn(async (_body: { advanceId: string; purchaseId: string; amount: string }, key: string) => {
      void key;
      throw new ApiRequestError(0, 'UNAVAILABLE', 'The server could not be reached.');
    });
    const resolveApplication = vi.fn(async () => ({
      id: 'application-2',
      advanceId: 'advance-1',
      purchaseId: 'purchase-1',
      amount: '10000',
      available: '10000',
      applied: '40000',
      remaining: '60000',
    }));
    const advances = advanceClient({ apply, resolveApplication });
    const purchases = purchaseClient();
    renderDetails(advances, purchases);
    await screen.findByText('Advance available: 20,000 AMD');
    await user.type(screen.getByRole('textbox', { name: 'Amount to apply' }), '10000');
    await user.click(screen.getByRole('button', { name: 'Apply supplier advance' }));
    expect(await screen.findByRole('button', { name: checkSupplierAdvanceApplicationLabel })).toBeEnabled();
    expect(screen.getByRole('button', { name: 'Apply supplier advance' })).toBeDisabled();
    await user.click(screen.getByRole('button', { name: checkSupplierAdvanceApplicationLabel }));
    expect(apply).toHaveBeenCalledTimes(1);
    expect(resolveApplication).toHaveBeenCalledWith(apply.mock.calls[0][1]);
  });

  it('refreshes purchase details after a recorded application without posting again', async () => {
    const user = userEvent.setup();
    const apply = vi.fn(async () => ({
      id: 'application-2',
      advanceId: 'advance-1',
      purchaseId: 'purchase-1',
      amount: '10000',
      available: '10000',
      applied: '40000',
      remaining: '60000',
    }));
    const get = vi.fn()
      .mockRejectedValueOnce(new ApiRequestError(503, 'HTTP_ERROR', 'down'))
      .mockResolvedValueOnce({ ...detail, appliedAmount: '40000', remainingAmount: '60000' });
    const advances = advanceClient({ apply });
    const purchases = purchaseClient(get);
    renderDetails(advances, purchases);
    await screen.findByText('Advance available: 20,000 AMD');
    await user.type(screen.getByRole('textbox', { name: 'Amount to apply' }), '10000');
    await user.click(screen.getByRole('button', { name: 'Apply supplier advance' }));
    expect(await screen.findByRole('button', { name: refreshPurchaseDetailsLabel })).toBeEnabled();
    await user.click(screen.getByRole('button', { name: refreshPurchaseDetailsLabel }));
    await waitFor(() => expect(get).toHaveBeenCalledTimes(2));
    expect(apply).toHaveBeenCalledTimes(1);
  });

  it('does not treat the automatic advance choice as an unsaved edit', async () => {
    const user = userEvent.setup();
    renderDetails(advanceClient(), purchaseClient());
    await screen.findByText('Advance available: 20,000 AMD');
    await user.click(screen.getByRole('link', { name: 'Orders' }));
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
  });

  it('offers Stay and Leave for an ordinary draft, and only Stay while the application is unresolved', async () => {
    const user = userEvent.setup();
    const advances = advanceClient({
      apply: vi.fn(async () => {
        throw new ApiRequestError(0, 'UNAVAILABLE', 'The server could not be reached.');
      }),
    });
    renderDetails(advances, purchaseClient());
    await screen.findByLabelText('Amount to apply');
    await user.type(screen.getByRole('textbox', { name: 'Amount to apply' }), '10000');
    await user.click(screen.getByRole('link', { name: 'Orders' }));
    const draft = await screen.findByRole('dialog', { name: 'You have unsaved changes' });
    expect(draft).toHaveTextContent('Leave this draft? Unsaved edits will be discarded.');
    await user.click(screen.getByRole('button', { name: 'Stay' }));
    await user.click(screen.getByRole('button', { name: 'Apply supplier advance' }));
    expect(await screen.findByRole('button', { name: checkSupplierAdvanceApplicationLabel })).toBeEnabled();
    expect(screen.getByRole('button', { name: 'Apply supplier advance' })).toBeDisabled();
    expect(screen.getByRole('alert')).toHaveTextContent('A second application was not sent.');
    await user.click(screen.getByRole('link', { name: 'Orders' }));
    const held = await screen.findByRole('dialog', { name: 'Stay on this purchase' });
    expect(held).toHaveTextContent('Stay on this purchase until it is confirmed.');
    expect(screen.queryByRole('button', { name: 'Leave' })).not.toBeInTheDocument();
  });

  it('releases part of one application and does not send a payment', async () => {
    const user = userEvent.setup();
    const release = vi.fn(async (input: { applicationId: string; amount: string; reason: string; correctionDeclared: boolean }, key: string) => {
      void input;
      void key;
      return {
        id: 'release-1',
        applicationId: 'application-1',
        advanceId: 'advance-1',
        purchaseId: 'purchase-1',
        amount: '10000',
        available: '30000',
        applied: '20000',
        remaining: '80000',
        declaration: supplierPaymentCorrectionDeclaration,
      };
    });
    const advances = advanceClient({ release });
    const purchases = purchaseClient();
    renderDetails(advances, purchases, true);
    expect(await screen.findByText(/still releasable 30,000 AMD/)).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Release part of this application' }));
    const confirmation = screen.getByRole('checkbox', { name: supplierPaymentCorrectionDeclaration });
    expect(confirmation).not.toBeChecked();
    await user.type(screen.getByRole('textbox', { name: 'Amount to release' }), '10000');
    await user.type(screen.getByRole('textbox', { name: 'Release reason' }), 'Wrong amount');
    await user.click(confirmation);
    await user.click(screen.getByRole('button', { name: 'Post this release' }));
    expect(release).toHaveBeenCalledTimes(1);
    expect(release.mock.calls[0][0]).toEqual({
      applicationId: 'application-1',
      amount: '10000',
      reason: 'Wrong amount',
      correctionDeclared: true,
    });
    expect(purchases.recordSupplierPayment).not.toHaveBeenCalled();
  });

  it('lets an application-only user work without loading accounts', async () => {
    const user = userEvent.setup();
    const advances = advanceClient();
    const purchases = purchaseClient();
    purchases.list = vi.fn(async () => ({
      items: [{
        id: detail.id,
        supplierName: detail.supplierName,
        supplierActive: true,
        purchasedOn: detail.purchasedOn,
        supplierTotal: detail.supplierTotal,
        actualCost: detail.actualCost,
        taxState: detail.taxState,
        recoverableAmount: null,
        unallocatedAmount: detail.unallocatedAmount,
      }],
      page: 1,
      pageSize: 50,
      total: 1,
    }));
    purchases.get = vi.fn(async () => detail);
    const accounts: AccountsClient = {
      list: vi.fn(async () => {
        throw new Error('accounts were requested');
      }),
      read: vi.fn(),
      history: vi.fn(),
      create: vi.fn(),
      resolve: vi.fn(),
    };
    render(
      <ThemeProvider theme={theme}>
        <CssBaseline />
        <MemoryRouter>
          <PurchasesPage user={applier} client={purchases} fundingAccounts={accounts} advances={advances} />
        </MemoryRouter>
      </ThemeProvider>,
    );
    await user.click(await screen.findByRole('button', { name: 'Paper mill' }));
    expect(await screen.findByText('Advance available: 20,000 AMD')).toBeInTheDocument();
    expect(screen.queryByLabelText('Funding account')).not.toBeInTheDocument();
    expect(accounts.list).not.toHaveBeenCalled();
    expect(purchases.recordSupplierPayment).not.toHaveBeenCalled();
    expect(applier.permissions).not.toContain(recordSupplierPaymentsPermission);
  });
});
