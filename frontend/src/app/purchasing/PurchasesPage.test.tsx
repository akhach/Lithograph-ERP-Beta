import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { Link, MemoryRouter } from 'react-router';
import { describe, expect, it, vi } from 'vitest';
import CssBaseline from '@mui/material/CssBaseline';
import { ThemeProvider } from '@mui/material/styles';
import { theme } from '../../theme/theme';
import { ApiRequestError, type CurrentUser } from '../api/client';
import { viewAccountsPermission, type AccountsClient, type Account } from '../finance/accountClient';
import { PurchasingPage } from '../catalog/MaterialsPage';
import { viewParametersPermission, type MaterialsClient } from '../catalog/catalogClient';
import type { PurchasingClient } from './purchasingClient';
import {
  allocatePurchaseCostsPermission,
  recordPurchasesPermission,
  recordSupplierPaymentsPermission,
  viewActualCostPermission,
  type AllocationSave,
  type PurchaseClient,
  type PurchaseCorrectionInput,
  type PurchaseCreate,
  type PurchaseDetail,
} from './purchaseClient';
import { viewWorkPermission } from '../work/workClient';
import { PurchasesPage } from './PurchasesPage';
import { checkPurchaseLabel, purchaseLockedMessage, purchaseNotRecordedMessage, purchasePermissionHeldMessage, purchaseRecordedRefreshMessage, purchaseStillUnconfirmedMessage, uncertainPaidPurchaseMessage } from './purchaseRecovery';
import { checkSupplierPaymentLabel, recordSupplierPaymentLabel, refreshPurchaseDetailsLabel, supplierPaymentMeaning } from './supplierPaymentRecovery';

const director: CurrentUser = {
  id: 'user-1',
  username: 'director',
  roles: ['Director'],
  permissions: [viewActualCostPermission, recordPurchasesPermission, viewParametersPermission],
};

const recorder: CurrentUser = {
  id: 'user-2',
  username: 'recorder',
  roles: ['Recorder'],
  permissions: [recordPurchasesPermission],
};

const posted: PurchaseDetail = {
  id: 'purchase-1',
  supplierId: 'supplier-1',
  supplierName: 'Board mill',
  supplierActive: true,
  purchasedOn: '2026-10-15',
  currency: 'AMD',
  supplierTotal: '120000',
  taxState: 'unconfirmed',
  recoverableAmount: null,
  actualCost: '120000',
  unallocatedAmount: '120000',
  allocationSequence: 0,
  allocatedAmount: '0',
  allocations: [],
  correctionSequence: 0,
  originalSupplierTotal: '120000',
  originalTaxState: 'unconfirmed',
  originalRecoverableAmount: null,
  originalActualCost: '120000',
  corrections: [],
  lines: [
    {
      id: 'line-1',
      sortOrder: 1,
      specifications: 'Boards',
      quantityUnit: 'sheet',
      priceBasis: 'per sheet',
      quantity: '2',
      unitPrice: '60000',
      referenceAmount: '120000',
      lineTotal: '120000',
      discrepancyReason: null,
    },
  ],
  recordedAt: '2026-10-15T12:00:00Z',
  payable: { obligationId: 'payable-1', amount: '120000', currency: 'AMD' },
  appliedAmount: '0',
  remainingAmount: '120000',
  payments: [],
};

function renderPage(user: CurrentUser, client: PurchaseClient) {
  return render(
    <ThemeProvider theme={theme}>
      <CssBaseline />
      <MemoryRouter>
        <PurchasesPage user={user} client={client} />
      </MemoryRouter>
    </ThemeProvider>,
  );
}

function client(create: PurchaseClient['create'] = vi.fn(async () => posted)): PurchaseClient {
  return {
    list: vi.fn(async () => ({ items: [], page: 1, pageSize: 50, total: 0 })),
    get: vi.fn(async () => posted),
    create,
    resolve: vi.fn(async () => posted),
    listSuppliers: vi.fn(async () => ({ items: [{ id: 'supplier-1', name: 'Board mill', active: true }], page: 1, pageSize: 50, total: 1 })),
    allocate: vi.fn(async () => posted),
    resolveAllocation: vi.fn(async () => posted),
    correct: vi.fn(async () => posted),
    resolveCorrection: vi.fn(async () => posted),
    recordSupplierPayment: vi.fn(),
    resolveSupplierPayment: vi.fn(),
    correctSupplierPayment: vi.fn(),
    resolveSupplierPaymentCorrection: vi.fn(),
    searchTargets: vi.fn(async () => ({ items: [], page: 1, pageSize: 50, total: 0 })),
  };
}

async function chooseSupplier(user: ReturnType<typeof userEvent.setup>) {
  await user.selectOptions(await screen.findByRole('combobox', { name: 'Supplier' }), 'supplier-1');
}

async function enterBasis(user: ReturnType<typeof userEvent.setup>) {
  await user.type(screen.getByRole('textbox', { name: 'What the quantity measures for line 1' }), 'sheet');
  await user.type(screen.getByRole('textbox', { name: 'What one unit price applies to for line 1' }), 'per sheet');
}

describe('Purchases', () => {
  it('shows the reference beside the supplier line total and requires a difference reason', async () => {
    const user = userEvent.setup();
    const bodies: PurchaseCreate[] = [];
    const api = client(vi.fn(async (body: PurchaseCreate) => {
      bodies.push(body);
      return posted;
    }));
    renderPage(director, api);
    await user.click(screen.getByRole('button', { name: 'New purchase' }));
    await chooseSupplier(user);
    await enterBasis(user);
    await user.type(screen.getByRole('textbox', { name: 'Quantity for line 1' }), '2.5');
    await user.type(screen.getByRole('textbox', { name: 'Unit price for line 1' }), '10.5');
    expect(screen.getByLabelText('Reference amount for line 1')).toHaveTextContent('26.25 AMD');
    await user.type(screen.getByRole('textbox', { name: 'Supplier line total for line 1' }), '26');
    expect(screen.getByRole('checkbox', { name: 'Confirm the difference for line 1' })).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Save' }));
    expect(screen.getByRole('alert')).toHaveTextContent('not rounded');
    expect(api.create).not.toHaveBeenCalled();

    await user.click(screen.getByRole('checkbox', { name: 'Confirm the difference for line 1' }));
    await user.type(screen.getByRole('textbox', { name: 'Reason for the difference on line 1' }), 'Supplier invoice says 26.');
    await user.click(screen.getByRole('button', { name: 'Save' }));
    await screen.findByText('These lines are the original purchase facts. A correction does not change them.');
    expect(bodies[0]?.lines[0]).toMatchObject({
      quantityUnit: 'sheet',
      priceBasis: 'per sheet',
      quantity: '2.5',
      unitPrice: '10.5',
      lineTotal: '26',
      confirmDiscrepancy: true,
      discrepancyReason: 'Supplier invoice says 26.',
    });
    expect(screen.getByText('Quantity measures: sheet')).toBeInTheDocument();
    expect(screen.getByText('One unit price applies to: per sheet')).toBeInTheDocument();
    expect(bodies[0]?.taxState).toBe('unconfirmed');
    expect(bodies[0]?.recoverableAmount).toBeNull();
    expect(bodies[0]).not.toHaveProperty('actualCost');
    expect(screen.queryByRole('button', { name: 'Save' })).not.toBeInTheDocument();
    expect(screen.getByText('Supplier payable: 120,000 AMD')).toBeInTheDocument();
    expect(screen.getByText('Recoverable tax not confirmed')).toBeInTheDocument();
  });

  it('does not ask for a reason when the line total matches the reference', async () => {
    const user = userEvent.setup();
    const api = client();
    renderPage(director, api);
    await user.click(screen.getByRole('button', { name: 'New purchase' }));
    await chooseSupplier(user);
    await enterBasis(user);
    expect(screen.getByLabelText('Quantity unit for line 1')).toHaveTextContent('Quantity measures: sheet');
    expect(screen.getByLabelText('Price basis for line 1')).toHaveTextContent('One unit price applies to: per sheet');
    await user.type(screen.getByRole('textbox', { name: 'Quantity for line 1' }), '2');
    await user.type(screen.getByRole('textbox', { name: 'Unit price for line 1' }), '60000');
    await user.type(screen.getByRole('textbox', { name: 'Supplier line total for line 1' }), '120000');
    expect(screen.getByLabelText('Reference amount for line 1')).toHaveTextContent('120,000 AMD');
    expect(screen.queryByRole('checkbox', { name: 'Confirm the difference for line 1' })).not.toBeInTheDocument();
    expect(screen.getByText('Supplier total: 120,000 AMD')).toBeInTheDocument();
    expect(screen.getByText(/Actual cost: 120,000 AMD/)).toBeInTheDocument();
  });

  it('lets a Director confirm recoverable tax and keeps it distinct from the supplier payable', async () => {
    const user = userEvent.setup();
    const bodies: PurchaseCreate[] = [];
    const api = client(vi.fn(async (body: PurchaseCreate) => {
      bodies.push(body);
      return {
        ...posted,
        taxState: 'confirmed',
        recoverableAmount: '20000',
        actualCost: '100000',
      };
    }));
    renderPage(director, api);
    await user.click(screen.getByRole('button', { name: 'New purchase' }));
    await chooseSupplier(user);
    await enterBasis(user);
    await user.type(screen.getByRole('textbox', { name: 'Quantity for line 1' }), '2');
    await user.type(screen.getByRole('textbox', { name: 'Unit price for line 1' }), '60000');
    await user.type(screen.getByRole('textbox', { name: 'Supplier line total for line 1' }), '120000');
    await user.click(screen.getByRole('radio', { name: 'Recoverable tax confirmed' }));
    await user.type(screen.getByRole('textbox', { name: 'Recoverable amount' }), '20000');
    expect(screen.getByText('Supplier total: 120,000 AMD')).toBeInTheDocument();
    expect(screen.getByText('Actual cost: 100,000 AMD')).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Save' }));
    await screen.findByText('These lines are the original purchase facts. A correction does not change them.');
    expect(bodies[0]?.taxState).toBe('confirmed');
    expect(bodies[0]?.recoverableAmount).toBe('20000');
    expect(screen.getByText('Recoverable tax confirmed: 20,000 AMD')).toBeInTheDocument();
    expect(screen.getByText('Supplier payable: 120,000 AMD')).toBeInTheDocument();
    expect(screen.getAllByText('Actual cost: 100,000 AMD').length).toBeGreaterThan(0);
  });

  it('keeps recoverable-tax confirmation on the Director role', async () => {
    const user = userEvent.setup();
    const bodies: PurchaseCreate[] = [];
    const api = client(vi.fn(async (body: PurchaseCreate) => {
      bodies.push(body);
      return posted;
    }));
    renderPage(recorder, api);
    await user.click(screen.getByRole('button', { name: 'New purchase' }));
    expect(screen.getByText('Confirming recoverable tax requires the Director role.')).toBeInTheDocument();
    expect(screen.queryByRole('radio', { name: 'Recoverable tax confirmed' })).not.toBeInTheDocument();
    await chooseSupplier(user);
    await user.click(screen.getByRole('button', { name: 'Save' }));
    expect(screen.getByRole('alert')).toHaveTextContent('Enter what the quantity measures.');
    expect(api.create).not.toHaveBeenCalled();
    await enterBasis(user);
    await user.type(screen.getByRole('textbox', { name: 'Quantity for line 1' }), '2');
    await user.type(screen.getByRole('textbox', { name: 'Unit price for line 1' }), '60000');
    await user.type(screen.getByRole('textbox', { name: 'Supplier line total for line 1' }), '120000');
    await user.click(screen.getByRole('button', { name: 'Save' }));
    await screen.findByText('These lines are the original purchase facts. A correction does not change them.');
    expect(bodies[0]?.taxState).toBe('unconfirmed');
    expect(bodies[0]?.recoverableAmount).toBeNull();
  });

  it('asks before closing a dirty draft', async () => {
    const user = userEvent.setup();
    renderPage(director, client());
    await user.click(screen.getByRole('button', { name: 'New purchase' }));
    await user.type(await screen.findByRole('textbox', { name: 'Specifications for line 1' }), 'Boards');
    await user.click(screen.getByRole('button', { name: 'Close' }));
    expect(await screen.findByRole('dialog', { name: 'You have unsaved changes' })).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Stay' }));
    await waitFor(() => {
      expect(screen.queryByRole('dialog', { name: 'You have unsaved changes' })).not.toBeInTheDocument();
    });
    expect(screen.getByRole('textbox', { name: 'Specifications for line 1' })).toHaveValue('Boards');
    await user.click(screen.getByRole('button', { name: 'Cancel' }));
    await user.click(await screen.findByRole('button', { name: 'Leave' }));
    expect(screen.queryByRole('textbox', { name: 'Specifications for line 1' })).not.toBeInTheDocument();
  });

  it('keeps the original key after a lost response and recovers the posted purchase', async () => {
    const user = userEvent.setup();
    const keys: string[] = [];
    const api = client(vi.fn(async (_body: PurchaseCreate, key: string) => {
      keys.push(key);
      throw new ApiRequestError(0, 'UNAVAILABLE', 'The server could not be reached.');
    }));
    renderPage(director, api);
    await user.click(screen.getByRole('button', { name: 'New purchase' }));
    await chooseSupplier(user);
    await enterBasis(user);
    await user.type(screen.getByRole('textbox', { name: 'Quantity for line 1' }), '2');
    await user.type(screen.getByRole('textbox', { name: 'Unit price for line 1' }), '60000');
    await user.type(screen.getByRole('textbox', { name: 'Supplier line total for line 1' }), '120000');
    await user.click(screen.getByRole('button', { name: 'Save' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('may still be saving');
    expect(screen.getByRole('button', { name: 'Retry the original save' })).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Check whether the purchase was recorded' }));
    await screen.findByText('These lines are the original purchase facts. A correction does not change them.');
    expect(api.create).toHaveBeenCalledTimes(1);
    expect(api.resolve).toHaveBeenCalledWith(keys[0]);
  });

  it('does not send another purchase when the key was reused', async () => {
    const user = userEvent.setup();
    const api = client(vi.fn(async () => {
      throw new ApiRequestError(422, 'IDEMPOTENCY_KEY_REUSED', 'This idempotency key was already used for a different request.');
    }));
    renderPage(director, api);
    await user.click(screen.getByRole('button', { name: 'New purchase' }));
    await chooseSupplier(user);
    await enterBasis(user);
    await user.type(screen.getByRole('textbox', { name: 'Quantity for line 1' }), '2');
    await user.type(screen.getByRole('textbox', { name: 'Unit price for line 1' }), '60000');
    await user.type(screen.getByRole('textbox', { name: 'Supplier line total for line 1' }), '120000');
    await user.click(screen.getByRole('button', { name: 'Save' }));
    await screen.findByText('These lines are the original purchase facts. A correction does not change them.');
    expect(api.create).toHaveBeenCalledTimes(1);
    expect(api.resolve).toHaveBeenCalledTimes(1);
  });

  it('uses a new key after an ordinary validation error', async () => {
    const user = userEvent.setup();
    const keys: string[] = [];
    const api = client(vi.fn(async (_body: PurchaseCreate, key: string) => {
      keys.push(key);
      if (keys.length === 1) {
        throw new ApiRequestError(400, 'VALIDATION_FAILED', 'One or more fields are invalid.', { 'lines[0].quantity': ['Enter a quantity from 0.000001 through 999,999,999,999 with at most 6 decimal places. Extra decimal places are not rounded.'] });
      }
      return posted;
    }));
    renderPage(director, api);
    await user.click(screen.getByRole('button', { name: 'New purchase' }));
    await chooseSupplier(user);
    await enterBasis(user);
    await user.type(screen.getByRole('textbox', { name: 'Quantity for line 1' }), '2');
    await user.type(screen.getByRole('textbox', { name: 'Unit price for line 1' }), '60000');
    await user.type(screen.getByRole('textbox', { name: 'Supplier line total for line 1' }), '120000');
    await user.click(screen.getByRole('button', { name: 'Save' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('at most 6 decimal places');
    await user.click(screen.getByRole('button', { name: 'Save' }));
    await screen.findByText('These lines are the original purchase facts. A correction does not change them.');
    expect(keys).toHaveLength(2);
    expect(keys[0]).not.toBe(keys[1]);
  });

  it('shows the exact reference for a high-precision product and a missing historical basis', async () => {
    const user = userEvent.setup();
    const quantity = '999999999999';
    const unitPrice = '999999999999.999999';
    const reference = '999999999998999999000000.000001';
    const historical: PurchaseDetail = {
      ...posted,
      id: 'historical',
      lines: [{ ...posted.lines[0], quantityUnit: null, priceBasis: null, referenceAmount: '26.25' }],
    };
    const api = client();
    api.list = vi.fn(async () => ({
      items: [{
        id: 'historical',
        supplierName: 'Old mill',
        supplierActive: true,
        purchasedOn: '2026-10-01',
        supplierTotal: '26',
        actualCost: '26',
        taxState: 'unconfirmed',
        recoverableAmount: null,
        unallocatedAmount: '26',
      }],
      page: 1,
      pageSize: 50,
      total: 1,
    }));
    api.get = vi.fn(async () => historical);
    renderPage(director, api);
    await user.click(await screen.findByRole('button', { name: 'Old mill' }));
    expect(await screen.findByText('Quantity unit not recorded')).toBeInTheDocument();
    expect(screen.getByText('Price basis not recorded')).toBeInTheDocument();
    expect(screen.getByText('Reference amount 26.25 AMD')).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'New purchase' }));
    await chooseSupplier(user);
    await enterBasis(user);
    await user.type(screen.getByRole('textbox', { name: 'Quantity for line 1' }), quantity);
    await user.type(screen.getByRole('textbox', { name: 'Unit price for line 1' }), unitPrice);
    expect(screen.getByLabelText('Reference amount for line 1').textContent?.replaceAll(',', '')).toContain(`${reference} AMD`);
  });

  it('does not list purchases without view or record permission', () => {
    const api = client();
    renderPage({ ...director, roles: [], permissions: ['purchasing.view_supplier_prices'] }, api);
    expect(screen.getByText('You do not have permission to view purchases.')).toBeInTheDocument();
    expect(api.list).not.toHaveBeenCalled();
  });

  it('asks before leaving the purchases tab with a dirty draft', async () => {
    const user = userEvent.setup();
    const materials: MaterialsClient = {
      listItems: vi.fn(async () => ({ items: [], page: 1, pageSize: 50, total: 0 })),
      getItem: vi.fn(),
      createItem: vi.fn(),
      updateItem: vi.fn(),
      listCategoryOptions: vi.fn(async () => ({ items: [], page: 1, pageSize: 50, total: 0 })),
    };
    render(
      <ThemeProvider theme={theme}>
        <CssBaseline />
        <MemoryRouter>
          <PurchasingPage user={director} client={materials} pricesClient={pricesStub()} purchasesClient={client()} />
        </MemoryRouter>
      </ThemeProvider>,
    );
    await user.click(screen.getByRole('tab', { name: 'Purchases' }));
    await user.click(await screen.findByRole('button', { name: 'New purchase' }));
    await user.type(await screen.findByRole('textbox', { name: 'Specifications for line 1' }), 'Boards');
    await user.click(screen.getByRole('tab', { name: 'Materials & services' }));
    expect(await screen.findByRole('dialog', { name: 'You have unsaved changes' })).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Stay' }));
    await waitFor(() => {
      expect(screen.queryByRole('dialog', { name: 'You have unsaved changes' })).not.toBeInTheDocument();
    });
    expect(screen.getByRole('textbox', { name: 'Specifications for line 1' })).toHaveValue('Boards');
  });

  it('saves an allocation draft and keeps the original key after an uncertain response', async () => {
    const user = userEvent.setup();
    const keys: string[] = [];
    const bodies: AllocationSave[] = [];
    const api = client();
    api.list = vi.fn(async () => ({
      items: [{
        id: 'purchase-1',
        supplierName: 'Board mill',
        supplierActive: true,
        purchasedOn: '2026-10-15',
        supplierTotal: '120000',
        actualCost: '120000',
        taxState: 'unconfirmed',
        recoverableAmount: null,
        unallocatedAmount: '120000',
      }],
      page: 1,
      pageSize: 50,
      total: 1,
    }));
    api.allocate = vi.fn(async (_id: string, body: AllocationSave, key: string) => {
      keys.push(key);
      bodies.push(body);
      if (keys.length === 1) {
        throw new ApiRequestError(0, 'UNAVAILABLE', 'The server could not be reached.');
      }
      return {
        ...posted,
        allocationSequence: 1,
        allocatedAmount: '10000',
        unallocatedAmount: '110000',
        allocations: [{
          id: 'allocation-1',
          targetKind: 'overhead',
          orderId: null,
          projectId: null,
          orderReference: null,
          orderTitle: null,
          projectReference: null,
          projectTitle: null,
          purchaseLineId: null,
          purchaseLineSortOrder: null,
          amount: '10000',
        }],
      };
    });
    renderPage({ ...director, permissions: [...director.permissions, allocatePurchaseCostsPermission, viewWorkPermission] }, api);
    await user.click(await screen.findByRole('button', { name: 'Board mill' }));
    expect(await screen.findAllByText('Actual cost: 120,000 AMD')).not.toHaveLength(0);
    expect(screen.getByText('Allocated: 0 AMD')).toBeInTheDocument();
    expect(screen.getByText('Unallocated remainder: 120,000 AMD')).toBeInTheDocument();
    expect(screen.getByText(/does not limit the amount/)).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Add allocation' }));
    expect(screen.getByRole('combobox', { name: 'Target type for allocation 1' })).toHaveValue('overhead');
    await user.type(screen.getByRole('textbox', { name: 'Amount for allocation 1' }), '10000');
    await user.click(screen.getByRole('button', { name: 'Save allocations' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('may still be saving');
    await user.click(screen.getByRole('button', { name: 'Retry the original allocation save' }));
    expect(await screen.findByText('Allocated: 10,000 AMD')).toBeInTheDocument();
    expect(keys).toHaveLength(2);
    expect(keys[0]).toBe(keys[1]);
    expect(bodies[0]?.expectedSequence).toBe(0);
    expect(bodies[0]?.lines[0]?.targetKind).toBe('overhead');
    expect(bodies[0]?.lines[0]?.amount).toBe('10000');
    expect(screen.getByRole('button', { name: 'Cancel' })).toHaveClass('MuiButton-outlined');
  });

  it('asks before discarding an allocation draft and hides editing without permission', async () => {
    const user = userEvent.setup();
    const api = client();
    api.list = vi.fn(async () => ({
      items: [{
        id: 'purchase-1',
        supplierName: 'Board mill',
        supplierActive: true,
        purchasedOn: '2026-10-15',
        supplierTotal: '120000',
        actualCost: '120000',
        taxState: 'unconfirmed',
        recoverableAmount: null,
        unallocatedAmount: '120000',
      }],
      page: 1,
      pageSize: 50,
      total: 1,
    }));
    const view = renderPage(director, api);
    await user.click(await screen.findByRole('button', { name: 'Board mill' }));
    expect(await screen.findByText('Unallocated remainder: 120,000 AMD')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Save allocations' })).not.toBeInTheDocument();
    view.unmount();

    renderPage({ ...director, permissions: [...director.permissions, allocatePurchaseCostsPermission, viewWorkPermission] }, api);
    await user.click(await screen.findByRole('button', { name: 'Board mill' }));
    await user.click(await screen.findByRole('button', { name: 'Add allocation' }));
    await user.type(screen.getByRole('textbox', { name: 'Amount for allocation 1' }), '5');
    await user.click(screen.getByRole('button', { name: 'Cancel' }));
    expect(await screen.findByRole('dialog', { name: 'You have unsaved changes' })).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Stay' }));
    await waitFor(() => {
      expect(screen.queryByRole('dialog', { name: 'You have unsaved changes' })).not.toBeInTheDocument();
    });
    expect(screen.getByRole('textbox', { name: 'Amount for allocation 1' })).toHaveValue('5');
  });

  it('lets a Director confirm a correction and keeps the original key after an uncertain response', async () => {
    const user = userEvent.setup();
    const keys: string[] = [];
    const bodies: PurchaseCorrectionInput[] = [];
    const api = client();
    api.list = vi.fn(async () => ({
      items: [{
        id: 'purchase-1',
        supplierName: 'Board mill',
        supplierActive: true,
        purchasedOn: '2026-10-15',
        supplierTotal: '120000',
        actualCost: '120000',
        taxState: 'unconfirmed',
        recoverableAmount: null,
        unallocatedAmount: '120000',
      }],
      page: 1,
      pageSize: 50,
      total: 1,
    }));
    api.correct = vi.fn(async (_id: string, body: PurchaseCorrectionInput, key: string) => {
      keys.push(key);
      bodies.push(body);
      if (keys.length === 1) {
        throw new ApiRequestError(0, 'UNAVAILABLE', 'The server could not be reached.');
      }
      return {
        ...posted,
        supplierTotal: '100000',
        actualCost: '100000',
        unallocatedAmount: '100000',
        correctionSequence: 1,
        corrections: [{
          id: 'correction-1',
          sequence: 1,
          supplierTotal: '100000',
          previousSupplierTotal: '120000',
          taxState: 'unconfirmed',
          previousTaxState: 'unconfirmed',
          recoverableAmount: null,
          previousRecoverableAmount: null,
          actualCost: '100000',
          previousActualCost: '120000',
          payableDelta: '-20000',
          reason: 'Supplier revised the invoice.',
          recordedAt: '2026-10-15T13:00:00Z',
        }],
      };
    });
    renderPage(director, api);
    await user.click(await screen.findByRole('button', { name: 'Board mill' }));
    expect(await screen.findByText('Original purchase lines')).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Correct purchase' }));
    const total = screen.getByRole('textbox', { name: 'Proposed supplier total' });
    await user.clear(total);
    await user.type(total, '100000');
    await user.type(screen.getByRole('textbox', { name: 'Correction reason' }), 'Supplier revised the invoice.');
    expect(screen.getByText('Payable change: decreases by 20,000 AMD')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Cancel correction' })).toHaveClass('MuiButton-outlined');
    await user.click(screen.getByRole('button', { name: 'Confirm correction' }));
    await user.click(screen.getByRole('button', { name: 'Post this correction' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('may still be saving');
    await user.click(screen.getByRole('button', { name: 'Retry the original correction' }));
    expect(await screen.findByText(/Correction 1: supplier total/)).toBeInTheDocument();
    expect(keys).toHaveLength(2);
    expect(keys[0]).toBe(keys[1]);
    expect(bodies[0]?.expectedSequence).toBe(0);
    expect(bodies[0]?.supplierTotal).toBe('100000');
    expect(bodies[0]?.reason).toBe('Supplier revised the invoice.');
    expect(bodies[1]).toEqual(bodies[0]);
  });

  it('hides purchase correction from a user who is not a Director', async () => {
    const user = userEvent.setup();
    const api = client();
    api.list = vi.fn(async () => ({
      items: [{
        id: 'purchase-1',
        supplierName: 'Board mill',
        supplierActive: true,
        purchasedOn: '2026-10-15',
        supplierTotal: '120000',
        actualCost: '120000',
        taxState: 'unconfirmed',
        recoverableAmount: null,
        unallocatedAmount: '120000',
      }],
      page: 1,
      pageSize: 50,
      total: 1,
    }));
    renderPage(recorder, api);
    await user.click(await screen.findByRole('button', { name: 'Board mill' }));
    expect(await screen.findByText('Original purchase lines')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Correct purchase' })).not.toBeInTheDocument();
  });

  it('keeps an unresolved supplier payment in place and then recovers it', async () => {
    const user = userEvent.setup();
    const keys: string[] = [];
    let checks = 0;
    const api = paymentClient();
    api.recordSupplierPayment = vi.fn(async (_id: string, _body: { amount: string }, key: string) => {
      keys.push(key);
      throw new ApiRequestError(0, 'NETWORK', 'The server could not be reached.');
    });
    api.resolveSupplierPayment = vi.fn(async (key: string) => {
      expect(key).toBe(keys[0]);
      checks += 1;
      if (checks === 1) {
        throw new ApiRequestError(503, 'UNAVAILABLE', 'Secret mill 90000');
      }
      return paidResult;
    });
    api.get = vi.fn(async (id: string) => {
      expect(id).toBe(payable.id);
      return checks < 2 ? payable : paidPurchase;
    });
    renderPayments(payer, api, true);
    await openPayable(user);
    await submitPayment(user);
    expect(api.recordSupplierPayment).toHaveBeenCalledTimes(1);
    expect(screen.getByRole('button', { name: recordSupplierPaymentLabel })).toBeDisabled();
    expect(screen.getByRole('button', { name: checkSupplierPaymentLabel })).toBeEnabled();

    await user.click(screen.getByRole('button', { name: 'New purchase' }));
    const blocked = await screen.findByRole('dialog', { name: 'Stay on this purchase' });
    expect(blocked).toHaveTextContent('This supplier payment is still unresolved. Stay on this purchase until it is confirmed.');
    expect(within(blocked).queryByRole('button', { name: 'Leave' })).not.toBeInTheDocument();
    await user.click(within(blocked).getByRole('button', { name: 'Stay' }));
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    expect(screen.queryByRole('heading', { name: 'New purchase' })).not.toBeInTheDocument();
    expect(screen.getByRole('button', { name: checkSupplierPaymentLabel })).toBeEnabled();

    await user.click(screen.getByRole('button', { name: 'Close' }));
    await user.click(within(await screen.findByRole('dialog', { name: 'Stay on this purchase' })).getByRole('button', { name: 'Stay' }));
    await user.click(screen.getByRole('button', { name: 'Ink mill' }));
    await user.click(within(await screen.findByRole('dialog', { name: 'Stay on this purchase' })).getByRole('button', { name: 'Stay' }));
    expect(screen.getByRole('heading', { name: 'Purchase' })).toBeInTheDocument();
    expect(screen.getAllByText('Supplier: Board mill').length).toBeGreaterThan(0);

    await user.click(screen.getByRole('link', { name: 'Orders' }));
    const navigation = await screen.findByRole('dialog', { name: 'Stay on this purchase' });
    expect(within(navigation).queryByRole('button', { name: 'Leave' })).not.toBeInTheDocument();
    await user.click(within(navigation).getByRole('button', { name: 'Stay' }));
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());

    await user.click(screen.getByRole('button', { name: checkSupplierPaymentLabel }));
    expect(await screen.findByRole('alert')).toHaveTextContent('We couldn\'t confirm whether this payment was recorded.');
    expect(screen.getByRole('alert')).not.toHaveTextContent('Secret mill');
    expect(screen.getByRole('alert')).not.toHaveTextContent('90000');
    expect(api.recordSupplierPayment).toHaveBeenCalledTimes(1);
    expect(api.resolveSupplierPayment).toHaveBeenCalledTimes(1);

    await user.click(screen.getByRole('button', { name: checkSupplierPaymentLabel }));
    expect((await screen.findAllByText('Remaining: 70,000 AMD')).length).toBeGreaterThan(0);
    expect(api.recordSupplierPayment).toHaveBeenCalledTimes(1);
    expect(api.resolveSupplierPayment).toHaveBeenCalledTimes(2);
    expect(api.get).toHaveBeenCalledTimes(2);
    expect(screen.queryByRole('button', { name: checkSupplierPaymentLabel })).not.toBeInTheDocument();
  });

  it('refreshes purchase details after a recorded payment without sending another payment', async () => {
    const user = userEvent.setup();
    let reads = 0;
    const api = paymentClient();
    api.recordSupplierPayment = vi.fn(async () => paidResult);
    api.get = vi.fn(async (id: string) => {
      expect(id).toBe(payable.id);
      reads += 1;
      if (reads === 2) {
        throw new ApiRequestError(400, 'VALIDATION_FAILED', 'One or more fields are invalid.', { purchaseId: ['Secret mill 90000'] });
      }
      return reads === 1 ? payable : paidPurchase;
    });
    renderPayments(payer, api);
    await openPayable(user);
    await submitPayment(user);
    expect(await screen.findByRole('alert')).toHaveTextContent('Payment recorded; purchase details could not be refreshed.');
    expect(screen.getByRole('alert')).not.toHaveTextContent('Secret mill');
    expect(screen.getByRole('button', { name: recordSupplierPaymentLabel })).toBeDisabled();
    expect(screen.queryByRole('button', { name: checkSupplierPaymentLabel })).not.toBeInTheDocument();
    expect(api.recordSupplierPayment).toHaveBeenCalledTimes(1);
    expect(api.resolveSupplierPayment).not.toHaveBeenCalled();

    await user.click(screen.getByRole('button', { name: 'Ink mill' }));
    const blocked = await screen.findByRole('dialog', { name: 'Stay on this purchase' });
    expect(blocked).toHaveTextContent('Payment recorded; purchase details could not be refreshed.');
    expect(within(blocked).queryByRole('button', { name: 'Leave' })).not.toBeInTheDocument();
    await user.click(within(blocked).getByRole('button', { name: 'Stay' }));
    expect(screen.getAllByText('Supplier: Board mill').length).toBeGreaterThan(0);

    await user.click(screen.getByRole('button', { name: 'Refresh purchase details' }));
    expect((await screen.findAllByText('Remaining: 70,000 AMD')).length).toBeGreaterThan(0);
    expect(api.recordSupplierPayment).toHaveBeenCalledTimes(1);
    expect(api.resolveSupplierPayment).not.toHaveBeenCalled();
    expect(api.get).toHaveBeenCalledTimes(3);
    expect(screen.queryByText('Ink mill')).toBeInTheDocument();
    expect(screen.getAllByText('Supplier: Board mill').length).toBeGreaterThan(0);
  });

  it('asks before leaving an unsaved payment draft and keeps the entered amount', async () => {
    const user = userEvent.setup();
    const api = paymentClient();
    renderPayments(payer, api, true);
    await openPayable(user);
    await user.selectOptions(await screen.findByRole('combobox', { name: 'Funding account' }), cash.id);
    await user.type(screen.getByRole('textbox', { name: 'Amount' }), '30000');
    await user.click(screen.getByRole('button', { name: 'New purchase' }));
    expect(await screen.findByRole('dialog', { name: 'You have unsaved changes' })).toHaveTextContent('Leave this draft? Unsaved edits will be discarded.');
    await user.click(screen.getByRole('button', { name: 'Stay' }));
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    expect(screen.getByRole('textbox', { name: 'Amount' })).toHaveValue('30000');
    expect(api.recordSupplierPayment).not.toHaveBeenCalled();

    await user.click(screen.getByRole('link', { name: 'Orders' }));
    await user.click(within(await screen.findByRole('dialog', { name: 'You have unsaved changes' })).getByRole('button', { name: 'Stay' }));
    expect(screen.getByRole('textbox', { name: 'Amount' })).toHaveValue('30000');

    await user.click(screen.getByRole('button', { name: 'Close' }));
    await user.click(within(await screen.findByRole('dialog', { name: 'You have unsaved changes' })).getByRole('button', { name: 'Leave' }));
    expect(screen.queryByRole('textbox', { name: 'Amount' })).not.toBeInTheDocument();
    expect(screen.queryByRole('heading', { name: 'Purchase' })).not.toBeInTheDocument();
  });

  it('blocks a purchasing tab change while a supplier payment is unresolved', async () => {
    const user = userEvent.setup();
    const materials: MaterialsClient = {
      listItems: vi.fn(async () => ({ items: [], page: 1, pageSize: 50, total: 0 })),
      getItem: vi.fn(),
      createItem: vi.fn(),
      updateItem: vi.fn(),
      listCategoryOptions: vi.fn(async () => ({ items: [], page: 1, pageSize: 50, total: 0 })),
    };
    const api = paymentClient();
    api.recordSupplierPayment = vi.fn(async () => {
      throw new ApiRequestError(0, 'NETWORK', 'The server could not be reached.');
    });
    render(
      <ThemeProvider theme={theme}>
        <CssBaseline />
        <MemoryRouter>
          <PurchasingPage
            user={payer}
            client={materials}
            pricesClient={pricesStub()}
            purchasesClient={api}
            fundingAccounts={fundingClient()}
          />
        </MemoryRouter>
      </ThemeProvider>,
    );
    await user.click(screen.getByRole('tab', { name: 'Purchases' }));
    await openPayable(user);
    await submitPayment(user);
    await user.click(screen.getByRole('tab', { name: 'Materials & services' }));
    const blocked = await screen.findByRole('dialog', { name: 'Stay on this purchase' });
    expect(blocked).toHaveTextContent('This supplier payment is still unresolved. Stay on this purchase until it is confirmed.');
    expect(within(blocked).queryByRole('button', { name: 'Leave' })).not.toBeInTheDocument();
    await user.click(within(blocked).getByRole('button', { name: 'Stay' }));
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    expect(screen.getByRole('button', { name: checkSupplierPaymentLabel })).toBeEnabled();
    expect(screen.getByRole('tab', { name: 'Purchases' })).toHaveAttribute('aria-selected', 'true');
    expect(api.recordSupplierPayment).toHaveBeenCalledTimes(1);
  });

  it('records an unpaid purchase when Paid now stays off', async () => {
    const user = userEvent.setup();
    const bodies: PurchaseCreate[] = [];
    const api = client(vi.fn(async (body: PurchaseCreate) => {
      bodies.push(body);
      return posted;
    }));
    renderPage(recorder, api);
    await user.click(screen.getByRole('button', { name: 'New purchase' }));
    expect(screen.queryByRole('checkbox', { name: 'Paid now' })).not.toBeInTheDocument();
    await chooseSupplier(user);
    await enterBasis(user);
    await user.type(screen.getByRole('textbox', { name: 'Quantity for line 1' }), '1');
    await user.type(screen.getByRole('textbox', { name: 'Unit price for line 1' }), '100000');
    await user.type(screen.getByRole('textbox', { name: 'Supplier line total for line 1' }), '100000');
    await user.click(screen.getByRole('button', { name: 'Save' }));
    await screen.findByText('These lines are the original purchase facts. A correction does not change them.');
    expect(bodies[0]?.payment).toBeNull();
    expect(api.recordSupplierPayment).not.toHaveBeenCalled();
  });

  it('saves one partial Paid now payment with the purchase', async () => {
    const user = userEvent.setup();
    const bodies: PurchaseCreate[] = [];
    const paid = { ...payable, appliedAmount: '60000', remainingAmount: '40000', actualCost: '100000' };
    const api = client(vi.fn(async (body: PurchaseCreate) => {
      bodies.push(body);
      return paid;
    }));
    api.get = vi.fn(async () => paid);
    render(
      <ThemeProvider theme={theme}>
        <CssBaseline />
        <MemoryRouter>
          <PurchasesPage user={payer} client={api} fundingAccounts={fundingClient()} />
        </MemoryRouter>
      </ThemeProvider>,
    );
    await user.click(screen.getByRole('button', { name: 'New purchase' }));
    const paidNow = await screen.findByRole('checkbox', { name: 'Paid now' });
    expect(paidNow).not.toBeChecked();
    await user.click(paidNow);
    expect(screen.getByText(supplierPaymentMeaning)).toBeInTheDocument();
    expect(screen.getByText('This payment applies to the supplier total, not the actual cost.')).toBeInTheDocument();
    await chooseSupplier(user);
    await enterBasis(user);
    await user.type(screen.getByRole('textbox', { name: 'Quantity for line 1' }), '1');
    await user.type(screen.getByRole('textbox', { name: 'Unit price for line 1' }), '100000');
    await user.type(screen.getByRole('textbox', { name: 'Supplier line total for line 1' }), '100000');
    await user.selectOptions(screen.getByRole('combobox', { name: 'Funding account' }), cash.id);
    await user.type(screen.getByRole('textbox', { name: 'Payment amount' }), '60000');
    await user.type(screen.getByLabelText('Payment date'), '2026-11-18');
    await user.click(screen.getByRole('button', { name: 'Save' }));
    expect(await screen.findAllByText('Remaining: 40,000 AMD')).not.toHaveLength(0);
    expect(screen.getAllByText('Actual cost: 100,000 AMD').length).toBeGreaterThan(0);
    expect(bodies).toHaveLength(1);
    expect(bodies[0]?.payment).toEqual({ accountId: cash.id, amount: '60000', businessOn: '2026-11-18' });
    expect(api.recordSupplierPayment).not.toHaveBeenCalled();
    expect(api.create).toHaveBeenCalledTimes(1);
  });

  it('keeps the purchase draft when the payment is rejected and allows saving it unpaid', async () => {
    const user = userEvent.setup();
    const keys: string[] = [];
    const bodies: PurchaseCreate[] = [];
    const api = client(vi.fn(async (body: PurchaseCreate, key: string) => {
      keys.push(key);
      bodies.push(body);
      if (bodies.length === 1) {
        throw new ApiRequestError(400, 'VALIDATION_FAILED', 'One or more fields are invalid.', { amount: ['This payment is more than the amount still owed.'] });
      }
      return posted;
    }));
    render(
      <ThemeProvider theme={theme}>
        <CssBaseline />
        <MemoryRouter>
          <PurchasesPage user={payer} client={api} fundingAccounts={fundingClient()} />
        </MemoryRouter>
      </ThemeProvider>,
    );
    await user.click(screen.getByRole('button', { name: 'New purchase' }));
    await user.click(await screen.findByRole('checkbox', { name: 'Paid now' }));
    await chooseSupplier(user);
    await enterBasis(user);
    await user.type(screen.getByRole('textbox', { name: 'Quantity for line 1' }), '1');
    await user.type(screen.getByRole('textbox', { name: 'Unit price for line 1' }), '100000');
    await user.type(screen.getByRole('textbox', { name: 'Supplier line total for line 1' }), '100000');
    await user.selectOptions(screen.getByRole('combobox', { name: 'Funding account' }), cash.id);
    await user.type(screen.getByRole('textbox', { name: 'Payment amount' }), '100001');
    await user.type(screen.getByLabelText('Payment date'), '2026-11-18');
    await user.click(screen.getByRole('button', { name: 'Save' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('more than the amount still owed');
    expect(screen.getByRole('checkbox', { name: 'Paid now' })).toBeChecked();
    expect(screen.getByRole('textbox', { name: 'Payment amount' })).toHaveValue('100001');
    expect(screen.getByRole('textbox', { name: 'Supplier line total for line 1' })).toHaveValue('100000');
    await user.click(screen.getByRole('checkbox', { name: 'Paid now' }));
    await user.click(screen.getByRole('button', { name: 'Save' }));
    await screen.findByText('These lines are the original purchase facts. A correction does not change them.');
    expect(api.create).toHaveBeenCalledTimes(2);
    expect(keys[0]).not.toBe(keys[1]);
    expect(bodies[1]?.payment).toBeNull();
    expect(api.recordSupplierPayment).not.toHaveBeenCalled();
  });

  it('keeps an unresolved paid purchase in place until the check reads it back', async () => {
    const user = userEvent.setup();
    const paid = { ...payable, appliedAmount: '60000', remainingAmount: '40000' };
    const api = client(vi.fn(async () => {
      throw new ApiRequestError(0, 'NETWORK', 'The server could not be reached.');
    }));
    api.resolve = vi.fn(async () => paid);
    api.get = vi.fn(async () => paid);
    render(
      <ThemeProvider theme={theme}>
        <CssBaseline />
        <MemoryRouter>
          <Link to="/orders">Orders</Link>
          <PurchasesPage user={payer} client={api} fundingAccounts={fundingClient()} />
        </MemoryRouter>
      </ThemeProvider>,
    );
    await user.click(screen.getByRole('button', { name: 'New purchase' }));
    await user.click(await screen.findByRole('checkbox', { name: 'Paid now' }));
    await chooseSupplier(user);
    await enterBasis(user);
    await user.type(screen.getByRole('textbox', { name: 'Quantity for line 1' }), '1');
    await user.type(screen.getByRole('textbox', { name: 'Unit price for line 1' }), '100000');
    await user.type(screen.getByRole('textbox', { name: 'Supplier line total for line 1' }), '100000');
    await user.selectOptions(screen.getByRole('combobox', { name: 'Funding account' }), cash.id);
    await user.type(screen.getByRole('textbox', { name: 'Payment amount' }), '60000');
    await user.type(screen.getByLabelText('Payment date'), '2026-11-18');
    await user.click(screen.getByRole('button', { name: 'Save' }));
    expect(await screen.findByRole('alert')).toHaveTextContent(uncertainPaidPurchaseMessage);
    await user.click(screen.getByRole('button', { name: 'New purchase' }));
    const blocked = await screen.findByRole('dialog', { name: 'Stay on this purchase' });
    expect(blocked).toHaveTextContent(purchaseLockedMessage);
    expect(within(blocked).queryByRole('button', { name: 'Leave' })).not.toBeInTheDocument();
    await user.click(within(blocked).getByRole('button', { name: 'Stay' }));
    expect(screen.getByRole('heading', { name: 'New purchase' })).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: checkPurchaseLabel }));
    expect(await screen.findAllByText('Remaining: 40,000 AMD')).not.toHaveLength(0);
    expect(api.create).toHaveBeenCalledTimes(1);
    expect(api.resolve).toHaveBeenCalledTimes(1);
    expect(api.recordSupplierPayment).not.toHaveBeenCalled();
  });

  it('offers only a refresh when the paid purchase was stored and the details cannot load', async () => {
    const user = userEvent.setup();
    const paid = { ...payable, appliedAmount: '60000', remainingAmount: '40000' };
    let reads = 0;
    const api = client(vi.fn(async () => {
      throw new ApiRequestError(0, 'NETWORK', 'The server could not be reached.');
    }));
    api.resolve = vi.fn(async () => paid);
    api.get = vi.fn(async () => {
      reads += 1;
      if (reads === 1) {
        throw new ApiRequestError(500, 'INTERNAL', 'Secret mill 90000');
      }
      return paid;
    });
    render(
      <ThemeProvider theme={theme}>
        <CssBaseline />
        <MemoryRouter>
          <PurchasesPage user={payer} client={api} fundingAccounts={fundingClient()} />
        </MemoryRouter>
      </ThemeProvider>,
    );
    await user.click(screen.getByRole('button', { name: 'New purchase' }));
    await user.click(await screen.findByRole('checkbox', { name: 'Paid now' }));
    await chooseSupplier(user);
    await enterBasis(user);
    await user.type(screen.getByRole('textbox', { name: 'Quantity for line 1' }), '1');
    await user.type(screen.getByRole('textbox', { name: 'Unit price for line 1' }), '100000');
    await user.type(screen.getByRole('textbox', { name: 'Supplier line total for line 1' }), '100000');
    await user.selectOptions(screen.getByRole('combobox', { name: 'Funding account' }), cash.id);
    await user.type(screen.getByRole('textbox', { name: 'Payment amount' }), '60000');
    await user.type(screen.getByLabelText('Payment date'), '2026-11-18');
    await user.click(screen.getByRole('button', { name: 'Save' }));
    expect(await screen.findByRole('alert')).toHaveTextContent(uncertainPaidPurchaseMessage);
    await user.click(screen.getByRole('button', { name: checkPurchaseLabel }));
    const alert = await screen.findByText(purchaseRecordedRefreshMessage);
    expect(alert).not.toHaveTextContent('Secret mill');
    expect(screen.queryByRole('button', { name: checkPurchaseLabel })).not.toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Save' })).toBeDisabled();
    await user.click(screen.getByRole('button', { name: refreshPurchaseDetailsLabel }));
    expect(await screen.findAllByText('Remaining: 40,000 AMD')).not.toHaveLength(0);
    expect(api.create).toHaveBeenCalledTimes(1);
    expect(api.resolve).toHaveBeenCalledTimes(1);
    expect(api.recordSupplierPayment).not.toHaveBeenCalled();
    expect(reads).toBe(2);
  });

  it('keeps the original paid purchase when permission is lost after the save', async () => {
    const user = userEvent.setup();
    const paid = {
      ...payable,
      appliedAmount: '60000',
      remainingAmount: '40000',
      payments: [{ id: 'payment-1', amount: '60000', businessOn: '2026-11-18', accountId: cash.id, accountName: cash.name }],
    };
    const createKeys: string[] = [];
    const resolveKeys: string[] = [];
    let checks = 0;
    const api = client(vi.fn(async (_body: PurchaseCreate, key: string) => {
      createKeys.push(key);
      throw new ApiRequestError(403, 'FORBIDDEN', 'Secret mill 90000');
    }));
    api.resolve = vi.fn(async (key: string) => {
      resolveKeys.push(key);
      checks += 1;
      if (checks === 1) {
        throw new ApiRequestError(403, 'FORBIDDEN', 'Secret mill 90000');
      }
      if (checks === 2) {
        throw new ApiRequestError(404, 'NOT_FOUND', 'This purchase was not recorded.');
      }
      return paid;
    });
    api.get = vi.fn(async () => paid);
    render(
      <ThemeProvider theme={theme}>
        <CssBaseline />
        <MemoryRouter>
          <Link to="/orders">Orders</Link>
          <PurchasesPage user={payer} client={api} fundingAccounts={fundingClient()} />
        </MemoryRouter>
      </ThemeProvider>,
    );
    await user.click(screen.getByRole('button', { name: 'New purchase' }));
    await user.click(await screen.findByRole('checkbox', { name: 'Paid now' }));
    await chooseSupplier(user);
    await enterBasis(user);
    await user.type(screen.getByRole('textbox', { name: 'Quantity for line 1' }), '1');
    await user.type(screen.getByRole('textbox', { name: 'Unit price for line 1' }), '100000');
    await user.type(screen.getByRole('textbox', { name: 'Supplier line total for line 1' }), '100000');
    await user.selectOptions(screen.getByRole('combobox', { name: 'Funding account' }), cash.id);
    await user.type(screen.getByRole('textbox', { name: 'Payment amount' }), '60000');
    await user.type(screen.getByLabelText('Payment date'), '2026-11-18');
    await user.click(screen.getByRole('button', { name: 'Save' }));
    const denied = await screen.findByRole('alert');
    expect(denied).toHaveTextContent(purchasePermissionHeldMessage);
    expect(denied).not.toHaveTextContent('Secret mill');
    expect(denied).not.toHaveTextContent(purchaseNotRecordedMessage);
    expect(screen.getByRole('button', { name: 'Save' })).toBeDisabled();
    expect(screen.getByRole('textbox', { name: 'Payment amount' })).toHaveValue('60000');
    await user.click(screen.getByRole('link', { name: 'Orders' }));
    const blocked = await screen.findByRole('dialog', { name: 'Stay on this purchase' });
    expect(blocked).toHaveTextContent(purchaseLockedMessage);
    expect(within(blocked).queryByRole('button', { name: 'Leave' })).not.toBeInTheDocument();
    await user.click(within(blocked).getByRole('button', { name: 'Stay' }));
    await user.click(screen.getByRole('button', { name: checkPurchaseLabel }));
    await waitFor(() => expect(api.resolve).toHaveBeenCalledTimes(1));
    const stillDenied = screen.getByRole('alert');
    expect(stillDenied).toHaveTextContent(purchasePermissionHeldMessage);
    expect(stillDenied).not.toHaveTextContent(purchaseNotRecordedMessage);
    expect(screen.getByRole('button', { name: 'Save' })).toBeDisabled();
    await user.click(screen.getByRole('button', { name: checkPurchaseLabel }));
    const missing = await screen.findByText(purchaseStillUnconfirmedMessage);
    expect(missing).not.toHaveTextContent('This purchase was not recorded.');
    expect(missing).not.toHaveTextContent(purchaseNotRecordedMessage);
    expect(screen.getByRole('button', { name: 'Save' })).toBeDisabled();
    await user.click(screen.getByRole('button', { name: checkPurchaseLabel }));
    expect(await screen.findAllByText('Remaining: 40,000 AMD')).not.toHaveLength(0);
    expect(api.create).toHaveBeenCalledTimes(1);
    expect(api.resolve).toHaveBeenCalledTimes(3);
    expect(resolveKeys.every((key) => key === createKeys[0])).toBe(true);
    expect(api.recordSupplierPayment).not.toHaveBeenCalled();
  });
});

const cash: Account = {
  id: 'account-1',
  name: 'Petty cash',
  kind: 'cash',
  currency: 'AMD',
  openingAmount: '100000',
  openingOn: '2026-10-01',
  balance: '100000',
  recordedAt: '2026-10-01T00:00:00Z',
  responsibleEmployee: null,
};

const payer: CurrentUser = {
  id: 'user-3',
  username: 'payer',
  roles: ['Director'],
  permissions: [viewActualCostPermission, recordPurchasesPermission, viewAccountsPermission, recordSupplierPaymentsPermission],
};

const payable: PurchaseDetail = {
  ...posted,
  supplierTotal: '100000',
  actualCost: '100000',
  unallocatedAmount: '100000',
  originalSupplierTotal: '100000',
  originalActualCost: '100000',
  lines: [{ ...posted.lines[0], quantity: '1', unitPrice: '100000', referenceAmount: '100000', lineTotal: '100000' }],
  payable: { obligationId: 'payable-1', amount: '100000', currency: 'AMD' },
  appliedAmount: '0',
  remainingAmount: '100000',
  payments: [],
};

const paidPurchase: PurchaseDetail = {
  ...payable,
  appliedAmount: '30000',
  remainingAmount: '70000',
  payments: [{ id: 'payment-1', amount: '30000', businessOn: '2026-11-18', accountId: cash.id, accountName: cash.name }],
};

const paidResult = {
  id: 'payment-1',
  purchaseId: payable.id,
  amount: '30000',
  currency: 'AMD',
  businessOn: '2026-11-18',
  accountId: cash.id,
  accountName: cash.name,
  appliedAmount: '30000',
  remainingAmount: '70000',
};

function fundingClient(): AccountsClient {
  return {
    list: vi.fn(async () => ({ accounts: [cash], currency: 'AMD', balanceTotal: '100000', page: 1, pageSize: 100, totalCount: 1 })),
    read: vi.fn(),
    history: vi.fn(),
    create: vi.fn(),
    resolve: vi.fn(),
  };
}

function paymentClient(): PurchaseClient {
  const api = client();
  api.list = vi.fn(async () => ({
    items: [
      summaryOf(payable, '100000'),
      summaryOf({ ...payable, id: 'purchase-2', supplierName: 'Ink mill' }, '100000'),
    ],
    page: 1,
    pageSize: 50,
    total: 2,
  }));
  api.get = vi.fn(async () => payable);
  return api;
}

function summaryOf(detail: PurchaseDetail, amount: string) {
  return {
    id: detail.id,
    supplierName: detail.supplierName,
    supplierActive: true,
    purchasedOn: detail.purchasedOn,
    supplierTotal: amount,
    actualCost: amount,
    taxState: 'unconfirmed' as const,
    recoverableAmount: null,
    unallocatedAmount: amount,
  };
}

function renderPayments(user: CurrentUser, api: PurchaseClient, withLink = false) {
  return render(
    <ThemeProvider theme={theme}>
      <CssBaseline />
      <MemoryRouter initialEntries={['/purchasing']}>
        {withLink ? <Link to="/orders">Orders</Link> : null}
        <PurchasesPage user={user} client={api} fundingAccounts={fundingClient()} />
      </MemoryRouter>
    </ThemeProvider>,
  );
}

async function openPayable(user: ReturnType<typeof userEvent.setup>) {
  await user.click(await screen.findByRole('button', { name: 'Board mill' }));
  await screen.findByRole('option', { name: 'Petty cash (cash)' });
}

async function submitPayment(user: ReturnType<typeof userEvent.setup>) {
  await user.selectOptions(screen.getByRole('combobox', { name: 'Funding account' }), cash.id);
  await user.type(screen.getByRole('textbox', { name: 'Amount' }), '30000');
  await user.type(screen.getByLabelText('Business date'), '2026-11-18');
  await user.click(screen.getByRole('button', { name: recordSupplierPaymentLabel }));
}

function pricesStub(): PurchasingClient {
  const page = async () => ({ items: [], page: 1, pageSize: 50, total: 0 });
  return {
    listQuotations: vi.fn(page),
    getQuotation: vi.fn(),
    listQuotationVersions: vi.fn(page),
    createQuotation: vi.fn(),
    reviseQuotation: vi.fn(),
    listInternalRates: vi.fn(page),
    getInternalRate: vi.fn(),
    listInternalRateVersions: vi.fn(page),
    createInternalRate: vi.fn(),
    reviseInternalRate: vi.fn(),
    listSupplierOptions: vi.fn(page),
    listItemOptions: vi.fn(page),
    listPurchasePrices: vi.fn(page),
    getPurchasePrice: vi.fn(),
    listPurchasePriceVersions: vi.fn(page),
    savePurchasePrice: vi.fn(),
    resolvePurchasePrice: vi.fn(),
    getPurchasePriceByLine: vi.fn(),
  };
}
