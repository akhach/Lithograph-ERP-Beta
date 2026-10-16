import { ApiRequestError } from '../api/client';

export type CorrectionFailureKind = 'rejected' | 'uncertain' | 'reused';

export const uncertainCorrectionMessage =
  'This correction may still be saving. Retry the original correction before changing it. A new correction was not sent.';

export const correctionNotRecordedMessage =
  'This correction was not recorded. Retry the original correction. A new correction was not sent.';

export const reusedMissingMessage =
  'This correction key was already used. The correction was not found. Check again. A new correction was not sent.';

export const reusedUncheckedMessage =
  'The correction could not be checked. Check again with the original correction. A new correction was not sent.';

export const uncertainUncheckedMessage =
  'The correction could not be checked. Check again, or retry the original correction. A new correction was not sent.';

export const checkCorrectionLabel = 'Check whether the correction was recorded';

export const savingCorrectionLabel = 'Recording the correction…';

export function classifyCorrectionFailure(error: unknown): CorrectionFailureKind {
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
