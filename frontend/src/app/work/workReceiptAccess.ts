import { viewAccountsPermission } from '../finance/accountClient';
import {
  allocateCustomerReceiptsPermission,
  recordCustomerReceiptsPermission,
  viewCustomerMoneyPermission,
} from '../finance/receiptClient';
import type { CurrentUser } from '../api/client';
import type { WorkReceivable } from './workClient';

export function canRecordWorkReceipt(
  user: CurrentUser,
  customer: { kind: string },
  receivable?: WorkReceivable | null,
): boolean {
  return user.permissions.includes(viewAccountsPermission)
    && user.permissions.includes(viewCustomerMoneyPermission)
    && user.permissions.includes(recordCustomerReceiptsPermission)
    && user.permissions.includes(allocateCustomerReceiptsPermission)
    && (customer.kind === 'company' || customer.kind === 'contact')
    && Boolean(receivable?.obligationId);
}
