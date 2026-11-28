import { ApiRequestError } from '../api/client';

export const correctCustomerRefundLabel = 'Correct a recorded customer refund';

export const checkCustomerRefundCorrectionLabel = 'Check whether the correction was recorded.';

export const refreshCustomerRefundCorrectionLabel = 'Refresh the payout figures.';

export const customerRefundCorrectionDeclaration =
  'This corrects a recording mistake. It does not mean the money moved again.';

export const customerRefundCorrectionLockedMessage =
  'This customer-refund correction is still unresolved. Stay here until it is confirmed.';

export const uncertainCustomerRefundCorrectionMessage =
  'This correction may still be finishing. Check the original request before changing it. A second correction was not sent.';

export const customerRefundCorrectionNotConfirmedMessage =
  'This correction could not yet be confirmed. Check again with the original request. A new correction was not sent.';

export const reusedCustomerRefundCorrectionMessage =
  'This correction key was already used for a different request. Check again. A new correction was not sent.';

export const customerRefundCorrectionChangedMessage =
  'This payout was corrected by someone else. The current record is shown below. The previous correction was not sent.';

export const customerRefundCorrectionUnreadableMessage =
  'Correction recorded; current payout figures could not be refreshed.';

export const customerRefundCorrectionDraftMessage =
  'Choose void or replace. A replacement needs one AMD account, a positive whole AMD amount, and a business date.';

export const customerRefundCorrectionReasonMessage =
  'Enter a reason of 1 to 500 characters.';

export const customerRefundCorrectionConfirmMessage =
  'Confirm that this corrects a recording mistake and does not mean the money moved again.';

export const customerRefundCorrectionUncheckedMessage =
  'The payout list could not be checked. The correction was not sent.';

export type CustomerRefundCorrectionFailureKind = 'rejected' | 'uncertain' | 'reused';

export function classifyCustomerRefundCorrectionFailure(error: unknown): CustomerRefundCorrectionFailureKind {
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
