import { apiRequest } from '../api/client';
import { isWholeAmd } from '../purchasing/decimalText';
import type { AllocationLineInput, PurchaseCreate } from '../purchasing/purchaseClient';

type Evidence = { reference: string; businessOn: string };
type Payment<T> = Evidence & { amount: T };
export type Draft<T = number | string> = {
  startingOn: string;
  accounts: { reference: string; name: string; kind: string; amount: T }[];
  sales: (Evidence & {
    ownerId: string; project: boolean; expectedVersion: number; customerKind: string;
    customerId: string; price: T; taxTreatment: string; payments: Payment<T>[];
  })[];
  purchases: {
    reference: string; purchase: PurchaseCreate; allocations: AllocationLineInput[]; payments: Payment<T>[];
  }[];
  balances: (Payment<T> & { kind: string; partyKind: string; partyId: string })[];
  employees: (Payment<T> & { kind: string; employeeId: string; month?: string | null })[];
  loans: (Evidence & { lender: string; principal: T })[];
};

export type Position = {
  factId: string; sourceId: string; previousId: string | null; kind: string;
  reference: string; amount: number; remaining: number | null;
};
export type Review = {
  localConfirmationAllowed?: boolean;
  revision: number; stage: 'draft' | 'completed' | 'm1-m5-confirmed';
  draft: Draft<number>; totals: Record<string, number>;
  documents: { reference: string; total: number; remaining: number }[];
  positions: Position[];
  history: {
    revision: number; action: string; actorUserId: string; recordedAt: string;
    reason: string | null; draft: Draft<number>; entries: Position[];
  }[];
};

export const blank: Draft = {
  startingOn: '', accounts: [], sales: [], purchases: [], balances: [], employees: [], loans: [],
};

export function whole(value: number | string, allowZero = false) {
  if (!isWholeAmd(String(value), allowZero)) {
    throw new Error(`Enter whole AMD from ${allowZero ? 0 : 1} through 999,999,999,999.`);
  }
  return Number(value);
}

// Only the opening envelope uses JSON numbers. Purchase lines and allocations retain decimal text.
export function prepare(d: Draft): Draft<number> {
  if (!d.startingOn) throw new Error('Choose a starting date in step 1.');
  const paid = <T extends Payment<number | string>>(row: T) => ({ ...row, amount: whole(row.amount) });
  return {
    startingOn: d.startingOn,
    accounts: d.accounts.map(a => ({ ...a, amount: whole(a.amount, true) })),
    sales: d.sales.map(s => ({ ...s, price: whole(s.price), payments: s.payments.map(paid) })),
    purchases: d.purchases.map(p => ({ ...p, payments: p.payments.map(paid) })),
    balances: d.balances.map(paid), employees: d.employees.map(paid),
    loans: d.loans.map(l => ({ ...l, principal: whole(l.principal) })),
  };
}

export type Intent =
  | { path: 'draft'; draft: Draft<number> }
  | { path: 'confirm'; confirm: true }
  | { path: 'corrections'; confirm: true; factId: string; amount: number; reason: string };
export type Submission = Intent & { expectedRevision: number; idempotencyKey: string };
const root = '/api/finance/opening';
export const openingClient = {
  read: () => apiRequest<Review>(root, 'GET'),
  post: ({ path, ...body }: Submission) => apiRequest<Review>(`${root}/${path}`, 'POST', body),
};
