import { fireEvent, render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { useState } from 'react';
import { Link, MemoryRouter } from 'react-router';
import { describe, expect, it, vi } from 'vitest';
import CssBaseline from '@mui/material/CssBaseline';
import { ThemeProvider } from '@mui/material/styles';
import { ApiRequestError } from '../api/client';
import { theme } from '../../theme/theme';
import type { Account } from './accountClient';
import { ExpenseAdvanceApplicationForm, ExpenseAdvanceEmployees } from './ExpenseAdvanceStaff';
import type { ExpenseAdvanceClient, ExpenseAdvancePage } from './expenseAdvanceClient';
import {
  checkExpenseAdvanceApplicationLabel,
  checkExpenseAdvanceLabel,
  checkExpenseAdvanceReturnLabel,
  expenseAdvanceApplicationNotRecordedMessage,
  expenseAdvanceNotRecordedMessage,
  expenseAdvanceNotice,
  expenseAdvanceReturnNotRecordedMessage,
} from './expenseAdvanceRecovery';
import type { PurchaseClient, PurchaseDetail } from '../purchasing/purchaseClient';

const accounts: Account[] = [{
  id: 'cash-1',
  name: 'Desk cash',
  kind: 'cash',
  currency: 'AMD',
  openingAmount: '80000',
  openingOn: '2026-10-01',
  balance: '80000',
  recordedAt: '2026-10-01T00:00:00Z',
  responsibleEmployee: null,
}];

const advances: ExpenseAdvancePage<never> = { items: [], page: 1, pageSize: 50, total: 0 };

function client(overrides: Partial<ExpenseAdvanceClient> = {}): ExpenseAdvanceClient {
  return {
    list: vi.fn(async () => advances),
    listEmployees: vi.fn(async () => ({
      items: [{ id: 'employee-1', fullName: 'Nareh Buyer' }],
      page: 1,
      pageSize: 50,
      total: 1,
    })),
    issue: vi.fn(),
    resolveIssue: vi.fn(),
    apply: vi.fn(),
    resolveApplication: vi.fn(),
    returnCash: vi.fn(),
    resolveReturn: vi.fn(),
    ...overrides,
  };
}

function RecoveredApplication({ client: api, purchases }: { client: ExpenseAdvanceClient; purchases: PurchaseClient }) {
  const [current, setCurrent] = useState(detail);
  return (
    <ExpenseAdvanceApplicationForm
      client={api}
      purchases={purchases}
      detail={current}
      canApply
      onDirtyChange={() => undefined}
      onHoldChange={() => undefined}
      onChanged={setCurrent}
    />
  );
}

function renderEmployees(api: ExpenseAdvanceClient) {
  return render(
    <ThemeProvider theme={theme}>
      <CssBaseline />
      <MemoryRouter>
        <Link to="/orders">Orders</Link>
        <ExpenseAdvanceEmployees client={api} accounts={accounts} canRecord onLeave={() => undefined} />
      </MemoryRouter>
    </ThemeProvider>,
  );
}

const detail: PurchaseDetail = {
  id: 'purchase-1',
  supplierId: 'supplier-1',
  supplierName: 'Paper mill',
  supplierActive: true,
  purchasedOn: '2026-10-15',
  currency: 'AMD',
  supplierTotal: '45000',
  taxState: 'unconfirmed',
  recoverableAmount: null,
  actualCost: '45000',
  unallocatedAmount: '45000',
  lines: [],
  recordedAt: '2026-10-15T12:00:00Z',
  payable: { obligationId: 'payable-1', amount: '45000', currency: 'AMD' },
  appliedAmount: '0',
  remainingAmount: '45000',
  payments: [],
  advanceApplications: [],
  allocationSequence: 0,
  allocatedAmount: '0',
  allocations: [],
  correctionSequence: 0,
  originalSupplierTotal: '45000',
  originalTaxState: 'unconfirmed',
  originalRecoverableAmount: null,
  originalActualCost: '45000',
  corrections: [],
};

describe('expense advance staff', () => {
  it('asks to stay with an unsaved issue and does not show a request key', async () => {
    const user = userEvent.setup();
    renderEmployees(client());
    expect(await screen.findByRole('option', { name: 'Nareh Buyer' })).toBeInTheDocument();
    expect(screen.getByText(expenseAdvanceNotice)).toBeInTheDocument();
    expect(screen.queryByLabelText(/idempotency|request key|advance id/i)).not.toBeInTheDocument();
    await user.selectOptions(screen.getByRole('combobox', { name: 'Employee' }), 'employee-1');
    await user.click(screen.getByRole('link', { name: 'Orders' }));
    expect(await screen.findByRole('button', { name: 'Stay' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Leave' })).toBeInTheDocument();
  });

  it('keeps a lost issue and checks it without a second post', async () => {
    const user = userEvent.setup();
    const issue = vi.fn<ExpenseAdvanceClient['issue']>(async () => {
      throw new ApiRequestError(403, 'FORBIDDEN', 'no');
    });
    const resolveIssue = vi.fn(async () => ({
      advanceId: 'advance-1',
      employeeId: 'employee-1',
      accountId: 'cash-1',
      amount: '50000',
      currency: 'AMD',
      businessOn: '2026-11-28',
      held: '50000',
      recorded: 'Recorded',
    }));
    const api = client({
      issue,
      resolveIssue,
      list: vi.fn(async () => ({
        items: [{
          advanceId: 'advance-1',
          employeeId: 'employee-1',
          employeeName: 'Nareh Buyer',
          issued: '50000',
          applied: '0',
          returned: '0',
          held: '50000',
          currency: 'AMD',
          businessOn: '2026-11-28',
        }],
        page: 1,
        pageSize: 50,
        total: 1,
      })),
    });
    renderEmployees(api);
    await screen.findByRole('option', { name: 'Nareh Buyer' });
    await user.selectOptions(screen.getByRole('combobox', { name: 'Employee' }), 'employee-1');
    await user.selectOptions(screen.getByRole('combobox', { name: 'Account' }), 'cash-1');
    await user.type(screen.getByRole('textbox', { name: 'Amount' }), '50000');
    fireEvent.change(screen.getByLabelText('Business date'), { target: { value: '2026-11-28' } });
    await user.click(screen.getByRole('button', { name: 'Issue expense advance' }));
    expect(await screen.findByRole('button', { name: checkExpenseAdvanceLabel })).toBeEnabled();
    await user.click(screen.getByRole('button', { name: checkExpenseAdvanceLabel }));
    expect(issue).toHaveBeenCalledTimes(1);
    expect(resolveIssue).toHaveBeenCalledWith(issue.mock.calls[0][1]);
  });

  it('keeps the issue fields editable after a definite rejection', async () => {
    const user = userEvent.setup();
    const issue = vi.fn(async () => {
      throw new ApiRequestError(400, 'VALIDATION_FAILED', 'rejected', { amount: ['Enter a whole AMD amount.'] });
    });
    const api = client({ issue });
    renderEmployees(api);
    await screen.findByRole('option', { name: 'Nareh Buyer' });
    await user.selectOptions(screen.getByRole('combobox', { name: 'Employee' }), 'employee-1');
    await user.selectOptions(screen.getByRole('combobox', { name: 'Account' }), 'cash-1');
    await user.type(screen.getByRole('textbox', { name: 'Amount' }), '50000');
    fireEvent.change(screen.getByLabelText('Business date'), { target: { value: '2026-11-28' } });
    await user.click(screen.getByRole('button', { name: 'Issue expense advance' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('Enter a whole AMD amount.');
    expect(screen.getByRole('textbox', { name: 'Amount' })).toBeEnabled();
    expect(screen.getByRole('combobox', { name: 'Employee' })).toBeEnabled();
    expect(screen.queryByRole('button', { name: checkExpenseAdvanceLabel })).not.toBeInTheDocument();
    expect(issue).toHaveBeenCalledTimes(1);
  });

  it('lets an application choose an advance without an account and recover one dropped response', async () => {
    const user = userEvent.setup();
    const apply = vi.fn(async () => {
      throw new ApiRequestError(0, 'UNAVAILABLE', 'down');
    });
    const resolveApplication = vi.fn(async () => ({
      applicationId: 'application-1',
      advanceId: 'advance-1',
      purchaseId: 'purchase-1',
      amount: '45000',
      currency: 'AMD',
      held: '5000',
      payableRemaining: '0',
    }));
    const api = client({
      apply,
      resolveApplication,
      list: vi.fn(async () => ({
        items: [{
          advanceId: 'advance-1',
          employeeId: 'employee-1',
          employeeName: 'Nareh Buyer',
          issued: '50000',
          applied: '0',
          returned: '0',
          held: '50000',
          currency: 'AMD',
          businessOn: '2026-11-28',
        }],
        page: 1,
        pageSize: 50,
        total: 1,
      })),
    });
    const purchases: PurchaseClient = {
      list: vi.fn(),
      get: vi.fn(async () => ({ ...detail, appliedAmount: '45000', remainingAmount: '0' })),
      create: vi.fn(),
      resolve: vi.fn(),
      listSuppliers: vi.fn(),
      allocate: vi.fn(),
      resolveAllocation: vi.fn(),
      correct: vi.fn(),
      resolveCorrection: vi.fn(),
      recordSupplierPayment: vi.fn(),
      resolveSupplierPayment: vi.fn(),
      correctSupplierPayment: vi.fn(),
      resolveSupplierPaymentCorrection: vi.fn(),
      searchTargets: vi.fn(),
    };
    render(
      <ThemeProvider theme={theme}>
        <CssBaseline />
        <ExpenseAdvanceApplicationForm
          client={api}
          purchases={purchases}
          detail={detail}
          canApply
          onDirtyChange={() => undefined}
          onHoldChange={() => undefined}
          onChanged={() => undefined}
        />
      </ThemeProvider>,
    );
    await user.selectOptions(await screen.findByRole('combobox', { name: 'Employee advance' }), 'advance-1');
    expect(screen.getByText('Held by employee: 50,000 AMD')).toBeInTheDocument();
    expect(screen.getByText('Remaining on purchase: 45,000 AMD')).toBeInTheDocument();
    expect(screen.queryByLabelText('Account')).not.toBeInTheDocument();
    expect(screen.queryByLabelText(/idempotency|advance id/i)).not.toBeInTheDocument();
    expect(api.listEmployees).not.toHaveBeenCalled();
    await user.type(screen.getByRole('textbox', { name: 'Amount to apply' }), '45000');
    await user.click(screen.getByRole('button', { name: 'Apply employee advance' }));
    expect(await screen.findByRole('button', { name: checkExpenseAdvanceApplicationLabel })).toBeEnabled();
    await user.click(screen.getByRole('button', { name: checkExpenseAdvanceApplicationLabel }));
    expect(apply).toHaveBeenCalledTimes(1);
    expect(resolveApplication).toHaveBeenCalledTimes(1);
    expect(purchases.recordSupplierPayment).not.toHaveBeenCalled();
  });

  it.each([
    {
      action: 'advance',
      secret: 'Secret desk 80000',
      unconfirmed: expenseAdvanceNotRecordedMessage,
      checkLabel: checkExpenseAdvanceLabel,
      writeLabel: 'Issue expense advance',
      figure: 'still held 50,000 AMD',
    },
    {
      action: 'application',
      secret: 'Secret supplier payable',
      unconfirmed: expenseAdvanceApplicationNotRecordedMessage,
      checkLabel: checkExpenseAdvanceApplicationLabel,
      writeLabel: 'Apply employee advance',
      figure: 'Remaining on purchase: 0 AMD',
    },
    {
      action: 'return',
      secret: 'Secret return account',
      unconfirmed: expenseAdvanceReturnNotRecordedMessage,
      checkLabel: checkExpenseAdvanceReturnLabel,
      writeLabel: 'Record returned cash',
      figure: 'still held 0 AMD',
    },
  ] as const)('keeps the $action after an uncertain post when the first recovery is not found', async ({ action, secret, unconfirmed, checkLabel, writeLabel, figure }) => {
    const user = userEvent.setup();
    let recovered = false;
    const advance = {
      advanceId: 'advance-1',
      employeeId: 'employee-1',
      employeeName: 'Nareh Buyer',
      issued: '50000',
      applied: action === 'application' || action === 'return' ? '45000' : '0',
      returned: action === 'return' ? '5000' : '0',
      held: action === 'return' ? '0' : action === 'application' ? '5000' : '50000',
      currency: 'AMD',
      businessOn: '2026-11-28',
    };
    const openAdvance = { ...advance, returned: '0', held: '5000', applied: '45000' };
    const list = vi.fn(async (selection: { outstandingOnly?: boolean }) => {
      if (selection.outstandingOnly) {
        return { items: [action === 'return' ? openAdvance : advance], page: 1, pageSize: 50, total: 1 };
      }
      return {
        items: recovered ? [advance] : [],
        page: 1,
        pageSize: 50,
        total: recovered ? 1 : 0,
      };
    });
    const issue = vi.fn<ExpenseAdvanceClient['issue']>(async () => {
      throw new ApiRequestError(403, 'FORBIDDEN', secret);
    });
    const resolveIssue = vi.fn()
      .mockRejectedValueOnce(new ApiRequestError(404, 'NOT_FOUND', 'This advance was not recorded.'))
      .mockImplementationOnce(async () => {
        recovered = true;
        return {
          advanceId: 'advance-1',
          employeeId: 'employee-1',
          accountId: 'cash-1',
          amount: '50000',
          currency: 'AMD',
          businessOn: '2026-11-28',
          held: '50000',
          recorded: 'Recorded',
        };
      });
    const apply = vi.fn<ExpenseAdvanceClient['apply']>(async () => {
      throw new ApiRequestError(403, 'FORBIDDEN', secret);
    });
    const resolveApplication = vi.fn()
      .mockRejectedValueOnce(new ApiRequestError(404, 'NOT_FOUND', 'This application was not recorded.'))
      .mockResolvedValueOnce({
        applicationId: 'application-1',
        advanceId: 'advance-1',
        purchaseId: 'purchase-1',
        amount: '45000',
        currency: 'AMD',
        held: '5000',
        payableRemaining: '0',
      });
    const returnCash = vi.fn<ExpenseAdvanceClient['returnCash']>(async () => {
      throw new ApiRequestError(403, 'FORBIDDEN', secret);
    });
    const resolveReturn = vi.fn()
      .mockRejectedValueOnce(new ApiRequestError(404, 'NOT_FOUND', 'This return was not recorded.'))
      .mockImplementationOnce(async () => {
        recovered = true;
        return {
          returnId: 'return-1',
          advanceId: 'advance-1',
          accountId: 'cash-1',
          amount: '5000',
          currency: 'AMD',
          businessOn: '2026-11-28',
          held: '0',
          recorded: 'Recorded',
        };
      });
    const api = client({ list, issue, resolveIssue, apply, resolveApplication, returnCash, resolveReturn });
    if (action === 'application') {
      const purchases: PurchaseClient = {
        list: vi.fn(),
        get: vi.fn(async () => ({ ...detail, appliedAmount: '45000', remainingAmount: '0' })),
        create: vi.fn(),
        resolve: vi.fn(),
        listSuppliers: vi.fn(),
        allocate: vi.fn(),
        resolveAllocation: vi.fn(),
        correct: vi.fn(),
        resolveCorrection: vi.fn(),
        recordSupplierPayment: vi.fn(),
        resolveSupplierPayment: vi.fn(),
        correctSupplierPayment: vi.fn(),
        resolveSupplierPaymentCorrection: vi.fn(),
        searchTargets: vi.fn(),
      };
      render(
        <ThemeProvider theme={theme}>
          <CssBaseline />
          <RecoveredApplication client={api} purchases={purchases} />
        </ThemeProvider>,
      );
      await user.selectOptions(await screen.findByRole('combobox', { name: 'Employee advance' }), 'advance-1');
      await user.type(screen.getByRole('textbox', { name: 'Amount to apply' }), '45000');
    } else {
      renderEmployees(api);
      await screen.findByRole('option', { name: 'Nareh Buyer' });
      if (action === 'advance') {
        await user.selectOptions(screen.getByRole('combobox', { name: 'Employee' }), 'employee-1');
        await user.selectOptions(screen.getByRole('combobox', { name: 'Account' }), 'cash-1');
        await user.type(screen.getByRole('textbox', { name: 'Amount' }), '50000');
        fireEvent.change(screen.getByLabelText('Business date'), { target: { value: '2026-11-28' } });
      } else {
        await user.selectOptions(await screen.findByRole('combobox', { name: 'Expense advance' }), 'advance-1');
        await user.selectOptions(screen.getByRole('combobox', { name: 'Receiving account' }), 'cash-1');
        await user.type(screen.getByRole('textbox', { name: 'Amount returned' }), '5000');
        fireEvent.change(screen.getByLabelText('Return date'), { target: { value: '2026-11-28' } });
      }
    }
    await user.click(screen.getByRole('button', { name: writeLabel }));
    expect(await screen.findByRole('alert')).not.toHaveTextContent(secret);
    expect(screen.getByRole('button', { name: writeLabel })).toBeDisabled();
    await user.click(screen.getByRole('button', { name: checkLabel }));
    expect(await screen.findByRole('alert')).toHaveTextContent(unconfirmed);
    expect(screen.getByRole('alert')).not.toHaveTextContent('was not recorded');
    expect(screen.getByRole('alert')).not.toHaveTextContent(secret);
    expect(screen.getByRole('button', { name: writeLabel })).toBeDisabled();
    expect(screen.getByRole('button', { name: checkLabel })).toBeEnabled();
    await user.click(screen.getByRole('button', { name: checkLabel }));
    expect(await screen.findByText(figure, { exact: false })).toBeInTheDocument();
    if (action === 'advance') {
      expect(issue).toHaveBeenCalledTimes(1);
      expect(resolveIssue).toHaveBeenCalledTimes(2);
      expect(resolveIssue.mock.calls[0][0]).toBe(issue.mock.calls[0][1]);
      expect(resolveIssue.mock.calls[1][0]).toBe(issue.mock.calls[0][1]);
    } else if (action === 'application') {
      expect(apply).toHaveBeenCalledTimes(1);
      expect(resolveApplication).toHaveBeenCalledTimes(2);
      expect(resolveApplication.mock.calls[0][0]).toBe(apply.mock.calls[0][1]);
      expect(resolveApplication.mock.calls[1][0]).toBe(apply.mock.calls[0][1]);
    } else {
      expect(returnCash).toHaveBeenCalledTimes(1);
      expect(resolveReturn).toHaveBeenCalledTimes(2);
      expect(resolveReturn.mock.calls[0][0]).toBe(returnCash.mock.calls[0][1]);
      expect(resolveReturn.mock.calls[1][0]).toBe(returnCash.mock.calls[0][1]);
    }
  });

  it('records a return against the outstanding advance on page 2', async () => {
    const user = userEvent.setup();
    const pageOne = {
      advanceId: 'advance-page-1',
      employeeId: 'employee-1',
      employeeName: 'Armen Buyer',
      issued: '10000',
      applied: '0',
      returned: '0',
      held: '10000',
      currency: 'AMD',
      businessOn: '2026-11-01',
    };
    const pageTwo = {
      advanceId: 'advance-page-2',
      employeeId: 'employee-2',
      employeeName: 'Nareh Buyer',
      issued: '5000',
      applied: '0',
      returned: '0',
      held: '5000',
      currency: 'AMD',
      businessOn: '2026-11-28',
    };
    const returnCash = vi.fn<ExpenseAdvanceClient['returnCash']>(async () => ({
      returnId: 'return-1',
      advanceId: 'advance-page-2',
      accountId: 'cash-1',
      amount: '5000',
      currency: 'AMD',
      businessOn: '2026-11-28',
      held: '0',
      recorded: 'Recorded',
    }));
    const api = client({
      returnCash,
      list: vi.fn(async (selection: { outstandingOnly?: boolean; page?: number }) => {
        if (selection.outstandingOnly && selection.page === 2) {
          return { items: [pageTwo], page: 2, pageSize: 50, total: 51 };
        }
        if (selection.outstandingOnly) {
          return { items: [pageOne], page: 1, pageSize: 50, total: 51 };
        }
        return { items: [], page: 1, pageSize: 50, total: 0 };
      }),
    });
    renderEmployees(api);
    await user.click(await screen.findByRole('button', { name: 'Next outstanding advances' }));
    await screen.findByRole('option', { name: /Nareh Buyer · held/ });
    await user.selectOptions(screen.getByRole('combobox', { name: 'Expense advance' }), 'advance-page-2');
    await user.selectOptions(screen.getByRole('combobox', { name: 'Receiving account' }), 'cash-1');
    await user.type(screen.getByRole('textbox', { name: 'Amount returned' }), '5000');
    fireEvent.change(screen.getByLabelText('Return date'), { target: { value: '2026-11-28' } });
    await user.click(screen.getByRole('button', { name: 'Record returned cash' }));
    expect(returnCash).toHaveBeenCalledTimes(1);
    expect(returnCash.mock.calls[0][0].advanceId).toBe('advance-page-2');
    expect(returnCash.mock.calls[0][0].advanceId).not.toBe('advance-page-1');
  });
});
