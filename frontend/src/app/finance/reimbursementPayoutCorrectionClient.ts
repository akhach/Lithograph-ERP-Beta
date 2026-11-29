import { apiRequest, type CurrentUser } from '../api/client';
import { viewAccountsPermission } from './accountClient';
import { viewEmployeeMoneyPermission } from './expenseAdvanceClient';

export type ReimbursementPayoutEntry = {
  payoutId: string;
  targetPayoutId: string | null;
  targetCorrectionId: string | null;
  voided: boolean;
  accountId: string | null;
  accountName: string | null;
  amount: string | null;
  businessOn: string | null;
};

type Figures = {
  reimbursementId: string;
  approvedAmount: string;
  paidAmount: string;
  remainingAmount: string;
};

export type ReimbursementCorrectionList = Figures & {
  currency: string;
  entries: ReimbursementPayoutEntry[];
};

type Target = { targetPayoutId: string } | { targetCorrectionId: string };
type Replacement = { accountId: string; amount: string; businessOn: string };

export type ReimbursementCorrectionRequest = Target & {
  idempotencyKey: string;
  reason: string;
  correctionDeclared: true;
} & ({ action: 'void' } | ({ action: 'replace' } & Replacement));

export type ReimbursementCorrectionReceipt = Figures & {
  id: string;
  action: 'void' | 'replace';
  targetPayoutId: string | null;
  targetCorrectionId: string | null;
  payoutId: string;
  reason: string;
  declaration: string;
  recordedAt: string;
  accountId: string | null;
  amount: string | null;
  businessOn: string | null;
};

export type ReimbursementCorrectionClient = {
  read: (reimbursementId: string) => Promise<ReimbursementCorrectionList>;
  correct: (body: ReimbursementCorrectionRequest) => Promise<ReimbursementCorrectionReceipt>;
  resolve: (key: string) => Promise<ReimbursementCorrectionReceipt>;
};

export function canCorrectReimbursementPayout(user: CurrentUser): boolean {
  return user.roles.includes('Director')
    && user.permissions.includes(viewAccountsPermission)
    && user.permissions.includes(viewEmployeeMoneyPermission);
}

const route = '/api/finance/reimbursement-payout-corrections';

export const reimbursementCorrectionClient: ReimbursementCorrectionClient = {
  read: (id) => apiRequest(`${route}/reimbursements/${id}`, 'GET'),
  correct: (body) => apiRequest(route, 'POST', body),
  resolve: (key) => apiRequest(`${route}/recoveries/${key}`, 'GET'),
};
