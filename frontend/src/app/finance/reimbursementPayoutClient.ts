import { apiRequest, type CurrentUser } from '../api/client';
import { viewAccountsPermission } from './accountClient';
import { viewEmployeeMoneyPermission } from './expenseAdvanceClient';

export const recordReimbursementPayoutsPermission = 'finance.record_reimbursement_payouts';

export type ReimbursementOption = {
  reimbursementId: string;
  employeeId: string;
  employeeName: string;
  approvedAt: string;
  approved: string;
  paid: string;
  remaining: string;
  currency: string;
};

export type ReimbursementPage = {
  items: ReimbursementOption[];
  page: number;
  pageSize: number;
  total: number;
};

export type ReimbursementReceipt = {
  payoutId: string;
  accountId: string;
  amount: string;
  businessOn: string;
  reimbursement: ReimbursementOption;
};

export type ReimbursementPayoutRequest = {
  reimbursementId: string;
  accountId: string;
  amount: string;
  businessOn: string;
};

export type ReimbursementPayoutClient = {
  list: (params?: { employeeId?: string; search?: string; outstandingOnly?: boolean; page?: number; pageSize?: number }) => Promise<ReimbursementPage>;
  record: (body: ReimbursementPayoutRequest, idempotencyKey: string) => Promise<ReimbursementReceipt>;
  resolve: (idempotencyKey: string) => Promise<ReimbursementReceipt>;
};

function query(values: Record<string, string | number | boolean | undefined>): string {
  const params = new URLSearchParams();
  for (const [key, value] of Object.entries(values)) {
    if (value === undefined || value === '') {
      continue;
    }
    params.set(key, String(value));
  }
  return params.toString();
}

export function canRecordReimbursementPayout(user: CurrentUser): boolean {
  return (
    user.permissions.includes(recordReimbursementPayoutsPermission) &&
    user.permissions.includes(viewEmployeeMoneyPermission) &&
    user.permissions.includes(viewAccountsPermission)
  );
}

export const reimbursementPayoutClient: ReimbursementPayoutClient = {
  list: (params) =>
    apiRequest(
      `/api/finance/reimbursement-payouts/reimbursements?${query({
        employeeId: params?.employeeId,
        search: params?.search,
        outstandingOnly: params?.outstandingOnly ?? true,
        page: params?.page ?? 1,
        pageSize: params?.pageSize ?? 50,
      })}`,
      'GET',
    ),
  record: (body, idempotencyKey) =>
    apiRequest('/api/finance/reimbursement-payouts', 'POST', {
      ...body,
      idempotencyKey,
    }),
  resolve: (idempotencyKey) =>
    apiRequest(`/api/finance/reimbursement-payouts/recoveries/${idempotencyKey}`, 'GET'),
};
