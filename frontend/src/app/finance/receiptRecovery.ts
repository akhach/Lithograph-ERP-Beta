import { ApiRequestError } from '../api/client';

export type ReceiptFailureKind = 'rejected' | 'uncertain' | 'reused';

export const uncertainReceiptMessage =
  'This receipt may still be saving. Retry the original receipt before changing it. A new receipt was not sent.';

export const receiptNotRecordedMessage =
  'This receipt was not recorded. Retry the original receipt. A new receipt was not sent.';

export const reusedReceiptMissingMessage =
  'This receipt key was already used. The receipt was not found. Check again. A new receipt was not sent.';

export const reusedReceiptUncheckedMessage =
  'The receipt could not be checked. Check again with the original receipt. A new receipt was not sent.';

export const uncertainReceiptUncheckedMessage =
  'The receipt could not be checked. Check again, or retry the original receipt. A new receipt was not sent.';

export const checkReceiptLabel = 'Check whether the receipt was recorded';

export const savingReceiptLabel = 'Recording the receipt…';

export const uncertainReceiptCorrectionMessage =
  'This correction may still be saving. Retry the original correction before changing it. A new correction was not sent.';

export const checkReceiptCorrectionLabel = 'Check whether the correction was recorded';

export const savingReceiptCorrectionLabel = 'Recording the correction…';

export function classifyReceiptFailure(error: unknown): ReceiptFailureKind {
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
