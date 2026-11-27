import { apiRequest } from '../api/client';
import { viewWorkPermission } from './workClient';
import { viewCustomerMoneyPermission } from '../finance/receiptClient';

export type CancellationOwnerKind = 'order' | 'project';

export type CancellationDecisionPreview = {
  ownerKind: CancellationOwnerKind;
  ownerId: string;
  retainedAmount: string;
  receivableBefore: string;
  allocatedAmount: string;
  adjustment: string;
  refundDue: string;
  noMovement: string;
  notCredit: string;
  confirmation: string;
};

export type CancellationDecisionResult = {
  decisionId: string;
  ownerKind: CancellationOwnerKind;
  ownerId: string;
  retainedAmount: string;
  receivableBefore: string;
  allocatedAmount: string;
  adjustment: string;
  refundDue: string;
};

export type CancellationDecisionRecord = {
  decisionId: string;
  ownerKind: CancellationOwnerKind;
  ownerId: string;
  retainedAmount: string;
  receivableBefore: string;
  allocatedBefore: string;
  refundDue: string;
  paidAmount: string;
  remainingAmount: string;
  currentRemaining: string;
  notPaid: string;
};

export type CancellationDecisionRequest = {
  ownerKind: CancellationOwnerKind;
  ownerId: string;
  retainedAmount: string;
  confirmation: string;
};

export type CancellationDecisionClient = {
  preview: (body: { ownerKind: CancellationOwnerKind; ownerId: string; retainedAmount: string }) => Promise<CancellationDecisionPreview>;
  decide: (body: CancellationDecisionRequest & { idempotencyKey: string }) => Promise<CancellationDecisionResult>;
  resolve: (idempotencyKey: string) => Promise<CancellationDecisionResult>;
  read: (ownerKind: CancellationOwnerKind, ownerId: string) => Promise<CancellationDecisionRecord>;
};

export function canUseCancellationDecision(user: { roles: string[]; permissions: string[] }): boolean {
  return user.roles.includes('Director')
    && user.permissions.includes(viewWorkPermission)
    && user.permissions.includes(viewCustomerMoneyPermission);
}

export const cancellationDecisionClient: CancellationDecisionClient = {
  preview: (body) => apiRequest('/api/finance/cancellation-decisions/preview', 'POST', body),
  decide: (body) => apiRequest('/api/finance/cancellation-decisions', 'POST', body),
  resolve: (idempotencyKey) => apiRequest(`/api/finance/cancellation-decisions/recoveries/${idempotencyKey}`, 'GET'),
  read: (ownerKind, ownerId) => apiRequest(
    ownerKind === 'project'
      ? `/api/finance/cancellation-decisions/projects/${ownerId}`
      : `/api/finance/cancellation-decisions/orders/${ownerId}`,
    'GET',
  ),
};
