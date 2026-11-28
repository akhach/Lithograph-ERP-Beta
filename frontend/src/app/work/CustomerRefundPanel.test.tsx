import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter, Route, Routes } from 'react-router';
import { describe, expect, it, vi } from 'vitest';
import { ApiRequestError, type CurrentUser } from '../api/client';
import { type Account, type AccountsClient } from '../finance/accountClient';
import {
  canRecordCustomerRefund,
  recordCustomerRefundsPermission,
  type CustomerRefundClient,
  type CustomerRefundFacts,
  type CustomerRefundResult,
} from '../finance/customerRefundClient';
import { viewAccountsPermission } from '../finance/accountClient';
import { viewCustomerMoneyPermission } from '../finance/receiptClient';
import {
  checkCustomerRefundLabel,
  customerRefundFiguresChangedMessage,
  customerRefundFiguresUnreadableMessage,
  customerRefundLockedMessage,
  customerRefundMeaning,
  customerRefundNotConfirmedMessage,
  recordCustomerRefundLabel,
  refreshCustomerRefundFiguresLabel,
  uncertainCustomerRefundMessage,
} from '../finance/customerRefundRecovery';
import { checkDecisionLabel, confirmDecisionLabel, previewDecisionLabel, retainChargeLabel } from './cancellationDecisionRecovery';
import { canUseCancellationDecision, type CancellationDecisionClient, type CancellationDecisionRecord } from './cancellationDecisionClient';
import { CustomerRefundPanel } from './CustomerRefundPanel';
import { OrderDetailsPage } from './OrderDetailsPage';
import { ProjectDetailsPage } from './ProjectDetailsPage';
import { editWorkPermission, viewWorkPermission, type OrderDetail, type OrderDetailsClient, type ProjectClient, type ProjectDetail, type ProjectOrderPage } from './workClient';

const ownerId = 'aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa';
const decisionId = 'bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb';

const recorder: CurrentUser = {
  id: 'user-2',
  username: 'refund-recorder',
  roles: ['Refund desk'],
  permissions: [recordCustomerRefundsPermission, viewAccountsPermission, viewCustomerMoneyPermission, viewWorkPermission],
};

const restricted: CurrentUser = {
  ...recorder,
  permissions: [viewWorkPermission, viewCustomerMoneyPermission, viewAccountsPermission],
};

const openFacts: CustomerRefundFacts = {
  decisionId,
  authorizedAmount: '100000',
  paidAmount: '0',
  remainingAmount: '100000',
  currency: 'AMD',
};

const halfFacts: CustomerRefundFacts = {
  ...openFacts,
  paidAmount: '50000',
  remainingAmount: '50000',
};

const recorded: CustomerRefundResult = {
  refundId: 'cccccccc-cccc-4ccc-8ccc-cccccccccccc',
  accountId: 'acct-cash',
  amount: '50000',
  businessOn: '2026-10-16',
  recorded: customerRefundMeaning,
  ...halfFacts,
};

const cash: Account = {
  id: 'acct-cash',
  name: 'Desk cash',
  kind: 'cash',
  currency: 'AMD',
  openingAmount: '80000',
  openingOn: '2026-10-10',
  balance: '80000',
  recordedAt: '2026-10-10T00:00:00.000Z',
  responsibleEmployee: null,
};

const foreign: Account = { ...cash, id: 'acct-usd', name: 'Dollar drawer', currency: 'USD' };

function setupUser() {
  return userEvent.setup({ delay: null });
}

function accounts(): AccountsClient {
  return {
    list: vi.fn(async () => ({ accounts: [cash, foreign], currency: 'AMD', balanceTotal: '80000', page: 1, pageSize: 100, totalCount: 2 })),
    read: vi.fn(),
    history: vi.fn(),
    create: vi.fn(),
    resolve: vi.fn(),
  };
}

function refunds(overrides: Partial<CustomerRefundClient> = {}): CustomerRefundClient {
  return {
    read: vi.fn(async () => openFacts),
    record: vi.fn(async () => recorded),
    resolve: vi.fn(async () => recorded),
    ...overrides,
  };
}

function renderPanel(user: CurrentUser, client: CustomerRefundClient, projectChild = false) {
  return render(
    <CustomerRefundPanel user={user} ownerKind="order" ownerId={ownerId} projectChild={projectChild} client={client} accounts={accounts()} />,
  );
}

async function fill(user: ReturnType<typeof setupUser>, amount = '50000') {
  await screen.findByRole('option', { name: 'Desk cash (cash)' });
  await user.selectOptions(screen.getByRole('combobox', { name: 'Account' }), 'acct-cash');
  await user.type(screen.getByRole('textbox', { name: 'Amount (AMD)' }), amount);
  fireEvent.change(screen.getByLabelText('Business date'), { target: { value: '2026-10-16' } });
}

describe('Customer refund payout form', () => {
  it('recovers a lost payout without a second post', async () => {
    const user = setupUser();
    const record = vi.fn(async (body: {
      idempotencyKey: string;
      decisionId: string;
      accountId: string;
      amount: string;
      businessOn: string;
    }) => {
      expect(body).toMatchObject({ decisionId, accountId: 'acct-cash', amount: '50000', businessOn: '2026-10-16' });
      expect(body).not.toHaveProperty('authorizedAmount');
      throw new ApiRequestError(0, 'UNAVAILABLE', 'The server could not be reached.');
    });
    const read = vi.fn()
      .mockResolvedValueOnce(openFacts)
      .mockResolvedValueOnce(openFacts)
      .mockResolvedValue(halfFacts);
    const resolve = vi.fn(async () => recorded);
    const client = refunds({ record, read, resolve });
    renderPanel(recorder, client);
    await fill(user);
    await user.click(screen.getByRole('button', { name: recordCustomerRefundLabel }));
    expect(await screen.findByRole('button', { name: checkCustomerRefundLabel })).toBeEnabled();
    expect(screen.getByRole('button', { name: recordCustomerRefundLabel })).toBeDisabled();
    await user.click(screen.getByRole('button', { name: checkCustomerRefundLabel }));
    const saved = await screen.findByRole('region', { name: recordCustomerRefundLabel });
    expect(saved).toHaveTextContent('Amount paid back: 50,000 AMD');
    expect(saved).toHaveTextContent('Amount still to refund: 50,000 AMD');
    expect(saved).toHaveTextContent(customerRefundMeaning);
    expect(record).toHaveBeenCalledTimes(1);
    expect(record.mock.calls[0][0]).not.toHaveProperty('remainingAmount');
    expect(resolve).toHaveBeenCalledWith(record.mock.calls[0][0].idempotencyKey);
    expect(screen.queryByRole('button', { name: checkCustomerRefundLabel })).not.toBeInTheDocument();
  });

  it('keeps a rejected amount editable', async () => {
    const user = setupUser();
    const record = vi.fn(async () => {
      throw new ApiRequestError(422, 'VALIDATION', 'restricted-desk', { amount: ['This refund is more than the amount still to refund.'] });
    });
    const client = refunds({ record });
    renderPanel(recorder, client);
    await fill(user, '100001');
    await user.click(screen.getByRole('button', { name: recordCustomerRefundLabel }));
    expect(await screen.findByRole('alert')).toHaveTextContent('This refund is more than the amount still to refund.');
    expect(screen.getByRole('textbox', { name: 'Amount (AMD)' })).toHaveValue('100001');
    expect(screen.getByRole('button', { name: recordCustomerRefundLabel })).toBeEnabled();
    expect(screen.queryByText('restricted-desk')).not.toBeInTheDocument();
    expect(record).toHaveBeenCalledTimes(1);
  });

  it('keeps the entered amount when the figures change before posting', async () => {
    const user = setupUser();
    const record = vi.fn();
    const read = vi.fn()
      .mockResolvedValueOnce(openFacts)
      .mockResolvedValue({ ...openFacts, paidAmount: '60000', remainingAmount: '40000' });
    renderPanel(recorder, refunds({ record, read }));
    await fill(user, '50000');
    await user.click(screen.getByRole('button', { name: recordCustomerRefundLabel }));
    const region = await screen.findByRole('region', { name: recordCustomerRefundLabel });
    expect(region).toHaveTextContent(customerRefundFiguresChangedMessage);
    expect(region).toHaveTextContent('Amount paid back: 60,000 AMD');
    expect(region).toHaveTextContent('Amount still to refund: 40,000 AMD');
    expect(screen.getByRole('textbox', { name: 'Amount (AMD)' })).toHaveValue('50000');
    expect(record).not.toHaveBeenCalled();
  });

  it('shows a finished authorization without a payout action', async () => {
    renderPanel(recorder, refunds({
      read: vi.fn(async () => ({ ...openFacts, paidAmount: '100000', remainingAmount: '0' })),
    }));
    const region = await screen.findByRole('region', { name: recordCustomerRefundLabel });
    expect(region).toHaveTextContent('Amount authorized for refund: 100,000 AMD');
    expect(region).toHaveTextContent('Amount paid back: 100,000 AMD');
    expect(region).toHaveTextContent('Amount still to refund: 0 AMD');
    expect(screen.queryByRole('button', { name: recordCustomerRefundLabel })).not.toBeInTheDocument();
    expect(screen.queryByRole('combobox', { name: 'Account' })).not.toBeInTheDocument();
  });

  it('offers nothing on a project child or without an authorization', async () => {
    const child = refunds();
    const { unmount } = renderPanel(recorder, child, true);
    expect(screen.queryByRole('region', { name: recordCustomerRefundLabel })).not.toBeInTheDocument();
    expect(child.read).not.toHaveBeenCalled();
    unmount();

    const none = refunds({
      read: vi.fn(async () => ({ ...openFacts, authorizedAmount: '0', paidAmount: '0', remainingAmount: '0' })),
    });
    renderPanel(recorder, none);
    await waitFor(() => expect(none.read).toHaveBeenCalled());
    expect(screen.queryByRole('region', { name: recordCustomerRefundLabel })).not.toBeInTheDocument();
    expect(screen.queryByText('100,000')).not.toBeInTheDocument();
  });

  it('hides the payout from a viewer who lacks a required permission', async () => {
    const client = refunds({
      read: vi.fn(async () => {
        throw new ApiRequestError(403, 'FORBIDDEN', 'restricted-desk North Press 150000 City bank');
      }),
    });
    const { unmount } = renderPanel(restricted, client);
    expect(screen.queryByRole('region', { name: recordCustomerRefundLabel })).not.toBeInTheDocument();
    expect(screen.queryByText(/150000|North Press|City bank|restricted-desk/)).not.toBeInTheDocument();
    expect(client.read).not.toHaveBeenCalled();
    expect(canRecordCustomerRefund(restricted)).toBe(false);
    unmount();

    renderPanel(recorder, client);
    await waitFor(() => expect(client.read).toHaveBeenCalled());
    expect(screen.queryByText('restricted-desk')).not.toBeInTheDocument();
    expect(screen.queryByText('North Press')).not.toBeInTheDocument();
    expect(screen.queryByText('150000')).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: recordCustomerRefundLabel })).not.toBeInTheDocument();
  });

  it('does not claim failure or post again when recovery is forbidden', async () => {
    const user = setupUser();
    const record = vi.fn(async () => {
      throw new ApiRequestError(0, 'UNAVAILABLE', 'The server could not be reached.');
    });
    const resolve = vi.fn(async () => {
      throw new ApiRequestError(403, 'FORBIDDEN', 'restricted-desk North Press City bank');
    });
    renderPanel(recorder, refunds({ record, resolve }));
    await fill(user);
    await user.click(screen.getByRole('button', { name: recordCustomerRefundLabel }));
    await user.click(await screen.findByRole('button', { name: checkCustomerRefundLabel }));
    expect(await screen.findByRole('alert')).toHaveTextContent(customerRefundNotConfirmedMessage);
    expect(screen.queryByText('restricted-desk')).not.toBeInTheDocument();
    expect(screen.queryByText('North Press')).not.toBeInTheDocument();
    expect(screen.queryByText(/failed/i)).not.toBeInTheDocument();
    expect(record).toHaveBeenCalledTimes(1);
    expect(screen.getByRole('button', { name: recordCustomerRefundLabel })).toBeDisabled();
  });

  it('offers a read-only refresh when the recorded figures cannot be reread', async () => {
    const user = setupUser();
    const record = vi.fn(async () => recorded);
    const read = vi.fn()
      .mockResolvedValueOnce(openFacts)
      .mockResolvedValueOnce(openFacts)
      .mockRejectedValueOnce(new ApiRequestError(500, 'INTERNAL_ERROR', 'restricted-desk'))
      .mockResolvedValue(halfFacts);
    renderPanel(recorder, refunds({ record, read }));
    await fill(user);
    await user.click(screen.getByRole('button', { name: recordCustomerRefundLabel }));
    const stale = await screen.findByRole('region', { name: recordCustomerRefundLabel });
    expect(stale).toHaveTextContent(customerRefundFiguresUnreadableMessage);
    expect(stale).toHaveTextContent('Amount paid back: 50,000 AMD');
    expect(stale).toHaveTextContent('Amount still to refund: 50,000 AMD');
    expect(screen.queryByText('restricted-desk')).not.toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: refreshCustomerRefundFiguresLabel }));
    expect(await screen.findByRole('region', { name: recordCustomerRefundLabel })).not.toHaveTextContent(customerRefundFiguresUnreadableMessage);
    expect(record).toHaveBeenCalledTimes(1);
  });

  it('recovers a committed payout whose result read was forbidden', async () => {
    const user = setupUser();
    const unresolved = vi.fn();
    const record = vi.fn(async (body: { idempotencyKey: string }) => {
      expect(body.idempotencyKey).not.toBe('');
      throw new ApiRequestError(403, 'FORBIDDEN', 'restricted-desk North Press 150000 City bank');
    });
    const resolve = vi.fn()
      .mockRejectedValueOnce(new ApiRequestError(403, 'FORBIDDEN', 'restricted-desk North Press 150000 City bank'))
      .mockResolvedValueOnce(recorded);
    const read = vi.fn()
      .mockResolvedValueOnce(openFacts)
      .mockResolvedValueOnce(openFacts)
      .mockResolvedValue(halfFacts);
    const client = refunds({ record, resolve, read });
    render(
      <CustomerRefundPanel user={recorder} ownerKind="order" ownerId={ownerId} client={client} accounts={accounts()} onUnresolved={unresolved} />,
    );
    await fill(user);
    await user.click(screen.getByRole('button', { name: recordCustomerRefundLabel }));
    expect(await screen.findByRole('alert')).toHaveTextContent(uncertainCustomerRefundMessage);
    expect(screen.getByRole('button', { name: recordCustomerRefundLabel })).toBeDisabled();
    expect(unresolved).toHaveBeenLastCalledWith(true);
    await user.click(screen.getByRole('button', { name: checkCustomerRefundLabel }));
    expect(await screen.findByRole('alert')).toHaveTextContent(customerRefundNotConfirmedMessage);
    expect(screen.queryByText(/restricted-desk|North Press|City bank|150000/)).not.toBeInTheDocument();
    expect(screen.getByRole('button', { name: recordCustomerRefundLabel })).toBeDisabled();
    expect(unresolved).toHaveBeenLastCalledWith(true);
    expect(record).toHaveBeenCalledTimes(1);
    await user.click(screen.getByRole('button', { name: checkCustomerRefundLabel }));
    const saved = await screen.findByRole('region', { name: recordCustomerRefundLabel });
    expect(saved).toHaveTextContent('Amount paid back: 50,000 AMD');
    expect(saved).toHaveTextContent('Amount still to refund: 50,000 AMD');
    expect(record).toHaveBeenCalledTimes(1);
    expect(resolve).toHaveBeenCalledTimes(2);
    const postedKey = record.mock.calls[0][0].idempotencyKey;
    expect(resolve).toHaveBeenNthCalledWith(1, postedKey);
    expect(resolve).toHaveBeenNthCalledWith(2, postedKey);
  });

  it('does not offer another payout when the figures refresh is forbidden', async () => {
    const user = setupUser();
    const record = vi.fn(async () => recorded);
    const read = vi.fn()
      .mockResolvedValueOnce(openFacts)
      .mockResolvedValueOnce(openFacts)
      .mockRejectedValue(new ApiRequestError(403, 'FORBIDDEN', 'restricted-desk North Press 150000 City bank'));
    renderPanel(recorder, refunds({ record, read }));
    await fill(user);
    await user.click(screen.getByRole('button', { name: recordCustomerRefundLabel }));
    const stale = await screen.findByRole('region', { name: recordCustomerRefundLabel });
    expect(stale).toHaveTextContent(customerRefundFiguresUnreadableMessage);
    expect(stale).toHaveTextContent('Amount paid back: 50,000 AMD');
    expect(stale).toHaveTextContent('Amount still to refund: 50,000 AMD');
    expect(screen.queryByRole('button', { name: recordCustomerRefundLabel })).not.toBeInTheDocument();
    expect(screen.queryByText(/restricted-desk|North Press|City bank|150000/)).not.toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: refreshCustomerRefundFiguresLabel }));
    expect(await screen.findByRole('status')).toHaveTextContent(customerRefundFiguresUnreadableMessage);
    expect(screen.queryByRole('button', { name: recordCustomerRefundLabel })).not.toBeInTheDocument();
    expect(record).toHaveBeenCalledTimes(1);
  });

  it('does not post when the figures cannot be checked first', async () => {
    const user = setupUser();
    const record = vi.fn();
    const read = vi.fn()
      .mockResolvedValueOnce(openFacts)
      .mockRejectedValueOnce(new ApiRequestError(403, 'FORBIDDEN', 'restricted-desk North Press 150000 City bank'));
    renderPanel(recorder, refunds({ record, read }));
    await fill(user);
    await user.click(screen.getByRole('button', { name: recordCustomerRefundLabel }));
    expect(await screen.findByRole('alert')).toHaveTextContent('The payout figures could not be checked. The refund was not sent.');
    expect(screen.getByRole('textbox', { name: 'Amount (AMD)' })).toHaveValue('50000');
    expect(screen.getByRole('button', { name: recordCustomerRefundLabel })).toBeEnabled();
    expect(screen.queryByRole('button', { name: checkCustomerRefundLabel })).not.toBeInTheDocument();
    expect(screen.queryByText(/restricted-desk|North Press|City bank|150000/)).not.toBeInTheDocument();
    expect(record).not.toHaveBeenCalled();
  });

  it('keeps an unresolved payout when a later authorization refresh arrives', async () => {
    const user = setupUser();
    const record = vi.fn(async () => {
      throw new ApiRequestError(403, 'FORBIDDEN', 'restricted-desk');
    });
    const read = vi.fn(async () => openFacts);
    const client = refunds({ record, read });
    const view = render(
      <CustomerRefundPanel user={recorder} ownerKind="order" ownerId={ownerId} client={client} accounts={accounts()} authorizationVersion={0} />,
    );
    await fill(user);
    await user.click(screen.getByRole('button', { name: recordCustomerRefundLabel }));
    expect(await screen.findByRole('button', { name: checkCustomerRefundLabel })).toBeEnabled();
    const reads = read.mock.calls.length;
    view.rerender(
      <CustomerRefundPanel user={recorder} ownerKind="order" ownerId={ownerId} client={client} accounts={accounts()} authorizationVersion={1} />,
    );
    expect(screen.getByRole('button', { name: checkCustomerRefundLabel })).toBeEnabled();
    expect(screen.getByRole('button', { name: recordCustomerRefundLabel })).toBeDisabled();
    expect(read).toHaveBeenCalledTimes(reads);
    expect(record).toHaveBeenCalledTimes(1);
  });
});

const cancelledOrder: OrderDetail = {
  id: ownerId,
  referenceNumber: 'ORD-2026-000014',
  kind: 'standalone',
  projectId: null,
  projectReferenceNumber: null,
  customer: { kind: 'company', id: 'company-1', name: 'North Press' },
  representative: null,
  orderTypeId: 'type-1',
  orderTypeName: 'Poster',
  title: 'Reception cover',
  description: 'Cover',
  quantity: 1,
  workState: 'in_production',
  workFinishedAt: null,
  cancelledAt: '2026-10-16T12:00:00.000Z',
  cancellationReason: 'Stopped',
  deadline: null,
  isUrgent: false,
  settlementState: 'unavailable',
  derivedStatus: 'cancelled',
  version: 4,
  team: [],
  activity: [],
  folders: [],
  timeZone: 'Asia/Yerevan',
  defaultDeadlineTime: '18:00',
  images: [],
  checklist: [],
  canApprovePrice: false,
  agreedPrice: {
    sequence: 1,
    amount: 150000,
    currency: 'AMD',
    taxTreatment: 'includes_tax',
    cancellationTreatmentPending: false,
    history: [],
  },
  receivable: {
    obligationId: 'obligation-1',
    amount: 150000,
    currency: 'AMD',
    cancellationTreatment: 'resolved',
    adjustments: [],
  },
};

function pageOrders(): OrderDetailsClient {
  return {
    getOrder: vi.fn(async () => cancelledOrder),
    updateOrder: vi.fn(),
    finishOrder: vi.fn(),
    reopenOrder: vi.fn(),
    cancelOrder: vi.fn(),
    listOrderTypes: vi.fn(async () => [{ id: 'type-1', name: 'Poster', isActive: true, version: 1 }]),
    listAssignmentCandidates: vi.fn(async () => []),
    uploadImage: vi.fn(),
    searchCompanyContacts: vi.fn(async () => ({ items: [], page: 1, pageSize: 20, total: 0 })),
  };
}

function renderOrder(user: CurrentUser, client: CustomerRefundClient) {
  const orders = pageOrders();
  render(
    <MemoryRouter initialEntries={[`/orders/${cancelledOrder.id}`]}>
      <Routes>
        <Route path="orders/:orderId" element={<OrderDetailsPage user={user} client={orders} refundClient={client} accountsClient={accounts()} />} />
        <Route path="orders" element={<div>Orders home</div>} />
      </Routes>
    </MemoryRouter>,
  );
  return orders;
}

describe('Customer refund on the order', () => {
  it('uses Stay and Leave for an unsaved amount and blocks leaving a lost payout', async () => {
    const user = setupUser();
    const record = vi.fn(async () => {
      throw new ApiRequestError(0, 'UNAVAILABLE', 'The server could not be reached.');
    });
    const orders = renderOrder(recorder, refunds({ record }));
    expect(await screen.findByText('Reception cover')).toBeInTheDocument();
    expect(screen.queryByRole('textbox', { name: retainChargeLabel })).not.toBeInTheDocument();
    await fill(user);
    await user.click(screen.getByRole('button', { name: recordCustomerRefundLabel }));
    expect(await screen.findByRole('button', { name: checkCustomerRefundLabel })).toBeInTheDocument();
    const link = document.createElement('a');
    link.href = '/orders';
    link.textContent = 'Back to orders';
    document.body.append(link);
    await user.click(link);
    const dialog = await screen.findByRole('dialog', { name: 'Stay on this order' });
    expect(dialog).toHaveTextContent(customerRefundLockedMessage);
    expect(screen.queryByRole('button', { name: 'Leave' })).not.toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Stay' }));
    expect(screen.getByText('Reception cover')).toBeInTheDocument();
    expect(orders.updateOrder).not.toHaveBeenCalled();
    expect(orders.getOrder).toHaveBeenCalledTimes(1);
    expect(record).toHaveBeenCalledTimes(1);
    link.remove();
  });

  it('offers Leave for an amount that has not been submitted', async () => {
    const user = setupUser();
    const record = vi.fn();
    renderOrder(recorder, refunds({ record }));
    await screen.findByRole('textbox', { name: 'Amount (AMD)' });
    await user.type(screen.getByRole('textbox', { name: 'Amount (AMD)' }), '50000');
    const link = document.createElement('a');
    link.href = '/orders';
    link.textContent = 'Back to orders';
    document.body.append(link);
    await user.click(link);
    expect(await screen.findByRole('dialog', { name: 'You have unsaved changes' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Leave' })).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Stay' }));
    expect(await screen.findByRole('textbox', { name: 'Amount (AMD)' })).toHaveValue('50000');
    expect(record).not.toHaveBeenCalled();
    link.remove();
  });

  it('refreshes the Director summary without reloading the work record', async () => {
    const user = setupUser();
    const director: CurrentUser = {
      ...recorder,
      username: 'director',
      roles: ['Director'],
      permissions: [...recorder.permissions, editWorkPermission],
    };
    const saved: CancellationDecisionRecord = {
      decisionId,
      ownerKind: 'order',
      ownerId,
      retainedAmount: '50000',
      receivableBefore: '150000',
      allocatedBefore: '150000',
      refundDue: '100000',
      paidAmount: '0',
      remainingAmount: '100000',
      currentRemaining: '0',
      notPaid: '',
    };
    const decisions: CancellationDecisionClient = {
      preview: vi.fn(),
      decide: vi.fn(),
      resolve: vi.fn(),
      read: vi.fn()
        .mockResolvedValueOnce(saved)
        .mockResolvedValue({ ...saved, paidAmount: '50000', remainingAmount: '50000' }),
    };
    const orders = pageOrders();
    render(
      <MemoryRouter initialEntries={[`/orders/${cancelledOrder.id}`]}>
        <Routes>
          <Route
            path="orders/:orderId"
            element={(
              <OrderDetailsPage
                user={director}
                client={orders}
                decisionClient={decisions}
                refundClient={refunds()}
                accountsClient={accounts()}
              />
            )}
          />
        </Routes>
      </MemoryRouter>,
    );
    await fill(user);
    await user.click(screen.getByRole('button', { name: recordCustomerRefundLabel }));
    expect(await screen.findByText('Amount paid back: 50,000 AMD')).toBeInTheDocument();
    await waitFor(() => expect(decisions.read).toHaveBeenCalledTimes(2));
    expect(screen.getByText('Reception cover')).toBeInTheDocument();
    expect(orders.getOrder).toHaveBeenCalledTimes(1);
    expect(orders.updateOrder).not.toHaveBeenCalled();
  });

  it('blocks leaving after a forbidden payout response', async () => {
    const user = setupUser();
    const record = vi.fn(async () => {
      throw new ApiRequestError(403, 'FORBIDDEN', 'restricted-desk North Press 150000');
    });
    const orders = renderOrder(recorder, refunds({ record }));
    await fill(user);
    await user.click(screen.getByRole('button', { name: recordCustomerRefundLabel }));
    expect(await screen.findByRole('button', { name: checkCustomerRefundLabel })).toBeInTheDocument();
    const link = document.createElement('a');
    link.href = '/orders';
    link.textContent = 'Back to orders';
    document.body.append(link);
    await user.click(link);
    const dialog = await screen.findByRole('dialog', { name: 'Stay on this order' });
    expect(dialog).toHaveTextContent(customerRefundLockedMessage);
    expect(screen.queryByRole('button', { name: 'Leave' })).not.toBeInTheDocument();
    expect(record).toHaveBeenCalledTimes(1);
    expect(orders.getOrder).toHaveBeenCalledTimes(1);
    link.remove();
  });

  it('shows an empty payout form after the Director confirms on this page', async () => {
    const user = setupUser();
    const director = decisionUser();
    const refund = unseenThenAuthorized();
    const decisions = decisionFlow('order', ownerId);
    const orders = pageOrders();
    render(
      <MemoryRouter initialEntries={[`/orders/${cancelledOrder.id}`]}>
        <Routes>
          <Route
            path="orders/:orderId"
            element={(
              <OrderDetailsPage
                user={director}
                client={orders}
                decisionClient={decisions}
                refundClient={refund}
                accountsClient={accounts()}
              />
            )}
          />
        </Routes>
      </MemoryRouter>,
    );
    expect(canUseCancellationDecision(director)).toBe(true);
    expect(canRecordCustomerRefund(director)).toBe(true);
    expect(canUseCancellationDecision(recorder)).toBe(false);
    await screen.findByRole('textbox', { name: retainChargeLabel });
    await waitFor(() => expect(refund.read).toHaveBeenCalledTimes(1));
    expect(screen.queryByRole('button', { name: recordCustomerRefundLabel })).not.toBeInTheDocument();
    await user.type(screen.getByRole('textbox', { name: retainChargeLabel }), '50000');
    await user.click(screen.getByRole('button', { name: previewDecisionLabel }));
    expect(await screen.findByText('Amount committed to refund: 100,000 AMD')).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: confirmDecisionLabel }));
    expect(await screen.findByRole('textbox', { name: 'Amount (AMD)' })).toHaveValue('');
    expect(screen.getByRole('combobox', { name: 'Account' })).toHaveValue('');
    expect(screen.getByText('Reception cover')).toBeInTheDocument();
    expect(refund.record).not.toHaveBeenCalled();
    expect(decisions.decide).toHaveBeenCalledTimes(1);
    expect(orders.getOrder).toHaveBeenCalledTimes(1);
    expect(orders.updateOrder).not.toHaveBeenCalled();
  });
});

const cancelledProject: ProjectDetail = {
  id: 'project-1',
  referenceNumber: 'PRJ-2026-000004',
  customer: { kind: 'company', id: 'company-1', name: 'North Press' },
  representative: null,
  title: 'Lobby refresh',
  description: 'Refresh the lobby signs.',
  deadline: null,
  isUrgent: false,
  workFinishedAt: null,
  cancelledAt: '2026-10-16T12:00:00.000Z',
  cancellationReason: 'Stopped',
  settlementState: 'unavailable',
  derivedStatus: 'cancelled',
  version: 3,
  team: [],
  activity: [],
  images: [],
  folders: [],
  timeZone: 'Asia/Yerevan',
  defaultDeadlineTime: '18:00',
  finishedChildCount: 0,
  unfinishedChildCount: 0,
  cancelledChildCount: 0,
  agreedPrice: {
    sequence: 1,
    amount: 150000,
    currency: 'AMD',
    taxTreatment: 'includes_tax',
    cancellationTreatmentPending: true,
    history: [],
  },
  receivable: {
    obligationId: 'obligation-1',
    amount: 150000,
    currency: 'AMD',
    cancellationTreatment: 'pending',
    adjustments: [],
  },
};

const projectOrders: ProjectOrderPage = {
  items: [],
  page: 1,
  pageSize: 20,
  total: 0,
  finishedCount: 0,
  unfinishedCount: 0,
  cancelledCount: 0,
};

function decisionUser(): CurrentUser {
  return {
    ...recorder,
    username: 'director',
    roles: ['Director'],
    permissions: [...recorder.permissions, editWorkPermission],
  };
}

function decisionFlow(ownerKind: 'order' | 'project', id: string, recover = false): CancellationDecisionClient {
  const saved: CancellationDecisionRecord = {
    decisionId,
    ownerKind,
    ownerId: id,
    retainedAmount: '50000',
    receivableBefore: '150000',
    allocatedBefore: '150000',
    refundDue: '100000',
    paidAmount: '0',
    remainingAmount: '100000',
    currentRemaining: '0',
    notPaid: 'This refund has not been paid.',
  };
  return {
    preview: vi.fn(async () => ({
      ownerKind,
      ownerId: id,
      retainedAmount: '50000',
      receivableBefore: '150000',
      allocatedAmount: '150000',
      adjustment: '-100000',
      refundDue: '100000',
      noMovement: 'No money moves.',
      notCredit: 'The excess is due to the customer. It is not unapplied credit.',
      confirmation: 'preview-token',
    })),
    decide: vi.fn(async () => {
      if (recover) {
        throw new ApiRequestError(0, 'UNAVAILABLE', 'The server could not be reached.');
      }
      return {
        decisionId,
        ownerKind,
        ownerId: id,
        retainedAmount: '50000',
        receivableBefore: '150000',
        allocatedAmount: '150000',
        adjustment: '-100000',
        refundDue: '100000',
      };
    }),
    resolve: vi.fn(async () => ({
      decisionId,
      ownerKind,
      ownerId: id,
      retainedAmount: '50000',
      receivableBefore: '150000',
      allocatedAmount: '150000',
      adjustment: '-100000',
      refundDue: '100000',
    })),
    read: vi.fn()
      .mockRejectedValueOnce(new ApiRequestError(404, 'NOT_FOUND', 'This decision could not be matched.'))
      .mockResolvedValue(saved),
  };
}

function unseenThenAuthorized(): CustomerRefundClient {
  return refunds({
    read: vi.fn()
      .mockRejectedValueOnce(new ApiRequestError(404, 'NOT_FOUND', 'restricted-desk North Press 150000'))
      .mockResolvedValue(openFacts),
    record: vi.fn(),
  });
}

function projectClient(): ProjectClient {
  return {
    listProjects: vi.fn(),
    getProject: vi.fn(async () => cancelledProject),
    listProjectOrders: vi.fn(async () => projectOrders),
    createProject: vi.fn(),
    resolveProjectCreation: vi.fn(),
    updateProject: vi.fn(),
    finishProject: vi.fn(),
    reopenProject: vi.fn(),
    cancelProject: vi.fn(),
    listAssignmentCandidates: vi.fn(async () => []),
    searchCompanyContacts: vi.fn(async () => ({ items: [], page: 1, pageSize: 20, total: 0 })),
    uploadImage: vi.fn(),
    readClock: vi.fn(),
  };
}

describe('Customer refund on the project', () => {
  it('shows an empty payout form after the Director recovers a decision on this page', async () => {
    const user = setupUser();
    const director = decisionUser();
    const refund = unseenThenAuthorized();
    const decisions = decisionFlow('project', cancelledProject.id, true);
    const projects = projectClient();
    render(
      <MemoryRouter initialEntries={[`/projects/${cancelledProject.id}`]}>
        <Routes>
          <Route
            path="projects/:projectId"
            element={(
              <ProjectDetailsPage
                user={director}
                client={projects}
                decisionClient={decisions}
                refundClient={refund}
                accountsClient={accounts()}
              />
            )}
          />
        </Routes>
      </MemoryRouter>,
    );
    await screen.findByRole('textbox', { name: retainChargeLabel });
    await waitFor(() => expect(refund.read).toHaveBeenCalledTimes(1));
    expect(screen.queryByRole('button', { name: recordCustomerRefundLabel })).not.toBeInTheDocument();
    expect(screen.queryByText(/restricted-desk|150000/)).not.toBeInTheDocument();
    await user.type(screen.getByRole('textbox', { name: retainChargeLabel }), '50000');
    await user.click(screen.getByRole('button', { name: previewDecisionLabel }));
    expect(await screen.findByText('Amount committed to refund: 100,000 AMD')).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: confirmDecisionLabel }));
    await user.click(await screen.findByRole('button', { name: checkDecisionLabel }));
    expect(await screen.findByRole('textbox', { name: 'Amount (AMD)' })).toHaveValue('');
    expect(screen.getByRole('combobox', { name: 'Account' })).toHaveValue('');
    expect(screen.getByText('Lobby refresh')).toBeInTheDocument();
    expect(refund.record).not.toHaveBeenCalled();
    expect(decisions.decide).toHaveBeenCalledTimes(1);
    expect(decisions.resolve).toHaveBeenCalledTimes(1);
    expect(projects.getProject).toHaveBeenCalledTimes(1);
    expect(projects.updateProject).not.toHaveBeenCalled();
  });
});
