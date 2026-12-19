import { ApiRequestError } from '../api/client';
import { viewAccountsPermission } from '../finance/accountClient';
import { recordPurchasesPermission, recordSupplierPaymentsPermission, viewActualCostPermission } from './purchaseClient';

export function canRecordSupplierPayment(user: { permissions: string[] }) {
  return user.permissions.includes(recordSupplierPaymentsPermission)
    && user.permissions.includes(viewAccountsPermission)
    && (user.permissions.includes(viewActualCostPermission) || user.permissions.includes(recordPurchasesPermission));
}

export const recordSupplierPaymentLabel = 'Record supplier payment';

export const checkSupplierPaymentLabel = 'Check whether the payment was recorded.';

export const supplierPaymentMeaning =
  'This records money already paid. It does not instruct a bank to send money.';

export const supplierPaymentCheckpoint =
  'This records a new payment. It does not change a payment already recorded, and it is not a supplier refund.';

export const uncertainSupplierPaymentMessage =
  'This payment may still be finishing. Check the original payment before changing it. A second payment was not sent.';

export const supplierPaymentNotRecordedMessage =
  'This payment was not recorded. Check again with the original payment. A new payment was not sent.';

export const supplierPaymentDeniedMessage =
  'This payment could not be checked with the current permissions. Check again. A new payment was not sent.';

export const reusedSupplierPaymentMessage =
  'This payment key was already used for a different request. Check again. A new payment was not sent.';

export const supplierPaymentUnconfirmedMessage =
  'We couldn\'t confirm whether this payment was recorded.';

export const paymentRecordedRefreshMessage =
  'Payment recorded; purchase details could not be refreshed.';

export const refreshPurchaseDetailsLabel = 'Refresh purchase details';

export const supplierPaymentLockedMessage =
  'This supplier payment is still unresolved. Stay on this purchase until it is confirmed.';

export const supplierPaymentRefreshLockedMessage =
  'Payment recorded; purchase details could not be refreshed. Stay on this purchase until they refresh.';

export type SupplierPaymentFailureKind = 'rejected' | 'uncertain' | 'reused' | 'recoverable';

export function classifySupplierPaymentFailure(error: unknown): SupplierPaymentFailureKind {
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
