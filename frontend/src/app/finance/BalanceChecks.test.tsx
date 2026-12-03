import { act, fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { MemoryRouter } from 'react-router';
import { afterEach, describe, expect, it, vi } from 'vitest';
import type { CurrentUser } from '../api/client';
import { viewAccountsPermission } from './accountClient';
import { saveBalanceChecksPermission, viewBalanceChecksPermission } from './balanceCheckClient';
import { CashBankPage } from './CashBankPage';

const readGrants = [viewAccountsPermission, viewBalanceChecksPermission];
const saveGrants = [...readGrants, saveBalanceChecksPermission];
const date = '2026-11-27';
const cashPath = '/api/finance/accounts/cash/balance-checks';
const bankPath = '/api/finance/accounts/bank/balance-checks';
const cashCount = 'Physical cash count (AMD)';
const cutoffLabel = 'Business-date cutoff (inclusive)';
const saveLabel = 'Save reviewed check';
const recoverLabel = 'Check original receipt';
const refreshLabel = 'Refresh check details';
const retryLabel = 'Retry identical save';
const notSaved = 'Preview · Not saved';
const saved = 'Balance check saved';
const review = { accountId: 'cash', currency: 'AMD', cutoff: date, observed: '247000', reviewedLedger: '250000', difference: '-3000', reviewToken: 'review-1' };
const original = {
  id: 'check-1', accountId: 'cash', currency: 'AMD', cutoff: date, observed: '247000', reviewedLedger: '250000', difference: '-3000',
  actorUserId: 'actor-one', recordedAt: '2026-11-29T12:00:00+00:00',
};
const detail = { original, laterComparison: { ledger: '247000', differenceFromOriginalObservation: '0', comparedAt: '2026-11-29T13:00:00+00:00' } };
const accounts = [
  { id: 'cash', name: 'Desk cash', kind: 'cash', openingAmount: '250000', balance: '400000' },
  { id: 'bank', name: 'City bank', kind: 'bank', openingAmount: '0', balance: '0' },
].map((account) => ({ ...account, openingOn: '2026-11-01', currency: 'AMD', responsibleEmployee: null }));

const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'X-CSRF-Token': 'test' } });
type Call = { method: string; path: string; body?: string };
function setup(grants = saveGrants, override?: (call: Call) => Response | Promise<Response> | undefined) {
  const calls: Call[] = [];
  vi.stubGlobal('fetch', vi.fn(async (path: string, init: RequestInit) => {
    const call = { method: init.method!, path, body: init.body as string | undefined };
    calls.push(call);
    const response = override?.(call);
    if (response) return response;
    if (path === '/api/auth/csrf') return json({});
    if (path.startsWith('/api/finance/accounts?')) return json({ accounts, balanceTotal: '400000' });
    if (path.includes('/history?')) return json({ entries: [], totalCount: 0, pageSize: 50 });
    if (path === `${cashPath}/preview`) return json(review);
    if (path === `${bankPath}/preview`) return json({ ...review, accountId: 'bank', observed: '-1000', reviewedLedger: '0', difference: '-1000' });
    if (path === cashPath && call.method === 'POST') return json(original);
    if (path === `${cashPath}?page=1`) return json([original]);
    if (path === `${bankPath}?page=1`) return json([]);
    if (path === `${cashPath}/${original.id}`) return json(detail);
    if (path.startsWith(`${cashPath}/recoveries/`)) return json(original);
    throw Error(`Unexpected ${call.method} ${path}`);
  }));

  function tree(permissions: string[], id: string) {
    const user: CurrentUser = { id, username: 'synthetic', roles: ['Director'], permissions };
    return <MemoryRouter><CashBankPage user={user} /></MemoryRouter>;
  }
  const result = render(tree(grants, 'one'));
  return {
    changeUser: (permissions: string[], id = 'one') => result.rerender(tree(permissions, id)),
    checks: () => calls.filter((call) => call.path.includes('/balance-checks')),
    previews: () => calls.filter((call) => call.method === 'POST' && call.path.endsWith('/balance-checks/preview')),
    saves: () => calls.filter((call) => call.method === 'POST' && call.path.endsWith('/balance-checks')),
  };
}

function deferred() {
  let resolve!: (value: Response) => void;
  const result = new Promise<Response>((callback) => { resolve = callback; });
  return { result, resolve: async (value: Response) => { await act(async () => resolve(value)); } };
}

afterEach(() => vi.unstubAllGlobals());
const click = async (name: string | RegExp) => fireEvent.click(await screen.findByRole('button', { name }));
const fill = (label: string, value: string) => fireEvent.change(screen.getByLabelText(label, { exact: false }), { target: { value } });
const noButton = (name: string) => expect(screen.queryByRole('button', { name })).not.toBeInTheDocument();
async function openAccount(name = 'Desk cash') {
  const row = (await screen.findByText(name)).closest('tr')!;
  fireEvent.click(within(row).getByRole('button', { name: 'Open' }));
}
async function openChecks(name?: string) {
  await openAccount(name);
  await click('Balance checks');
}
async function reviewCash() {
  fill(cutoffLabel, date);
  fill(cashCount, '247000');
  await click('Preview balance check');
  await screen.findByText(notSaved);
}

describe('Cash & Bank balance checks (Finance §28)', () => {
  it('requires both read grants and does not infer authority from Director or a save grant', async () => {
    const s = setup([viewAccountsPermission, saveBalanceChecksPermission]);
    await openAccount();
    noButton('Balance checks');
    s.changeUser([viewBalanceChecksPermission, saveBalanceChecksPermission]);
    noButton('Balance checks');
    expect(s.checks()).toEqual([]);
  });

  it('allows read-only preview, paged list, detail and refresh without any save POST', async () => {
    const rows = Array.from({ length: 50 }, (_, i) => ({ ...original, id: `row-${i}` }));
    const s = setup(readGrants, ({ path }) => {
      if (path === `${cashPath}?page=1`) return json(rows);
      if (path === `${cashPath}?page=2`) return json([original]);
    });
    await openChecks();
    await reviewCash();
    expect(screen.getByText('Ledger balance at cutoff: 250,000 AMD')).toBeVisible();
    expect(screen.getByText('Difference (observed minus recorded): −3,000 AMD')).toBeVisible();
    noButton(saveLabel);
    await click('Saved checks');
    await click('Next');
    await click(/Open check for/);
    expect(await screen.findByText('Original difference (observed minus recorded): −3,000 AMD')).toBeVisible();
    expect(screen.getByText('Difference from original observation: 0 AMD')).toBeVisible();
    expect(screen.getByText(/not a new count, an adjustment, or proof/)).toBeVisible();
    expect(screen.getByText(`Saved by (user reference): ${original.actorUserId}`)).toBeVisible();
    expect(screen.getByText(`Saved at: ${original.recordedAt}`)).toBeVisible();
    expect(screen.getByText(`Comparison calculated at: ${detail.laterComparison.comparedAt}`)).toBeVisible();
    await click(refreshLabel);
    await screen.findByText('Later ledger comparison');
    await click('Back to checks');
    expect(screen.getByText('Saved checks · Page 2')).toBeVisible();
    await click('Previous');
    expect(await screen.findAllByRole('button', { name: /Open check for/ })).toHaveLength(50);
    expect(s.previews()).toHaveLength(1);
    expect(s.saves()).toEqual([]);
  });

  it('requires explicit input and uses the reviewed strings unchanged in a separate save', async () => {
    const canonical = { ...review, observed: '247001', reviewedLedger: '250001' };
    const s = setup(saveGrants, ({ path }) => path === `${cashPath}/preview` ? json(canonical) : undefined);
    await openChecks();
    expect(screen.getByLabelText(cutoffLabel, { exact: false })).toHaveValue('');
    await click('Preview balance check');
    expect(s.previews()).toEqual([]);
    await reviewCash();
    expect(s.previews()).toEqual([{ path: `${cashPath}/preview`, method: 'POST', body: JSON.stringify({ cutoff: date, observed: '247000' }) }]);
    expect(s.saves()).toEqual([]);
    await click(saveLabel);
    await screen.findByText(saved);
    expect(s.saves()).toHaveLength(1);
    expect(JSON.parse(s.saves()[0].body!)).toEqual({
      cutoff: date, observed: '247001', reviewedLedger: '250001', reviewToken: 'review-1', idempotencyKey: expect.any(String),
    });
    noButton(saveLabel);
  });

  it('invalidates the preview after amount and date edits, even if an old input is restored', async () => {
    const s = setup();
    await openChecks();
    await reviewCash();
    fill(cashCount, '248000');
    expect(screen.queryByText(notSaved)).not.toBeInTheDocument();
    noButton(saveLabel);
    fill(cashCount, '247000');
    noButton(saveLabel);
    await reviewCash();
    fill(cutoffLabel, '2026-11-28');
    expect(screen.queryByText(notSaved)).not.toBeInTheDocument();
    noButton(saveLabel);
    expect(s.previews()).toHaveLength(2);
    expect(s.saves()).toEqual([]);
  });

  it('does not restore a preview after inputs change while the preview POST is in flight', async () => {
    const late = deferred();
    const s = setup(saveGrants, ({ path }) => path === `${cashPath}/preview` ? late.result : undefined);
    await openChecks();
    fill(cutoffLabel, date);
    fill(cashCount, '247000');
    await click('Preview balance check');
    fill(cashCount, '248000');
    await late.resolve(json(review));
    expect(screen.queryByText(notSaved)).not.toBeInTheDocument();
    noButton(saveLabel);
    expect(s.previews()).toHaveLength(1);
    expect(s.saves()).toEqual([]);
  });

  for (const boundary of ['account', 'user', 'read grant'] as const) {
    it(`ignores a late preview after a change of ${boundary}`, async () => {
      const late = deferred();
      const s = setup(saveGrants, ({ path }) => path === `${cashPath}/preview` ? late.result : undefined);
      await openChecks();
      fill(cutoffLabel, date);
      fill(cashCount, '247000');
      await click('Preview balance check');
      if (boundary === 'account') {
        await click('Close balance checks');
        await openChecks('City bank');
        fill(cutoffLabel, date);
        fill('Comparable bank statement balance (AMD)', '-1000');
        await click('Preview balance check');
        expect(await screen.findByText('Comparable bank statement balance: −1,000 AMD')).toBeVisible();
      } else if (boundary === 'user') {
        s.changeUser(saveGrants, 'other');
        await openChecks();
      } else {
        s.changeUser([viewAccountsPermission, saveBalanceChecksPermission]);
        noButton('Balance checks');
      }
      await late.resolve(json(review));
      expect(screen.queryByText(/247,000 AMD/)).not.toBeInTheDocument();
      expect(s.checks().map(({ path }) => path)).toEqual([`${cashPath}/preview`, ...(boundary === 'account' ? [`${bankPath}/preview`] : [])]);
    });
  }

  it('hides already loaded details when either read grant is removed', async () => {
    const s = setup();
    await openChecks();
    await click('Saved checks');
    await click(/Open check for/);
    await screen.findByText('Later ledger comparison');
    s.changeUser([viewBalanceChecksPermission, saveBalanceChecksPermission]);
    expect(screen.queryByText(/Original difference|Later ledger comparison/)).not.toBeInTheDocument();
    noButton('Balance checks');
    expect(s.checks().map(({ path }) => path)).toEqual([`${cashPath}?page=1`, `${cashPath}/${original.id}`]);
  });

  it('requires a fresh preview and a separate save after a stale review even when the new difference is zero', async () => {
    let stale = false;
    const s = setup(saveGrants, ({ path, method }) => {
      if (path === cashPath && method === 'POST' && !stale) {
        stale = true;
        return json({ code: 'CONCURRENCY_CONFLICT' }, 409);
      }
      if (path === `${cashPath}/preview` && stale) return json({ ...review, reviewedLedger: '247000', difference: '0', reviewToken: 'review-2' });
    });
    await openChecks();
    await reviewCash();
    await click(saveLabel);
    await screen.findByText(/Nothing was saved. The cutoff ledger balance changed/);
    noButton(saveLabel);
    expect(s.previews()).toHaveLength(1);
    expect(s.saves()).toHaveLength(1);
    await click('Preview balance check');
    await screen.findByText('Difference (observed minus recorded): 0 AMD');
    expect(s.previews()).toHaveLength(2);
    expect(s.saves()).toHaveLength(1);
    await click(saveLabel);
    await screen.findByText(saved);
    const [first, second] = s.saves().map(({ body }) => JSON.parse(body!));
    expect(second).toEqual({ ...first, reviewedLedger: '247000', reviewToken: 'review-2', idempotencyKey: expect.any(String) });
    expect(second.idempotencyKey).not.toEqual(first.idempotencyKey);
  });

  it('holds an uncertain result on the original account; only a receipt 404 enables a deliberate identical save', async () => {
    let attempts = 0;
    let receiptStatus = 503;
    const s = setup(saveGrants, ({ path, method }) => {
      if (path === cashPath && method === 'POST' && ++attempts === 1) throw Error('lost');
      if (path.startsWith(`${cashPath}/recoveries/`)) return json({}, receiptStatus);
    });
    await openChecks();
    await reviewCash();
    await click(saveLabel);
    await screen.findByText(/save result is uncertain/);
    noButton(retryLabel);
    await click('Close balance checks');
    await openChecks('City bank');
    noButton(recoverLabel);
    await click('Close balance checks');
    await openChecks();
    await click(recoverLabel);
    await screen.findByText(/receipt could not be checked/);
    noButton(retryLabel);
    receiptStatus = 404;
    await click(recoverLabel);
    await screen.findByRole('button', { name: retryLabel });
    expect(s.saves()).toHaveLength(1);
    await click(retryLabel);
    await screen.findByText(saved);
    expect(s.saves()).toHaveLength(2);
    expect(s.saves()[1]).toEqual(s.saves()[0]);
    const key = JSON.parse(s.saves()[0].body!).idempotencyKey;
    expect(s.checks().filter(({ method }) => method === 'GET').map(({ path }) => path)).toEqual(Array(2).fill(`${cashPath}/recoveries/${key}`));
  });

  it('keeps a recovered save confirmed on failed detail refresh, including for a read-only user', async () => {
    const s = setup(saveGrants, ({ path, method }) => {
      if (path === cashPath && method === 'POST') throw Error('committed but response lost');
      if (path === `${cashPath}/${original.id}`) return json({}, 503);
    });
    await openChecks();
    await reviewCash();
    await click(saveLabel);
    await screen.findByText(/save result is uncertain/);
    await click(recoverLabel);
    await screen.findByText(saved);
    s.changeUser(readGrants);
    expect(await screen.findByText(saved)).toBeVisible();
    await click(refreshLabel);
    await screen.findByText(/save is confirmed, but details could not be refreshed/);
    expect(screen.getByText(saved)).toBeVisible();
    expect(screen.getByText('Original difference (observed minus recorded): −3,000 AMD')).toBeVisible();
    noButton(retryLabel);
    noButton(saveLabel);
    expect(s.saves()).toHaveLength(1);
    expect(s.checks().filter(({ method }) => method === 'GET').map(({ path }) => path)).toEqual([
      `${cashPath}/recoveries/${JSON.parse(s.saves()[0].body!).idempotencyKey}`, `${cashPath}/${original.id}`,
    ]);
  });

  for (const from of ['server denial', 'save grant lost'] as const) {
    it(`discards a retry on ${from} but permits the original authorized actor to check it by GET only`, async () => {
      const late = deferred();
      let receiptStatus = 404;
      const s = setup(saveGrants, ({ path, method }) => {
        if (path === cashPath && method === 'POST') return late.result;
        if (path.startsWith(`${cashPath}/recoveries/`)) return json(original, receiptStatus);
      });
      await openChecks();
      await reviewCash();
      await click(saveLabel);
      if (from === 'save grant lost') s.changeUser(readGrants);
      await late.resolve(from === 'server denial' ? json({}, 403) : json(original));
      await screen.findByText(/Only a read-only receipt check is possible for this request/);
      expect(screen.queryByText(/247,000 AMD|Balance check saved/)).not.toBeInTheDocument();
      if (from === 'save grant lost') {
        expect(screen.getByRole('button', { name: recoverLabel })).toBeDisabled();
        s.changeUser(saveGrants);
      }
      await click(recoverLabel);
      await screen.findByText(/Only another read is possible/);
      noButton(retryLabel);
      receiptStatus = 200;
      await click(recoverLabel);
      await screen.findByText(saved);
      expect(s.saves()).toHaveLength(1);
      s.changeUser(saveGrants, 'another');
      await openChecks();
      noButton(recoverLabel);
      expect(screen.queryByText(saved)).not.toBeInTheDocument();
    });
  }

  it('hides confirmed facts on detail denial and rechecks only by GET when access is restored', async () => {
    let status = 403;
    const s = setup(saveGrants, ({ path }) => path === `${cashPath}/${original.id}` ? json(detail, status) : undefined);
    await openChecks();
    await reviewCash();
    await click(saveLabel);
    await screen.findByText(saved);
    await click(refreshLabel);
    await screen.findByText(/Balance-check access is unavailable/);
    expect(screen.queryByText(/Balance check saved|247,000 AMD|actor-one/)).not.toBeInTheDocument();
    noButton(saveLabel);
    status = 200;
    await click(refreshLabel);
    await screen.findByText(saved);
    await waitFor(() => expect(s.saves()).toHaveLength(1));
  });
});
