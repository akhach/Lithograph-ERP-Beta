import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import { ThemeProvider } from '@mui/material/styles';
import { MemoryRouter } from 'react-router';
import { ApiRequestError, type CurrentUser } from '../api/client';
import { theme } from '../../theme/theme';
import { recordPurchasesPermission, type PurchaseClient, type PurchaseDetail, type PurchasePriceClient } from '../purchasing/purchaseClient';
import { PurchaseDetails } from '../purchasing/PurchasesPage';
import { refreshPurchaseDetailsLabel } from '../purchasing/supplierPaymentRecovery';
import { viewEmployeeMoneyPermission } from './expenseAdvanceClient';
import { PersonalContributionForm } from './PersonalContributionForm';
import {
  canConfirmPersonalContribution,
  confirmPersonalContributionsPermission,
  type PersonalContributionClient,
} from './personalContributionClient';
import {
  checkPersonalContributionLabel,
  confirmPersonalPaymentLabel,
  confirmPersonalPaymentMeaning,
  personalContributionLockedMessage,
  personalContributionNotRecordedMessage,
  personalContributionNotice,
  uncertainPersonalContributionMessage,
} from './personalContributionRecovery';

const detail: PurchaseDetail = {
  id: 'purchase-1',
  supplierId: 'supplier-1',
  supplierName: 'Paper mill',
  supplierActive: true,
  purchasedOn: '2026-10-15',
  currency: 'AMD',
  supplierTotal: '60000',
  taxState: 'unconfirmed',
  recoverableAmount: null,
  actualCost: '60000',
  unallocatedAmount: '0',
  lines: [],
  recordedAt: '2026-10-15T12:00:00Z',
  payable: { obligationId: 'payable-1', amount: '60000', currency: 'AMD' },
  appliedAmount: '50000',
  remainingAmount: '10000',
  payments: [],
  allocationSequence: 1,
  allocatedAmount: '60000',
  allocations: [],
  correctionSequence: 0,
  originalSupplierTotal: '60000',
  originalTaxState: 'unconfirmed',
  originalRecoverableAmount: null,
  originalActualCost: '60000',
  corrections: [],
};

const prices: PurchasePriceClient = { getByLine: vi.fn(), save: vi.fn(), resolve: vi.fn() };

function purchases(get = vi.fn(async () => ({ ...detail, appliedAmount: '60000', remainingAmount: '0' }))): PurchaseClient {
  return {
    list: vi.fn(),
    get,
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
}

function client(overrides: Partial<PersonalContributionClient> = {}): PersonalContributionClient {
  return {
    listEmployees: vi.fn(async () => ({
      items: [{ id: 'employee-1', fullName: 'Nareh Buyer' }],
      page: 1,
      pageSize: 50,
      total: 1,
    })),
    confirm: vi.fn(),
    resolve: vi.fn(),
    ...overrides,
  };
}

function renderForm(api: PersonalContributionClient, purchaseApi = purchases(), next = detail, recorded = null as null | {
  contributionId: string;
  reimbursementId: string;
  employeeId: string;
  purchaseId: string;
  amount: string;
  currency: string;
  payableRemaining: string;
  reimbursementDue: string;
}) {
  return render(
    <ThemeProvider theme={theme}>
      <PersonalContributionForm
        client={api}
        purchases={purchaseApi}
        detail={next}
        canConfirm
        recorded={recorded}
        onDirtyChange={() => undefined}
        onHoldChange={() => undefined}
        onRecorded={() => undefined}
        onChanged={() => undefined}
      />
    </ThemeProvider>,
  );
}

describe('personal contribution confirmation', () => {
  it('offers the action only to an active Director with the confirmation permissions', () => {
    const director: CurrentUser = {
      id: 'user-1',
      username: 'director',
      roles: ['Director'],
      permissions: [confirmPersonalContributionsPermission, viewEmployeeMoneyPermission, recordPurchasesPermission],
    };
    const granted: CurrentUser = { ...director, roles: ['Contribution grant'] };
    expect(canConfirmPersonalContribution(director)).toBe(true);
    expect(canConfirmPersonalContribution(granted)).toBe(false);
    expect(canConfirmPersonalContribution({ ...director, permissions: [viewEmployeeMoneyPermission, recordPurchasesPermission] })).toBe(false);
    expect(canConfirmPersonalContribution({ ...granted, roles: ['Director'], permissions: [confirmPersonalContributionsPermission, recordPurchasesPermission] })).toBe(false);
  });

  it('confirms a named employee for the open purchase and shows the personal payment apart from the total due', async () => {
    const user = userEvent.setup();
    const confirm = vi.fn<PersonalContributionClient['confirm']>(async () => ({
      contributionId: 'contribution-1',
      reimbursementId: 'reimbursement-1',
      employeeId: 'employee-1',
      purchaseId: 'purchase-1',
      amount: '10000',
      currency: 'AMD',
      payableRemaining: '0',
      reimbursementDue: '17000',
    }));
    const api = client({ confirm });
    renderForm(api);
    expect(await screen.findByRole('button', { name: confirmPersonalPaymentLabel })).toBeEnabled();
    expect(screen.getByText(confirmPersonalPaymentMeaning)).toBeInTheDocument();
    expect(screen.getByText(personalContributionNotice)).toBeInTheDocument();
    expect(screen.getByText('Remaining on purchase: 10,000 AMD')).toBeInTheDocument();
    expect(screen.queryByLabelText('Account')).not.toBeInTheDocument();
    expect(screen.queryByLabelText(/idempotency|employee id|purchase id/i)).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Pay' })).not.toBeInTheDocument();
    await user.selectOptions(screen.getByRole('combobox', { name: 'Employee' }), 'employee-1');
    await user.type(screen.getByRole('textbox', { name: 'Amount' }), '10000');
    await user.click(screen.getByRole('button', { name: confirmPersonalPaymentLabel }));
    expect(await screen.findByText('Personal payment on this purchase: 10,000 AMD')).toBeInTheDocument();
    expect(screen.getByText('Remaining on purchase: 0 AMD')).toBeInTheDocument();
    expect(screen.getByText('Total approved reimbursement due to this employee: 17,000 AMD')).toBeInTheDocument();
    expect(confirm).toHaveBeenCalledTimes(1);
    expect(confirm.mock.calls[0]?.[0]).toEqual({ employeeId: 'employee-1', purchaseId: 'purchase-1', amount: '10000' });
    expect(screen.queryByRole('button', { name: 'Pay' })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: confirmPersonalPaymentLabel })).not.toBeInTheDocument();
  });

  it('keeps the original request after a denied post and a recovery that is not found', async () => {
    const user = userEvent.setup();
    const secret = 'Secret employee 17000';
    const confirm = vi.fn<PersonalContributionClient['confirm']>(async () => {
      throw new ApiRequestError(403, 'FORBIDDEN', secret);
    });
    const resolve = vi.fn<PersonalContributionClient['resolve']>()
      .mockRejectedValueOnce(new ApiRequestError(404, 'NOT_FOUND', secret))
      .mockResolvedValueOnce({
        contributionId: 'contribution-1',
        reimbursementId: 'reimbursement-1',
        employeeId: 'employee-1',
        purchaseId: 'purchase-1',
        amount: '10000',
        currency: 'AMD',
        payableRemaining: '0',
        reimbursementDue: '10000',
      });
    const api = client({ confirm, resolve });
    renderForm(api);
    await user.selectOptions(await screen.findByRole('combobox', { name: 'Employee' }), 'employee-1');
    await user.type(screen.getByRole('textbox', { name: 'Amount' }), '10000');
    await user.click(screen.getByRole('button', { name: confirmPersonalPaymentLabel }));
    expect(await screen.findByRole('alert')).toHaveTextContent(uncertainPersonalContributionMessage);
    expect(screen.getByRole('alert')).not.toHaveTextContent(secret);
    expect(screen.getByRole('button', { name: confirmPersonalPaymentLabel })).toBeDisabled();
    await user.click(screen.getByRole('button', { name: checkPersonalContributionLabel }));
    expect(await screen.findByRole('alert')).toHaveTextContent(personalContributionNotRecordedMessage);
    expect(screen.getByRole('alert')).not.toHaveTextContent(secret);
    expect(screen.getByRole('button', { name: checkPersonalContributionLabel })).toBeEnabled();
    await user.click(screen.getByRole('button', { name: checkPersonalContributionLabel }));
    expect(await screen.findByText('Personal payment on this purchase: 10,000 AMD')).toBeInTheDocument();
    expect(confirm).toHaveBeenCalledTimes(1);
    expect(resolve).toHaveBeenCalledTimes(2);
    expect(resolve.mock.calls[0]?.[0]).toBe(confirm.mock.calls[0]?.[1]);
  });

  it('leaves a rejected amount editable', async () => {
    const user = userEvent.setup();
    const confirm = vi.fn(async () => {
      throw new ApiRequestError(400, 'VALIDATION_FAILED', 'rejected', {
        amount: ['This contribution is more than the amount still owed.'],
      });
    });
    renderForm(client({ confirm }));
    await user.selectOptions(await screen.findByRole('combobox', { name: 'Employee' }), 'employee-1');
    await user.type(screen.getByRole('textbox', { name: 'Amount' }), '10001');
    await user.click(screen.getByRole('button', { name: confirmPersonalPaymentLabel }));
    expect(await screen.findByRole('alert')).toHaveTextContent('more than the amount still owed');
    expect(screen.getByRole('textbox', { name: 'Amount' })).toBeEnabled();
    expect(screen.getByRole('combobox', { name: 'Employee' })).toBeEnabled();
    expect(screen.queryByRole('button', { name: checkPersonalContributionLabel })).not.toBeInTheDocument();
    expect(confirm).toHaveBeenCalledTimes(1);
  });

  it('offers only a refresh when the recorded payment cannot reload the purchase', async () => {
    const user = userEvent.setup();
    const confirm = vi.fn(async () => ({
      contributionId: 'contribution-1',
      reimbursementId: 'reimbursement-1',
      employeeId: 'employee-1',
      purchaseId: 'purchase-1',
      amount: '10000',
      currency: 'AMD',
      payableRemaining: '0',
      reimbursementDue: '10000',
    }));
    const get = vi.fn()
      .mockRejectedValueOnce(new ApiRequestError(500, 'INTERNAL_ERROR', 'Secret cash 30000'))
      .mockResolvedValueOnce({ ...detail, appliedAmount: '60000', remainingAmount: '0' });
    renderForm(client({ confirm }), purchases(get));
    await user.selectOptions(await screen.findByRole('combobox', { name: 'Employee' }), 'employee-1');
    await user.type(screen.getByRole('textbox', { name: 'Amount' }), '10000');
    await user.click(screen.getByRole('button', { name: confirmPersonalPaymentLabel }));
    expect(await screen.findByRole('alert')).toHaveTextContent('Personal payment recorded; purchase details could not be refreshed.');
    expect(screen.getByRole('alert')).not.toHaveTextContent('Secret cash');
    expect(screen.getByText('Total approved reimbursement due to this employee: 10,000 AMD')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: confirmPersonalPaymentLabel })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: checkPersonalContributionLabel })).not.toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: refreshPurchaseDetailsLabel }));
    expect(confirm).toHaveBeenCalledTimes(1);
    expect(get).toHaveBeenCalledTimes(2);
  });

  it('hides the action from a purchase reader and from a settled purchase', () => {
    const api = client();
    render(
      <ThemeProvider theme={theme}>
        <MemoryRouter>
          <PurchaseDetails
            client={purchases()}
            priceClient={prices}
            detail={detail}
            canAllocate={false}
            canCorrect={false}
            canConfirmPersonal={false}
            canSavePrice={false}
            personalContributions={api}
            onDirtyChange={() => undefined}
            onClose={() => undefined}
            onAllocated={() => undefined}
          />
        </MemoryRouter>
      </ThemeProvider>,
    );
    expect(screen.queryByRole('button', { name: confirmPersonalPaymentLabel })).not.toBeInTheDocument();
    expect(screen.queryByText('Nareh Buyer')).not.toBeInTheDocument();
    expect(screen.queryByText(/reimbursement/i)).not.toBeInTheDocument();
    expect(api.listEmployees).not.toHaveBeenCalled();
    expect(screen.getByText('Remaining: 10,000 AMD')).toBeInTheDocument();
    expect(screen.getAllByText('Actual cost: 60,000 AMD').length).toBeGreaterThan(0);
    renderForm(api, purchases(), { ...detail, remainingAmount: '0' });
    expect(screen.queryAllByRole('button', { name: confirmPersonalPaymentLabel })).toHaveLength(0);
  });

  it('asks to stay with an unresolved payment and to leave a dirty draft', async () => {
    const user = userEvent.setup();
    const confirm = vi.fn(async () => {
      throw new ApiRequestError(0, 'UNAVAILABLE', 'down');
    });
    const api = client({ confirm });
    const { unmount } = render(
      <ThemeProvider theme={theme}>
        <MemoryRouter>
          <PurchaseDetails
            client={purchases()}
            priceClient={prices}
            detail={detail}
            canAllocate={false}
            canCorrect={false}
            canConfirmPersonal
            canSavePrice={false}
            personalContributions={api}
            onDirtyChange={() => undefined}
            onClose={() => undefined}
            onAllocated={() => undefined}
          />
        </MemoryRouter>
      </ThemeProvider>,
    );
    await user.selectOptions(await screen.findByRole('combobox', { name: 'Employee' }), 'employee-1');
    await user.type(screen.getByRole('textbox', { name: 'Amount' }), '10000');
    await user.click(screen.getByRole('button', { name: 'Close' }));
    expect(await screen.findByRole('button', { name: 'Stay' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Leave' })).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Stay' }));
    await user.click(screen.getByRole('button', { name: confirmPersonalPaymentLabel }));
    expect(await screen.findByRole('alert')).toHaveTextContent(uncertainPersonalContributionMessage);
    await user.click(screen.getByRole('button', { name: 'Close' }));
    expect(await screen.findByText(personalContributionLockedMessage)).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Stay' })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Leave' })).not.toBeInTheDocument();
    unmount();
  });

  it('pages the employee names', async () => {
    const user = userEvent.setup();
    const listEmployees = vi.fn(async (_search: string, page = 1) => ({
      items: [{ id: `employee-${page}`, fullName: page === 1 ? 'Nareh Buyer' : 'Second Buyer' }],
      page,
      pageSize: 50,
      total: 51,
    }));
    renderForm(client({ listEmployees }));
    expect(await screen.findByRole('option', { name: 'Nareh Buyer' })).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Next employees' }));
    expect(await screen.findByRole('option', { name: 'Second Buyer' })).toBeInTheDocument();
    expect(listEmployees).toHaveBeenCalledWith('', 2);
  });
});
