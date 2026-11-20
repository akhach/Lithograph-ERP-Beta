import { apiRequest } from '../api/client';
import { formatStoredDecimal } from '../../shared/money/formatStoredDecimal';

export const viewActualCostPermission = 'costs.view_actual';

export const recordPurchasesPermission = 'purchasing.record_purchases';

export const allocatePurchaseCostsPermission = 'purchasing.allocate_purchase_costs';

export const recordSupplierPaymentsPermission = 'finance.record_supplier_payments';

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

export type PurchaseAdvanceApplication = {
  id: string;
  advanceId: string;
  amount: string;
  released: string;
  releasable: string;
};

export type PurchasePayment = {
  id: string;
  amount: string;
  businessOn: string;
  accountId: string | null;
  accountName: string | null;
  state?: 'current' | 'superseded' | 'voided';
  corrections?: PurchasePaymentCorrection[];
};

export type PurchasePaymentCorrection = {
  id: string;
  action: string;
  reason: string;
  amount: string | null;
  businessOn: string | null;
  accountId: string | null;
  accountName: string | null;
  current: boolean;
};

export type SupplierPaymentInput = {
  accountId: string;
  amount: string;
  businessOn: string;
};

export type SupplierPaymentCorrectionInput = {
  targetPaymentId: string | null;
  targetCorrectionId: string | null;
  action: 'void' | 'replace';
  accountId: string | null;
  amount: string | null;
  businessOn: string | null;
  reason: string;
  correctionDeclared: boolean;
};

export type SupplierPaymentCorrectionResult = {
  id: string;
  action: string;
  paymentId: string;
  purchaseId: string;
  effect: string;
};

export type SupplierPaymentResult = {
  id: string;
  purchaseId: string;
  amount: string;
  currency: string;
  businessOn: string;
  accountId: string;
  accountName: string;
  appliedAmount: string;
  remainingAmount: string;
};

export type PurchaseAllocation = {
  id: string;
  targetKind: string;
  orderId: string | null;
  projectId: string | null;
  orderReference: string | null;
  orderTitle: string | null;
  projectReference: string | null;
  projectTitle: string | null;
  purchaseLineId: string | null;
  purchaseLineSortOrder: number | null;
  amount: string;
};

export type AllocationTarget = {
  id: string;
  kind: string;
  referenceNumber: string;
  title: string;
  status: string;
};

export type AllocationLineInput = {
  allocationId: string | null;
  targetKind: 'order' | 'project' | 'overhead';
  orderId: string | null;
  projectId: string | null;
  purchaseLineId: string | null;
  amount: string;
};

export type AllocationSave = {
  expectedSequence: number;
  lines: AllocationLineInput[];
};

export type PurchaseCorrection = {
  id: string;
  sequence: number;
  supplierTotal: string;
  previousSupplierTotal: string;
  taxState: string;
  previousTaxState: string;
  recoverableAmount: string | null;
  previousRecoverableAmount: string | null;
  actualCost: string;
  previousActualCost: string;
  payableDelta: string | null;
  reason: string;
  recordedAt: string;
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
  appliedAmount: string;
  remainingAmount: string;
  payments: PurchasePayment[];
  advanceApplications?: PurchaseAdvanceApplication[];
  allocationSequence: number;
  allocatedAmount: string;
  allocations: PurchaseAllocation[];
  correctionSequence: number;
  originalSupplierTotal: string;
  originalTaxState: string;
  originalRecoverableAmount: string | null;
  originalActualCost: string;
  corrections: PurchaseCorrection[];
};

export type PurchaseCorrectionInput = {
  supplierTotal: string;
  taxState: 'unconfirmed' | 'confirmed';
  recoverableAmount: string | null;
  reason: string;
  expectedSequence: number;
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

export type PurchasePaymentCreate = {
  accountId: string;
  amount: string;
  businessOn: string;
};

export type PurchaseCreate = {
  supplierId: string;
  purchasedOn: string;
  taxState: 'unconfirmed' | 'confirmed';
  recoverableAmount: string | null;
  lines: PurchaseLineInput[];
  payment?: PurchasePaymentCreate | null;
};

export type PurchasePriceVersion = {
  id: string;
  sequence: number;
  isCurrent: boolean;
  sourceKind: string;
  amount: string;
  currency: string;
  priceBasis: string;
  quantityUnit: string;
  quotedBatchQuantity: string | null;
  quantityFrom: string | null;
  quantityTo: string | null;
  taxTreatment: string;
  sourceLineSortOrder?: number;
  sourceQuantity?: string;
  sourceQuantityUnit?: string | null;
  sourcePriceBasis?: string | null;
  sourceUnitPrice?: string;
  sourceLineTotal?: string;
  sourceSpecifications?: string | null;
  purchasedOn?: string;
  purchaseHadCorrection?: boolean;
  recordedAt: string;
};

export type PurchasePriceSummary = {
  id: string;
  version: number;
  sequence: number;
  purchaseId?: string;
  purchaseLineId?: string;
  supplierId: string;
  supplierName: string;
  supplierActive: boolean;
  purchasedOn?: string;
  sourceLineSortOrder?: number;
  sourceSpecifications?: string | null;
  amount: string;
  currency: string;
  priceBasis: string;
  quantityUnit: string;
  quotedBatchQuantity: string | null;
  quantityFrom: string | null;
  quantityTo: string | null;
  taxTreatment: string;
  purchaseHadCorrection?: boolean;
  sourceKind: string;
};

export type PurchasePriceDetail = {
  id: string;
  version: number;
  purchaseId?: string;
  purchaseLineId?: string;
  supplierId: string;
  supplierName: string;
  supplierActive: boolean;
  current: PurchasePriceVersion;
};

export type PurchasePriceSave = {
  purchaseId: string;
  purchaseLineId: string;
  expectedVersion: number;
  amount: string;
  currency: string;
  priceBasis: string;
  quantityUnit: string;
  quotedBatchQuantity: string | null;
  quantityFrom: string | null;
  quantityTo: string | null;
  taxTreatment: string;
};

export type PurchasePriceClient = {
  getByLine: (purchaseLineId: string) => Promise<PurchasePriceDetail>;
  save: (body: PurchasePriceSave, idempotencyKey: string) => Promise<PurchasePriceDetail>;
  resolve: (idempotencyKey: string) => Promise<PurchasePriceDetail>;
};

export type PurchaseClient = {
  list: (search: string, page: number) => Promise<PurchasePage<PurchaseSummary>>;
  get: (id: string) => Promise<PurchaseDetail>;
  create: (body: PurchaseCreate, idempotencyKey: string) => Promise<PurchaseDetail>;
  resolve: (idempotencyKey: string) => Promise<PurchaseDetail>;
  listSuppliers: (search: string, page: number) => Promise<PurchasePage<PurchaseSupplier>>;
  allocate: (purchaseId: string, body: AllocationSave, idempotencyKey: string) => Promise<PurchaseDetail>;
  resolveAllocation: (idempotencyKey: string) => Promise<PurchaseDetail>;
  correct: (purchaseId: string, body: PurchaseCorrectionInput, idempotencyKey: string) => Promise<PurchaseDetail>;
  resolveCorrection: (idempotencyKey: string) => Promise<PurchaseDetail>;
  recordSupplierPayment: (purchaseId: string, body: SupplierPaymentInput, idempotencyKey: string) => Promise<SupplierPaymentResult>;
  resolveSupplierPayment: (idempotencyKey: string) => Promise<SupplierPaymentResult>;
  correctSupplierPayment: (body: SupplierPaymentCorrectionInput, idempotencyKey: string) => Promise<SupplierPaymentCorrectionResult>;
  resolveSupplierPaymentCorrection: (idempotencyKey: string) => Promise<SupplierPaymentCorrectionResult>;
  searchTargets: (kind: 'order' | 'project', search: string, page: number) => Promise<PurchasePage<AllocationTarget>>;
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
  allocate: (purchaseId, body, idempotencyKey) => apiRequest(`/api/purchasing/purchases/${purchaseId}/allocations`, 'POST', { ...body, idempotencyKey }),
  resolveAllocation: (idempotencyKey) => apiRequest(`/api/purchasing/purchases/allocation-recoveries/${idempotencyKey}`, 'GET'),
  correct: (purchaseId, body, idempotencyKey) => apiRequest(`/api/purchasing/purchases/${purchaseId}/corrections`, 'POST', { ...body, idempotencyKey }),
  resolveCorrection: (idempotencyKey) => apiRequest(`/api/purchasing/purchases/correction-recoveries/${idempotencyKey}`, 'GET'),
  recordSupplierPayment: (purchaseId, body, idempotencyKey) => apiRequest('/api/finance/supplier-payments', 'POST', {
    purchaseId,
    accountId: body.accountId,
    amount: body.amount,
    businessOn: body.businessOn,
    idempotencyKey,
  }),
  resolveSupplierPayment: (idempotencyKey) => apiRequest(`/api/finance/supplier-payments/recoveries/${idempotencyKey}`, 'GET'),
  correctSupplierPayment: (body, idempotencyKey) => apiRequest('/api/finance/supplier-payment-corrections', 'POST', { ...body, idempotencyKey }),
  resolveSupplierPaymentCorrection: (idempotencyKey) => apiRequest(`/api/finance/supplier-payment-corrections/recoveries/${idempotencyKey}`, 'GET'),
  searchTargets: (kind, search, page) => apiRequest(`/api/purchasing/purchases/allocation-targets?${query({ kind, search, page, pageSize: 50 })}`, 'GET'),
};

export const purchasePriceClient: PurchasePriceClient = {
  getByLine: (purchaseLineId) => apiRequest(`/api/purchasing/purchase-prices/by-line/${purchaseLineId}`, 'GET'),
  save: (body, idempotencyKey) => apiRequest('/api/purchasing/purchase-prices', 'POST', { ...body, idempotencyKey }),
  resolve: (idempotencyKey) => apiRequest(`/api/purchasing/purchase-prices/recoveries/${idempotencyKey}`, 'GET'),
};

export function taxRecoveryLabel(state: string, amount: string | null): string {
  if (state === 'confirmed') {
    return `Recoverable tax confirmed: ${formatStoredDecimal(amount ?? '0')} AMD`;
  }
  return 'Recoverable tax not confirmed';
}
