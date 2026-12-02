import { apiRequest } from '../api/client';
import { accountsClient } from './accountClient';
import { salaryClient, type SalaryEmployee, type SalaryPage } from './salaryClient';

export const recordAdvancePermission = 'finance.record_salary_advance';
export const applyAdvancePermission = 'finance.apply_salary_advance';
export type Advance = { advanceId: string; employeeId: string; businessOn: string; amount: string; unapplied: string };
export type EligiblePeriod = { periodId: string; month: string; approved: string; remaining: string };
export type Application = { applicationId: string; advanceId: string; periodId: string; amount: string };
export type RecordBody = { employeeId: string; accountId: string; amount: string; businessOn: string; idempotencyKey: string };
export type ApplyBody = { periodId: string; amount: string; expectedUnapplied: string; expectedRemainingDue: string; idempotencyKey: string };
export type RecordingReceipt = { advance: Advance; accountId: string; movementId: string };
export type ApplicationReceipt = { application: Application; unapplied: string; remainingDue: string };

const root = '/api/finance/salary-advances';
function lookup<T>(path: string, page: number, filters: Record<string, string> = {}) {
  const query = new URLSearchParams({ page: String(page), pageSize: '50', ...filters });
  return apiRequest<SalaryPage<T>>(`${root}${path}?${query}`, 'GET');
}
const applications = (id: string) => `/${encodeURIComponent(id)}/applications`;
export const salaryAdvanceClient = {
  recipients: (search: string, page: number) => lookup<SalaryEmployee>('/recipients', page, { search }),
  advances: (page: number) => lookup<Advance>('', page),
  eligible: (employeeId: string, page: number) => lookup<EligiblePeriod>(`/employees/${encodeURIComponent(employeeId)}/eligible-periods`, page),
  applications: (id: string, page: number) => lookup<Application>(applications(id), page),
  accounts: accountsClient.list,
  period: salaryClient.detail,
  record: (body: RecordBody) => apiRequest<RecordingReceipt>(root, 'POST', body),
  apply: (id: string, body: ApplyBody) => apiRequest<ApplicationReceipt>(root + applications(id), 'POST', body),
  recoverRecording: (key: string) => apiRequest<RecordingReceipt>(`${root}/recoveries/${encodeURIComponent(key)}`, 'GET'),
  recoverApplication: (key: string) => apiRequest<ApplicationReceipt>(`${root}/application-recoveries/${encodeURIComponent(key)}`, 'GET'),
};
export type AdvanceClient = typeof salaryAdvanceClient;
