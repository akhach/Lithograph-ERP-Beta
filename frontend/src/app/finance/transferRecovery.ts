import { ApiRequestError } from '../api/client';

export type TransferFailureKind = 'rejected' | 'uncertain' | 'reused';

export const uncertainTransferMessage =
  'This transfer may still be saving. Retry the original transfer before changing it. A new transfer was not sent.';

export const transferNotRecordedMessage =
  'This transfer was not recorded. Retry the original transfer. A new transfer was not sent.';

export const reusedMissingMessage =
  'This transfer key was already used. The transfer was not found. Check again. A new transfer was not sent.';

export const reusedUncheckedMessage =
  'The transfer could not be checked. Check again with the original transfer. A new transfer was not sent.';

export const uncertainUncheckedMessage =
  'The transfer could not be checked. Check again, or retry the original transfer. A new transfer was not sent.';

export const checkTransferLabel = 'Check whether the transfer was recorded';

export const savingTransferLabel = 'Recording the transfer…';

export function classifyTransferFailure(error: unknown): TransferFailureKind {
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
