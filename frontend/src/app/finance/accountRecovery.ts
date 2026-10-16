import { ApiRequestError } from '../api/client';

export type AccountFailureKind = 'rejected' | 'uncertain' | 'reused';

export const uncertainAccountMessage =
  'This account may still be saving. Retry the original save before changing it. A new account was not sent.';

export const accountNotRecordedMessage =
  'This account was not recorded. Retry the original save. A new account was not sent.';

export const reusedMissingMessage =
  'This account key was already used. The account was not found. Check again. A new account was not sent.';

export const reusedUncheckedMessage =
  'The account could not be checked. Check again with the original save. A new account was not sent.';

export const uncertainUncheckedMessage =
  'The account could not be checked. Check again, or retry the original save. A new account was not sent.';

export const checkAccountLabel = 'Check whether the account was recorded';

export const savingAccountLabel = 'Creating the account…';

export function classifyAccountFailure(error: unknown): AccountFailureKind {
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
