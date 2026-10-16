import { apiRequest } from '../api/client';

export const viewAccountsPermission = 'finance.view_accounts';
export const manageAccountsPermission = 'finance.manage_accounts';

export type AccountHistoryEntry = {
  id: string;
  transferId: string | null;
  direction: 'in' | 'out';
  label: string;
  amount: string;
  currency: string;
  businessOn: string;
  postingSequence: number;
  counterpartyAccountId: string | null;
  counterpartyAccountName: string | null;
  balanceAfter: string;
};

export type AccountHistory = {
  accountId: string;
  openingAmount: string;
  openingOn: string;
  balance: string;
  currency: string;
  entries: AccountHistoryEntry[];
  page: number;
  pageSize: number;
  totalCount: number;
};

export type AccountEmployee = {
  id: string;
  fullName: string;
  initials: string;
  avatarColor: string;
  isActive: boolean;
};

export type Account = {
  id: string;
  name: string;
  kind: 'cash' | 'bank';
  currency: string;
  openingAmount: string;
  openingOn: string;
  balance: string;
  recordedAt: string;
  responsibleEmployee: AccountEmployee | null;
};

export type AccountList = {
  accounts: Account[];
  currency: string;
  balanceTotal: string;
  page: number;
  pageSize: number;
  totalCount: number;
};

export type AccountDraft = {
  name: string;
  kind: string;
  currency: string;
  openingAmount: string;
  openingOn: string;
  responsibleEmployeeId: string | null;
};

export type AccountsClient = {
  list: (search: string, pageSize?: number) => Promise<AccountList>;
  read: (id: string) => Promise<Account>;
  history: (id: string, page?: number) => Promise<AccountHistory>;
  create: (draft: AccountDraft, idempotencyKey: string) => Promise<Account>;
  resolve: (idempotencyKey: string) => Promise<Account>;
};

function listPath(search: string, pageSize = 50): string {
  const params = new URLSearchParams({ page: '1', pageSize: String(pageSize) });
  if (search.trim().length > 0) {
    params.set('search', search.trim());
  }
  return `/api/finance/accounts?${params.toString()}`;
}

export const accountsClient: AccountsClient = {
  list: (search, pageSize) => apiRequest<AccountList>(listPath(search, pageSize), 'GET'),
  read: (id) => apiRequest<Account>(`/api/finance/accounts/${id}`, 'GET'),
  history: (id, page = 1) => apiRequest<AccountHistory>(`/api/finance/accounts/${id}/history?page=${page}&pageSize=50`, 'GET'),
  create: (draft, idempotencyKey) => apiRequest<Account>('/api/finance/accounts', 'POST', {
    idempotencyKey,
    name: draft.name,
    kind: draft.kind,
    currency: draft.currency,
    openingAmount: draft.openingAmount,
    openingOn: draft.openingOn,
    responsibleEmployeeId: draft.responsibleEmployeeId,
  }),
  resolve: (idempotencyKey) => apiRequest<Account>(`/api/finance/accounts/recoveries/${idempotencyKey}`, 'GET'),
};
