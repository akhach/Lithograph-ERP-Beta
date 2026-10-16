import { apiRequest } from '../api/client';

export const viewAccountsPermission = 'finance.view_accounts';
export const manageAccountsPermission = 'finance.manage_accounts';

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
  list: (search: string) => Promise<AccountList>;
  read: (id: string) => Promise<Account>;
  create: (draft: AccountDraft, idempotencyKey: string) => Promise<Account>;
  resolve: (idempotencyKey: string) => Promise<Account>;
};

function listPath(search: string): string {
  const params = new URLSearchParams({ page: '1', pageSize: '50' });
  if (search.trim().length > 0) {
    params.set('search', search.trim());
  }
  return `/api/finance/accounts?${params.toString()}`;
}

export const accountsClient: AccountsClient = {
  list: (search) => apiRequest<AccountList>(listPath(search), 'GET'),
  read: (id) => apiRequest<Account>(`/api/finance/accounts/${id}`, 'GET'),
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
