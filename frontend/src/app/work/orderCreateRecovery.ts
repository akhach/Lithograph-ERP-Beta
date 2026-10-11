import { ApiRequestError } from '../api/client';

export type CreateFailureKind = 'rejected' | 'uncertain' | 'reused';

export const uncertainCreateMessage =
  'The order may still be saving. Retry the original save before sending any later edits. A second order will not be created.';

export const reusedUnresolvedMessage =
  'The saved order could not be found. Recovery did not succeed.';

export const reusedForbiddenMessage =
  'The saved order cannot be opened with your current access. Recovery did not succeed.';

export const reusedUncheckedMessage =
  'The saved order could not be checked. Recovery did not succeed.';

export function reusedResolvedMessage(referenceNumber: string) {
  return `This key already saved ${referenceNumber}. Changes still on this draft were not saved onto that order.`;
}

export const recoveredEditMessage =
  'This order was created from the original save. Edits made after that save are still in this draft and are not saved yet.';

export const recoveredClientMessage = ' A later client or project change was not applied.';

const createNoticePrefix = 'order-create-notice:';

export function classifyCreateFailure(error: unknown): CreateFailureKind {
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

export function writeCreateNotice(orderId: string, message: string) {
  sessionStorage.setItem(createNoticePrefix + orderId, message);
}

export function takeCreateNotice(orderId: string): string | null {
  const message = sessionStorage.getItem(createNoticePrefix + orderId);
  if (message) {
    sessionStorage.removeItem(createNoticePrefix + orderId);
  }
  return message;
}
