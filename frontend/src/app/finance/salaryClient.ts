import { apiRequest } from '../api/client';

export const salaryViewPermission = 'finance.view_salary';
export const salaryPreparePermission = 'finance.prepare_salary';
export const salaryApprovePermission = 'finance.approve_salary';

export const salaryComponents = [
  ['basePay', 'Base pay'],
  ['overtimeHours', 'Overtime hours'],
  ['overtimeRate', 'Overtime rate (AMD/hour)'],
  ['jobPay', 'Job-based pay'],
  ['bonus', 'Bonuses'],
  ['deductions', 'Manual deductions'],
] as const;

export type SalaryComponents = Record<typeof salaryComponents[number][0], string>;
export type SalaryEmployee = { employeeId: string; employeeName: string };
export type SalaryPeriod = SalaryEmployee & { id: string; month: string; status: 'draft' | 'approved' };
export type SalaryDetail = SalaryPeriod & {
  components: SalaryComponents | null;
  openingArrears?: boolean;
  version: number;
  net: string;
  currency: string;
  approval: { reviewedVersion: number; approvedAt: string; amount?: string } | null;
};
export type SalaryPage<T> = { items: T[]; page: number; pageSize: number; total: number };
export type CreateSalaryRequest = { employeeId: string; month: string; components: SalaryComponents; idempotencyKey: string };
export type ApproveSalaryRequest = { expectedVersion: number; idempotencyKey: string };
export type SalaryIntent =
  | { kind: 'create'; body: CreateSalaryRequest }
  | { kind: 'approve'; id: string; body: ApproveSalaryRequest };
export type SalaryReceiptKey = { kind: SalaryIntent['kind']; idempotencyKey: string };

const route = '/api/finance/salary-periods';

function query(search: string, page: number, month?: string) {
  const params = new URLSearchParams({ search, page: String(page), pageSize: '50' });
  if (month) params.set('month', month);
  return `?${params}`;
}

export const salaryClient = {
  employees: (search: string, page: number) => apiRequest<SalaryPage<SalaryEmployee>>(`${route}/employees${query(search, page)}`, 'GET'),
  periods: (search: string, month: string, page: number) => apiRequest<SalaryPage<SalaryPeriod>>(`${route}${query(search, page, month)}`, 'GET'),
  detail: (id: string) => apiRequest<SalaryDetail>(`${route}/${encodeURIComponent(id)}`, 'GET'),
  edit: (id: string, expectedVersion: number, components: SalaryComponents) =>
    apiRequest<SalaryDetail>(`${route}/${encodeURIComponent(id)}`, 'PUT', { expectedVersion, components }),
  submit: (intent: SalaryIntent) =>
    apiRequest<SalaryDetail>(intent.kind === 'create' ? route : `${route}/${encodeURIComponent(intent.id)}/approval`, 'POST', intent.body),
  recover: ({ kind, idempotencyKey }: SalaryReceiptKey) =>
    apiRequest<SalaryDetail>(`${route}/${kind === 'create' ? 'draft' : 'approval'}-recoveries/${encodeURIComponent(idempotencyKey)}`, 'GET'),
};

export type SalaryClient = typeof salaryClient;
