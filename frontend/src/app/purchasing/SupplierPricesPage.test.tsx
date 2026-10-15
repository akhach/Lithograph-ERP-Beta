import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router';
import { describe, expect, it, vi } from 'vitest';
import CssBaseline from '@mui/material/CssBaseline';
import { ThemeProvider } from '@mui/material/styles';
import { theme } from '../../theme/theme';
import type { CurrentUser } from '../api/client';
import { PurchasingPage } from '../catalog/MaterialsPage';
import { viewParametersPermission, type MaterialsClient } from '../catalog/catalogClient';
import { viewPartnersPermission } from '../partners/partnersClient';
import { SupplierPricesPage } from './SupplierPricesPage';
import {
  manageSupplierPricesPermission,
  presentPrice,
  viewSupplierPricesPermission,
  type InternalRateDetail,
  type InternalRateSummary,
  type InternalRateVersion,
  type PurchasingClient,
  type PurchasingPage as PricePage,
  type QuotationDetail,
  type QuotationSummary,
  type QuotationVersion,
} from './purchasingClient';

const director: CurrentUser = {
  id: 'user-1',
  username: 'director',
  roles: ['Director'],
  permissions: [viewSupplierPricesPermission, manageSupplierPricesPermission, viewPartnersPermission, viewParametersPermission],
};

const five: QuotationSummary = {
  id: 'q-five',
  version: 2,
  sequence: 2,
  supplierId: 'supplier-1',
  supplierName: 'Offset Partner',
  supplierActive: true,
  itemId: 'paper',
  itemName: 'Offset paper',
  specifications: 'Offset sheets',
  source: 'quotation',
  priceBasis: 'per sheet',
  quotedBatchQuantity: '5000',
  quantityFrom: '5000',
  quantityTo: '5000',
  amount: '70000',
  currency: 'AMD',
  taxTreatment: 'included',
  quotedOn: '2026-10-12',
  validFrom: '2026-10-01',
  validTo: '2026-10-01',
};

const ten: QuotationSummary = {
  ...five,
  id: 'q-ten',
  version: 1,
  sequence: 1,
  supplierId: 'supplier-2',
  supplierName: 'Print supplier B',
  supplierActive: false,
  amount: '100000',
  currency: 'USD',
  taxTreatment: 'excluded',
  quotedBatchQuantity: '10000',
  quantityFrom: '10000',
  quantityTo: null,
  validFrom: '2026-09-01',
  validTo: null,
};

const earlier: QuotationVersion = {
  id: 'v1',
  sequence: 1,
  isCurrent: false,
  specifications: 'Offset sheets',
  source: 'quotation',
  priceBasis: 'per sheet',
  quotedBatchQuantity: '5000',
  quantityFrom: '5000',
  quantityTo: '5000',
  amount: '65000',
  currency: 'AMD',
  taxTreatment: 'included',
  quotedOn: '2026-10-01',
  validFrom: '2026-10-01',
  validTo: '2026-10-01',
  inclusions: null,
  exclusions: null,
  notes: null,
  recordedAt: '2026-10-01T00:00:00Z',
};

const currentVersion: QuotationVersion = {
  ...earlier,
  id: 'v2',
  sequence: 2,
  isCurrent: true,
  amount: '70000',
  quotedOn: '2026-10-12',
  recordedAt: '2026-10-12T00:00:00Z',
};

const detail: QuotationDetail = {
  id: five.id,
  version: 2,
  supplierId: five.supplierId,
  supplierName: five.supplierName,
  supplierActive: true,
  itemId: five.itemId,
  itemName: five.itemName,
  current: currentVersion,
};

const coated: QuotationSummary = {
  ...five,
  id: 'q-coated',
  version: 1,
  sequence: 1,
  supplierId: 'supplier-3',
  supplierName: 'Coated mill',
  itemId: null,
  itemName: null,
  specifications: 'Coated stock',
  priceBasis: 'coated stock',
  quotedBatchQuantity: '2500',
  quantityFrom: null,
  quantityTo: null,
  amount: '12.500000',
  currency: 'AMD',
};

const machine: InternalRateSummary = {
  id: 'rate-1',
  version: 2,
  sequence: 2,
  kind: 'machine',
  name: 'Heidelberg',
  priceBasis: 'per hour',
  amount: '4.500000',
  currency: 'EUR',
  recordedOn: '2026-10-12',
  validFrom: null,
  validTo: null,
};

const rateCurrent: InternalRateVersion = {
  id: 'rate-v2',
  sequence: 2,
  isCurrent: true,
  name: 'Heidelberg',
  priceBasis: 'per hour',
  amount: '4.500000',
  currency: 'EUR',
  recordedOn: '2026-10-12',
  validFrom: null,
  validTo: null,
  notes: null,
  recordedAt: '2026-10-12T00:00:00Z',
};

const bindery: InternalRateSummary = {
  ...machine,
  id: 'rate-2',
  version: 1,
  sequence: 1,
  kind: 'labor',
  name: 'Bindery',
  priceBasis: 'per finished sheet',
  amount: '1.123456',
  currency: 'USD',
};

const rateDetail: InternalRateDetail = {
  id: machine.id,
  version: 2,
  kind: 'machine',
  current: rateCurrent,
};

function pageOf<T>(items: T[], total = items.length, page = 1): PricePage<T> {
  return { items, page, pageSize: 50, total };
}

function client(overrides: Partial<PurchasingClient> = {}): PurchasingClient {
  return {
    listQuotations: vi.fn(async () => pageOf([five, ten, coated])),
    getQuotation: vi.fn(async () => detail),
    listQuotationVersions: vi.fn(async () => pageOf([currentVersion, earlier])),
    createQuotation: vi.fn(),
    reviseQuotation: vi.fn(),
    listInternalRates: vi.fn(async () => pageOf([machine, bindery])),
    getInternalRate: vi.fn(async () => rateDetail),
    listInternalRateVersions: vi.fn(async () => pageOf([rateCurrent])),
    createInternalRate: vi.fn(),
    reviseInternalRate: vi.fn(),
    listSupplierOptions: vi.fn(async () => pageOf([])),
    listItemOptions: vi.fn(async () => pageOf([])),
    listPurchasePrices: vi.fn(async () => pageOf([])),
    getPurchasePrice: vi.fn(),
    listPurchasePriceVersions: vi.fn(async () => pageOf([])),
    savePurchasePrice: vi.fn(),
    resolvePurchasePrice: vi.fn(),
    getPurchasePriceByLine: vi.fn(),
    ...overrides,
  };
}

function renderPrices(prices: PurchasingClient, user: CurrentUser = director) {
  return render(
    <ThemeProvider theme={theme}>
      <CssBaseline />
      <MemoryRouter>
        <SupplierPricesPage user={user} client={prices} />
      </MemoryRouter>
    </ThemeProvider>,
  );
}

describe('Supplier price quantities', () => {
  it('shows a fractional sheet quantity and keeps grouped whole quantities', () => {
    expect(presentPrice('10', 'AMD', 'per sheet', '2.5').quantityText).toBe('2.5 sheets');
    expect(presentPrice('10', 'AMD', 'per sheet', '1').quantityText).toBe('1 sheet');
    expect(presentPrice('10', 'AMD', 'per sheet', '5000').quantityText).toBe('5,000 sheets');
    expect(presentPrice('10', 'AMD', 'per sheet', '5000.0').quantityText).toBe('5,000 sheets');
  });
});

describe('Supplier prices', () => {
  it('keeps batch totals, currencies, and overlapping quotations visible', async () => {
    const user = userEvent.setup({ delay: null });
    const prices = client();
    renderPrices(prices);

    expect(await screen.findByRole('button', { name: 'Offset Partner, Offset paper, batch 5,000' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Print supplier B (inactive), Offset paper, batch 10,000' })).toBeInTheDocument();
    expect(screen.getAllByText('70,000 AMD · Batch total').length).toBeGreaterThan(0);
    expect(screen.getAllByText('5,000 sheets').length).toBeGreaterThan(0);
    expect(screen.getByText('100,000 USD · Batch total')).toBeInTheDocument();
    expect(screen.getByText('10,000 sheets')).toBeInTheDocument();
    expect(screen.getByText('12.5 AMD · Batch total')).toBeInTheDocument();
    expect(screen.getByText('Batch quantity: 2,500')).toBeInTheDocument();
    expect(screen.getByText('Basis: coated stock')).toBeInTheDocument();
    expect(screen.getByText(/Applicable quantity: not recorded/)).toBeInTheDocument();
    expect(screen.queryByText('2,500 stock')).not.toBeInTheDocument();
    expect(screen.getByText(/Applicable quantity: 10,000–end not recorded/)).toBeInTheDocument();
    expect(screen.getByText(/Applicable quantity: 5,000–5,000/)).toBeInTheDocument();
    expect(screen.getByText('2026-09-01 to end not recorded')).toBeInTheDocument();
    expect(screen.getByText(/They are not converted into each other/)).toBeInTheDocument();
    expect(screen.queryByText(/for a batch of/)).not.toBeInTheDocument();
    expect(screen.queryByText('65,000 AMD · Batch total')).not.toBeInTheDocument();
    expect(screen.queryByText('14 AMD')).not.toBeInTheDocument();
    expect(screen.queryByText('10 USD')).not.toBeInTheDocument();
    expect(screen.queryByText(/preview/i)).not.toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'Offset Partner, Offset paper, batch 5,000' }));
    expect(await screen.findByRole('heading', { name: 'Revise quotation' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Save revision' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Cancel' })).toHaveClass('MuiButton-outlined');
    expect(screen.queryByRole('button', { name: 'Save quotation' })).not.toBeInTheDocument();
    expect(screen.getByText(/Earlier version 1/)).toBeInTheDocument();
    expect(screen.getByText(/Current version 2/)).toBeInTheDocument();
    expect(screen.getByText(/65,000 AMD · Batch total/)).toBeInTheDocument();
    expect(screen.getByRole('textbox', { name: 'Amount' })).toHaveValue('70000');
  });

  it('discards a revision on cancel and asks before closing a dirty draft', async () => {
    const user = userEvent.setup({ delay: null });
    const reviseQuotation = vi.fn();
    renderPrices(client({ reviseQuotation }));

    await user.click(await screen.findByRole('button', { name: 'Offset Partner, Offset paper, batch 5,000' }));
    const amount = await screen.findByRole('textbox', { name: 'Amount' });
    expect(screen.getByRole('button', { name: 'Close' })).toBeInTheDocument();
    await user.clear(amount);
    await user.type(amount, '71000');
    await user.click(screen.getByRole('button', { name: 'Cancel' }));
    expect(screen.getByRole('textbox', { name: 'Amount' })).toHaveValue('70000');
    expect(reviseQuotation).not.toHaveBeenCalled();

    await user.clear(screen.getByRole('textbox', { name: 'Amount' }));
    await user.type(screen.getByRole('textbox', { name: 'Amount' }), '71000');
    await user.click(screen.getByRole('button', { name: 'Close' }));
    expect(await screen.findByRole('dialog', { name: 'You have unsaved changes' })).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Stay' }));
    await waitFor(() => {
      expect(screen.queryByRole('dialog', { name: 'You have unsaved changes' })).not.toBeInTheDocument();
    });
    expect(screen.getByRole('textbox', { name: 'Amount' })).toHaveValue('71000');

    await user.click(screen.getByRole('button', { name: 'Close' }));
    await user.click(await screen.findByRole('button', { name: 'Leave' }));
    await waitFor(() => {
      expect(screen.queryByRole('heading', { name: 'Revise quotation' })).not.toBeInTheDocument();
    });
    expect(reviseQuotation).not.toHaveBeenCalled();
  });

  it('starts a separate quotation with no tax treatment selected', async () => {
    const user = userEvent.setup({ delay: null });
    renderPrices(client());

    await user.click(await screen.findByRole('button', { name: 'Add quotation' }));
    expect(screen.getByRole('heading', { name: 'Add quotation' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Save quotation' })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Save revision' })).not.toBeInTheDocument();
    expect(screen.getByRole('combobox', { name: 'Tax treatment' })).toHaveValue('');
    expect(screen.getByRole('combobox', { name: 'Currency' })).toHaveValue('');
    expect(screen.getByText('Unknown is not zero tax. This screen does not add or subtract tax.')).toBeInTheDocument();
  });

  it('keeps internal rates separate from supplier tax treatment', async () => {
    const user = userEvent.setup({ delay: null });
    renderPrices(client());

    await user.click(await screen.findByRole('button', { name: 'Internal rates' }));
    expect(await screen.findByRole('button', { name: 'Heidelberg' })).toBeInTheDocument();
    expect(screen.getAllByText('4.5 EUR/hour').length).toBeGreaterThan(0);
    expect(screen.queryByText('4.500000')).not.toBeInTheDocument();
    expect(screen.getByText('1.123456 USD · Unit rate')).toBeInTheDocument();
    expect(screen.getByText('Basis: per finished sheet')).toBeInTheDocument();
    expect(screen.queryByText('1.123456 USD/finished')).not.toBeInTheDocument();
    expect(screen.queryByRole('combobox', { name: 'Tax treatment' })).not.toBeInTheDocument();
    expect(screen.queryByText(/preview/i)).not.toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'Heidelberg' }));
    expect(await screen.findByRole('heading', { name: 'Revise internal rate' })).toBeInTheDocument();
    expect(screen.getByText('Kind: Machine')).toBeInTheDocument();
    expect(screen.queryByRole('combobox', { name: 'Tax treatment' })).not.toBeInTheDocument();
    expect(screen.queryByRole('combobox', { name: 'Supplier' })).not.toBeInTheDocument();
    expect(screen.getByRole('textbox', { name: 'Amount' })).toHaveValue('4.500000');
    expect(screen.getAllByText('4.5 EUR/hour').length).toBeGreaterThan(1);
  });

  it('asks the server for the next page', async () => {
    const user = userEvent.setup({ delay: null });
    const listQuotations = vi.fn(async (query: { page: number }) => {
      if (query.page === 2) {
        return pageOf([{ ...ten, id: 'q-last', itemName: null, specifications: 'Roll 051' }], 51, 2);
      }
      return pageOf([five], 51, 1);
    });
    renderPrices(client({ listQuotations }));

    await user.click(await screen.findByRole('button', { name: 'Next page' }));
    expect(listQuotations).toHaveBeenCalledWith(expect.objectContaining({ page: 2, pageSize: 50 }));
    expect(await screen.findByRole('button', { name: /Roll 051/ })).toBeInTheDocument();
  });

  it('lets a view-only user read prices without recording them', async () => {
    const user = userEvent.setup({ delay: null });
    const prices = client();
    renderPrices(prices, { ...director, permissions: [viewSupplierPricesPermission] });

    expect(await screen.findByRole('button', { name: 'Offset Partner, Offset paper, batch 5,000' })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Add quotation' })).not.toBeInTheDocument();
    expect(screen.queryByRole('combobox', { name: 'Filter by supplier' })).not.toBeInTheDocument();
    expect(prices.listSupplierOptions).not.toHaveBeenCalled();
    expect(prices.listItemOptions).not.toHaveBeenCalled();

    await user.click(screen.getByRole('button', { name: 'Offset Partner, Offset paper, batch 5,000' }));
    expect(await screen.findByRole('heading', { name: 'Quotation' })).toBeInTheDocument();
    expect(screen.getByText(/Earlier version 1/)).toBeInTheDocument();
    expect(screen.getByRole('textbox', { name: 'Notes' })).toBeDisabled();
    expect(screen.queryByRole('button', { name: 'Save revision' })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Cancel' })).not.toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Close' })).toBeInTheDocument();
  });

  it('hides prices without the supplier-price permission', () => {
    const prices = client();
    renderPrices(prices, { ...director, permissions: [] });
    expect(screen.getByText('You do not have permission to view supplier prices.')).toBeInTheDocument();
    expect(prices.listQuotations).not.toHaveBeenCalled();
  });

  it('asks before leaving the supplier prices tab with a dirty draft', async () => {
    const user = userEvent.setup({ delay: null });
    const materials: MaterialsClient = {
      listItems: vi.fn(async () => pageOf([])),
      getItem: vi.fn(),
      createItem: vi.fn(),
      updateItem: vi.fn(),
      listCategoryOptions: vi.fn(async () => pageOf([])),
    };
    render(
      <ThemeProvider theme={theme}>
        <CssBaseline />
        <MemoryRouter>
          <PurchasingPage user={director} client={materials} pricesClient={client()} />
        </MemoryRouter>
      </ThemeProvider>,
    );

    await user.click(screen.getByRole('tab', { name: 'Supplier prices' }));
    await user.click(await screen.findByRole('button', { name: 'Add quotation' }));
    await user.type(screen.getByRole('textbox', { name: 'Specifications' }), 'New quote');
    await user.click(screen.getByRole('tab', { name: 'Materials & services' }));
    expect(await screen.findByRole('dialog', { name: 'You have unsaved changes' })).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Stay' }));
    await waitFor(() => {
      expect(screen.queryByRole('dialog', { name: 'You have unsaved changes' })).not.toBeInTheDocument();
    });
    expect(screen.getByRole('textbox', { name: 'Specifications' })).toHaveValue('New quote');
  });
});
