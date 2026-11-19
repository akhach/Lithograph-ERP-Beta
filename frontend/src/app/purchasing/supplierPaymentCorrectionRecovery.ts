import { ApiRequestError } from '../api/client';
import { viewAccountsPermission } from '../finance/accountClient';
import { recordPurchasesPermission, viewActualCostPermission } from './purchaseClient';

export const supplierPaymentCorrectionDeclaration =
  'This corrects a recording mistake. It does not mean the money moved again.';

export const supplierPaymentCorrectionMeaning =
  'This correction does not mean the money moved again. A supplier refund is not this action.';

export const postSupplierPaymentCorrectionLabel = 'Post this correction';

export const checkSupplierPaymentCorrectionLabel = 'Check the original correction';

export const uncertainSupplierPaymentCorrectionMessage =
  'This correction may still be saving. Check the original correction before changing it. A second correction was not sent.';

export const supplierPaymentCorrectionNotSavedMessage =
  'This correction was not saved. Check again with the original correction. A new correction was not sent.';

export const reusedSupplierPaymentCorrectionMessage =
  'This correction key was already used for a different request. Check again. A new correction was not sent.';

export const supplierPaymentCorrectionRefreshMessage =
  'Correction recorded; purchase details could not be refreshed.';

export const supplierPaymentCorrectionLockedMessage =
  'This supplier-payment correction is still unresolved. Stay on this purchase until it is confirmed.';

export type SupplierPaymentCorrectionFailure = 'rejected' | 'uncertain' | 'reused';

export function canCorrectSupplierPayment(user: { roles: string[]; permissions: string[] }): boolean {
  return user.roles.includes('Director')
    && user.permissions.includes(viewAccountsPermission)
    && (user.permissions.includes(viewActualCostPermission) || user.permissions.includes(recordPurchasesPermission));
}

export function classifySupplierPaymentCorrectionFailure(error: unknown): SupplierPaymentCorrectionFailure {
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
