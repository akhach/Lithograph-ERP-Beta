import { apiRequest } from '../api/client';

export const viewCustomerMoneyPermission = 'finance.view_customer_money';
export const recordCustomerReceiptsPermission = 'finance.record_customer_receipts';
export const allocateCustomerReceiptsPermission = 'finance.allocate_customer_receipts';

export const receiptDeclaration = 'The money was received into this account on this date.';

export const receiptCorrectionDeclaration =
  'This corrects a recording mistake. It does not mean the money moved again.';

export type ReceiptCustomer = {
  kind: 'company' | 'contact';
  id: string;
  name: string;
  isActive: boolean;
};

export type ReceiptChainEntry = {
  receiptId: string;
  accountId: string | null;
  accountName: string | null;
  amount: string | null;
  businessOn: string | null;
  state: 'current' | 'superseded' | 'voided';
  correctionId: string | null;
  action: 'void' | 'replace' | null;
};

export type CustomerReceipt = {
  id: string;
  accountId: string | null;
  accountName: string | null;
  customerKind: 'company' | 'contact' | null;
  customerId: string | null;
  customerName: string | null;
  customerIsActive: boolean | null;
  amount: string | null;
  currency: string | null;
  businessOn: string | null;
  note: string | null;
  effect: 'Unapplied' | 'Allocated' | 'Superseded' | 'Voided' | 'Customer receipt' | null;
  unappliedAmount: string | null;
  declaration: string | null;
  isCurrent: boolean | null;
  state: 'current' | 'superseded' | 'voided' | null;
  postingSequence: number | null;
  recordedAt: string | null;
  chain: ReceiptChainEntry[] | null;
  allocatedAmount?: string | null;
  allocationVersion?: number | null;
};

export type ReceiptList = {
  receipts: CustomerReceipt[];
  page: number;
  pageSize: number;
  totalCount: number;
};

export type ReceiptCustomerList = {
  customers: ReceiptCustomer[];
  page: number;
  pageSize: number;
  totalCount: number;
};

export type ReceiptDraft = {
  accountId: string;
  customerKind: 'company' | 'contact';
  customerId: string;
  amount: string;
  currency: string;
  businessOn: string;
  note: string | null;
  receiptDeclared: boolean;
  allocations?: { obligationId: string; amount: string }[];
};

export type EligibleObligation = {
  obligationId: string;
  document?: { kind: 'order' | 'project' | 'customerDebt'; reference: string; title?: string | null } | null;
  obligationAmount: string;
  allocatedAmount: string;
  remainingAmount: string;
  allocatedHere: string;
  cancellationTreatment: string;
  canAllocate: boolean;
};

export type ReceiptCorrection = {
  id: string;
  targetReceiptId: string;
  action: 'void' | 'replace';
  reason: string | null;
  declaration: string;
  replacementReceiptId: string | null;
  replacementAccountId: string | null;
  replacementAccountName: string | null;
  replacementCustomerKind: 'company' | 'contact' | null;
  replacementCustomerId: string | null;
  replacementCustomerName: string | null;
  replacementAmount: string | null;
  replacementBusinessOn: string | null;
  replacementNote: string | null;
  recordedAt: string;
};

export type ReceiptCorrectionDraft = {
  targetReceiptId: string;
  action: 'void' | 'replace';
  accountId: string | null;
  customerKind: 'company' | 'contact' | null;
  customerId: string | null;
  amount: string | null;
  businessOn: string | null;
  note: string | null;
  reason: string;
  correctionDeclared: boolean;
  outstandingConfirmed?: boolean;
};

export type ReceiptsClient = {
  list: (page: number, search: string) => Promise<ReceiptList>;
  read: (id: string) => Promise<CustomerReceipt>;
  create: (draft: ReceiptDraft, idempotencyKey: string) => Promise<CustomerReceipt>;
  resolve: (idempotencyKey: string) => Promise<CustomerReceipt>;
  searchCustomers: (search: string) => Promise<ReceiptCustomerList>;
  obligations: (receiptId: string) => Promise<EligibleObligation[]>;
  customerObligations: (kind: 'company' | 'contact', customerId: string) => Promise<EligibleObligation[]>;
  allocate: (receiptId: string, action: 'allocate' | 'release', obligationId: string, amount: string, idempotencyKey: string) => Promise<CustomerReceipt>;
  resolveAllocation: (idempotencyKey: string) => Promise<CustomerReceipt>;
  correct: (draft: ReceiptCorrectionDraft, idempotencyKey: string) => Promise<ReceiptCorrection>;
  resolveCorrection: (idempotencyKey: string) => Promise<ReceiptCorrection>;
};

export const receiptsClient: ReceiptsClient = {
  list: (page, search) => apiRequest<ReceiptList>(`/api/finance/receipts?page=${page}&pageSize=50&search=${encodeURIComponent(search)}`, 'GET'),
  read: (id) => apiRequest<CustomerReceipt>(`/api/finance/receipts/${id}`, 'GET'),
  create: (draft, idempotencyKey) => apiRequest<CustomerReceipt>(
    draft.allocations && draft.allocations.length > 0 ? '/api/finance/receipts/with-allocations' : '/api/finance/receipts',
    'POST',
    { idempotencyKey, ...draft },
  ),
  resolve: (idempotencyKey) => apiRequest<CustomerReceipt>(`/api/finance/receipts/recoveries/${idempotencyKey}`, 'GET'),
  searchCustomers: (search) => apiRequest<ReceiptCustomerList>(`/api/finance/receipts/customers?page=1&pageSize=50&search=${encodeURIComponent(search)}`, 'GET'),
  obligations: async (receiptId) => {
    const result = await apiRequest<{ obligations: EligibleObligation[] }>(`/api/finance/receipts/obligations?receiptId=${receiptId}`, 'GET');
    return result.obligations;
  },
  customerObligations: async (kind, customerId) => {
    const result = await apiRequest<{ obligations: EligibleObligation[] }>(
      `/api/finance/receipts/obligations?customerKind=${kind}&customerId=${customerId}`,
      'GET',
    );
    return result.obligations;
  },
  allocate: (receiptId, action, obligationId, amount, idempotencyKey) => apiRequest<CustomerReceipt>('/api/finance/receipt-allocations', 'POST', {
    idempotencyKey,
    receiptId,
    action,
    lines: [{ obligationId, amount }],
  }),
  resolveAllocation: (idempotencyKey) => apiRequest<CustomerReceipt>(`/api/finance/receipt-allocations/recoveries/${idempotencyKey}`, 'GET'),
  correct: (draft, idempotencyKey) => apiRequest<ReceiptCorrection>('/api/finance/receipt-corrections', 'POST', { idempotencyKey, ...draft }),
  resolveCorrection: (idempotencyKey) => apiRequest<ReceiptCorrection>(`/api/finance/receipt-corrections/recoveries/${idempotencyKey}`, 'GET'),
};
