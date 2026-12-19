import { act, fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { MemoryRouter } from 'react-router';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { viewAccountsPermission } from './accountClient';
import { CashBankPage } from './CashBankPage';
import { recordLoanEventPermission, viewLoanDetailsPermission } from './loanEventClient';

const endpoint = '/api/finance/loan-events';
const grants = [viewAccountsPermission, viewLoanDetailsPermission, recordLoanEventPermission];
const lender = 'Synthetic lender';
const date = '2026-11-23';
const entry = 'Record a loan event';
const payment = 'Record loan payment already made';
const receipt = 'Record loan principal already received';
const newEvent = 'No — I confirmed it was not recorded elsewhere';
const save = 'Save reviewed event';
const check = 'Check original receipt';
const retry = 'Retry identical save';
const returnToEntry = 'Return to blank entry';
const completion = /already happened/;
const recorded = 'Loan event recorded';
const fact = { id: 'private-fact', lender, businessOn: date, kind: 'payment', currency: 'AMD', amount: '110000', principalPaid: '100000', interestPaid: '10000' };
const account = { id: 'cash', name: 'Synthetic cash', kind: 'cash', currency: 'AMD', openingOn: '2026-11-01', openingAmount: '0', balance: '890000' };
const otherAccount = { ...account, id: 'bank', name: 'Synthetic bank', kind: 'bank', balance: '0' };
const history = {
  entries: [
    { id: 'movement-in', label: 'Incoming payment', businessOn: '2026-11-22', amount: '1000000', currency: 'AMD', postingSequence: 1, balanceAfter: '1000000' },
    { id: 'movement-out', label: 'Outgoing payment', businessOn: date, amount: '110000', currency: 'AMD', postingSequence: 2, balanceAfter: '890000' },
  ],
  totalCount: 2, pageSize: 50,
};

type Call = { method: string; path: string; body?: string };
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'X-CSRF-Token': 'synthetic' } });
const unavailable = () => Promise.reject(new Error('Simulated lost response'));
const denied = (status: number) => json({ message: `Do not disclose ${lender}` }, status);

function setup(override?: (call: Call) => Response | Promise<Response> | undefined, permissions = grants) {
  const calls: Call[] = [];
  vi.stubGlobal('fetch', vi.fn(async (path: string, init: RequestInit) => {
    const call = { method: init.method!, path, body: init.body as string | undefined };
    calls.push(call);
    const response = override?.(call);
    if (response) return response;
    if (path === '/api/auth/csrf') return json({});
    if (path.startsWith('/api/finance/accounts?')) return json({ accounts: [account, otherAccount], balanceTotal: '890000' });
    if (path.startsWith('/api/finance/accounts/cash/history?')) return json(history);
    if (path === endpoint && call.method === 'POST') return json({ id: fact.id });
    if (path === `${endpoint}/${fact.id}`) return json(fact);
    if (path.startsWith(`${endpoint}/recoveries/`)) return json({ id: fact.id });
    throw new Error(`Unexpected ${call.method} ${path}`);
  }));

  const tree = (next: string[], id: string) => (
    <MemoryRouter><CashBankPage user={{ id, username: id, roles: ['Director'], permissions: next, localFinancialOpening: true }} /></MemoryRouter>
  );
  const view = render(tree(permissions, 'recorder'));
  return {
    change: (next: string[], id = 'recorder') => view.rerender(tree(next, id)),
    calls,
    loans: () => calls.filter(({ path }) => path.startsWith(endpoint)),
    posts: () => calls.filter(({ path, method }) => path === endpoint && method === 'POST'),
  };
}

afterEach(() => { vi.unstubAllGlobals(); vi.unstubAllEnvs(); });
const click = async (name: string) => fireEvent.click(await screen.findByRole('button', { name }));
const absent = (name: string) => expect(screen.queryByRole('button', { name })).not.toBeInTheDocument();
const fill = (name: string, value: string) => fireEvent.change(screen.getByLabelText(name), { target: { value } });
async function choose(name: string, option: string) {
  fireEvent.mouseDown(screen.getByRole('combobox', { name }));
  fireEvent.click(await screen.findByRole('option', { name: option }));
}

async function attest(overlap = newEvent) {
  fireEvent.click(screen.getByRole('checkbox', { name: completion }));
  await choose('Already recorded elsewhere?', overlap);
}

async function draft(kind = payment, total = '110000') {
  await within(screen.getByTestId('account-list')).findByText(account.name);
  await click(entry);
  await choose('Event', kind);
  await choose('AMD account', account.name);
  fill('Lender', lender);
  fill('Business date', date);
  fill('Total (AMD)', total);
}

async function reviewedPayment() {
  await draft();
  fill('Principal paid (AMD)', '100000');
  fill('Interest paid (AMD)', '10000');
  await attest();
  await click('Review loan event');
  await screen.findByText('Review · Not recorded');
}

describe('Cash & Bank loan recording (Finance §29)', () => {
  it('links only the selected opening loan and retains the documented split', async () => {
    vi.stubEnv('VITE_R2_SYNTHETIC_TESTING', 'false');
    const { posts } = setup(({ path }) => {
      if (path === `${endpoint}/loans`) return json(['First', 'Second'].map(reference => ({
        reference, lender, loanId: `loan-${reference}`, remainingPrincipal: '700000',
      })));
      if (path === `${endpoint}/${fact.id}`) return json({ ...fact, loanId: 'loan-Second' });
    });
    await draft();
    await click('Find an opening loan');
    await screen.findByLabelText('Payment target');
    await choose('Payment target', `Second · ${lender} · 700,000 AMD`);
    expect(screen.getByText(/Remaining principal: 700,000 AMD/)).toBeVisible();
    fill('Principal paid (AMD)', '100000');
    fill('Interest paid (AMD)', '10000');
    await attest();
    await click('Review loan event');
    await click(save);
    await screen.findByText(recorded);
    expect(JSON.parse(posts()[0].body!)).toMatchObject({
      lender, loanId: 'loan-Second', principalPaid: '100000', interestPaid: '10000',
    });
  });
  it('requires every grant, leaves account history generic and never reads loan facts for other viewers', async () => {
    const s = setup(undefined, [viewAccountsPermission]);
    fireEvent.click(within((await screen.findByText(account.name)).closest('tr')!).getByRole('button', { name: 'Open' }));
    expect(await screen.findByText(/Incoming payment · 1,000,000 AMD/)).toBeVisible();
    expect(screen.getByText(/Outgoing payment · 110,000 AMD/)).toBeVisible();
    expect(screen.getByText('Balance 890,000 AMD')).toBeVisible();
    expect(screen.queryByText(/loan|private-fact|Synthetic lender|principal paid/i)).not.toBeInTheDocument();
    for (const subset of [[], [viewLoanDetailsPermission], [recordLoanEventPermission],
      grants.slice(0, 2), [grants[0], grants[2]], grants.slice(1)]) {
      s.change(subset);
      absent(entry);
    }
    expect(s.loans()).toEqual([]);
  });

  it('reviews all facts together, invalidates on edit, and posts a split once with a private fact read', async () => {
    const s = setup();
    await reviewedPayment();
    const dialog = within(screen.getByRole('dialog'));
    for (const value of ['Account: Synthetic cash', `Lender: ${lender}`, `Business date: ${date}`, 'Total paid: 110,000 AMD',
      'Principal paid: 100,000 AMD', 'Interest paid: 10,000 AMD']) expect(dialog.getByText(value)).toBeVisible();
    expect(s.loans()).toEqual([]);
    await click('Edit reviewed facts');
    fill('Lender', 'Documented lender');
    absent(save);
    await click('Review loan event');
    expect(await screen.findByText(/Stop unless/)).toBeVisible();
    await attest();
    await click('Review loan event');
    expect(await screen.findByText('Lender: Documented lender')).toBeVisible();
    await click(save);
    expect(await screen.findByText('Confirmed loan detail')).toBeVisible();
    expect(s.loans().map(({ method, path }) => `${method} ${path}`)).toEqual([`POST ${endpoint}`, `GET ${endpoint}/${fact.id}`]);
    expect(JSON.parse(s.posts()[0].body!)).toEqual({
      accountId: account.id, kind: 'payment', lender: 'Documented lender', businessOn: date, amount: '110000',
      principalPaid: '100000', interestPaid: '10000', completed: true, recordedElsewhere: false, idempotencyKey: expect.any(String),
    });
    expect(dialog.queryByText(/account:|private-fact/i)).not.toBeInTheDocument();
  });

  it.each(['kind', 'account', 'lender', 'date', 'total', 'principal', 'interest'])(
    'clears both declarations when %s changes before the first review',
    async (field) => {
      const s = setup();
      await draft();
      fill('Principal paid (AMD)', '100000');
      fill('Interest paid (AMD)', '10000');
      await attest();
      expect(screen.getByRole('checkbox', { name: completion })).toBeChecked();
      expect(screen.getByRole('combobox', { name: 'Already recorded elsewhere?' })).toHaveTextContent(newEvent);

      switch (field) {
        case 'kind': await choose('Event', receipt); break;
        case 'account': await choose('AMD account', otherAccount.name); break;
        case 'lender': fill('Lender', 'Another synthetic lender'); break;
        case 'date': fill('Business date', '2026-11-24'); break;
        case 'total': fill('Total (AMD)', '110001'); break;
        case 'principal': fill('Principal paid (AMD)', '100001'); break;
        case 'interest': fill('Interest paid (AMD)', '10001'); break;
      }
      expect(screen.getByRole('checkbox', { name: completion })).not.toBeChecked();
      expect(screen.getByRole('combobox', { name: 'Already recorded elsewhere?' })).not.toHaveTextContent(newEvent);

      // Restore a complete split without restoring either declaration.
      if (field === 'total') fill('Interest paid (AMD)', '10001');
      if (field === 'principal' || field === 'interest') fill('Total (AMD)', '110001');
      await click('Review loan event');
      expect(await screen.findByText(/Stop unless/)).toBeVisible();
      absent(save);
      expect(s.loans()).toEqual([]);

      // Choosing overlap first must not prevent completing the other declaration.
      await choose('Already recorded elsewhere?', newEvent);
      await click('Review loan event');
      expect(await screen.findByText(/Stop unless/)).toBeVisible();
      fireEvent.click(screen.getByRole('checkbox', { name: completion }));
      await click('Review loan event');
      expect(await screen.findByText('Review · Not recorded')).toBeVisible();
      expect(s.loans()).toEqual([]);
    },
  );

  it('records a receipt as all principal received without any paid portions', async () => {
    const s = setup(({ path }) => path === `${endpoint}/${fact.id}`
      ? json({ ...fact, kind: 'receipt', amount: '1000000', principalPaid: null, interestPaid: null }) : undefined);
    await draft(receipt, '1000000');
    expect(screen.queryByLabelText('Principal paid (AMD)')).not.toBeInTheDocument();
    await attest();
    await click('Review loan event');
    expect(await screen.findByText('Total principal received: 1,000,000 AMD')).toBeVisible();
    await click(save);
    expect(await screen.findByText('Confirmed loan detail')).toBeVisible();
    const body = JSON.parse(s.posts()[0].body!);
    expect(body).toMatchObject({ kind: 'receipt', amount: '1000000' });
    expect(body).not.toHaveProperty('principalPaid');
    expect(body).not.toHaveProperty('interestPaid');
  });

  it('blocks missing, incomplete, fractional, zero or excess portions without filling the remainder', async () => {
    const s = setup();
    await draft();
    for (const [principal, interest] of [['', ''], ['100000', ''], ['100000', '10001'], ['100000.5', '10000'], ['110000', '0']]) {
      fill('Principal paid (AMD)', principal);
      fill('Interest paid (AMD)', interest);
      await attest();
      await click('Review loan event');
      expect(await screen.findByText(/complete documented split/)).toBeVisible();
      expect(screen.getByLabelText('Interest paid (AMD)')).toHaveValue(interest);
      absent(save);
    }
    expect(s.loans()).toEqual([]);
  });

  it('stops for overlap or uncertainty but does not infer overlap from the same account, date and total', async () => {
    const s = setup();
    fireEvent.click(within((await screen.findByText(account.name)).closest('tr')!).getByRole('button', { name: 'Open' }));
    expect(await screen.findByText(/Outgoing payment · 110,000 AMD/)).toBeVisible();
    await draft();
    fill('Interest paid (AMD)', '110000');
    await attest('Yes — it was already recorded');
    for (const option of ['Yes — it was already recorded', 'I cannot establish that it is new']) {
      await choose('Already recorded elsewhere?', option);
      await click('Review loan event');
      expect(await screen.findByText(/Stop unless/)).toBeVisible();
      absent(save);
    }
    expect(s.loans()).toEqual([]);
    await choose('Already recorded elsewhere?', newEvent);
    await click('Review loan event');
    await click(save);
    await screen.findByText('Confirmed loan detail');
    const body = JSON.parse(s.posts()[0].body!);
    expect(body).toMatchObject({ amount: '110000', interestPaid: '110000', recordedElsewhere: false });
    expect(body).not.toHaveProperty('principalPaid');
  });

  it('recovers a lost POST response by actor-scoped GET, even after closing and reopening the dialog', async () => {
    const s = setup(({ method }) => method === 'POST' ? unavailable() : undefined);
    await reviewedPayment();
    await click(save);
    expect(await screen.findByText(/result is uncertain/)).toBeVisible();
    absent(retry);
    await click('Close');
    await click(entry);
    absent(save);
    await click(check);
    expect(await screen.findByText('Confirmed loan detail')).toBeVisible();
    const key = JSON.parse(s.posts()[0].body!).idempotencyKey;
    expect(s.loans().map(({ method, path }) => `${method} ${path}`)).toEqual([
      `POST ${endpoint}`, `GET ${endpoint}/recoveries/${key}`, `GET ${endpoint}/${fact.id}`,
    ]);
  });

  it('permits a byte-identical retry only after a recovery 404 and never posts automatically', async () => {
    let posts = 0;
    let reads = 0;
    const s = setup(({ path, method }) => {
      if (method === 'POST' && ++posts === 1) return unavailable();
      if (path.includes('/recoveries/')) return ++reads === 1 ? json({}, 503) : json({}, 404);
    });
    await reviewedPayment();
    await click(save);
    await click(check);
    expect(await screen.findByText(/receipt could not be checked/)).toBeVisible();
    absent(retry);
    await click(check);
    await screen.findByText(/No receipt found/);
    expect(s.posts()).toHaveLength(1);
    await click(retry);
    await screen.findByText('Confirmed loan detail');
    expect(s.posts()).toHaveLength(2);
    expect(s.posts()[1].body).toBe(s.posts()[0].body);
  });

  it('explains a validation-rejected retry and missing receipt, then can deliberately return to a blank entry without a POST', async () => {
    let posts = 0;
    const s = setup(({ method, path }) => {
      if (method === 'POST') return ++posts === 1 ? unavailable() : json({
        code: 'VALIDATION_ERROR', errors: { amount: ['This entry would put the dated account balance outside its limits.'] },
      }, 400);
      if (path.includes('/recoveries/')) return json({}, 404);
    });
    await reviewedPayment();
    await click(save);
    await click(check);
    await click(retry);
    expect(await screen.findByText(/identical retry was rejected by validation/)).toBeVisible();
    absent(retry);
    absent(returnToEntry);
    await click(check);
    expect(await screen.findByText(/No receipt has been found.*does not prove it was not recorded/)).toBeVisible();
    expect(screen.getByRole('button', { name: check })).toBeEnabled();
    absent(retry);
    const [first, second] = s.posts();
    const key = JSON.parse(first.body!).idempotencyKey;
    expect(second.body).toBe(first.body);
    expect(s.loans()).toEqual([
      first, { method: 'GET', path: `${endpoint}/recoveries/${key}`, body: undefined },
      second, { method: 'GET', path: `${endpoint}/recoveries/${key}`, body: undefined },
    ]);
    const returnButton = screen.getByRole('button', { name: returnToEntry });
    expect(returnButton).toBeDisabled();
    fireEvent.click(screen.getByRole('checkbox', { name: /verified the event’s status/ }));
    fireEvent.click(returnButton);
    expect(screen.getByLabelText('Lender')).toHaveValue('');
    expect(screen.getByLabelText('Business date')).toHaveValue('');
    expect(screen.getByLabelText('Total (AMD)')).toHaveValue('');
    expect(screen.getByRole('checkbox', { name: completion })).not.toBeChecked();
    expect(screen.getByRole('combobox', { name: 'Already recorded elsewhere?' })).not.toHaveTextContent(newEvent);
    absent(check);
    absent(save);
    expect(s.posts()).toEqual([first, second]);
    expect(s.loans()).toHaveLength(4);
  });

  it.each(['post', 'recovery', 'after-rejection'] as const)('denial on %s drops writable state and only permits checking by read', async (phase) => {
    let checks = 0;
    let posts = 0;
    const s = setup(({ method, path }) => {
      if (method === 'POST') {
        posts++;
        return phase === 'post' ? denied(401) : posts === 2 ? json({}, 400) : unavailable();
      }
      if (path.includes('/recoveries/')) {
        checks++;
        return (phase === 'recovery' && checks === 1) || (phase === 'after-rejection' && checks === 2)
          ? denied(403) : json({}, 404);
      }
    });
    await reviewedPayment();
    await click(save);
    if (phase !== 'post') await click(check);
    if (phase === 'after-rejection') {
      await click(retry);
      await click(check);
    }
    expect(await screen.findByText(/Access was denied/)).toBeVisible();
    expect(screen.queryByText(lender, { exact: false })).not.toBeInTheDocument();
    await click(check);
    await screen.findByText(/Only another read is possible/);
    absent(retry);
    absent(save);
    absent(returnToEntry);
    expect(s.posts()).toHaveLength(phase === 'after-rejection' ? 2 : 1);
  });

  it('keeps a successful POST confirmed through a failed detail read and refresh, then clears detail on denial', async () => {
    let reads = 0;
    const s = setup(({ path }) => {
      if (path !== `${endpoint}/${fact.id}`) return;
      reads++;
      if (reads === 1 || reads === 3) return unavailable();
      if (reads === 4) return denied(403);
    });
    await reviewedPayment();
    await click(save);
    expect(await screen.findByText(/save is confirmed, but/)).toBeVisible();
    expect(screen.getByText(recorded)).toBeVisible();
    absent(save);
    await click('Read confirmed detail');
    expect(await screen.findByText(`Lender: ${lender}`)).toBeVisible();
    await click('Refresh confirmed detail');
    await screen.findByText(/save is confirmed, but/);
    expect(screen.getByText(`Lender: ${lender}`)).toBeVisible();
    await click('Refresh confirmed detail');
    await screen.findByText(/Access was denied/);
    expect(screen.queryByText(lender, { exact: false })).not.toBeInTheDocument();
    expect(screen.getByText(recorded)).toBeVisible();
    expect(s.posts()).toHaveLength(1);
    expect(s.loans().slice(1).every(({ path, method }) => path === `${endpoint}/${fact.id}` && method === 'GET')).toBe(true);
  });

  it('lets a now purpose-only viewer re-read a known fact without any account facts or new account requests', async () => {
    const s = setup();
    await reviewedPayment();
    await click(save);
    await screen.findByText('Confirmed loan detail');
    const nextCall = s.calls.length;
    s.change([viewLoanDetailsPermission]);
    expect(screen.queryByText(account.name, { exact: false })).not.toBeInTheDocument();
    await click('Read confirmed detail');
    expect(await screen.findByText(`Lender: ${lender}`)).toBeVisible();
    expect(screen.queryByText(account.name, { exact: false })).not.toBeInTheDocument();
    expect(s.calls.slice(nextCall)).toEqual([{ method: 'GET', path: `${endpoint}/${fact.id}`, body: undefined }]);
  });

  it('discards the writable body on grant loss and keeps only a same-user read address', async () => {
    const s = setup(({ method, path }) => method === 'POST' ? unavailable() : path.includes('/recoveries/') ? json({}, 404) : undefined);
    await reviewedPayment();
    await click(save);
    await screen.findByText(/result is uncertain/);
    s.change(grants.slice(0, 2));
    absent(check);
    s.change(grants);
    await click(check);
    await screen.findByText(/Only another read is possible/);
    absent(retry);
    expect(s.posts()).toHaveLength(1);
  });

  it('does not carry a pending request or apply a late response across signed-in users', async () => {
    let settle!: (value: Response) => void;
    const late = new Promise<Response>((resolve) => { settle = resolve; });
    const s = setup(({ method }) => method === 'POST' ? late : undefined);
    await reviewedPayment();
    await click(save);
    await waitFor(() => expect(s.posts()).toHaveLength(1));
    s.change(grants, 'new-recorder');
    await act(async () => settle(json({ id: fact.id })));
    await click(entry);
    expect(screen.getByLabelText('Lender')).toHaveValue('');
    absent(check);
    absent(retry);
    expect(s.loans()).toHaveLength(1);
  });
});
