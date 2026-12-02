import { apiRequest } from '../api/client';
import { accountsClient } from './accountClient';

export const salaryRecordPaymentPermission = 'finance.record_salary_payment';

export type SalarySettlement = {
  employeeId: string;
  periods: {
    periodId: string;
    month: string;
    approved: string;
    remaining: string;
    payments: { businessOn: string; paymentAmount: string; allocated: string }[];
  }[];
};

export type SalaryPaymentDraft = {
  employeeId: string;
  accountId: string;
  amount: string;
  businessOn: string;
  allocations?: { periodId: string; amount: string }[];
};
export type SalaryPaymentRequest = SalaryPaymentDraft & { idempotencyKey: string };

export type SalaryPaymentReceipt = Omit<SalaryPaymentDraft, 'allocations'> & {
  paymentId: string;
  allocations: { periodId: string; amount: string; remaining: string }[];
};

const route = '/api/finance/salary-payments';

export const salaryPaymentClient = {
  settlement: (employeeId: string) =>
    apiRequest<SalarySettlement>(`${route}/employees/${encodeURIComponent(employeeId)}/settlement`, 'GET'),
  record: (request: SalaryPaymentRequest) => apiRequest<SalaryPaymentReceipt>(route, 'POST', request),
  recover: (key: string) => apiRequest<SalaryPaymentReceipt>(`${route}/recoveries/${encodeURIComponent(key)}`, 'GET'),
  accounts: accountsClient.list,
  account: accountsClient.read,
  history: accountsClient.history,
};

export type SalaryPaymentClient = typeof salaryPaymentClient;
