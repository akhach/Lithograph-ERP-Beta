import { apiRequest } from '../api/client';
import type { PurchasePriceDetail, PurchasePriceSave, PurchasePriceSummary, PurchasePriceVersion } from './purchaseClient';
import { formatStoredDecimal } from '../../shared/money/formatStoredDecimal';

export const viewSupplierPricesPermission = 'purchasing.view_supplier_prices';

export const manageSupplierPricesPermission = 'purchasing.manage_supplier_prices';

const sheetBasis = 'per sheet';

const hourBasis = 'per hour';

export const currencies = ['AMD', 'USD', 'EUR', 'RUB', 'GBP', 'CNY'] as const;

export type Currency = (typeof currencies)[number];

export type TaxTreatment = 'included' | 'excluded' | 'unknown';

export type RateKind = 'machine' | 'labor';

export type PurchasingPage<T> = {
  items: T[];
  page: number;
  pageSize: number;
  total: number;
};

export type QuotationSummary = {
  id: string;
  version: number;
  sequence: number;
  supplierId: string;
  supplierName: string;
  supplierActive: boolean;
  itemId: string | null;
  itemName: string | null;
  specifications: string | null;
  source: string;
  priceBasis: string;
  quotedBatchQuantity: string | null;
  quantityFrom: string | null;
  quantityTo: string | null;
  amount: string;
  currency: string;
  taxTreatment: string;
  quotedOn: string;
  validFrom: string | null;
  validTo: string | null;
};

export type QuotationVersion = {
  id: string;
  sequence: number;
  isCurrent: boolean;
  specifications: string | null;
  source: string;
  priceBasis: string;
  quotedBatchQuantity: string | null;
  quantityFrom: string | null;
  quantityTo: string | null;
  amount: string;
  currency: string;
  taxTreatment: string;
  quotedOn: string;
  validFrom: string | null;
  validTo: string | null;
  inclusions: string | null;
  exclusions: string | null;
  notes: string | null;
  recordedAt: string;
};

export type QuotationDetail = {
  id: string;
  version: number;
  supplierId: string;
  supplierName: string;
  supplierActive: boolean;
  itemId: string | null;
  itemName: string | null;
  current: QuotationVersion;
};

export type InternalRateSummary = {
  id: string;
  version: number;
  sequence: number;
  kind: RateKind;
  name: string;
  priceBasis: string;
  amount: string;
  currency: string;
  recordedOn: string;
  validFrom: string | null;
  validTo: string | null;
};

export type InternalRateVersion = {
  id: string;
  sequence: number;
  isCurrent: boolean;
  name: string;
  priceBasis: string;
  amount: string;
  currency: string;
  recordedOn: string;
  validFrom: string | null;
  validTo: string | null;
  notes: string | null;
  recordedAt: string;
};

export type InternalRateDetail = {
  id: string;
  version: number;
  kind: RateKind;
  current: InternalRateVersion;
};

export type SupplierOption = {
  id: string;
  name: string;
  active: boolean;
};

export type ItemOption = {
  id: string;
  name: string;
};

export type QuotationDraft = {
  supplierId: string;
  itemId: string | null;
  specifications: string;
  priceBasis: string;
  quotedBatchQuantity: string;
  quantityFrom: string;
  quantityTo: string;
  amount: string;
  currency: string;
  taxTreatment: string;
  quotedOn: string;
  validFrom: string;
  validTo: string;
  inclusions: string;
  exclusions: string;
  notes: string;
};

export type RateDraft = {
  kind: string;
  name: string;
  priceBasis: string;
  amount: string;
  currency: string;
  recordedOn: string;
  validFrom: string;
  validTo: string;
  notes: string;
};

export type QuotationQuery = {
  search: string;
  supplierId: string | null;
  itemId: string | null;
  page: number;
  pageSize: 50 | 100;
};

export type RateQuery = {
  search: string;
  kind: 'all' | RateKind;
  page: number;
  pageSize: 50 | 100;
};

export type PurchasingClient = {
  listQuotations: (query: QuotationQuery) => Promise<PurchasingPage<QuotationSummary>>;
  getQuotation: (id: string) => Promise<QuotationDetail>;
  listQuotationVersions: (id: string, page: number) => Promise<PurchasingPage<QuotationVersion>>;
  createQuotation: (draft: QuotationDraft) => Promise<QuotationDetail>;
  reviseQuotation: (id: string, expectedVersion: number, draft: QuotationDraft) => Promise<QuotationDetail>;
  listInternalRates: (query: RateQuery) => Promise<PurchasingPage<InternalRateSummary>>;
  getInternalRate: (id: string) => Promise<InternalRateDetail>;
  listInternalRateVersions: (id: string, page: number) => Promise<PurchasingPage<InternalRateVersion>>;
  createInternalRate: (draft: RateDraft) => Promise<InternalRateDetail>;
  reviseInternalRate: (id: string, expectedVersion: number, draft: RateDraft) => Promise<InternalRateDetail>;
  listSupplierOptions: (search: string, includeInactive: boolean, page: number) => Promise<PurchasingPage<SupplierOption>>;
  listItemOptions: (search: string, page: number) => Promise<PurchasingPage<ItemOption>>;
  listPurchasePrices: (query: { search: string; page: number; pageSize: 50 | 100 }) => Promise<PurchasingPage<PurchasePriceSummary>>;
  getPurchasePrice: (id: string) => Promise<PurchasePriceDetail>;
  listPurchasePriceVersions: (id: string, page: number) => Promise<PurchasingPage<PurchasePriceVersion>>;
  savePurchasePrice: (body: PurchasePriceSave, idempotencyKey: string) => Promise<PurchasePriceDetail>;
  resolvePurchasePrice: (idempotencyKey: string) => Promise<PurchasePriceDetail>;
  getPurchasePriceByLine: (purchaseLineId: string) => Promise<PurchasePriceDetail>;
};

function blankToNull(value: string) {
  const trimmed = value.trim();
  return trimmed.length === 0 ? null : trimmed;
}

function quotationBody(draft: QuotationDraft) {
  return {
    supplierId: draft.supplierId,
    itemId: draft.itemId,
    specifications: blankToNull(draft.specifications),
    source: 'quotation',
    priceBasis: draft.priceBasis,
    quotedBatchQuantity: blankToNull(draft.quotedBatchQuantity),
    quantityFrom: blankToNull(draft.quantityFrom),
    quantityTo: blankToNull(draft.quantityTo),
    amount: draft.amount.trim(),
    currency: draft.currency,
    taxTreatment: draft.taxTreatment,
    quotedOn: draft.quotedOn || null,
    validFrom: draft.validFrom || null,
    validTo: draft.validTo || null,
    inclusions: blankToNull(draft.inclusions),
    exclusions: blankToNull(draft.exclusions),
    notes: blankToNull(draft.notes),
  };
}

function rateBody(draft: RateDraft) {
  return {
    kind: draft.kind,
    name: draft.name,
    priceBasis: draft.priceBasis,
    amount: draft.amount.trim(),
    currency: draft.currency,
    recordedOn: draft.recordedOn || null,
    validFrom: draft.validFrom || null,
    validTo: draft.validTo || null,
    notes: blankToNull(draft.notes),
  };
}

function queryString(values: Record<string, string | number | boolean | null | undefined>) {
  const params = new URLSearchParams();
  for (const [key, value] of Object.entries(values)) {
    if (value === null || value === undefined || value === '') {
      continue;
    }
    params.set(key, String(value));
  }
  return params.toString();
}

export const purchasingClient: PurchasingClient = {
  listQuotations: (query) =>
    apiRequest(`/api/purchasing/quotations?${queryString({ search: query.search, supplierId: query.supplierId, itemId: query.itemId, page: query.page, pageSize: query.pageSize })}`, 'GET'),
  getQuotation: (id) => apiRequest(`/api/purchasing/quotations/${id}`, 'GET'),
  listQuotationVersions: (id, page) => apiRequest(`/api/purchasing/quotations/${id}/versions?${queryString({ page, pageSize: 50 })}`, 'GET'),
  createQuotation: (draft) => apiRequest('/api/purchasing/quotations', 'POST', quotationBody(draft)),
  reviseQuotation: (id, expectedVersion, draft) =>
    apiRequest(`/api/purchasing/quotations/${id}/revisions`, 'POST', { expectedVersion, ...quotationBody(draft) }),
  listInternalRates: (query) =>
    apiRequest(`/api/purchasing/internal-rates?${queryString({ search: query.search, kind: query.kind, page: query.page, pageSize: query.pageSize })}`, 'GET'),
  getInternalRate: (id) => apiRequest(`/api/purchasing/internal-rates/${id}`, 'GET'),
  listInternalRateVersions: (id, page) => apiRequest(`/api/purchasing/internal-rates/${id}/versions?${queryString({ page, pageSize: 50 })}`, 'GET'),
  createInternalRate: (draft) => apiRequest('/api/purchasing/internal-rates', 'POST', rateBody(draft)),
  reviseInternalRate: (id, expectedVersion, draft) =>
    apiRequest(`/api/purchasing/internal-rates/${id}/revisions`, 'POST', { expectedVersion, ...rateBody(draft) }),
  listSupplierOptions: (search, includeInactive, page) =>
    apiRequest(`/api/purchasing/supplier-options?${queryString({ search, includeInactive, page, pageSize: 50 })}`, 'GET'),
  listItemOptions: (search, page) => apiRequest(`/api/purchasing/item-options?${queryString({ search, page, pageSize: 50 })}`, 'GET'),
  listPurchasePrices: (query) =>
    apiRequest(`/api/purchasing/purchase-prices?${queryString({ search: query.search, page: query.page, pageSize: query.pageSize })}`, 'GET'),
  getPurchasePrice: (id) => apiRequest(`/api/purchasing/purchase-prices/${id}`, 'GET'),
  listPurchasePriceVersions: (id, page) => apiRequest(`/api/purchasing/purchase-prices/${id}/versions?${queryString({ page, pageSize: 50 })}`, 'GET'),
  savePurchasePrice: (body, idempotencyKey) => apiRequest('/api/purchasing/purchase-prices', 'POST', { ...body, idempotencyKey }),
  resolvePurchasePrice: (idempotencyKey) => apiRequest(`/api/purchasing/purchase-prices/recoveries/${idempotencyKey}`, 'GET'),
  getPurchasePriceByLine: (purchaseLineId) => apiRequest(`/api/purchasing/purchase-prices/by-line/${purchaseLineId}`, 'GET'),
};

export type PricePresentation = {
  amountText: string;
  quantityText: string | null;
  basisText: string | null;
};

export function presentPrice(amount: string, currency: string, basis: string, batch: string | null): PricePresentation {
  const money = `${formatStoredDecimal(amount)} ${currency}`;
  const recordedBasis = basis.trim();
  if (batch) {
    const quantity = formatStoredDecimal(batch);
    if (recordedBasis === sheetBasis) {
      return {
        amountText: `${money} · Batch total`,
        quantityText: `${quantity} ${quantity === '1' ? 'sheet' : 'sheets'}`,
        basisText: null,
      };
    }

    return {
      amountText: `${money} · Batch total`,
      quantityText: `Batch quantity: ${quantity}`,
      basisText: `Basis: ${basis}`,
    };
  }

  if (recordedBasis === hourBasis) {
    return {
      amountText: `${formatStoredDecimal(amount)} ${currency}/hour`,
      quantityText: null,
      basisText: null,
    };
  }

  return {
    amountText: `${money} · Unit rate`,
    quantityText: null,
    basisText: `Basis: ${basis}`,
  };
}

export function priceSummary(presentation: PricePresentation): string {
  return [presentation.amountText, presentation.quantityText, presentation.basisText]
    .filter((part): part is string => part !== null)
    .join('. ');
}

export function validityLabel(from: string | null, to: string | null) {
  if (!from && !to) {
    return 'Validity not recorded';
  }
  if (from && !to) {
    return `${from} to end not recorded`;
  }
  if (!from && to) {
    return `start not recorded to ${to}`;
  }
  return `${from} to ${to}, inclusive`;
}

export function rangeLabel(from: string | null, to: string | null) {
  if (!from && !to) {
    return 'Applicable quantity: not recorded';
  }
  const start = from ? formatStoredDecimal(from) : 'start not recorded';
  const end = to ? formatStoredDecimal(to) : 'end not recorded';
  return `Applicable quantity: ${start}–${end}`;
}

export function taxLabel(value: string) {
  if (value === 'included') {
    return 'Included';
  }
  if (value === 'excluded') {
    return 'Excluded';
  }
  if (value === 'unknown') {
    return 'Unknown';
  }
  return value;
}

export function supplierLabel(name: string, active: boolean) {
  return active ? name : `${name} (inactive)`;
}
