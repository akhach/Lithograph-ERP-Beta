import { apiRequest } from '../api/client';
import { formatStoredDecimal } from '../../shared/money/formatStoredDecimal';

export const viewActualCostPermission = 'costs.view_actual';

export const recordPurchasesPermission = 'purchasing.record_purchases';

export type PurchasePage<T> = {
  items: T[];
  page: number;
  pageSize: number;
  total: number;
};

export type PurchaseSummary = {
  id: string;
  supplierName: string;
  supplierActive: boolean;
  purchasedOn: string;
  supplierTotal: string;
  actualCost: string;
  taxState: string;
  recoverableAmount: string | null;
  unallocatedAmount: string;
};

export type PurchaseLine = {
  id: string;
  sortOrder: number;
  specifications: string | null;
  quantityUnit: string | null;
  priceBasis: string | null;
  quantity: string;
  unitPrice: string;
  referenceAmount: string;
  lineTotal: string;
  discrepancyReason: string | null;
};

export type PurchasePayable = {
  obligationId: string;
  amount: string;
  currency: string;
};

export type PurchaseDetail = {
  id: string;
  supplierId: string;
  supplierName: string;
  supplierActive: boolean;
  purchasedOn: string;
  currency: string;
  supplierTotal: string;
  taxState: string;
  recoverableAmount: string | null;
  actualCost: string;
  unallocatedAmount: string;
  lines: PurchaseLine[];
  recordedAt: string;
  payable: PurchasePayable;
};

export type PurchaseSupplier = {
  id: string;
  name: string;
  active: boolean;
};

export type PurchaseLineInput = {
  specifications: string | null;
  quantityUnit: string;
  priceBasis: string;
  quantity: string;
  unitPrice: string;
  lineTotal: string;
  confirmDiscrepancy: boolean;
  discrepancyReason: string | null;
};

export type PurchaseCreate = {
  supplierId: string;
  purchasedOn: string;
  taxState: 'unconfirmed' | 'confirmed';
  recoverableAmount: string | null;
  lines: PurchaseLineInput[];
};

export type PurchaseClient = {
  list: (search: string, page: number) => Promise<PurchasePage<PurchaseSummary>>;
  get: (id: string) => Promise<PurchaseDetail>;
  create: (body: PurchaseCreate, idempotencyKey: string) => Promise<PurchaseDetail>;
  resolve: (idempotencyKey: string) => Promise<PurchaseDetail>;
  listSuppliers: (search: string, page: number) => Promise<PurchasePage<PurchaseSupplier>>;
};

function query(values: Record<string, string | number | null | undefined>) {
  const params = new URLSearchParams();
  for (const [key, value] of Object.entries(values)) {
    if (value === null || value === undefined || value === '') {
      continue;
    }
    params.set(key, String(value));
  }
  return params.toString();
}

export const purchaseClient: PurchaseClient = {
  list: (search, page) => apiRequest(`/api/purchasing/purchases?${query({ search, page, pageSize: 50 })}`, 'GET'),
  get: (id) => apiRequest(`/api/purchasing/purchases/${id}`, 'GET'),
  create: (body, idempotencyKey) => apiRequest('/api/purchasing/purchases', 'POST', { ...body, idempotencyKey }),
  resolve: (idempotencyKey) => apiRequest(`/api/purchasing/purchases/recoveries/${idempotencyKey}`, 'GET'),
  listSuppliers: (search, page) => apiRequest(`/api/purchasing/purchases/supplier-options?${query({ search, page, pageSize: 50 })}`, 'GET'),
};

export function taxRecoveryLabel(state: string, amount: string | null): string {
  if (state === 'confirmed') {
    return `Recoverable tax confirmed: ${formatStoredDecimal(amount ?? '0')} AMD`;
  }
  return 'Recoverable tax not confirmed';
}
