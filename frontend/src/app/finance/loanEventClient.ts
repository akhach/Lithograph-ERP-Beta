import { apiRequest } from '../api/client';

export const viewLoanDetailsPermission = 'finance.view_loan_details';
export const recordLoanEventPermission = 'finance.record_loan_event';

export type LoanKind = 'receipt' | 'payment';

type LoanFacts = {
  kind: LoanKind;
  lender: string;
  businessOn: string;
  amount: string;
};

export type LoanEventDraft = LoanFacts & {
  accountId: string;
  principalPaid?: string;
  interestPaid?: string;
  completed: true;
  recordedElsewhere: false;
};

export type RecordLoanEvent = Readonly<LoanEventDraft & { idempotencyKey: string }>;
export type LoanEventDetail = LoanFacts & {
  id: string;
  currency: 'AMD';
  principalPaid: string | null;
  interestPaid: string | null;
};

type LoanReceipt = { id: string };
const path = '/api/finance/loan-events';

export const loanEventClient = {
  record: (request: RecordLoanEvent) => apiRequest<LoanReceipt>(path, 'POST', request),
  recover: (key: string) => apiRequest<LoanReceipt>(`${path}/recoveries/${encodeURIComponent(key)}`, 'GET'),
  detail: (id: string) => apiRequest<LoanEventDetail>(`${path}/${encodeURIComponent(id)}`, 'GET'),
};
