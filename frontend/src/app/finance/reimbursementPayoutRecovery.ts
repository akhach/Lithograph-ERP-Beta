import { ApiRequestError } from '../api/client';

export const recordReimbursementPayoutLabel = 'Record reimbursement already paid';
export const checkReimbursementPayoutLabel = 'Check whether the payout was recorded.';
export const retryReimbursementPayoutLabel = 'Retry payout';
export const refreshReimbursementPayoutFiguresLabel = 'Refresh payout figures';
export const recordAnotherReimbursementPayoutLabel = 'Record another reimbursement payout';

export const reimbursementPayoutMeaning =
  'This records a reimbursement payment already made to an employee. It does not instruct a bank to send money.';

export const reimbursementPayoutNotice =
  'Synthetic testing only. Use this form to record a payout already made. An eligible Director can correct a bookkeeping mistake separately. Money actually returned by an employee is not a correction.';

export const reimbursementPayoutLockedMessage =
  'This reimbursement payout is still unresolved. Stay here until it is confirmed.';

export const uncertainReimbursementPayoutMessage =
  'This payout may still be finishing. Check whether the payout was recorded before changing it. A second payout was not sent.';

export const reusedReimbursementPayoutMessage =
  'This payout key was already used for a different request. Check again. A new payout was not sent.';

export const reimbursementPayoutNotRecordedMessage =
  'No receipt was found yet. Check again or retry the same request.';

export const reimbursementPayoutFiguresUnreadableMessage =
  'Payout recorded; current reimbursement figures could not be refreshed.';

export const reimbursementPayoutForbiddenMessage =
  'You do not have permission to record reimbursement payouts.';

export const reimbursementPayoutDraftMessage =
  'Choose an approved reimbursement and an account, then enter a positive whole AMD amount and a business date.';

export type ReimbursementPayoutFailureKind = 'rejected' | 'uncertain' | 'reused' | 'forbidden';

export function classifyReimbursementPayoutFailure(error: unknown): ReimbursementPayoutFailureKind {
  if (!(error instanceof ApiRequestError)) {
    return 'uncertain';
  }
  if (error.status === 403) {
    return 'forbidden';
  }
  if (error.status === 422 && error.code === 'IDEMPOTENCY_KEY_REUSED') {
    return 'reused';
  }
  if (error.code === 'IDEMPOTENCY_IN_PROGRESS' || error.status === 0 || error.status === 408 || error.status >= 500) {
    return 'uncertain';
  }
  if (error.status === 400 || error.status === 404 || error.status === 422) {
    return 'rejected';
  }
  return 'uncertain';
}
