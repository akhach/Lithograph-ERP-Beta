import { apiRequest, type CurrentUser } from '../api/client';
import { canReadPurchases, viewEmployeeMoneyPermission } from './expenseAdvanceClient';

export const confirmPersonalContributionsPermission = 'finance.confirm_personal_contributions';

export type PersonalContributionEmployee = {
  id: string;
  fullName: string;
};

export type PersonalContributionEmployeePage = {
  items: PersonalContributionEmployee[];
  page: number;
  pageSize: number;
  total: number;
};

export type PersonalContribution = {
  contributionId: string;
  reimbursementId: string;
  employeeId: string;
  purchaseId: string;
  amount: string;
  currency: string;
  payableRemaining: string;
  reimbursementDue: string;
};

export type PersonalContributionClient = {
  listEmployees: (search: string, page?: number) => Promise<PersonalContributionEmployeePage>;
  confirm: (body: { employeeId: string; purchaseId: string; amount: string }, idempotencyKey: string) => Promise<PersonalContribution>;
  resolve: (idempotencyKey: string) => Promise<PersonalContribution>;
};

function query(values: Record<string, string | number | undefined>): string {
  const params = new URLSearchParams();
  for (const [key, value] of Object.entries(values)) {
    if (value === undefined || value === '') {
      continue;
    }
    params.set(key, String(value));
  }
  return params.toString();
}

export function canConfirmPersonalContribution(user: CurrentUser): boolean {
  return user.roles.includes('Director')
    && user.permissions.includes(confirmPersonalContributionsPermission)
    && user.permissions.includes(viewEmployeeMoneyPermission)
    && canReadPurchases(user);
}

export const personalContributionClient: PersonalContributionClient = {
  listEmployees: (search, page = 1) => apiRequest(`/api/finance/personal-contributions/employees?${query({ search, page, pageSize: 50 })}`, 'GET'),
  confirm: (body, idempotencyKey) => apiRequest('/api/finance/personal-contributions', 'POST', { ...body, idempotencyKey }),
  resolve: (idempotencyKey) => apiRequest(`/api/finance/personal-contributions/recoveries/${idempotencyKey}`, 'GET'),
};
