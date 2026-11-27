import { apiRequest } from '../api/client';
import { viewAccountsPermission } from './accountClient';
import { viewCustomerMoneyPermission } from './receiptClient';
import { viewWorkPermission } from '../work/workClient';

export const recordCustomerRefundsPermission = 'finance.record_customer_refunds';

export type CustomerRefundOwnerKind = 'order' | 'project';

export type CustomerRefundFacts = {
  decisionId: string;
  authorizedAmount: string;
  paidAmount: string;
  remainingAmount: string;
  currency: string;
};

export type CustomerRefundResult = CustomerRefundFacts & {
  refundId: string;
  accountId: string;
  amount: string;
  businessOn: string;
  recorded: string;
};

export type CustomerRefundRequest = {
  decisionId: string;
  accountId: string;
  amount: string;
  businessOn: string;
};

export type CustomerRefundClient = {
  read: (ownerKind: CustomerRefundOwnerKind, ownerId: string) => Promise<CustomerRefundFacts>;
  record: (body: CustomerRefundRequest & { idempotencyKey: string }) => Promise<CustomerRefundResult>;
  resolve: (idempotencyKey: string) => Promise<CustomerRefundResult>;
};

export function canRecordCustomerRefund(user: { permissions: string[] }): boolean {
  return user.permissions.includes(recordCustomerRefundsPermission)
    && user.permissions.includes(viewAccountsPermission)
    && user.permissions.includes(viewCustomerMoneyPermission)
    && user.permissions.includes(viewWorkPermission);
}

export const customerRefundClient: CustomerRefundClient = {
  read: (ownerKind, ownerId) => apiRequest(
    ownerKind === 'project'
      ? `/api/finance/customer-refunds/projects/${ownerId}`
      : `/api/finance/customer-refunds/orders/${ownerId}`,
    'GET',
  ),
  record: (body) => apiRequest('/api/finance/customer-refunds', 'POST', body),
  resolve: (idempotencyKey) => apiRequest(`/api/finance/customer-refunds/recoveries/${idempotencyKey}`, 'GET'),
};
