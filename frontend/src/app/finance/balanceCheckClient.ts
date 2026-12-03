import { apiRequest } from '../api/client';

export const viewBalanceChecksPermission = 'finance.view_balance_checks';
export const saveBalanceChecksPermission = 'finance.save_balance_checks';
export const balanceCheckPageSize = 50;

export type BalanceObservation = { cutoff: string; observed: string };
type ReviewedAmounts = BalanceObservation & { reviewedLedger: string };
type CheckFacts = ReviewedAmounts & { accountId: string; currency: 'AMD'; difference: string };

export type BalanceReview = CheckFacts & { reviewToken: string };
export type SaveBalanceCheck = ReviewedAmounts & { reviewToken: string; idempotencyKey: string };
export type SavedBalanceCheck = CheckFacts & { id: string; actorUserId: string; recordedAt: string };
export type BalanceCheckDetail = {
  original: SavedBalanceCheck;
  laterComparison: { ledger: string; differenceFromOriginalObservation: string; comparedAt: string };
};

const path = (accountId: string) => `/api/finance/accounts/${encodeURIComponent(accountId)}/balance-checks`;

export const balanceCheckClient = {
  preview: (accountId: string, observation: BalanceObservation) =>
    apiRequest<BalanceReview>(`${path(accountId)}/preview`, 'POST', observation),
  save: (accountId: string, request: SaveBalanceCheck) =>
    apiRequest<SavedBalanceCheck>(path(accountId), 'POST', request),
  list: (accountId: string, page: number) =>
    apiRequest<SavedBalanceCheck[]>(`${path(accountId)}?page=${page}`, 'GET'),
  detail: (accountId: string, id: string) =>
    apiRequest<BalanceCheckDetail>(`${path(accountId)}/${encodeURIComponent(id)}`, 'GET'),
  recover: (accountId: string, key: string) =>
    apiRequest<SavedBalanceCheck>(`${path(accountId)}/recoveries/${encodeURIComponent(key)}`, 'GET'),
};

// These addresses live only in the signed-in user's Cash & Bank workspace, under the
// original account ID. A pending payload is never retained across loss of write access.
export type BalanceCheckHold =
  | { kind: 'pending'; request: SaveBalanceCheck; retry: boolean }
  | { kind: 'receiptOnly'; key: string }
  | { kind: 'confirmed'; id: string; original?: SavedBalanceCheck };

export function restrictBalanceCheckHolds(holds: ReadonlyMap<string, BalanceCheckHold>, canRead = false) {
  return new Map(Array.from(holds, ([id, hold]): [string, BalanceCheckHold] => [
    id,
    hold.kind === 'pending' ? { kind: 'receiptOnly', key: hold.request.idempotencyKey }
      : hold.kind === 'confirmed' && !canRead ? { kind: 'confirmed', id: hold.id }
        : hold,
  ]));
}
