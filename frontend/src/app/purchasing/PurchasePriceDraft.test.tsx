import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router';
import { describe, expect, it, vi } from 'vitest';
import CssBaseline from '@mui/material/CssBaseline';
import { ThemeProvider } from '@mui/material/styles';
import { theme } from '../../theme/theme';
import { ApiRequestError, type CurrentUser } from '../api/client';
import { PurchasesPage } from './PurchasesPage';
import { SupplierPricesPage } from './SupplierPricesPage';
import {
  manageSupplierPricesPermission,
  viewSupplierPricesPermission,
  type PurchasingClient,
} from './purchasingClient';
import {
  recordPurchasesPermission,
  viewActualCostPermission,
  type PurchaseClient,
  type PurchaseDetail,
  type PurchasePriceClient,
  type PurchasePriceDetail,
  type PurchasePriceSave,
  type PurchasePriceSummary,
  type PurchasePriceVersion,
} from './purchaseClient';

const buyer: CurrentUser = {
  id: 'user-1',
  username: 'buyer',
  roles: ['Buyer'],
  permissions: [viewActualCostPermission, recordPurchasesPermission, manageSupplierPricesPermission, viewSupplierPricesPermission],
};

const recorder: CurrentUser = {
  id: 'user-2',
  username: 'recorder',
  roles: ['Recorder'],
  permissions: [recordPurchasesPermission],
};

const line = {
  id: 'line-1',
  sortOrder: 1,
  specifications: 'paper',
  quantityUnit: 'sheet',
  priceBasis: 'per sheet',
  quantity: '2.5',
  unitPrice: '1.234567',
  referenceAmount: '3.0864175',
  lineTotal: '3',
  discrepancyReason: 'The supplier line total is not the unit price.',
};

const purchase: PurchaseDetail = {
  id: 'purchase-1',
  supplierId: 'supplier-1',
  supplierName: 'Board mill',
  supplierActive: true,
  purchasedOn: '2026-10-15',
  currency: 'AMD',
  supplierTotal: '3',
  taxState: 'confirmed',
  recoverableAmount: '1',
  actualCost: '2',
  unallocatedAmount: '1',
  lines: [line],
  recordedAt: '2026-10-15T00:00:00Z',
  payable: { obligationId: 'payable-1', amount: '3', currency: 'AMD' },
  appliedAmount: '0',
  remainingAmount: '3',
  payments: [],
  allocationSequence: 1,
  allocatedAmount: '1',
  allocations: [],
  correctionSequence: 1,
  originalSupplierTotal: '3',
  originalTaxState: 'unconfirmed',
  originalRecoverableAmount: null,
  originalActualCost: '3',
  corrections: [],
};

const savedPrice: PurchasePriceDetail = {
  id: 'price-1',
  version: 1,
  purchaseId: purchase.id,
  purchaseLineId: line.id,
  supplierId: purchase.supplierId,
  supplierName: purchase.supplierName,
  supplierActive: true,
  current: {
    id: 'version-1',
    sequence: 1,
    isCurrent: true,
    sourceKind: 'purchase',
    amount: '100000.5',
    currency: 'AMD',
    priceBasis: 'per sheet',
    quantityUnit: 'sheet',
    quotedBatchQuantity: '4',
    quantityFrom: null,
    quantityTo: null,
    taxTreatment: 'unknown',
    sourceLineSortOrder: 1,
    sourceQuantity: '2.5',
    sourceQuantityUnit: 'sheet',
    sourcePriceBasis: 'per sheet',
    sourceUnitPrice: '1.234567',
    sourceLineTotal: '3',
    sourceSpecifications: 'paper',
    purchasedOn: '2026-10-15',
    purchaseHadCorrection: true,
    recordedAt: '2026-10-15T00:00:00Z',
  },
};

function purchaseApi(detail: PurchaseDetail = purchase): PurchaseClient {
  return {
    list: vi.fn(async () => ({ items: [{ id: detail.id, supplierName: detail.supplierName, supplierActive: true, purchasedOn: detail.purchasedOn, supplierTotal: detail.supplierTotal, actualCost: detail.actualCost, taxState: detail.taxState, recoverableAmount: detail.recoverableAmount, unallocatedAmount: detail.unallocatedAmount }], page: 1, pageSize: 50, total: 1 })),
    get: vi.fn(async () => detail),
    create: vi.fn(),
    resolve: vi.fn(),
    listSuppliers: vi.fn(async () => ({ items: [], page: 1, pageSize: 50, total: 0 })),
    allocate: vi.fn(),
    resolveAllocation: vi.fn(),
    correct: vi.fn(),
    resolveCorrection: vi.fn(),
    recordSupplierPayment: vi.fn(),
    resolveSupplierPayment: vi.fn(),
    correctSupplierPayment: vi.fn(),
    resolveSupplierPaymentCorrection: vi.fn(),
    searchTargets: vi.fn(async () => ({ items: [], page: 1, pageSize: 50, total: 0 })),
  };
}

function renderPurchases(user: CurrentUser, prices: PurchasePriceClient, detail = purchase) {
  return render(
    <ThemeProvider theme={theme}>
      <CssBaseline />
      <MemoryRouter>
        <PurchasesPage user={user} client={purchaseApi(detail)} priceClient={prices} />
      </MemoryRouter>
    </ThemeProvider>,
  );
}

describe('Save as supplier price', () => {
  it('asks for an explicit amount on a corrected purchase and does not divide the batch', async () => {
    const user = userEvent.setup();
    const bodies: PurchasePriceSave[] = [];
    const prices: PurchasePriceClient = {
      getByLine: vi.fn(async () => {
        throw new ApiRequestError(404, 'NOT_FOUND', 'No supplier price is recorded for that purchase line.');
      }),
      save: vi.fn(async (body) => {
        bodies.push(body);
        return savedPrice;
      }),
      resolve: vi.fn(),
    };
    renderPurchases(buyer, prices);
    await user.click(await screen.findByRole('button', { name: 'Board mill' }));
    await user.click(await screen.findByRole('button', { name: 'Save as supplier price' }));
    expect(await screen.findByLabelText('Amount')).toHaveValue('');
    expect(screen.getByText(/This line is an original purchase fact/)).toBeInTheDocument();
    expect(screen.getByText('Source: Purchase. Board mill. Purchased 2026-10-15. Line 1.')).toBeInTheDocument();
    expect(screen.getByText('Original unit price: 1.234567 AMD')).toBeInTheDocument();
    expect(screen.getByText(/A batch quantity does not divide it into a unit rate/)).toBeInTheDocument();
    expect(screen.getByText('Recoverable tax on the purchase does not set this tax label.')).toBeInTheDocument();
    expect(screen.getByLabelText('Tax treatment')).toHaveValue('');
    expect(screen.getByRole('button', { name: 'Cancel supplier price' })).toHaveClass('MuiButton-outlined');

    await user.click(screen.getByRole('button', { name: 'Save supplier price' }));
    expect(prices.save).not.toHaveBeenCalled();
    expect(screen.getByRole('alert')).toHaveTextContent('Enter the amount, currency, price basis, quantity unit, and tax treatment.');

    await user.type(screen.getByLabelText('Amount'), '100000.5');
    await user.type(screen.getByLabelText('Batch quantity'), '4');
    await user.selectOptions(screen.getByLabelText('Tax treatment'), 'unknown');
    await user.click(screen.getByRole('button', { name: 'Save supplier price' }));
    expect(bodies).toEqual([
      expect.objectContaining({
        purchaseId: 'purchase-1',
        purchaseLineId: 'line-1',
        expectedVersion: 0,
        amount: '100000.5',
        currency: 'AMD',
        priceBasis: 'per sheet',
        quantityUnit: 'sheet',
        quotedBatchQuantity: '4',
        taxTreatment: 'unknown',
      }),
    ]);
    expect(bodies[0].amount).not.toBe('3');
    expect(bodies[0].amount).not.toBe('25000.125');
  });

  it('keeps the original key when the save is uncertain', async () => {
    const user = userEvent.setup();
    const keys: string[] = [];
    const prices: PurchasePriceClient = {
      getByLine: vi.fn(async () => {
        throw new ApiRequestError(404, 'NOT_FOUND', 'missing');
      }),
      save: vi.fn(async (_body, key) => {
        keys.push(key);
        if (keys.length === 1) {
          throw new ApiRequestError(500, 'INTERNAL_ERROR', 'failed');
        }
        return savedPrice;
      }),
      resolve: vi.fn(async () => savedPrice),
    };
    renderPurchases(buyer, prices, { ...purchase, correctionSequence: 0, taxState: 'unconfirmed', recoverableAmount: null });
    await user.click(await screen.findByRole('button', { name: 'Board mill' }));
    await user.click(await screen.findByRole('button', { name: 'Save as supplier price' }));
    expect(await screen.findByLabelText('Amount')).toHaveValue('1.234567');
    await user.selectOptions(screen.getByLabelText('Tax treatment'), 'excluded');
    await user.click(screen.getByRole('button', { name: 'Save supplier price' }));
    expect(await screen.findByText(/may still be saving/)).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Retry the original supplier price' }));
    await waitFor(() => expect(keys).toHaveLength(2));
    expect(keys[0]).toBe(keys[1]);
    await waitFor(() => expect(screen.queryByRole('button', { name: 'Cancel supplier price' })).not.toBeInTheDocument());
  });

  it('protects a dirty amount and hides the action without supplier-price management', async () => {
    const user = userEvent.setup();
    const prices: PurchasePriceClient = {
      getByLine: vi.fn(async () => {
        throw new ApiRequestError(404, 'NOT_FOUND', 'missing');
      }),
      save: vi.fn(),
      resolve: vi.fn(),
    };
    const { unmount } = renderPurchases(buyer, prices, { ...purchase, correctionSequence: 0 });
    await user.click(await screen.findByRole('button', { name: 'Board mill' }));
    await user.click(await screen.findByRole('button', { name: 'Save as supplier price' }));
    await user.clear(await screen.findByLabelText('Amount'));
    await user.type(screen.getByLabelText('Amount'), '8.25');
    await user.click(screen.getByRole('button', { name: 'Cancel supplier price' }));
    expect(await screen.findByRole('dialog', { name: 'You have unsaved changes' })).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Stay' }));
    expect(screen.getByLabelText('Amount')).toHaveValue('8.25');
    unmount();

    renderPurchases(recorder, prices);
    await user.click(await screen.findByRole('button', { name: 'Board mill' }));
    expect(screen.queryByRole('button', { name: 'Save as supplier price' })).not.toBeInTheDocument();
  });
});

describe('Purchase prices in supplier prices', () => {
  it('shows the purchase source and keeps an earlier version readable', async () => {
    const user = userEvent.setup();
    const summary: PurchasePriceSummary = {
      id: 'price-1',
      version: 2,
      sequence: 2,
      purchaseId: 'purchase-1',
      purchaseLineId: 'line-1',
      supplierId: 'supplier-1',
      supplierName: 'Board mill',
      supplierActive: true,
      purchasedOn: '2026-10-15',
      sourceLineSortOrder: 1,
      sourceSpecifications: 'paper',
      amount: '8.25',
      currency: 'AMD',
      priceBasis: 'per sheet',
      quantityUnit: 'sheet',
      quotedBatchQuantity: null,
      quantityFrom: null,
      quantityTo: null,
      taxTreatment: 'excluded',
      purchaseHadCorrection: true,
      sourceKind: 'purchase',
    };
    const earlier: PurchasePriceVersion = { ...savedPrice.current, id: 'version-1', sequence: 1, isCurrent: false, amount: '100000.5', purchaseHadCorrection: false };
    const current: PurchasePriceVersion = { ...savedPrice.current, id: 'version-2', sequence: 2, isCurrent: true, amount: '8.25', quotedBatchQuantity: null, taxTreatment: 'excluded', purchaseHadCorrection: true };
    const detail: PurchasePriceDetail = { ...savedPrice, version: 2, current };
    const prices = {
      listPurchasePrices: vi.fn(async () => ({ items: [summary], page: 1, pageSize: 50, total: 1 })),
      getPurchasePrice: vi.fn(async () => detail),
      listPurchasePriceVersions: vi.fn(async () => ({ items: [current, earlier], page: 1, pageSize: 50, total: 2 })),
      savePurchasePrice: vi.fn(),
      resolvePurchasePrice: vi.fn(),
      getPurchasePriceByLine: vi.fn(),
      listQuotations: vi.fn(async () => ({ items: [], page: 1, pageSize: 50, total: 0 })),
      getQuotation: vi.fn(),
      listQuotationVersions: vi.fn(async () => ({ items: [], page: 1, pageSize: 50, total: 0 })),
      createQuotation: vi.fn(),
      reviseQuotation: vi.fn(),
      listInternalRates: vi.fn(async () => ({ items: [], page: 1, pageSize: 50, total: 0 })),
      getInternalRate: vi.fn(),
      listInternalRateVersions: vi.fn(async () => ({ items: [], page: 1, pageSize: 50, total: 0 })),
      createInternalRate: vi.fn(),
      reviseInternalRate: vi.fn(),
      listSupplierOptions: vi.fn(async () => ({ items: [], page: 1, pageSize: 50, total: 0 })),
      listItemOptions: vi.fn(async () => ({ items: [], page: 1, pageSize: 50, total: 0 })),
    } as PurchasingClient;
    render(
      <ThemeProvider theme={theme}>
        <CssBaseline />
        <MemoryRouter>
          <SupplierPricesPage user={buyer} client={prices} />
        </MemoryRouter>
      </ThemeProvider>,
    );
    await user.click(screen.getByRole('button', { name: 'Purchase prices' }));
    expect(await screen.findByRole('button', { name: 'Board mill, line 1' })).toBeInTheDocument();
    expect(screen.getByText(/Source: Purchase. Purchased 2026-10-15/)).toBeInTheDocument();
    expect(screen.queryByText(/Source: Quotation/)).not.toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Board mill, line 1' }));
    expect(await screen.findByText(/Earlier version 1/)).toHaveTextContent('Source: Purchase');
    expect(screen.getByText(/Current version 2/)).toHaveTextContent('Source: Purchase');
    expect(screen.getByText(/Earlier version 1/)).toHaveTextContent('100,000.5 AMD · Batch total');
    expect(screen.queryByRole('button', { name: 'Open purchase' })).not.toBeInTheDocument();
  });

  it('hides purchase facts and the purchase link without purchase access', async () => {
    const user = userEvent.setup();
    const prices = priceClient();
    render(
      <ThemeProvider theme={theme}>
        <CssBaseline />
        <MemoryRouter>
          <SupplierPricesPage
            user={{ ...buyer, permissions: [viewSupplierPricesPermission] }}
            client={prices}
            onOpenPurchase={vi.fn()}
          />
        </MemoryRouter>
      </ThemeProvider>,
    );
    await user.click(screen.getByRole('button', { name: 'Purchase prices' }));
    expect(await screen.findByRole('button', { name: 'Board mill' })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Board mill, line 1' })).not.toBeInTheDocument();
    expect(screen.queryByText(/Purchased 2026-10-15/)).not.toBeInTheDocument();
    expect(screen.queryByText(/paper/)).not.toBeInTheDocument();
    expect(screen.queryByText(/Original line/)).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Open purchase' })).not.toBeInTheDocument();
    expect(screen.getByText(/Source: Purchase/)).toBeInTheDocument();
  });

  it('opens a purchase only when the caller may read it', async () => {
    const user = userEvent.setup();
    const open = vi.fn();
    render(
      <ThemeProvider theme={theme}>
        <CssBaseline />
        <MemoryRouter>
          <SupplierPricesPage user={buyer} client={priceClient()} onOpenPurchase={open} />
        </MemoryRouter>
      </ThemeProvider>,
    );
    await user.click(screen.getByRole('button', { name: 'Purchase prices' }));
    await user.click(await screen.findByRole('button', { name: 'Open purchase' }));
    expect(open).toHaveBeenCalledWith('purchase-1');
  });
});

function priceClient(): PurchasingClient {
  const summary: PurchasePriceSummary = {
    id: 'price-1',
    version: 2,
    sequence: 2,
    purchaseId: 'purchase-1',
    purchaseLineId: 'line-1',
    supplierId: 'supplier-1',
    supplierName: 'Board mill',
    supplierActive: true,
    purchasedOn: '2026-10-15',
    sourceLineSortOrder: 1,
    sourceSpecifications: 'paper',
    amount: '8.25',
    currency: 'AMD',
    priceBasis: 'per sheet',
    quantityUnit: 'sheet',
    quotedBatchQuantity: null,
    quantityFrom: null,
    quantityTo: null,
    taxTreatment: 'excluded',
    purchaseHadCorrection: true,
    sourceKind: 'purchase',
  };
  const earlier: PurchasePriceVersion = { ...savedPrice.current, id: 'version-1', sequence: 1, isCurrent: false, amount: '100000.5', purchaseHadCorrection: false };
  const current: PurchasePriceVersion = { ...savedPrice.current, id: 'version-2', sequence: 2, isCurrent: true, amount: '8.25', quotedBatchQuantity: null, taxTreatment: 'excluded', purchaseHadCorrection: true };
  const detail: PurchasePriceDetail = { ...savedPrice, version: 2, current };
  return {
    listPurchasePrices: vi.fn(async () => ({ items: [summary], page: 1, pageSize: 50, total: 1 })),
    getPurchasePrice: vi.fn(async () => detail),
    listPurchasePriceVersions: vi.fn(async () => ({ items: [current, earlier], page: 1, pageSize: 50, total: 2 })),
    savePurchasePrice: vi.fn(),
    resolvePurchasePrice: vi.fn(),
    getPurchasePriceByLine: vi.fn(),
    listQuotations: vi.fn(async () => ({ items: [], page: 1, pageSize: 50, total: 0 })),
    getQuotation: vi.fn(),
    listQuotationVersions: vi.fn(async () => ({ items: [], page: 1, pageSize: 50, total: 0 })),
    createQuotation: vi.fn(),
    reviseQuotation: vi.fn(),
    listInternalRates: vi.fn(async () => ({ items: [], page: 1, pageSize: 50, total: 0 })),
    getInternalRate: vi.fn(),
    listInternalRateVersions: vi.fn(async () => ({ items: [], page: 1, pageSize: 50, total: 0 })),
    createInternalRate: vi.fn(),
    reviseInternalRate: vi.fn(),
    listSupplierOptions: vi.fn(async () => ({ items: [], page: 1, pageSize: 50, total: 0 })),
    listItemOptions: vi.fn(async () => ({ items: [], page: 1, pageSize: 50, total: 0 })),
  } as PurchasingClient;
}
