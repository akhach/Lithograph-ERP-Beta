import { ApiRequestError } from '../api/client';

export const retainChargeLabel = 'Cancellation charge to retain (AMD).';

export const previewDecisionLabel = 'Preview';

export const confirmDecisionLabel = 'Confirm';

export const checkDecisionLabel = 'Check whether the decision was recorded.';

export const decisionDoesNotPayMessage = 'Confirming this decision does not pay the refund.';

export const decisionNotPaidMessage = 'This refund has not been paid.';

export const noRefundAuthorizedMessage = 'No refund was authorized.';

export const amountPaidBackLabel = 'Amount paid back';

export const amountStillToRefundLabel = 'Amount still to refund';

export const workRemainsCancelledMessage = 'The work remains Cancelled.';

export const uncertainDecisionMessage =
  'This cancellation decision may still be finishing. Check the original request before changing it. A second decision was not sent.';

export const decisionNotConfirmedMessage =
  'This decision could not yet be confirmed. Check again with the original request. A new decision was not sent.';

export const reusedDecisionMessage =
  'This decision key was already used for a different request. Check again. A new decision was not sent.';

export const decisionLockedMessage =
  'This cancellation decision is still unresolved. Stay here until it is confirmed.';

export const figuresChangedMessage = 'The figures changed. Preview this charge again.';

export const savedDecisionUnreadMessage = 'The saved decision could not be read.';

export const currentDebtUnreadMessage = 'Current customer debt could not be refreshed.';

export const payoutFiguresUnreadableMessage = 'Decision recorded; current payout figures could not be refreshed.';

export const refreshPayoutFiguresLabel = 'Refresh the payout figures.';

export type DecisionFailureKind = 'rejected' | 'uncertain' | 'reused';

export function classifyDecisionFailure(error: unknown): DecisionFailureKind {
  if (!(error instanceof ApiRequestError)) {
    return 'uncertain';
  }
  if (error.code === 'IDEMPOTENCY_IN_PROGRESS' || error.status === 0 || error.status === 408 || error.status >= 500) {
    return 'uncertain';
  }
  if (error.status === 422 && error.code === 'IDEMPOTENCY_KEY_REUSED') {
    return 'reused';
  }
  return 'rejected';
}

export function decisionDebt(retained: string, allocated: string): string {
  if (!/^\d+$/.test(retained) || !/^\d+$/.test(allocated)) {
    return '';
  }
  const left = BigInt(retained);
  const paid = BigInt(allocated);
  return (left > paid ? left - paid : 0n).toString();
}
