import { createContext } from 'react';
import type { CurrentUser } from '../api/client';

export const OpeningAccess = createContext<{ permissions: string[]; check: (error: unknown) => void }>({
  permissions: [], check: () => {},
});

export function supportsOpening(user: CurrentUser) {
  return user.localFinancialOpening === true ||
    (import.meta.env.DEV && import.meta.env.VITE_R2_SYNTHETIC_TESTING === 'true');
}

export function canOpen(user: CurrentUser) {
  return supportsOpening(user) && user.roles.includes('Director') && [
    'finance.view_accounts', 'finance.manage_accounts', 'work.view_work', 'sales.agree_price',
    'sales.view_selling_price', 'finance.view_customer_money', 'finance.record_customer_receipts',
    'finance.allocate_customer_receipts', 'purchasing.record_purchases', 'costs.view_actual',
    'purchasing.allocate_purchase_costs', 'finance.record_supplier_payments',
    'finance.record_supplier_advances', 'finance.apply_supplier_advances',
  ].every(p => user.permissions.includes(p));
}
