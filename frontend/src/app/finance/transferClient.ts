import { apiRequest } from '../api/client';

export const transferBetweenAccountsPermission = 'finance.transfer_between_accounts';

export const transferDeclaration =
  'The money left the source account and arrived in the destination account on this date, with no fee.';

export type AccountTransfer = {
  id: string;
  sourceAccountId: string;
  sourceAccountName: string;
  sourceAccountKind: 'cash' | 'bank';
  destinationAccountId: string;
  destinationAccountName: string;
  destinationAccountKind: 'cash' | 'bank';
  amount: string;
  currency: string;
  businessOn: string;
  note: string | null;
  declaration: string;
  sourcePostingSequence: number;
  destinationPostingSequence: number;
  recordedAt: string;
  effect: 'recorded' | 'replaced' | 'voided';
  correctionTargetId: string | null;
  correctionTargetKind: 'transfer' | 'correction' | null;
  chain: TransferChainEntry[];
};

export type TransferChainEntry = {
  id: string;
  action: 'void' | 'replace';
  reason: string;
  declaration: string;
  recordedAt: string;
  sourceAccountId: string | null;
  sourceAccountName: string | null;
  destinationAccountId: string | null;
  destinationAccountName: string | null;
  amount: string | null;
  businessOn: string | null;
  current: boolean;
};

export type TransferList = {
  transfers: AccountTransfer[];
  page: number;
  pageSize: number;
  totalCount: number;
};

export type TransferDraft = {
  sourceAccountId: string;
  destinationAccountId: string;
  amount: string;
  currency: string;
  businessOn: string;
  note: string | null;
  completionDeclared: boolean;
};

export type TransfersClient = {
  list: (page: number) => Promise<TransferList>;
  read: (id: string) => Promise<AccountTransfer>;
  create: (draft: TransferDraft, idempotencyKey: string) => Promise<AccountTransfer>;
  resolve: (idempotencyKey: string) => Promise<AccountTransfer>;
};

export const transfersClient: TransfersClient = {
  list: (page) => apiRequest<TransferList>(`/api/finance/transfers?page=${page}&pageSize=50`, 'GET'),
  read: (id) => apiRequest<AccountTransfer>(`/api/finance/transfers/${id}`, 'GET'),
  create: (draft, idempotencyKey) => apiRequest<AccountTransfer>('/api/finance/transfers', 'POST', {
    idempotencyKey,
    sourceAccountId: draft.sourceAccountId,
    destinationAccountId: draft.destinationAccountId,
    amount: draft.amount,
    currency: draft.currency,
    businessOn: draft.businessOn,
    note: draft.note,
    completionDeclared: draft.completionDeclared,
  }),
  resolve: (idempotencyKey) => apiRequest<AccountTransfer>(`/api/finance/transfers/recoveries/${idempotencyKey}`, 'GET'),
};
