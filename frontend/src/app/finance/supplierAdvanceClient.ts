import { apiRequest, type CurrentUser } from '../api/client';
import { viewAccountsPermission } from './accountClient';
import { recordPurchasesPermission, viewActualCostPermission } from '../purchasing/purchaseClient';

export const recordSupplierAdvancesPermission = 'finance.record_supplier_advances';

export const recordSupplierRefundsPermission = 'finance.record_supplier_refunds';

export const applySupplierAdvancesPermission = 'finance.apply_supplier_advances';

export type SupplierAdvancePage<T> = {
  items: T[];
  page: number;
  pageSize: number;
  total: number;
};

export type SupplierAdvanceSupplier = {
  id: string;
  name: string;
};

export type SupplierAdvanceListItem = {
  id: string;
  supplierId: string;
  supplierName: string;
  supplierActive: boolean;
  amount: string;
  businessOn: string;
  available: string;
  applied: string;
  accountId?: string | null;
  accountName?: string | null;
};

export type SupplierAdvanceSelection = SupplierAdvancePage<SupplierAdvanceListItem> & {
  purchaseApplied?: string | null;
  purchaseRemaining?: string | null;
  purchaseActualCost?: string | null;
};

export type SupplierAdvanceApplicationLine = {
  id: string;
  purchaseId: string;
  purchasedOn: string;
  amount: string;
  released: string;
  releasable: string;
};

export type SupplierAdvanceHistoryLine = {
  id: string;
  action: string;
  reason: string;
  accountId?: string | null;
  accountName?: string | null;
  amount: string | null;
  businessOn: string | null;
  current: boolean;
};

export type SupplierAdvanceDetail = {
  id: string;
  supplierId: string;
  supplierName: string;
  supplierActive: boolean;
  amount: string;
  businessOn: string;
  available: string;
  applied: string;
  voided: boolean;
  targetAdvanceId: string | null;
  targetCorrectionId: string | null;
  accountId?: string | null;
  accountName?: string | null;
  applications: SupplierAdvanceApplicationLine[];
  applicationPage: number;
  applicationPageSize: number;
  applicationTotal: number;
  corrections: SupplierAdvanceHistoryLine[];
  refunds?: SupplierRefundLine[];
};

export type SupplierRefundLine = {
  id: string;
  amount: string;
  effective: string;
  businessOn: string;
  voided: boolean;
  targetRefundId?: string | null;
  targetCorrectionId?: string | null;
  accountId?: string | null;
  accountName?: string | null;
};

export type SupplierRefundResult = {
  id: string;
  advanceId: string;
  amount: string;
  businessOn: string;
  available: string;
  applied: string;
  accountId?: string | null;
  accountName?: string | null;
};

export type SupplierRefundCorrectionInput = {
  targetRefundId: string | null;
  targetCorrectionId: string | null;
  action: 'void' | 'replace';
  accountId: string | null;
  amount: string | null;
  businessOn: string | null;
  reason: string;
  correctionDeclared: boolean;
};

export type SupplierRefundCorrectionResult = {
  id: string;
  action: string;
  advanceId: string;
  available: string;
  applied: string;
  declaration: string;
};

export type SupplierRefundClient = {
  record: (
    body: { advanceId: string; accountId: string; amount: string; businessOn: string },
    idempotencyKey: string,
  ) => Promise<SupplierRefundResult>;
  resolve: (idempotencyKey: string) => Promise<SupplierRefundResult>;
  correct: (body: SupplierRefundCorrectionInput, idempotencyKey: string) => Promise<SupplierRefundCorrectionResult>;
  resolveCorrection: (idempotencyKey: string) => Promise<SupplierRefundCorrectionResult>;
};

export type SupplierAdvanceRecord = {
  id: string;
  supplierId: string;
  amount: string;
  currency: string;
  businessOn: string;
  accountId?: string;
  accountName?: string;
  available: string;
};

export type SupplierAdvanceApplicationResult = {
  id: string;
  advanceId: string;
  purchaseId: string;
  amount: string;
  available: string;
  applied: string;
  remaining: string;
};

export type SupplierAdvanceReleaseResult = {
  id: string;
  applicationId: string;
  advanceId: string;
  purchaseId: string;
  amount: string;
  available: string;
  applied: string;
  remaining: string;
  declaration: string;
};

export type SupplierAdvanceCorrectionInput = {
  targetAdvanceId: string | null;
  targetCorrectionId: string | null;
  action: 'void' | 'replace';
  accountId: string | null;
  amount: string | null;
  businessOn: string | null;
  reason: string;
  correctionDeclared: boolean;
};

export type SupplierAdvanceCorrectionResult = {
  id: string;
  action: string;
  advanceId: string;
  available: string;
  declaration: string;
};

export type SupplierAdvanceListQuery = {
  supplierId?: string;
  purchaseId?: string;
  availableOnly?: boolean;
  search?: string;
  page?: number;
};

export type SupplierAdvanceClient = {
  listSuppliers: (search: string, page: number) => Promise<SupplierAdvancePage<SupplierAdvanceSupplier>>;
  list: (query: SupplierAdvanceListQuery) => Promise<SupplierAdvanceSelection>;
  read: (id: string, applicationPage?: number) => Promise<SupplierAdvanceDetail>;
  record: (body: { supplierId: string; accountId: string; amount: string; businessOn: string }, idempotencyKey: string) => Promise<SupplierAdvanceRecord>;
  resolve: (idempotencyKey: string) => Promise<SupplierAdvanceRecord>;
  apply: (body: { advanceId: string; purchaseId: string; amount: string }, idempotencyKey: string) => Promise<SupplierAdvanceApplicationResult>;
  resolveApplication: (idempotencyKey: string) => Promise<SupplierAdvanceApplicationResult>;
  release: (
    body: { applicationId: string; amount: string; reason: string; correctionDeclared: boolean },
    idempotencyKey: string,
  ) => Promise<SupplierAdvanceReleaseResult>;
  resolveRelease: (idempotencyKey: string) => Promise<SupplierAdvanceReleaseResult>;
  correct: (body: SupplierAdvanceCorrectionInput, idempotencyKey: string) => Promise<SupplierAdvanceCorrectionResult>;
  resolveCorrection: (idempotencyKey: string) => Promise<SupplierAdvanceCorrectionResult>;
};

function canReadPurchases(user: { permissions: string[] }) {
  return user.permissions.includes(viewActualCostPermission) || user.permissions.includes(recordPurchasesPermission);
}

export function canRecordSupplierAdvance(user: { permissions: string[] }): boolean {
  return user.permissions.includes(recordSupplierAdvancesPermission)
    && user.permissions.includes(viewAccountsPermission)
    && canReadPurchases(user);
}

export function canApplySupplierAdvance(user: { permissions: string[] }): boolean {
  return user.permissions.includes(applySupplierAdvancesPermission) && canReadPurchases(user);
}

export function canReleaseSupplierAdvance(user: CurrentUser): boolean {
  return user.roles.includes('Director') && canReadPurchases(user);
}

export function canCorrectSupplierAdvance(user: CurrentUser): boolean {
  return user.roles.includes('Director')
    && user.permissions.includes(viewAccountsPermission)
    && canReadPurchases(user);
}

export function canRecordSupplierRefund(user: CurrentUser): boolean {
  return user.permissions.includes(recordSupplierRefundsPermission)
    && user.permissions.includes(viewAccountsPermission)
    && canReadPurchases(user);
}

export function canCorrectSupplierRefund(user: CurrentUser): boolean {
  return user.roles.includes('Director')
    && user.permissions.includes(viewAccountsPermission)
    && canReadPurchases(user);
}

function query(values: Record<string, string | number | boolean | undefined>): string {
  const params = new URLSearchParams();
  for (const [key, value] of Object.entries(values)) {
    if (value === undefined || value === '') {
      continue;
    }
    params.set(key, String(value));
  }
  return params.toString();
}

export const supplierAdvanceClient: SupplierAdvanceClient = {
  listSuppliers: (search, page) => apiRequest(`/api/finance/supplier-advances/suppliers?${query({ search, page, pageSize: 50 })}`, 'GET'),
  list: (selection) => apiRequest(`/api/finance/supplier-advances?${query({
    supplierId: selection.supplierId,
    purchaseId: selection.purchaseId,
    availableOnly: selection.availableOnly ? true : undefined,
    search: selection.search,
    page: selection.page ?? 1,
    pageSize: 50,
  })}`, 'GET'),
  read: (id, applicationPage = 1) => apiRequest(
    `/api/finance/supplier-advances/${id}?${query({ applicationPage, applicationPageSize: 50 })}`,
    'GET',
  ),
  record: (body, idempotencyKey) => apiRequest('/api/finance/supplier-advances', 'POST', { ...body, idempotencyKey }),
  resolve: (idempotencyKey) => apiRequest(`/api/finance/supplier-advances/recoveries/${idempotencyKey}`, 'GET'),
  apply: (body, idempotencyKey) => apiRequest('/api/finance/supplier-advance-applications', 'POST', { ...body, idempotencyKey }),
  resolveApplication: (idempotencyKey) => apiRequest(`/api/finance/supplier-advance-applications/recoveries/${idempotencyKey}`, 'GET'),
  release: (body, idempotencyKey) => apiRequest('/api/finance/supplier-advance-releases', 'POST', { ...body, idempotencyKey }),
  resolveRelease: (idempotencyKey) => apiRequest(`/api/finance/supplier-advance-releases/recoveries/${idempotencyKey}`, 'GET'),
  correct: (body, idempotencyKey) => apiRequest('/api/finance/supplier-advance-corrections', 'POST', { ...body, idempotencyKey }),
  resolveCorrection: (idempotencyKey) => apiRequest(`/api/finance/supplier-advance-corrections/recoveries/${idempotencyKey}`, 'GET'),
};

export const supplierRefundClient: SupplierRefundClient = {
  record: (body, idempotencyKey) => apiRequest('/api/finance/supplier-refunds', 'POST', { ...body, idempotencyKey }),
  resolve: (idempotencyKey) => apiRequest(`/api/finance/supplier-refunds/recoveries/${idempotencyKey}`, 'GET'),
  correct: (body, idempotencyKey) => apiRequest('/api/finance/supplier-refund-corrections', 'POST', { ...body, idempotencyKey }),
  resolveCorrection: (idempotencyKey) => apiRequest(`/api/finance/supplier-refund-corrections/recoveries/${idempotencyKey}`, 'GET'),
};
