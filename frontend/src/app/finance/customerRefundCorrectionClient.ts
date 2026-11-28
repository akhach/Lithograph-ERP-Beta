import { apiRequest } from '../api/client';
import { viewAccountsPermission } from './accountClient';
import { viewCustomerMoneyPermission } from './receiptClient';
import { viewWorkPermission } from '../work/workClient';
import type { CustomerRefundOwnerKind } from './customerRefundClient';

export type CustomerRefundCorrectionEntry = {
  refundId: string;
  targetRefundId: string | null;
  targetCorrectionId: string | null;
  voided: boolean;
  accountId: string | null;
  accountName: string | null;
  amount: string | null;
  businessOn: string | null;
};

export type CustomerRefundCorrectionList = {
  decisionId: string;
  authorizedAmount: string;
  paidAmount: string;
  remainingAmount: string;
  currency: string;
  entries: CustomerRefundCorrectionEntry[];
};

export type CustomerRefundCorrectionResult = {
  id: string;
  action: 'void' | 'replace';
  targetRefundId: string | null;
  targetCorrectionId: string | null;
  refundId: string;
  decisionId: string;
  reason: string;
  declaration: string;
  recordedAt: string;
  accountId: string | null;
  amount: string | null;
  businessOn: string | null;
  authorizedAmount: string;
  paidAmount: string;
  remainingAmount: string;
};

export type CustomerRefundCorrectionRequest = {
  targetRefundId?: string;
  targetCorrectionId?: string;
  action: 'void' | 'replace';
  accountId?: string;
  amount?: string;
  businessOn?: string;
  reason: string;
  correctionDeclared: true;
};

export type CustomerRefundCorrectionClient = {
  read: (ownerKind: CustomerRefundOwnerKind, ownerId: string) => Promise<CustomerRefundCorrectionList>;
  correct: (body: CustomerRefundCorrectionRequest & { idempotencyKey: string }) => Promise<CustomerRefundCorrectionResult>;
  resolve: (idempotencyKey: string) => Promise<CustomerRefundCorrectionResult>;
};

export function canCorrectCustomerRefund(user: { roles: string[]; permissions: string[] }): boolean {
  return user.roles.includes('Director')
    && user.permissions.includes(viewAccountsPermission)
    && user.permissions.includes(viewCustomerMoneyPermission)
    && user.permissions.includes(viewWorkPermission);
}

export const customerRefundCorrectionClient: CustomerRefundCorrectionClient = {
  read: (ownerKind, ownerId) => apiRequest(
    ownerKind === 'project'
      ? `/api/finance/customer-refund-corrections/projects/${ownerId}`
      : `/api/finance/customer-refund-corrections/orders/${ownerId}`,
    'GET',
  ),
  correct: (body) => apiRequest('/api/finance/customer-refund-corrections', 'POST', body),
  resolve: (idempotencyKey) => apiRequest(`/api/finance/customer-refund-corrections/recoveries/${idempotencyKey}`, 'GET'),
};
