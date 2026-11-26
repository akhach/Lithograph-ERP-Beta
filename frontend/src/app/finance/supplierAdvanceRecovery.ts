import { ApiRequestError } from '../api/client';

export const supplierDepositMeaning =
  'This records a supplier deposit that has already been paid. It does not create a purchase and it does not instruct a bank to send money.';

export const recordSupplierDepositLabel = 'Record supplier deposit';

export const checkSupplierDepositLabel = 'Check whether the deposit was recorded.';

export const uncertainSupplierDepositMessage =
  'This deposit may still be finishing. Check the original deposit before changing it. A second deposit was not sent.';

export const supplierDepositNotRecordedMessage =
  'This deposit was not recorded. Check again with the original deposit. A new deposit was not sent.';

export const reusedSupplierDepositMessage =
  'This deposit key was already used for a different request. Check again. A new deposit was not sent.';

export const supplierDepositRefreshMessage =
  'Deposit recorded; its details could not be refreshed.';

export const supplierDepositLockedMessage =
  'This supplier deposit is still unresolved. Stay here until it is confirmed.';

export const applySupplierAdvanceMeaning =
  'This applies an existing supplier advance to this purchase. No cash moves and no payment is sent.';

export const applySupplierAdvanceLabel = 'Apply supplier advance';

export const checkSupplierAdvanceApplicationLabel = 'Check whether the application was recorded.';

export const uncertainSupplierAdvanceApplicationMessage =
  'This application may still be finishing. Check the original application before changing it. A second application was not sent.';

export const supplierAdvanceApplicationNotRecordedMessage =
  'This application was not recorded. Check again with the original application. A new application was not sent.';

export const reusedSupplierAdvanceApplicationMessage =
  'This application key was already used for a different request. Check again. A new application was not sent.';

export const supplierAdvanceApplicationRefreshMessage =
  'Application recorded; purchase details could not be refreshed.';

export const supplierAdvanceApplicationLockedMessage =
  'This supplier-advance application is still unresolved. Stay on this purchase until it is confirmed.';

export const releaseSupplierAdvanceMeaning =
  'This releases part of one application. No cash moves and no payment is sent.';

export const postSupplierAdvanceReleaseLabel = 'Post this release';

export const checkSupplierAdvanceReleaseLabel = 'Check whether the release was recorded.';

export const uncertainSupplierAdvanceReleaseMessage =
  'This release may still be finishing. Check the original release before changing it. A second release was not sent.';

export const supplierAdvanceReleaseNotRecordedMessage =
  'This release was not recorded. Check again with the original release. A new release was not sent.';

export const reusedSupplierAdvanceReleaseMessage =
  'This release key was already used for a different request. Check again. A new release was not sent.';

export const supplierAdvanceReleaseRefreshMessage =
  'Release recorded; purchase details could not be refreshed.';

export const supplierAdvanceReleaseLockedMessage =
  'This supplier-advance release is still unresolved. Stay on this purchase until it is confirmed.';

export const supplierAdvanceCorrectionMeaning =
  'This correction does not mean the money moved again. A supplier refund is not this action.';

export const postSupplierAdvanceCorrectionLabel = 'Post this correction';

export const checkSupplierAdvanceCorrectionLabel = 'Check the original correction';

export const uncertainSupplierAdvanceCorrectionMessage =
  'This correction may still be saving. Check the original correction before changing it. A second correction was not sent.';

export const supplierAdvanceCorrectionNotSavedMessage =
  'This correction was not saved. Check again with the original correction. A new correction was not sent.';

export const reusedSupplierAdvanceCorrectionMessage =
  'This correction key was already used for a different request. Check again. A new correction was not sent.';

export const supplierAdvanceCorrectionRefreshMessage =
  'Correction recorded; the deposit details could not be refreshed.';

export const supplierAdvanceCorrectionLockedMessage =
  'This supplier-advance correction is still unresolved. Stay here until it is confirmed.';

export const refreshSupplierDepositLabel = 'Refresh supplier deposit';

export const supplierRefundMeaning =
  'This records money the supplier has already sent back. It does not change what the purchase still owes, does not create a purchase, and does not instruct a bank to send money.';

export const recordSupplierRefundLabel = 'Record supplier refund';

export const checkSupplierRefundLabel = 'Check whether the refund was recorded.';

export const uncertainSupplierRefundMessage =
  'This refund may still be finishing. Check the original refund before changing it. A second refund was not sent.';

export const supplierRefundNotRecordedMessage =
  'This refund could not yet be confirmed. Check again with the original refund. A new refund was not sent.';

export const reusedSupplierRefundMessage =
  'This refund key was already used for a different request. Check again. A new refund was not sent.';

export const supplierRefundRefreshMessage =
  'Refund recorded; its details could not be refreshed.';

export const supplierRefundLockedMessage =
  'This supplier refund is still unresolved. Stay here until it is confirmed.';

export const postSupplierRefundCorrectionLabel = 'Post this refund correction';

export const checkSupplierRefundCorrectionLabel = 'Check the original refund correction';

export const uncertainSupplierRefundCorrectionMessage =
  'This refund correction may still be saving. Check the original correction before changing it. A second correction was not sent.';

export const supplierRefundCorrectionNotSavedMessage =
  'This refund correction could not yet be confirmed. Check again with the original correction. A new correction was not sent.';

export const reusedSupplierRefundCorrectionMessage =
  'This refund correction key was already used for a different request. Check again. A new correction was not sent.';

export const supplierRefundCorrectionRefreshMessage =
  'Refund correction recorded; the deposit details could not be refreshed.';

export const supplierRefundCorrectionLockedMessage =
  'This supplier-refund correction is still unresolved. Stay here until it is confirmed.';

export type SupplierAdvanceFailureKind = 'rejected' | 'uncertain' | 'reused' | 'recoverable';

export function classifySupplierAdvanceFailure(error: unknown): SupplierAdvanceFailureKind {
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
