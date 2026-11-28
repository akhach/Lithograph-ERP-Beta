import { fireEvent, render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter, Route, Routes } from 'react-router';
import { describe, expect, it, vi } from 'vitest';
import { ApiRequestError, type CurrentUser } from '../api/client';
import { viewAccountsPermission, type Account, type AccountsClient } from '../finance/accountClient';
import {
  canCorrectCustomerRefund,
  type CustomerRefundCorrectionClient,
  type CustomerRefundCorrectionList,
  type CustomerRefundCorrectionRequest,
  type CustomerRefundCorrectionResult,
} from '../finance/customerRefundCorrectionClient';
import { recordCustomerRefundsPermission, type CustomerRefundClient } from '../finance/customerRefundClient';
import {
  checkCustomerRefundCorrectionLabel,
  correctCustomerRefundLabel,
  customerRefundCorrectionChangedMessage,
  customerRefundCorrectionDeclaration,
  customerRefundCorrectionLockedMessage,
  customerRefundCorrectionNotConfirmedMessage,
  customerRefundCorrectionUnreadableMessage,
  refreshCustomerRefundCorrectionLabel,
} from '../finance/customerRefundCorrectionRecovery';
import { viewCustomerMoneyPermission } from '../finance/receiptClient';
import { CustomerRefundCorrectionPanel } from './CustomerRefundCorrectionPanel';
import { OrderDetailsPage } from './OrderDetailsPage';
import { ProjectDetailsPage } from './ProjectDetailsPage';
import { viewWorkPermission, type OrderDetail, type OrderDetailsClient, type ProjectClient, type ProjectDetail } from './workClient';

const ownerId = 'aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa';
const decisionId = 'bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb';
const reason = 'The bank payout was recorded by mistake';

type PostedCorrection = CustomerRefundCorrectionRequest & { idempotencyKey: string };

const director: CurrentUser = {
  id: 'user-1',
  username: 'director',
  roles: ['Director'],
  permissions: [viewAccountsPermission, viewCustomerMoneyPermission, viewWorkPermission],
};

const recorder: CurrentUser = {
  id: 'user-2',
  username: 'refund-recorder',
  roles: ['Refund desk'],
  permissions: [recordCustomerRefundsPermission, viewAccountsPermission, viewCustomerMoneyPermission, viewWorkPermission],
};

const cash: Account = {
  id: 'acct-cash',
  name: 'Desk cash',
  kind: 'cash',
  currency: 'AMD',
  openingAmount: '80000',
  openingOn: '2026-10-10',
  balance: '30000',
  recordedAt: '2026-10-10T00:00:00.000Z',
  responsibleEmployee: null,
};

const bank: Account = { ...cash, id: 'acct-bank', name: 'City bank', kind: 'bank', balance: '100000' };

const openList: CustomerRefundCorrectionList = {
  decisionId,
  authorizedAmount: '100000',
  paidAmount: '100000',
  remainingAmount: '0',
  currency: 'AMD',
  entries: [
    {
      refundId: 'refund-cash',
      targetRefundId: 'refund-cash',
      targetCorrectionId: null,
      voided: false,
      accountId: 'acct-cash',
      accountName: 'Desk cash',
      amount: '50000',
      businessOn: '2026-10-16',
    },
    {
      refundId: 'refund-bank',
      targetRefundId: 'refund-bank',
      targetCorrectionId: null,
      voided: false,
      accountId: 'acct-bank',
      accountName: 'City bank',
      amount: '50000',
      businessOn: '2026-10-17',
    },
  ],
};

const replacedList: CustomerRefundCorrectionList = {
  ...openList,
  paidAmount: '90000',
  remainingAmount: '10000',
  entries: [
    {
      refundId: 'refund-cash',
      targetRefundId: null,
      targetCorrectionId: 'corr-cash',
      voided: false,
      accountId: 'acct-cash',
      accountName: 'Desk cash',
      amount: '40000',
      businessOn: '2026-10-16',
    },
    openList.entries[1],
  ],
};

const voidedList: CustomerRefundCorrectionList = {
  ...openList,
  paidAmount: '50000',
  remainingAmount: '50000',
  entries: [
    openList.entries[0],
    {
      refundId: 'refund-bank',
      targetRefundId: null,
      targetCorrectionId: null,
      voided: true,
      accountId: null,
      accountName: null,
      amount: null,
      businessOn: null,
    },
  ],
};

const replaced: CustomerRefundCorrectionResult = {
  id: 'corr-cash',
  action: 'replace',
  targetRefundId: 'refund-cash',
  targetCorrectionId: null,
  refundId: 'refund-cash',
  decisionId,
  reason: 'Recorded the wrong cash amount',
  declaration: customerRefundCorrectionDeclaration,
  recordedAt: '2026-11-28T01:00:00.000Z',
  accountId: 'acct-cash',
  amount: '40000',
  businessOn: '2026-10-16',
  authorizedAmount: '100000',
  paidAmount: '90000',
  remainingAmount: '10000',
};

const voided: CustomerRefundCorrectionResult = {
  id: 'corr-bank',
  action: 'void',
  targetRefundId: 'refund-bank',
  targetCorrectionId: null,
  refundId: 'refund-bank',
  decisionId,
  reason,
  declaration: customerRefundCorrectionDeclaration,
  recordedAt: '2026-11-28T01:00:00.000Z',
  accountId: null,
  amount: null,
  businessOn: null,
  authorizedAmount: '100000',
  paidAmount: '50000',
  remainingAmount: '50000',
};

function setupUser() {
  return userEvent.setup({ delay: null });
}

function accounts(): AccountsClient {
  return {
    list: vi.fn(async () => ({ accounts: [cash, bank], currency: 'AMD', balanceTotal: '130000', page: 1, pageSize: 100, totalCount: 2 })),
    read: vi.fn(),
    history: vi.fn(),
    create: vi.fn(),
    resolve: vi.fn(),
  };
}

function corrections(overrides: Partial<CustomerRefundCorrectionClient> = {}): CustomerRefundCorrectionClient {
  return {
    read: vi.fn(async () => openList),
    correct: vi.fn(async () => replaced),
    resolve: vi.fn(async () => replaced),
    ...overrides,
  };
}

function renderPanel(user: CurrentUser, client: CustomerRefundCorrectionClient, projectChild = false) {
  return render(
    <CustomerRefundCorrectionPanel user={user} ownerKind="order" ownerId={ownerId} projectChild={projectChild} client={client} accounts={accounts()} />,
  );
}

async function chooseCash(user: ReturnType<typeof setupUser>) {
  await user.click(await screen.findByRole('radio', { name: 'Desk cash, 50,000 AMD, 2026-10-16' }));
}

async function fillReplace(user: ReturnType<typeof setupUser>) {
  await chooseCash(user);
  await user.click(screen.getByRole('radio', { name: 'Replace the account, amount, and date' }));
  await screen.findByRole('option', { name: 'Desk cash (cash)' });
  await user.selectOptions(screen.getByRole('combobox', { name: 'Replacement account' }), 'acct-cash');
  await user.type(screen.getByRole('textbox', { name: 'Replacement amount' }), '40000');
  fireEvent.change(screen.getByLabelText('Replacement date'), { target: { value: '2026-10-16' } });
  await user.type(screen.getByRole('textbox', { name: 'Correction reason' }), 'Recorded the wrong cash amount');
}

describe('Customer refund correction', () => {
  it('replaces a 50,000 cash payout with 40,000 and sends one current target', async () => {
    const user = setupUser();
    const read = vi.fn()
      .mockResolvedValueOnce(openList)
      .mockResolvedValueOnce(openList)
      .mockResolvedValueOnce(replacedList);
    const correct = vi.fn(async (_body: PostedCorrection) => replaced);
    renderPanel(director, corrections({ read, correct }));
    expect(canCorrectCustomerRefund(director)).toBe(true);
    expect(await screen.findByText('Amount still to refund: 0 AMD')).toBeInTheDocument();
    await fillReplace(user);
    expect(screen.getByRole('checkbox', { name: customerRefundCorrectionDeclaration })).not.toBeChecked();
    await user.click(screen.getByRole('checkbox', { name: customerRefundCorrectionDeclaration }));
    fireEvent.change(screen.getByRole('textbox', { name: 'Replacement amount' }), { target: { value: '40001' } });
    expect(screen.getByRole('checkbox', { name: customerRefundCorrectionDeclaration })).not.toBeChecked();
    fireEvent.change(screen.getByRole('textbox', { name: 'Replacement amount' }), { target: { value: '40000' } });
    await user.click(screen.getByRole('checkbox', { name: customerRefundCorrectionDeclaration }));
    await user.click(screen.getByRole('button', { name: correctCustomerRefundLabel }));
    expect(await screen.findByText('Amount paid back: 90,000 AMD')).toBeInTheDocument();
    expect(screen.getByText('Amount still to refund: 10,000 AMD')).toBeInTheDocument();
    expect(screen.getByRole('radio', { name: 'Desk cash, 40,000 AMD, 2026-10-16' })).toBeInTheDocument();
    expect(correct).toHaveBeenCalledTimes(1);
    const replacedBody = correct.mock.calls[0]?.[0];
    expect(replacedBody).toEqual({
      idempotencyKey: expect.any(String),
      targetRefundId: 'refund-cash',
      action: 'replace',
      accountId: 'acct-cash',
      amount: '40000',
      businessOn: '2026-10-16',
      reason: 'Recorded the wrong cash amount',
      correctionDeclared: true,
    });
    expect(replacedBody).not.toHaveProperty('decisionId');
    expect(replacedBody).not.toHaveProperty('targetCorrectionId');
  });

  it('reloads a stale target and does not apply the old draft to its replacement', async () => {
    const user = setupUser();
    let changed = false;
    const read = vi.fn(async () => (changed ? {
      ...openList,
      entries: [
        { ...openList.entries[0], targetRefundId: null, targetCorrectionId: 'corr-other', amount: '30000' },
        openList.entries[1],
      ],
    } : openList));
    const correct = vi.fn(async (_body: PostedCorrection) => {
      changed = true;
      throw new ApiRequestError(400, 'VALIDATION', 'stale', { targetRefundId: ['Only the current record can be corrected, and only once.'] });
    });
    renderPanel(director, corrections({ read, correct }));
    await fillReplace(user);
    await user.click(screen.getByRole('checkbox', { name: customerRefundCorrectionDeclaration }));
    await user.click(screen.getByRole('button', { name: correctCustomerRefundLabel }));
    expect(await screen.findByRole('alert')).toHaveTextContent(customerRefundCorrectionChangedMessage);
    expect(screen.getByRole('radio', { name: 'Desk cash, 30,000 AMD, 2026-10-16' })).toBeChecked();
    expect(screen.queryByRole('textbox', { name: 'Replacement amount' })).not.toBeInTheDocument();
    expect(screen.queryByDisplayValue('Recorded the wrong cash amount')).not.toBeInTheDocument();
    expect(correct).toHaveBeenCalledTimes(1);
    expect(correct.mock.calls[0]?.[0]).toMatchObject({ targetRefundId: 'refund-cash', amount: '40000' });
  });

  it('recovers a dropped void without a second correction and removes the voided action', async () => {
    const user = setupUser();
    const correct = vi.fn(async (_body: PostedCorrection) => {
      throw new ApiRequestError(0, 'UNAVAILABLE', 'City bank 50000');
    });
    const resolve = vi.fn(async () => voided);
    const read = vi.fn()
      .mockResolvedValueOnce(openList)
      .mockResolvedValueOnce(openList)
      .mockResolvedValueOnce(voidedList);
    renderPanel(director, corrections({ read, correct, resolve }));
    await user.click(await screen.findByRole('radio', { name: 'City bank, 50,000 AMD, 2026-10-17' }));
    await user.click(screen.getByRole('radio', { name: 'Void this incorrect record' }));
    await user.type(screen.getByRole('textbox', { name: 'Correction reason' }), reason);
    await user.click(screen.getByRole('checkbox', { name: customerRefundCorrectionDeclaration }));
    await user.click(screen.getByRole('button', { name: correctCustomerRefundLabel }));
    expect(await screen.findByRole('button', { name: checkCustomerRefundCorrectionLabel })).toBeEnabled();
    expect(screen.getByRole('button', { name: correctCustomerRefundLabel })).toBeDisabled();
    expect(correct).toHaveBeenCalledTimes(1);
    const voidedBody = correct.mock.calls[0]?.[0];
    expect(voidedBody).toEqual({
      idempotencyKey: expect.any(String),
      targetRefundId: 'refund-bank',
      action: 'void',
      reason,
      correctionDeclared: true,
    });
    await user.click(screen.getByRole('button', { name: checkCustomerRefundCorrectionLabel }));
    expect(await screen.findByText('Amount paid back: 50,000 AMD')).toBeInTheDocument();
    expect(screen.getByText('Amount still to refund: 50,000 AMD')).toBeInTheDocument();
    expect(screen.getByText('Voided payout')).toBeInTheDocument();
    expect(screen.queryByRole('radio', { name: /City bank/ })).not.toBeInTheDocument();
    expect(resolve).toHaveBeenCalledWith(voidedBody?.idempotencyKey);
    expect(correct).toHaveBeenCalledTimes(1);
  });

  it('treats a forbidden correction response as inconclusive and hides its body', async () => {
    const user = setupUser();
    const correct = vi.fn(async () => {
      throw new ApiRequestError(403, 'FORBIDDEN', 'secret-balance City bank 150000');
    });
    const resolve = vi.fn()
      .mockRejectedValueOnce(new ApiRequestError(403, 'FORBIDDEN', 'secret-balance City bank 150000'))
      .mockResolvedValueOnce(voided);
    const read = vi.fn()
      .mockResolvedValueOnce(openList)
      .mockResolvedValueOnce(openList)
      .mockResolvedValueOnce(voidedList);
    renderPanel(director, corrections({ read, correct, resolve }));
    await user.click(await screen.findByRole('radio', { name: 'City bank, 50,000 AMD, 2026-10-17' }));
    await user.click(screen.getByRole('radio', { name: 'Void this incorrect record' }));
    await user.type(screen.getByRole('textbox', { name: 'Correction reason' }), reason);
    await user.click(screen.getByRole('checkbox', { name: customerRefundCorrectionDeclaration }));
    await user.click(screen.getByRole('button', { name: correctCustomerRefundLabel }));
    expect(await screen.findByText(customerRefundCorrectionLockedMessage)).toBeInTheDocument();
    expect(screen.queryByText(/secret-balance|150000/)).not.toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: checkCustomerRefundCorrectionLabel }));
    expect(await screen.findByText(customerRefundCorrectionNotConfirmedMessage)).toBeInTheDocument();
    expect(screen.queryByText(/secret-balance|150000/)).not.toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: checkCustomerRefundCorrectionLabel }));
    expect(await screen.findByText('Amount paid back: 50,000 AMD')).toBeInTheDocument();
    expect(correct).toHaveBeenCalledTimes(1);
  });

  it('hides stale payout figures when the recorded correction cannot be reread', async () => {
    const user = setupUser();
    const read = vi.fn()
      .mockResolvedValueOnce(openList)
      .mockResolvedValueOnce(openList)
      .mockRejectedValueOnce(new ApiRequestError(503, 'UNAVAILABLE', 'paid 100000'))
      .mockResolvedValueOnce(voidedList);
    const correct = vi.fn(async () => voided);
    renderPanel(director, corrections({ read, correct }));
    await user.click(await screen.findByRole('radio', { name: 'City bank, 50,000 AMD, 2026-10-17' }));
    await user.click(screen.getByRole('radio', { name: 'Void this incorrect record' }));
    await user.type(screen.getByRole('textbox', { name: 'Correction reason' }), reason);
    await user.click(screen.getByRole('checkbox', { name: customerRefundCorrectionDeclaration }));
    await user.click(screen.getByRole('button', { name: correctCustomerRefundLabel }));
    const stale = await screen.findByRole('region', { name: correctCustomerRefundLabel });
    expect(stale).toHaveTextContent(customerRefundCorrectionUnreadableMessage);
    expect(stale).not.toHaveTextContent('100,000');
    expect(stale).not.toHaveTextContent('50,000');
    expect(screen.queryByRole('button', { name: correctCustomerRefundLabel })).not.toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: refreshCustomerRefundCorrectionLabel }));
    expect(await screen.findByText('Amount paid back: 50,000 AMD')).toBeInTheDocument();
    expect(correct).toHaveBeenCalledTimes(1);
  });

  it('offers Stay and Leave before switching a dirty payout', async () => {
    const user = setupUser();
    renderPanel(director, corrections());
    await chooseCash(user);
    await user.type(screen.getByRole('textbox', { name: 'Correction reason' }), 'Wrong payout');
    await user.click(screen.getByRole('radio', { name: 'City bank, 50,000 AMD, 2026-10-17' }));
    expect(await screen.findByRole('dialog', { name: 'You have unsaved changes' })).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Stay' }));
    expect(await screen.findByRole('radio', { name: 'Desk cash, 50,000 AMD, 2026-10-16' })).toBeChecked();
    expect(screen.getByRole('textbox', { name: 'Correction reason' })).toHaveValue('Wrong payout');
    await user.click(screen.getByRole('radio', { name: 'City bank, 50,000 AMD, 2026-10-17' }));
    await user.click(screen.getByRole('button', { name: 'Leave' }));
    expect(await screen.findByRole('radio', { name: 'City bank, 50,000 AMD, 2026-10-17' })).toBeChecked();
    expect(screen.getByRole('textbox', { name: 'Correction reason' })).toHaveValue('');
  });

  it('shows the action to a Director without the recorder grant', async () => {
    const read = vi.fn(async () => openList);
    renderPanel(director, corrections({ read }));
    expect(await screen.findByRole('region', { name: correctCustomerRefundLabel })).toBeInTheDocument();
    expect(director.permissions).not.toContain(recordCustomerRefundsPermission);
    expect(read).toHaveBeenCalledWith('order', ownerId);
  });

  it('does not offer a correction to a recorder or a project child', async () => {
    const read = vi.fn(async () => openList);
    const recorderView = renderPanel(recorder, corrections({ read }));
    expect(screen.queryByRole('region', { name: correctCustomerRefundLabel })).not.toBeInTheDocument();
    recorderView.unmount();
    renderPanel(director, corrections({ read }), true);
    expect(screen.queryByRole('region', { name: correctCustomerRefundLabel })).not.toBeInTheDocument();
    expect(read).not.toHaveBeenCalled();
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
  settlementState: 'settled',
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
  agreedPrice: null,
  receivable: null,
};

function pageOrders(after: OrderDetail = cancelledOrder): OrderDetailsClient {
  return {
    getOrder: vi.fn()
      .mockResolvedValueOnce(cancelledOrder)
      .mockResolvedValue(after),
    updateOrder: vi.fn(),
    finishOrder: vi.fn(),
    reopenOrder: vi.fn(),
    cancelOrder: vi.fn(),
    listOrderTypes: vi.fn(async () => []),
    listAssignmentCandidates: vi.fn(async () => []),
    uploadImage: vi.fn(),
    searchCompanyContacts: vi.fn(async () => ({ items: [], page: 1, pageSize: 20, total: 0 })),
  };
}

function renderOrder(user: CurrentUser, client: CustomerRefundCorrectionClient, orders = pageOrders()) {
  render(
    <MemoryRouter initialEntries={[`/orders/${cancelledOrder.id}`]}>
      <Routes>
        <Route path="orders/:orderId" element={<OrderDetailsPage user={user} client={orders} correctionClient={client} accountsClient={accounts()} />} />
        <Route path="orders" element={<div>Orders home</div>} />
      </Routes>
    </MemoryRouter>,
  );
  return orders;
}

describe('Customer refund correction on the order', () => {
  it('refreshes settlement without replacing the cancelled work', async () => {
    const user = setupUser();
    const read = vi.fn()
      .mockResolvedValueOnce(openList)
      .mockResolvedValueOnce(openList)
      .mockResolvedValueOnce(voidedList);
    const orders = renderOrder(director, corrections({
      read,
      correct: vi.fn(async () => voided),
    }), pageOrders({ ...cancelledOrder, settlementState: 'unavailable', derivedStatus: 'cancelled' }));
    expect(await screen.findByText('Reception cover')).toBeInTheDocument();
    expect(screen.getAllByText('Settled').length).toBeGreaterThan(0);
    await user.click(await screen.findByRole('radio', { name: 'City bank, 50,000 AMD, 2026-10-17' }));
    await user.click(screen.getByRole('radio', { name: 'Void this incorrect record' }));
    await user.type(screen.getByRole('textbox', { name: 'Correction reason' }), reason);
    await user.click(screen.getByRole('checkbox', { name: customerRefundCorrectionDeclaration }));
    await user.click(screen.getByRole('button', { name: correctCustomerRefundLabel }));
    expect(await screen.findByText('Payment tracking unavailable')).toBeInTheDocument();
    expect(screen.queryByText('Settled')).not.toBeInTheDocument();
    expect(screen.getByText('Reception cover')).toBeInTheDocument();
    expect(screen.getByText('Amount paid back: 50,000 AMD')).toBeInTheDocument();
    expect(orders.updateOrder).not.toHaveBeenCalled();
    expect(orders.getOrder).toHaveBeenCalledTimes(2);
  });

  it('keeps an unsaved correction on the page and blocks leaving a lost one', async () => {
    const user = setupUser();
    const correct = vi.fn(async () => {
      throw new ApiRequestError(0, 'UNAVAILABLE', 'The server could not be reached.');
    });
    renderOrder(director, corrections({ correct }));
    await user.click(await screen.findByRole('radio', { name: 'Desk cash, 50,000 AMD, 2026-10-16' }));
    await user.type(screen.getByRole('textbox', { name: 'Correction reason' }), 'Wrong payout');
    const link = document.createElement('a');
    link.href = '/orders';
    link.textContent = 'Back to orders';
    document.body.append(link);
    await user.click(link);
    expect(await screen.findByRole('dialog', { name: 'You have unsaved changes' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Leave' })).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Stay' }));
    expect(await screen.findByRole('textbox', { name: 'Correction reason' })).toHaveValue('Wrong payout');
    await user.click(screen.getByRole('radio', { name: 'Void this incorrect record' }));
    await user.click(screen.getByRole('checkbox', { name: customerRefundCorrectionDeclaration }));
    await user.click(screen.getByRole('button', { name: correctCustomerRefundLabel }));
    expect(await screen.findByRole('button', { name: checkCustomerRefundCorrectionLabel })).toBeInTheDocument();
    await user.click(link);
    const dialog = await screen.findByRole('dialog', { name: 'Stay on this order' });
    expect(dialog).toHaveTextContent(customerRefundCorrectionLockedMessage);
    expect(screen.queryByRole('button', { name: 'Leave' })).not.toBeInTheDocument();
    expect(correct).toHaveBeenCalledTimes(1);
    link.remove();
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
  settlementState: 'settled',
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
  agreedPrice: null,
  receivable: null,
};

function projectClient(): ProjectClient {
  return {
    listProjects: vi.fn(),
    getProject: vi.fn(async () => cancelledProject),
    listProjectOrders: vi.fn(async () => ({ items: [], page: 1, pageSize: 20, total: 0, finishedCount: 0, unfinishedCount: 0, cancelledCount: 0 })),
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

describe('Customer refund correction on the project', () => {
  it('shows the action to a Director and not to a recorder', async () => {
    const read = vi.fn(async () => openList);
    const refunds: CustomerRefundClient = {
      read: vi.fn(async () => { throw new ApiRequestError(404, 'NOT_FOUND', 'none'); }),
      record: vi.fn(),
      resolve: vi.fn(),
    };
    document.querySelectorAll('a[href="/orders"]').forEach((node) => node.remove());
    const { unmount } = render(
      <MemoryRouter initialEntries={['/projects/project-1']}>
        <Routes>
          <Route path="projects/:projectId" element={<ProjectDetailsPage user={director} client={projectClient()} correctionClient={corrections({ read })} refundClient={refunds} accountsClient={accounts()} />} />
        </Routes>
      </MemoryRouter>,
    );
    expect(await screen.findByRole('region', { name: correctCustomerRefundLabel })).toBeInTheDocument();
    expect(read).toHaveBeenCalledWith('project', 'project-1');
    unmount();
    const recorderRead = vi.fn(async () => openList);
    render(
      <MemoryRouter initialEntries={['/projects/project-1']}>
        <Routes>
          <Route path="projects/:projectId" element={<ProjectDetailsPage user={recorder} client={projectClient()} correctionClient={corrections({ read: recorderRead })} refundClient={refunds} accountsClient={accounts()} />} />
        </Routes>
      </MemoryRouter>,
    );
    expect(await screen.findByText('Lobby refresh')).toBeInTheDocument();
    expect(screen.queryByRole('region', { name: correctCustomerRefundLabel })).not.toBeInTheDocument();
    expect(recorderRead).not.toHaveBeenCalled();
  });
});
