import { ApiRequestError } from '../api/client';

export const approvingPriceLabel = 'Approving the price…';

export const retryPriceLabel = 'Retry the original approval';

export const checkPriceLabel = 'Check whether the price was approved';

export const uncertainPriceMessage =
  'This price approval may still be finishing. Retry the original approval before changing it. A second approval was not sent.';

export const priceNotApprovedMessage =
  'This price was not approved. Retry the original approval. A new approval was not sent.';

export const reusedPriceMissingMessage =
  'This approval key was already used. The approved price was not found for this record. Check again. A new approval was not sent.';

export const reusedPriceUncheckedMessage =
  'The approved price could not be checked. Check again with the original approval. A new approval was not sent.';

export const uncertainPriceUncheckedMessage =
  'The approved price could not be checked. Check again, or retry the original approval. A new approval was not sent.';

export const priceLockedMessage =
  'This price approval is still unresolved. Stay on this page until it is confirmed.';

export type PriceFailureKind = 'rejected' | 'uncertain' | 'reused';

export function classifyPriceFailure(error: unknown): PriceFailureKind {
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
