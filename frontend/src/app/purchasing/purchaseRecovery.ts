import { ApiRequestError } from '../api/client';

export type PurchaseFailureKind = 'rejected' | 'uncertain' | 'reused';

export const uncertainPurchaseMessage =
  'This purchase may still be saving. Retry the original save before changing it. This records a purchase and a supplier payable. It does not record a payment.';

export const uncertainPaidPurchaseMessage =
  'This purchase may still be saving. Check the original save before changing it. The purchase and its payment are saved together.';

export const purchaseRecordedRefreshMessage =
  'Purchase recorded; purchase details could not be refreshed.';

export const purchaseLockedMessage =
  'This purchase is still unresolved. Stay on this page until it is confirmed.';

export const purchaseRefreshLockedMessage =
  'Purchase recorded; purchase details could not be refreshed. Stay on this page until they refresh.';

export const purchaseNotRecordedMessage =
  'This purchase was not recorded. Retry the original save. A new purchase was not sent.';

export const purchasePermissionHeldMessage =
  'This purchase could not be checked with the current permissions. Check again. A new purchase was not sent.';

export const purchaseStillUnconfirmedMessage =
  'The purchase could not be checked. Check again. A new purchase was not sent.';

export const reusedMissingMessage =
  'This purchase key was already used. The purchase was not found. Check again. A new purchase was not sent.';

export const reusedUncheckedMessage =
  'The purchase could not be checked. Check again with the original save. A new purchase was not sent.';

export const uncertainUncheckedMessage =
  'The purchase could not be checked. Check again, or retry the original save. A new purchase was not sent.';

export const checkPurchaseLabel = 'Check whether the purchase was recorded';

export const savingPurchaseLabel = 'Saving the purchase…';

export const uncertainAllocationMessage =
  'These allocations may still be saving. Retry the original save before changing them. This allocates cost. It does not change the purchase, the supplier payable, or a payment.';

export const allocationNotSavedMessage =
  'These allocations were not saved. Retry the original save. A new allocation save was not sent.';

export const allocationReusedMissingMessage =
  'This allocation key was already used. The allocation was not found. Check again. A new allocation save was not sent.';

export const allocationReusedUncheckedMessage =
  'The allocations could not be checked. Check again with the original save. A new allocation save was not sent.';

export const allocationUncheckedMessage =
  'The allocations could not be checked. Check again, or retry the original save. A new allocation save was not sent.';

export const checkAllocationLabel = 'Check whether the allocations were saved';

export const savingAllocationLabel = 'Saving the allocations…';

export const uncertainCorrectionMessage =
  'This correction may still be saving. Retry the original correction before changing it. This records a correction. It does not record a payment.';

export const correctionNotSavedMessage =
  'This correction was not saved. Retry the original correction. A new correction was not sent.';

export const correctionReusedMissingMessage =
  'This correction key was already used. The correction was not found. Check again. A new correction was not sent.';

export const correctionReusedUncheckedMessage =
  'The correction could not be checked. Check again with the original correction. A new correction was not sent.';

export const correctionUncheckedMessage =
  'The correction could not be checked. Check again, or retry the original correction. A new correction was not sent.';

export const checkCorrectionLabel = 'Check whether the correction was saved';

export const savingCorrectionLabel = 'Saving the correction…';

export const uncertainPriceMessage =
  'This supplier price may still be saving. Retry the original save before changing it. This records a supplier price. It does not change the purchase, the supplier payable, allocations, or a payment.';

export const priceNotSavedMessage =
  'This supplier price was not saved. Retry the original save. A new supplier price was not sent.';

export const priceReusedMissingMessage =
  'This supplier price key was already used. The supplier price was not found. Check again. A new supplier price was not sent.';

export const priceReusedUncheckedMessage =
  'The supplier price could not be checked. Check again with the original save. A new supplier price was not sent.';

export const priceUncheckedMessage =
  'The supplier price could not be checked. Check again, or retry the original save. A new supplier price was not sent.';

export const checkPriceLabel = 'Check whether the supplier price was saved';

export const savingPriceLabel = 'Saving the supplier price…';

export function classifyPurchaseFailure(error: unknown): PurchaseFailureKind {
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
