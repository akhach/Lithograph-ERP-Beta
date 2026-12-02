import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { MemoryRouter } from 'react-router';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { type CurrentUser } from '../api/client';
import { SalaryWorkspace } from './SalaryWorkspace';
import { applyAdvancePermission, recordAdvancePermission } from './salaryAdvanceClient';
import { viewAccountsPermission } from './accountClient';
import { salaryViewPermission } from './salaryClient';

const root = '/api/finance/salary-advances';
const employeeId = 'ffff0000-aaaa-4000-8000-00000000abcd';
const namesake = 'ffff0000-bbbb-4000-8000-00000000abcd';
const advance = { advanceId: 'advance-1', employeeId, businessOn: '2026-11-28', amount: '100000', unapplied: '100000' };
const period = { periodId: 'period-1', month: '2026-11', remaining: '300000', approved: '300000' };
const recording = { advance, accountId: 'cash', movementId: 'move-1' };
const applicationPath = `${root}/${advance.advanceId}/applications`;
const periodPath = `${root}/employees/${employeeId}/eligible-periods`;
const application = { application: { applicationId: 'application-1', advanceId: advance.advanceId, periodId: period.periodId, amount: '60000' },
  unapplied: '40000', remainingDue: '240000' };
const recordGrants = [salaryViewPermission, viewAccountsPermission, recordAdvancePermission];
const applyGrants = [salaryViewPermission, applyAdvancePermission];
const page = <T,>(...items: T[]) => ({ items, page: 1, pageSize: 50, total: items.length });
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'X-CSRF-Token': 'test' } });
type Handler = (path: string, method: string) => Response | undefined;
function setup(grants: string[], intercept?: Handler) {
  const calls: { method: string; path: string; body?: string }[] = [];
  vi.stubGlobal('fetch', vi.fn(async (url: string, init: RequestInit) => {
    const method = init.method!;
    calls.push({ method, path: url, body: init.body as string });
    const path = url.split('?')[0];
    const overridden = intercept?.(path, method);
    if (overridden) return overridden;
    if (path === '/api/auth/csrf') return json({});
    if (path === '/api/finance/accounts') return json({ accounts: [{ name: 'Desk cash', id: 'cash', kind: 'cash', currency: 'AMD', balance: '200000', openingOn: '2026-10-01' }], totalCount: 1 });
    if (path === `${root}/recipients`) return json(page(...[namesake, employeeId].map((id) => ({ employeeId: id, employeeName: 'Nareh' }))));
    if (path === root) return json(method === 'GET' ? page(advance) : recording);
    if (path === periodPath) return json(page(period));
    if (path === applicationPath) return json(method === 'GET' ? page(application.application) : application);
    if (path === '/api/finance/salary-periods/period-1') return json({ net: '300000', month: period.month });
    throw Error(`Unexpected request: ${method} ${path}`);
  }));
  const element = (permissions: string[], id: string) => {
    const user: CurrentUser = { id, username: 'synthetic', roles: [], permissions };
    return <MemoryRouter><SalaryWorkspace user={user} /></MemoryRouter>;
  };
  const result = render(element(grants, 'one'));
  return { calls, posts: () => calls.filter((r) => r.method === 'POST'),
    changeUser: (permissions: string[], id = 'one') => result.rerender(element(permissions, id)) };
}
afterEach(() => vi.unstubAllGlobals());
const click = async (name: string | RegExp) => fireEvent.click(await screen.findByRole('button', { name }));
const field = (label: string, value: string) => fireEvent.change(screen.getByLabelText(label), { target: { value } });
const missing = (name: string) => expect(screen.queryByRole('button', { name })).not.toBeInTheDocument();
async function selectAdvance() {
  await click('View advances and applications');
  await click('Find recorded advances');
  await click(/Advance advance-1/);
  await click('View eligible periods');
  await click(/2026-11 · Due/);
}
async function reviewApplication() {
  await selectAdvance(); field('Amount to apply (AMD)', '60000'); await click('Review application');
}
async function reviewRecording() {
  await click('Record an advance already paid'); field('Recipient name', 'Nar'); await click('Find eligible employees');
  await click(new RegExp(employeeId)); await click('Find funding accounts'); await click(/Desk cash · cash/);
  field('Advance amount (AMD)', '100000');
  expect(screen.getByRole('button', { name: 'Review recording' })).toBeDisabled();
  field('Business date', '2026-11-28'); await click('Review recording');
}
describe('Salary advances', () => {
  it('requires salary visibility and all independent recording grants', () => {
    const s = setup([applyAdvancePermission, recordAdvancePermission, viewAccountsPermission]);
    missing('View advances and applications'); missing('Record an advance already paid');
    for (const grants of [[salaryViewPermission, recordAdvancePermission], [salaryViewPermission, viewAccountsPermission], applyGrants]) {
      s.changeUser(grants); missing('Record an advance already paid');
    }
    expect(s.calls).toEqual([]);
  });
  it('shows salary-side selections and applications to a viewer, not funding facts or writable controls', async () => {
    const s = setup([salaryViewPermission]);
    await selectAdvance(); await click('View applications');
    await screen.findByText(/Application application-1 · Period period-1/);
    missing('Review application'); missing('Record an advance already paid');
    expect(s.calls.every((r) => r.method === 'GET' && r.path.startsWith(root) && !r.path.includes('recipients'))).toBe(true);
  });
  it('records a reviewed payment before any period lookup and never starts application', async () => {
    const s = setup(recordGrants); await reviewRecording();
    expect(screen.getByText(/Desk cash · cash · 100,000 AMD/)).toBeVisible();
    expect(screen.getByText(employeeId)).toBeVisible();
    expect(s.posts()).toHaveLength(0);
    await click('Record reviewed advance'); await screen.findByText('Advance recording confirmed');
    await screen.findByText(/Outgoing movement reference: move-1/);
    expect(JSON.parse(s.posts()[0].body!)).toEqual({ employeeId, accountId: 'cash', amount: '100000', businessOn: '2026-11-28', idempotencyKey: expect.any(String) });
    expect(s.calls.some(({ path }) => /period|application/.test(path))).toBe(false);
    await click('Back to salary periods'); await selectAdvance(); missing('Review application');
  });
  it('blocks both caps, zero and fractional AMD, then applies a partial amount with both reviewed strings', async () => {
    const s = setup(applyGrants, (p, m) => {
      if (p === periodPath) return json(page({ ...period, remaining: '50000' }));
      if (p === applicationPath && m === 'POST') return json({ application: { ...application.application, amount: '30000' }, remainingDue: '20000', unapplied: '70000' });
    });
    await selectAdvance();
    for (const amount of ['0', '2.5', '50001', '100001']) {
      field('Amount to apply (AMD)', amount); expect(screen.getByRole('button', { name: 'Review application' })).toBeDisabled();
    }
    expect(screen.getByText(/exceeds the unapplied/)).toBeVisible();
    expect(screen.getByText(/exceeds remaining salary/)).toBeVisible();
    field('Amount to apply (AMD)', '30000'); await click('Review application'); await click('Apply reviewed amount');
    await screen.findByText(/Advance application confirmed · 30,000 AMD/);
    expect(screen.getByText(/Unapplied: 70,000 AMD · Remaining salary due: 20,000 AMD/)).toBeVisible();
    expect(JSON.parse(s.posts()[0].body!)).toEqual({ amount: '30000', periodId: period.periodId, expectedUnapplied: '100000', expectedRemainingDue: '50000', idempotencyKey: expect.any(String) });
    expect(s.calls.some(({ path }) => /accounts|recipients/.test(path))).toBe(false);
  });
  it.each(['advance', 'period'])('rereads both after a stale %s balance even when 60,000 still fits; requires new review', async (changed) => {
    let stale = false;
    const s = setup(applyGrants, (p, m) => {
      if (!stale && p === applicationPath && m === 'POST') { stale = true; return json({ code: 'CONCURRENCY_CONFLICT' }, 409); }
      if (stale && p === root && m === 'GET') return json(page({ ...advance, unapplied: changed === 'advance' ? '90000' : '100000' }));
      if (stale && p === periodPath) return json(page({ ...period, remaining: changed === 'period' ? '290000' : '300000' }));
    });
    await reviewApplication(); await click('Apply reviewed amount'); await screen.findByText(/reviewed balances changed/);
    missing('Apply reviewed amount'); expect(s.posts()).toHaveLength(1);
    expect(screen.getByLabelText('Amount to apply (AMD)')).toHaveValue('60000');
    expect(s.calls.filter((r) => r.path.startsWith(`${root}?`))).toHaveLength(2);
    expect(s.calls.filter((r) => r.path.startsWith(periodPath))).toHaveLength(2);
    await click('Review application'); await click('Apply reviewed amount'); await screen.findByText(/Advance application confirmed/);
    const [old, fresh] = s.posts().map((r) => JSON.parse(r.body!));
    expect(fresh).toEqual({ ...old, idempotencyKey: expect.any(String), expectedUnapplied: changed === 'advance' ? '90000' : '100000',
      expectedRemainingDue: changed === 'period' ? '290000' : '300000' }); expect(fresh.idempotencyKey).not.toBe(old.idempotencyKey);
  });
  for (const kind of ['record', 'apply'] as const) {
    const record = kind === 'record';
    const grants = record ? recordGrants : applyGrants;
    const endpoint = record ? root : applicationPath;
    const recovery = `${root}/${record ? 'recoveries' : 'application-recoveries'}/`;
    const button = record ? 'Record reviewed advance' : 'Apply reviewed amount';
    const review = record ? reviewRecording : reviewApplication;
    const confirmation = record ? /Advance recording confirmed/ : /Advance application confirmed/;
    it(`${kind}: holds original bytes until its own receipt 404; confirmed refresh cannot repeat a POST`, async () => {
      let attempts = 0;
      const s = setup(grants, (p, m) => {
        if (p === endpoint && m === 'POST' && ++attempts === 1) throw Error('lost');
        if (p.startsWith(recovery)) return json({}, attempts === 1 ? 404 : 503);
      });
      await review(); await click(button); await screen.findByText(/result is uncertain/); missing('Retry identical request');
      await click('Check original receipt'); await click('Retry identical request'); await screen.findByText(confirmation);
      await click('Refresh confirmed receipt'); await screen.findByText(/latest balances could not be refreshed/);
      expect(screen.getByText(confirmation)).toBeVisible(); missing('Retry identical request');
      expect(s.posts()).toHaveLength(2); expect(s.posts()[1]).toEqual(s.posts()[0]);
      expect(s.calls.filter((r) => r.path === recovery + JSON.parse(s.posts()[0].body!).idempotencyKey)).toHaveLength(2);
    });
    it(`${kind}: denial erases facts and writable payload; original user can recover by GET only`, async () => {
      let status = 403;
      const s = setup(grants, (p, m) => {
        if (p === endpoint && m === 'POST') throw Error('lost');
        if (p.startsWith(recovery)) return json(record ? recording : application, status);
      });
      await review(); await click(button); await screen.findByText(/result is uncertain/); await click('Check original receipt');
      await screen.findByText(/Access to this request is unavailable/);
      expect(screen.queryByText(/Nareh|Desk cash|advance-1|300,000/)).not.toBeInTheDocument();
      s.changeUser([salaryViewPermission]); expect(screen.getByRole('button', { name: 'Check original receipt' })).toBeDisabled();
      s.changeUser(grants); status = 404; await click('Check original receipt'); await screen.findByText(/Only another read/); missing('Retry identical request');
      status = 200; await click('Check original receipt'); await screen.findByText(confirmation);
      expect(s.posts()).toHaveLength(1);
      s.changeUser(grants, 'two'); missing('Check original receipt'); missing('Refresh confirmed receipt');
      expect(screen.queryByText(confirmation)).not.toBeInTheDocument();
    });
  }
  it('does not accept a late recording response across permission loss or recover under a new user', async () => {
    const s = setup(recordGrants);
    await reviewRecording();
    let resolve!: (v: Response) => void;
    vi.mocked(fetch).mockImplementationOnce(() => new Promise<Response>((r) => { resolve = r; }));
    await click('Record reviewed advance');
    s.changeUser([salaryViewPermission]); s.changeUser(recordGrants);
    resolve(json(recording));
    await waitFor(() => expect(screen.getByRole('button', { name: 'Check original receipt' })).toBeEnabled());
    expect(screen.queryByText('Advance recording confirmed')).not.toBeInTheDocument();
    s.changeUser(recordGrants, 'two'); await click('Record an advance already paid'); missing('Check original receipt');
  });
});
