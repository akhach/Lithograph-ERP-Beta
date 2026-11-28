import { apiRequest, type CurrentUser } from '../api/client';
import { viewAccountsPermission } from './accountClient';
import { recordPurchasesPermission, viewActualCostPermission } from '../purchasing/purchaseClient';

export const viewEmployeeMoneyPermission = 'finance.view_employee_money';
export const recordExpenseAdvancesPermission = 'finance.record_expense_advances';
export const applyExpenseAdvancesPermission = 'finance.apply_expense_advances';

export type ExpenseAdvancePage<T> = {
  items: T[];
  page: number;
  pageSize: number;
  total: number;
};

export type ExpenseAdvanceEmployee = {
  id: string;
  fullName: string;
};

export type ExpenseAdvanceListItem = {
  advanceId: string;
  employeeId: string;
  employeeName: string;
  issued: string;
  applied: string;
  returned: string;
  held: string;
  currency: string;
  businessOn: string;
};

export type ExpenseAdvanceIssue = {
  advanceId: string;
  employeeId: string;
  accountId: string;
  amount: string;
  currency: string;
  businessOn: string;
  held: string;
  recorded: string;
};

export type ExpenseAdvanceApplication = {
  applicationId: string;
  advanceId: string;
  purchaseId: string;
  amount: string;
  currency: string;
  held: string;
  payableRemaining: string;
};

export type ExpenseAdvanceReturn = {
  returnId: string;
  advanceId: string;
  accountId: string;
  amount: string;
  currency: string;
  businessOn: string;
  held: string;
  recorded: string;
};

export type ExpenseAdvanceClient = {
  list: (selection: { outstandingOnly?: boolean; search?: string; page?: number }) => Promise<ExpenseAdvancePage<ExpenseAdvanceListItem>>;
  listEmployees: (search: string, page?: number) => Promise<ExpenseAdvancePage<ExpenseAdvanceEmployee>>;
  issue: (body: { employeeId: string; accountId: string; amount: string; businessOn: string }, idempotencyKey: string) => Promise<ExpenseAdvanceIssue>;
  resolveIssue: (idempotencyKey: string) => Promise<ExpenseAdvanceIssue>;
  apply: (body: { advanceId: string; purchaseId: string; amount: string }, idempotencyKey: string) => Promise<ExpenseAdvanceApplication>;
  resolveApplication: (idempotencyKey: string) => Promise<ExpenseAdvanceApplication>;
  returnCash: (body: { advanceId: string; accountId: string; amount: string; businessOn: string }, idempotencyKey: string) => Promise<ExpenseAdvanceReturn>;
  resolveReturn: (idempotencyKey: string) => Promise<ExpenseAdvanceReturn>;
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

export function canReadPurchases(user: CurrentUser): boolean {
  return user.permissions.includes(viewActualCostPermission) || user.permissions.includes(recordPurchasesPermission);
}

export function canRecordExpenseAdvance(user: CurrentUser): boolean {
  return user.permissions.includes(recordExpenseAdvancesPermission)
    && user.permissions.includes(viewAccountsPermission)
    && user.permissions.includes(viewEmployeeMoneyPermission);
}

export function canApplyExpenseAdvance(user: CurrentUser): boolean {
  return user.permissions.includes(applyExpenseAdvancesPermission)
    && user.permissions.includes(viewEmployeeMoneyPermission)
    && canReadPurchases(user);
}

export const expenseAdvanceClient: ExpenseAdvanceClient = {
  list: (selection) => apiRequest(`/api/finance/expense-advances?${query({
    outstandingOnly: selection.outstandingOnly ? true : undefined,
    search: selection.search,
    page: selection.page ?? 1,
    pageSize: 50,
  })}`, 'GET'),
  listEmployees: (search, page = 1) => apiRequest(`/api/finance/expense-advances/employees?${query({ search, page, pageSize: 50 })}`, 'GET'),
  issue: (body, idempotencyKey) => apiRequest('/api/finance/expense-advances', 'POST', { ...body, idempotencyKey }),
  resolveIssue: (idempotencyKey) => apiRequest(`/api/finance/expense-advances/recoveries/${idempotencyKey}`, 'GET'),
  apply: (body, idempotencyKey) => apiRequest('/api/finance/expense-advances/applications', 'POST', { ...body, idempotencyKey }),
  resolveApplication: (idempotencyKey) => apiRequest(`/api/finance/expense-advances/applications/recoveries/${idempotencyKey}`, 'GET'),
  returnCash: (body, idempotencyKey) => apiRequest('/api/finance/expense-advances/returns', 'POST', { ...body, idempotencyKey }),
  resolveReturn: (idempotencyKey) => apiRequest(`/api/finance/expense-advances/returns/recoveries/${idempotencyKey}`, 'GET'),
};
