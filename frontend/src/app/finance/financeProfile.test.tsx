import { fireEvent, render, screen } from '@testing-library/react';
import { MemoryRouter } from 'react-router';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { AppRoutes } from '../AppRoutes';

afterEach(() => vi.unstubAllGlobals());

describe.each([false, true])('finance notices with localFinancialOpening=%s', local => {
  function show(path: string, ...permissions: string[]) {
    const user = { id: 'reviewer', username: 'reviewer', roles: ['Director'],
      localFinancialOpening: local, permissions: ['finance.view_accounts', ...permissions] };
    vi.stubGlobal('fetch', vi.fn(async (url: string) => {
      if (url.startsWith('/api/finance/accounts?')) return Response.json({
        accounts: [{ id: 'cash', name: 'Desk', kind: 'cash', openingAmount: '100', balance: '100',
          openingOn: '2026-10-01', currency: 'AMD' }], balanceTotal: '100', totalCount: 1,
      });
      if (url.includes('/history?')) return Response.json({ entries: [], totalCount: 0, pageSize: 50 });
      if (url.startsWith('/api/finance/transfers?')) return Response.json({ transfers: [], totalCount: 0, page: 1, pageSize: 50 });
      if (url.startsWith('/api/finance/receipts?')) return Response.json({ receipts: [], totalCount: 0, page: 1, pageSize: 50 });
      if (url.startsWith('/api/finance/expense-advances') || url.startsWith('/api/finance/reimbursement-payouts'))
        return Response.json({ items: [], total: 0, page: 1, pageSize: 50 });
      throw Error(`Unexpected request: ${url}`);
    }));
    return render(<MemoryRouter initialEntries={[path]}>
      <AppRoutes user={user} onLogout={async () => {}} onChangePassword={async () => {}} />
    </MemoryRouter>);
  }
  function notice(element: HTMLElement) {
    expect(element.textContent?.includes('Synthetic testing only')).toBe(!local);
  }
  const click = async (name: string) => fireEvent.click(await screen.findByRole('button', { name }));

  it('preserves salary and advance explanations', async () => {
    show('/salaries', 'finance.view_salary', 'finance.record_salary_advance');
    notice(screen.getByText(/Approval records an obligation, not a payment/));
    await click('Record an advance already paid');
    notice(screen.getByText(/^Salary periods/, { selector: 'p' }));
    expect(screen.getByText(/does not send money or settle a salary period/)).toBeVisible();
  });

  it('distinguishes observations from ledger adjustments', async () => {
    show('/cash', 'finance.view_balance_checks');
    await click('Open');
    await click('Balance checks');
    notice(screen.getByText(/does not post a movement or adjust the ledger/));
  });

  it('preserves the loan recording boundary', async () => {
    show('/cash', 'finance.view_loan_details', 'finance.record_loan_event');
    await click('Record a loan event');
    notice(screen.getByRole('heading', { name: /^Loan event/ }));
    expect(screen.getByText(/Neither action sends money/)).toBeVisible();
  });

  it('keeps both reimbursement explanations', async () => {
    show('/cash', 'finance.view_employee_money', 'finance.record_reimbursement_payouts');
    fireEvent.click(screen.getByRole('tab', { name: 'Employees' }));
    notice(await screen.findByText(/Money actually returned by an employee is not a correction/));
    await click('Correct a recorded reimbursement payout');
    notice(screen.getByText(/This does not pay the employee again/));
  });
});
