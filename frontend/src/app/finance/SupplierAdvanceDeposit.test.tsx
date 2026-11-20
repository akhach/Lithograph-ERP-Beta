import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { Link, MemoryRouter } from 'react-router';
import { describe, expect, it, vi } from 'vitest';
import CssBaseline from '@mui/material/CssBaseline';
import { ThemeProvider } from '@mui/material/styles';
import { ApiRequestError, type CurrentUser } from '../api/client';
import { theme } from '../../theme/theme';
import type { Account } from './accountClient';
import { SupplierDepositForm } from './SupplierAdvanceDeposit';
import {
  canRecordSupplierAdvance,
  recordSupplierAdvancesPermission,
  type SupplierAdvanceClient,
  type SupplierAdvanceDetail,
} from './supplierAdvanceClient';
import { viewAccountsPermission } from './accountClient';
import { recordPurchasesPermission } from '../purchasing/purchaseClient';
import {
  checkSupplierDepositLabel,
  recordSupplierDepositLabel,
  refreshSupplierDepositLabel,
  supplierDepositMeaning,
} from './supplierAdvanceRecovery';

const cash: Account = {
  id: 'account-1',
  name: 'Desk cash',
  kind: 'cash',
  currency: 'AMD',
  openingAmount: '200000',
  openingOn: '2026-10-01',
  balance: '200000',
  recordedAt: '2026-10-01T00:00:00Z',
  responsibleEmployee: null,
};

const recorded: SupplierAdvanceDetail = {
  id: 'advance-1',
  supplierId: 'supplier-1',
  supplierName: 'Paper mill',
  supplierActive: true,
  amount: '50000',
  businessOn: '2026-10-10',
  available: '50000',
  applied: '0',
  voided: false,
  targetAdvanceId: 'advance-1',
  targetCorrectionId: null,
  accountId: cash.id,
  accountName: cash.name,
  applications: [],
  applicationPage: 1,
  applicationPageSize: 50,
  applicationTotal: 0,
  corrections: [],
};

const recorder: CurrentUser = {
  id: 'user-1',
  username: 'recorder',
  roles: ['Director'],
  permissions: [recordSupplierAdvancesPermission, viewAccountsPermission, recordPurchasesPermission],
};

function client(overrides: Partial<SupplierAdvanceClient> = {}): SupplierAdvanceClient {
  return {
    listSuppliers: vi.fn(async () => ({ items: [{ id: 'supplier-1', name: 'Paper mill' }], page: 1, pageSize: 50, total: 1 })),
    list: vi.fn(),
    read: vi.fn(async () => recorded),
    record: vi.fn(async () => ({
      id: 'advance-1',
      supplierId: 'supplier-1',
      amount: '50000',
      currency: 'AMD',
      businessOn: '2026-10-10',
      accountId: cash.id,
      accountName: cash.name,
      available: '50000',
    })),
    resolve: vi.fn(),
    apply: vi.fn(),
    resolveApplication: vi.fn(),
    release: vi.fn(),
    resolveRelease: vi.fn(),
    correct: vi.fn(),
    resolveCorrection: vi.fn(),
    ...overrides,
  };
}

function renderForm(advances: SupplierAdvanceClient) {
  return render(
    <ThemeProvider theme={theme}>
      <CssBaseline />
      <MemoryRouter>
        <Link to="/purchasing">Purchases</Link>
        <SupplierDepositForm
          client={advances}
          accounts={[cash]}
          onClose={() => undefined}
          onStay={() => undefined}
          onRecorded={() => undefined}
        />
      </MemoryRouter>
    </ThemeProvider>,
  );
}

async function fill(user: ReturnType<typeof userEvent.setup>) {
  await user.type(screen.getByRole('textbox', { name: 'Find a supplier' }), 'Paper');
  await user.click(screen.getByRole('button', { name: 'Search' }));
  await user.selectOptions(await screen.findByRole('combobox', { name: 'Supplier' }), 'supplier-1');
  await user.selectOptions(screen.getByRole('combobox', { name: 'Funding account' }), cash.id);
  await user.type(screen.getByRole('textbox', { name: 'Deposit amount' }), '50000');
  await user.type(screen.getByLabelText('Business date'), '2026-10-10');
}

describe('supplier deposit recording', () => {
  it('records money already paid without asking for an idempotency key', async () => {
    const user = userEvent.setup();
    const advances = client();
    renderForm(advances);
    expect(canRecordSupplierAdvance(recorder)).toBe(true);
    expect(screen.getByText(supplierDepositMeaning)).toBeInTheDocument();
    expect(screen.queryByText(cash.balance)).not.toBeInTheDocument();
    expect(screen.queryByLabelText(/idempotency/i)).not.toBeInTheDocument();
    await fill(user);
    await user.click(screen.getByRole('button', { name: recordSupplierDepositLabel }));
    expect(advances.record).toHaveBeenCalledWith({
      supplierId: 'supplier-1',
      accountId: cash.id,
      amount: '50000',
      businessOn: '2026-10-10',
    }, expect.any(String));
    expect(advances.apply).not.toHaveBeenCalled();
  });

  it('offers Stay and Leave for a draft, then keeps the original deposit when the response is lost', async () => {
    const user = userEvent.setup();
    const record = vi.fn(async (_body: { supplierId: string; accountId: string; amount: string; businessOn: string }, key: string) => {
      void key;
      throw new ApiRequestError(0, 'UNAVAILABLE', 'The server could not be reached.');
    });
    const resolve = vi.fn(async () => ({
      id: 'advance-1',
      supplierId: 'supplier-1',
      amount: '50000',
      currency: 'AMD',
      businessOn: '2026-10-10',
      available: '50000',
    }));
    const advances = client({ record, resolve });
    renderForm(advances);
    await user.type(screen.getByRole('textbox', { name: 'Find a supplier' }), 'Paper');
    await user.click(screen.getByRole('link', { name: 'Purchases' }));
    expect(await screen.findByRole('dialog', { name: 'You have unsaved changes' })).toHaveTextContent('Leave');
    await user.click(screen.getByRole('button', { name: 'Stay' }));
    await fill(user);
    await user.click(screen.getByRole('button', { name: recordSupplierDepositLabel }));
    expect(await screen.findByRole('button', { name: checkSupplierDepositLabel })).toBeEnabled();
    expect(screen.getByRole('button', { name: recordSupplierDepositLabel })).toBeDisabled();
    expect(screen.getByRole('alert')).toHaveTextContent('A second deposit was not sent.');
    await user.click(screen.getByRole('link', { name: 'Purchases' }));
    const held = await screen.findByRole('dialog', { name: 'Stay with this supplier deposit' });
    expect(held).toHaveTextContent('Stay here until it is confirmed.');
    expect(screen.queryByRole('button', { name: 'Leave' })).not.toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Stay' }));
    await user.click(screen.getByRole('button', { name: checkSupplierDepositLabel }));
    expect(record).toHaveBeenCalledTimes(1);
    expect(resolve).toHaveBeenCalledWith(record.mock.calls[0][1]);
  });

  it('refreshes a recorded deposit without posting it again', async () => {
    const user = userEvent.setup();
    const record = vi.fn(async () => ({
      id: 'advance-1',
      supplierId: 'supplier-1',
      amount: '50000',
      currency: 'AMD',
      businessOn: '2026-10-10',
      available: '50000',
    }));
    const read = vi.fn()
      .mockRejectedValueOnce(new ApiRequestError(503, 'HTTP_ERROR', 'down'))
      .mockResolvedValueOnce(recorded);
    const advances = client({ record, read });
    renderForm(advances);
    await fill(user);
    await user.click(screen.getByRole('button', { name: recordSupplierDepositLabel }));
    expect(await screen.findByRole('button', { name: refreshSupplierDepositLabel })).toBeEnabled();
    await user.click(screen.getByRole('button', { name: refreshSupplierDepositLabel }));
    await waitFor(() => expect(read).toHaveBeenCalledTimes(2));
    expect(record).toHaveBeenCalledTimes(1);
    expect(read).toHaveBeenCalledWith('advance-1');
  });
});
