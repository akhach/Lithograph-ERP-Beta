import { ApiRequestError } from '../api/client';

export const recordCustomerRefundLabel = 'Record customer refund';

export const checkCustomerRefundLabel = 'Check whether the refund was recorded.';

export const refreshCustomerRefundFiguresLabel = 'Refresh the payout figures.';

export const customerRefundMeaning =
  'This records money already paid back. It does not instruct a bank to send money.';

export const customerRefundLockedMessage =
  'This customer refund is still unresolved. Stay here until it is confirmed.';

export const uncertainCustomerRefundMessage =
  'This refund may still be finishing. Check the original request before changing it. A second refund was not sent.';

export const customerRefundNotConfirmedMessage =
  'This refund could not yet be confirmed. Check again with the original request. A new refund was not sent.';

export const reusedCustomerRefundMessage =
  'This refund key was already used for a different request. Check again. A new refund was not sent.';

export const customerRefundFiguresChangedMessage =
  'The payout figures changed. Review the amount still to refund before recording. The refund was not sent.';

export const customerRefundFiguresUnreadableMessage =
  'Refund recorded; current payout figures could not be refreshed.';

export const customerRefundDraftMessage =
  'Choose an AMD account, enter a positive whole AMD amount, and enter the business date.';

export type CustomerRefundFailureKind = 'rejected' | 'uncertain' | 'reused';

export function classifyCustomerRefundFailure(error: unknown): CustomerRefundFailureKind {
  if (!(error instanceof ApiRequestError)) {
    return 'uncertain';
  }
  if (error.status === 403 || error.code === 'IDEMPOTENCY_IN_PROGRESS' || error.status === 0 || error.status === 408 || error.status >= 500) {
    return 'uncertain';
  }
  if (error.status === 422 && error.code === 'IDEMPOTENCY_KEY_REUSED') {
    return 'reused';
  }
  return 'rejected';
}
