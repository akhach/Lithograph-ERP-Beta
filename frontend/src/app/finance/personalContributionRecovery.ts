import { ApiRequestError } from '../api/client';

export const confirmPersonalPaymentLabel = "Confirm employee's personal payment";

export const confirmPersonalPaymentMeaning =
  'This confirms the employee already paid the supplier personally. The company will owe the employee this amount. No company money moves.';

export const personalContributionNotice = 'A mistaken entry cannot yet be corrected.';

export const checkPersonalContributionLabel = 'Check whether the personal payment was recorded.';

export const uncertainPersonalContributionMessage =
  'This personal payment may still be finishing. Check the original personal payment before changing it. A second personal payment was not sent.';

export const personalContributionNotRecordedMessage =
  "We couldn't confirm whether the personal payment was recorded.";

export const reusedPersonalContributionMessage =
  'This personal payment key was already used for a different request. Check again. A new personal payment was not sent.';

export const personalContributionRefreshMessage =
  'Personal payment recorded; purchase details could not be refreshed.';

export const personalContributionLockedMessage =
  "This personal payment is still unresolved. Stay on this purchase until it is confirmed.";

export type PersonalContributionFailureKind = 'rejected' | 'uncertain' | 'reused' | 'recoverable';

export function classifyPersonalContributionFailure(error: unknown): PersonalContributionFailureKind {
  if (!(error instanceof ApiRequestError)) {
    return 'uncertain';
  }
  if (error.code === 'IDEMPOTENCY_IN_PROGRESS' || error.status === 0 || error.status === 408 || error.status >= 500) {
    return 'uncertain';
  }
  if (error.status === 422 && error.code === 'IDEMPOTENCY_KEY_REUSED') {
    return 'reused';
  }
  if (error.status === 403 || error.status === 404) {
    return 'recoverable';
  }
  return 'rejected';
}
