import { fireEvent, render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter, Route, Routes } from 'react-router';
import { describe, expect, it, vi } from 'vitest';
import { ApiRequestError, type CurrentUser } from '../api/client';
import { viewCustomerMoneyPermission } from '../finance/receiptClient';
import { CancellationDecisionPanel } from './CancellationDecisionPanel';
import {
  type CancellationDecisionClient,
  type CancellationDecisionPreview,
  type CancellationDecisionRecord,
  type CancellationDecisionRequest,
  type CancellationDecisionResult,
} from './cancellationDecisionClient';
import {
  checkDecisionLabel,
  confirmDecisionLabel,
  decisionDoesNotPayMessage,
  decisionLockedMessage,
  decisionNotConfirmedMessage,
  figuresChangedMessage,
  payoutFiguresUnreadableMessage,
  refreshPayoutFiguresLabel,
  previewDecisionLabel,
  retainChargeLabel,
  workRemainsCancelledMessage,
} from './cancellationDecisionRecovery';
import { OrderDetailsPage } from './OrderDetailsPage';
import {
  editWorkPermission,
  viewWorkPermission,
  type OrderDetail,
  type OrderDetailsClient,
} from './workClient';

const ownerId = 'aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa';

type DecisionBody = CancellationDecisionRequest & { idempotencyKey: string };

const overpaidPreview: CancellationDecisionPreview = {
  ownerKind: 'order',
  ownerId,
  retainedAmount: '50000',
  receivableBefore: '150000',
  allocatedAmount: '150000',
  adjustment: '-100000',
  refundDue: '100000',
  noMovement: 'No money moves.',
  notCredit: 'The excess is due to the customer. It is not unapplied credit.',
  confirmation: 'preview-token',
};

const overpaidRecord: CancellationDecisionRecord = {
  decisionId: 'decision-1',
  ownerKind: 'order',
  ownerId,
  retainedAmount: '50000',
  receivableBefore: '150000',
  allocatedBefore: '150000',
  refundDue: '100000',
  paidAmount: '0',
  remainingAmount: '100000',
  currentRemaining: '0',
  notPaid: 'This refund has not been paid.',
};

function missing(): CancellationDecisionClient['read'] {
  return vi.fn(async () => {
    throw new ApiRequestError(404, 'NOT_FOUND', 'This decision could not be matched.');
  });
}

function client(overrides: Partial<CancellationDecisionClient> = {}): CancellationDecisionClient {
  return {
    preview: vi.fn(async () => overpaidPreview),
    decide: vi.fn(async () => ({
      decisionId: overpaidRecord.decisionId,
      ownerKind: 'order' as const,
      ownerId,
      retainedAmount: '50000',
      receivableBefore: '150000',
      allocatedAmount: '150000',
      adjustment: '-100000',
      refundDue: '100000',
    })),
    resolve: vi.fn(),
    read: missing(),
    ...overrides,
  };
}

function setupUser() {
  return userEvent.setup({ delay: null });
}

function renderPanel(api: CancellationDecisionClient, ownerKind: 'order' | 'project' = 'order') {
  return render(
    <>
      <label>
        Banner note
        <input aria-label="Banner note" defaultValue="Keep this note" />
      </label>
      <CancellationDecisionPanel ownerKind={ownerKind} ownerId={ownerId} client={api} />
    </>,
  );
}

async function previewCharge(user: ReturnType<typeof setupUser>, api: CancellationDecisionClient, charge = '50000') {
  await screen.findByRole('textbox', { name: retainChargeLabel });
  await user.type(screen.getByRole('textbox', { name: retainChargeLabel }), charge);
  await user.click(screen.getByRole('button', { name: previewDecisionLabel }));
  expect(api.preview).toHaveBeenCalled();
}

describe('Cancellation decision panel', () => {
  it('previews a fully paid order and confirms 100,000 AMD authorized, without paying it', async () => {
    const user = setupUser();
    const read = vi.fn()
      .mockRejectedValueOnce(new ApiRequestError(404, 'NOT_FOUND', 'This decision could not be matched.'))
      .mockResolvedValue(overpaidRecord);
    const api = client({ read });
    renderPanel(api);
    await previewCharge(user, api);
    expect(screen.getByLabelText('Cancellation decision preview')).toHaveTextContent('Original receivable: 150,000 AMD');
    expect(screen.getByLabelText('Cancellation decision preview')).toHaveTextContent('Amount allocated: 150,000 AMD');
    expect(screen.getByLabelText('Cancellation decision preview')).toHaveTextContent('Charge retained: 50,000 AMD');
    expect(screen.getByLabelText('Cancellation decision preview')).toHaveTextContent('Remaining customer debt: 0 AMD');
    expect(screen.getByLabelText('Cancellation decision preview')).toHaveTextContent('Amount committed to refund: 100,000 AMD');
    expect(screen.getByText(decisionDoesNotPayMessage)).toBeInTheDocument();
    expect(screen.getByText('No money moves.')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /pay/i })).not.toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: confirmDecisionLabel }));
    const saved = await screen.findByRole('region', { name: 'Cancellation decision' });
    expect(saved).toHaveTextContent('Amount authorized for refund: 100,000 AMD');
    expect(saved).toHaveTextContent('Amount paid back: 0 AMD');
    expect(saved).toHaveTextContent('Amount still to refund: 100,000 AMD');
    expect(saved).toHaveTextContent('Current customer debt: 0 AMD');
    expect(saved).toHaveTextContent('This refund has not been paid.');
    expect(saved).toHaveTextContent(workRemainsCancelledMessage);
    expect(screen.getByRole('textbox', { name: 'Banner note' })).toHaveValue('Keep this note');
    expect(api.decide).toHaveBeenCalledTimes(1);
    expect(api.resolve).not.toHaveBeenCalled();
    expect(screen.queryByRole('button', { name: confirmDecisionLabel })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /pay/i })).not.toBeInTheDocument();
  });

  it('shows an exact charge with neither debt nor refund, and an underpaid charge with debt and no refund', async () => {
    const user = setupUser();
    const exact = client({
      preview: vi.fn(async () => ({
        ...overpaidPreview,
        allocatedAmount: '50000',
        adjustment: '-100000',
        refundDue: '0',
      })),
    });
    const { unmount } = renderPanel(exact);
    await previewCharge(user, exact);
    expect(screen.getByLabelText('Cancellation decision preview')).toHaveTextContent('Amount allocated: 50,000 AMD');
    expect(screen.getByLabelText('Cancellation decision preview')).toHaveTextContent('Remaining customer debt: 0 AMD');
    expect(screen.getByLabelText('Cancellation decision preview')).toHaveTextContent('Amount committed to refund: 0 AMD');
    unmount();

    const underpaid = client({
      preview: vi.fn(async () => ({
        ...overpaidPreview,
        allocatedAmount: '30000',
        adjustment: '-100000',
        refundDue: '0',
      })),
    });
    renderPanel(underpaid);
    await previewCharge(user, underpaid);
    expect(screen.getByLabelText('Cancellation decision preview')).toHaveTextContent('Amount allocated: 30,000 AMD');
    expect(screen.getByLabelText('Cancellation decision preview')).toHaveTextContent('Remaining customer debt: 20,000 AMD');
    expect(screen.getByLabelText('Cancellation decision preview')).toHaveTextContent('Amount committed to refund: 0 AMD');
  });

  it('drops the preview when the charge changes', async () => {
    const user = setupUser();
    const api = client();
    renderPanel(api);
    await previewCharge(user, api);
    expect(screen.getByText('Amount committed to refund: 100,000 AMD')).toBeInTheDocument();
    await user.type(screen.getByRole('textbox', { name: retainChargeLabel }), '0');
    expect(screen.queryByLabelText('Cancellation decision preview')).not.toBeInTheDocument();
    expect(screen.getByRole('button', { name: confirmDecisionLabel })).toBeDisabled();
    expect(screen.getByRole('textbox', { name: retainChargeLabel })).toHaveValue('500000');
  });

  it('keeps the typed charge when the preview is stale and asks for another preview', async () => {
    const user = setupUser();
    const decide = vi.fn(async () => {
      throw new ApiRequestError(400, 'VALIDATION_FAILED', 'This cancellation decision changed. Review it again.', {
        confirmation: ['This cancellation decision changed. Review it again.'],
      });
    });
    const api = client({ decide });
    renderPanel(api);
    await previewCharge(user, api);
    await user.click(screen.getByRole('button', { name: confirmDecisionLabel }));
    expect(await screen.findByRole('alert')).toHaveTextContent('This cancellation decision changed. Review it again.');
    expect(screen.getByRole('textbox', { name: retainChargeLabel })).toHaveValue('50000');
    expect(screen.queryByLabelText('Cancellation decision preview')).not.toBeInTheDocument();
    expect(screen.getByRole('button', { name: confirmDecisionLabel })).toBeDisabled();
    expect(decide).toHaveBeenCalledTimes(1);
    fireEvent.click(screen.getByRole('button', { name: confirmDecisionLabel }));
    expect(decide).toHaveBeenCalledTimes(1);
  });

  it('keeps one request when the confirmation response is lost and does not call that lookup a failure', async () => {
    const user = setupUser();
    const decide = vi.fn(async (body: DecisionBody) => {
      expect(body.ownerId).toBe(ownerId);
      throw new ApiRequestError(0, 'UNAVAILABLE', 'The server could not be reached.');
    });
    const resolve = vi.fn()
      .mockRejectedValueOnce(new ApiRequestError(404, 'NOT_FOUND', 'This decision could not be matched.'))
      .mockResolvedValue({
        decisionId: overpaidRecord.decisionId,
        ownerKind: 'order',
        ownerId,
        retainedAmount: '50000',
        receivableBefore: '150000',
        allocatedAmount: '150000',
        adjustment: '-100000',
        refundDue: '100000',
      });
    const read = vi.fn()
      .mockRejectedValueOnce(new ApiRequestError(404, 'NOT_FOUND', 'This decision could not be matched.'))
      .mockRejectedValueOnce(new ApiRequestError(404, 'NOT_FOUND', 'This decision could not be matched.'))
      .mockResolvedValue(overpaidRecord);
    const api = client({ decide, resolve, read });
    renderPanel(api);
    await previewCharge(user, api);
    await user.click(screen.getByRole('button', { name: confirmDecisionLabel }));
    expect(await screen.findByRole('button', { name: checkDecisionLabel })).toBeEnabled();
    expect(screen.getByRole('button', { name: confirmDecisionLabel })).toBeDisabled();
    expect(screen.getByText(decisionLockedMessage)).toBeInTheDocument();
    expect(decide).toHaveBeenCalledTimes(1);
    const firstCall = decide.mock.calls[0]?.[0];
    expect(firstCall).toBeDefined();
    const firstKey = firstCall?.idempotencyKey ?? '';
    const firstConfirmation = firstCall?.confirmation;

    await user.click(screen.getByRole('button', { name: checkDecisionLabel }));
    expect(await screen.findByRole('alert')).toHaveTextContent(decisionNotConfirmedMessage);
    expect(screen.getByRole('alert')).not.toHaveTextContent(/fail/i);
    expect(resolve).toHaveBeenCalledWith(firstKey);
    expect(decide).toHaveBeenCalledTimes(1);

    await user.click(screen.getByRole('button', { name: checkDecisionLabel }));
    const saved = await screen.findByRole('region', { name: 'Cancellation decision' });
    expect(saved).toHaveTextContent('Amount authorized for refund: 100,000 AMD');
    expect(decide).toHaveBeenCalledTimes(1);
    expect(firstCall?.confirmation).toBe(firstConfirmation);
    expect(firstCall?.ownerId).toBe(ownerId);
    expect(screen.getByRole('textbox', { name: 'Banner note' })).toHaveValue('Keep this note');
  });

  it('refreshes the saved decision when another director already decided', async () => {
    const user = setupUser();
    const decide = vi.fn(async () => {
      throw new ApiRequestError(400, 'VALIDATION_FAILED', 'This cancellation treatment is already decided.', {
        ownerId: ['This cancellation treatment is already decided.'],
      });
    });
    const read = vi.fn()
      .mockRejectedValueOnce(new ApiRequestError(404, 'NOT_FOUND', 'This decision could not be matched.'))
      .mockResolvedValue(overpaidRecord);
    const api = client({ decide, read });
    renderPanel(api);
    await previewCharge(user, api);
    await user.click(screen.getByRole('button', { name: confirmDecisionLabel }));
    const saved = await screen.findByRole('region', { name: 'Cancellation decision' });
    expect(saved).toHaveTextContent('Amount authorized for refund: 100,000 AMD');
    expect(api.resolve).not.toHaveBeenCalled();
    expect(decide).toHaveBeenCalledTimes(1);
  });

  it('shows paid and remaining after a payout, and no authorization when the refund due is zero', async () => {
    const partial = client({
      read: vi.fn(async () => ({
        ...overpaidRecord,
        paidAmount: '50000',
        remainingAmount: '50000',
        notPaid: '',
      })),
    });
    const { unmount } = renderPanel(partial);
    const saved = await screen.findByRole('region', { name: 'Cancellation decision' });
    expect(saved).toHaveTextContent('Amount authorized for refund: 100,000 AMD');
    expect(saved).toHaveTextContent('Amount paid back: 50,000 AMD');
    expect(saved).toHaveTextContent('Amount still to refund: 50,000 AMD');
    expect(saved).not.toHaveTextContent('This refund has not been paid.');
    expect(saved).toHaveTextContent(workRemainsCancelledMessage);
    unmount();

    const none = client({
      read: vi.fn(async () => ({
        ...overpaidRecord,
        refundDue: '0',
        paidAmount: '0',
        remainingAmount: '0',
        notPaid: 'No refund was authorized.',
      })),
    });
    renderPanel(none);
    const closed = await screen.findByRole('region', { name: 'Cancellation decision' });
    expect(closed).toHaveTextContent('No refund was authorized.');
    expect(closed).not.toHaveTextContent('Amount authorized for refund');
    expect(closed).not.toHaveTextContent('This refund has not been paid.');
  });

  it('keeps the known authorization when the payout figures cannot be refreshed', async () => {
    const user = setupUser();
    const decide = vi.fn(async () => {
      throw new ApiRequestError(0, 'UNAVAILABLE', 'The server could not be reached.');
    });
    const resolve = vi.fn(async () => ({
      decisionId: overpaidRecord.decisionId,
      ownerKind: 'order' as const,
      ownerId,
      retainedAmount: '50000',
      receivableBefore: '150000',
      allocatedAmount: '150000',
      adjustment: '-100000',
      refundDue: '100000',
    }));
    const read = vi.fn()
      .mockRejectedValueOnce(new ApiRequestError(404, 'NOT_FOUND', 'This decision could not be matched.'))
      .mockRejectedValueOnce(new ApiRequestError(500, 'INTERNAL_ERROR', 'restricted-desk'))
      .mockResolvedValue({
        ...overpaidRecord,
        paidAmount: '50000',
        remainingAmount: '50000',
        notPaid: '',
      });
    const api = client({ decide, resolve, read });
    renderPanel(api);
    await previewCharge(user, api);
    await user.click(screen.getByRole('button', { name: confirmDecisionLabel }));
    await user.click(await screen.findByRole('button', { name: checkDecisionLabel }));
    const stale = await screen.findByRole('region', { name: 'Cancellation decision' });
    expect(stale).toHaveTextContent('Amount authorized for refund: 100,000 AMD');
    expect(stale).toHaveTextContent(payoutFiguresUnreadableMessage);
    expect(stale).toHaveTextContent('Current customer debt could not be refreshed.');
    expect(stale).not.toHaveTextContent('Amount paid back');
    expect(stale).not.toHaveTextContent('Amount still to refund');
    expect(stale).not.toHaveTextContent('This refund has not been paid.');
    expect(stale).not.toHaveTextContent('No refund was authorized.');
    expect(stale).not.toHaveTextContent('restricted-desk');
    expect(decide).toHaveBeenCalledTimes(1);

    await user.click(screen.getByRole('button', { name: refreshPayoutFiguresLabel }));
    const refreshed = await screen.findByRole('region', { name: 'Cancellation decision' });
    expect(refreshed).toHaveTextContent('Amount paid back: 50,000 AMD');
    expect(refreshed).toHaveTextContent('Amount still to refund: 50,000 AMD');
    expect(refreshed).not.toHaveTextContent(payoutFiguresUnreadableMessage);
    expect(decide).toHaveBeenCalledTimes(1);
    expect(api.decide).toHaveBeenCalledTimes(1);
  });

  it('does not reveal a permission denial while the payout figures are unread', async () => {
    const user = setupUser();
    const decide = vi.fn(async () => {
      throw new ApiRequestError(0, 'UNAVAILABLE', 'The server could not be reached.');
    });
    const resolve = vi.fn(async () => ({
      decisionId: overpaidRecord.decisionId,
      ownerKind: 'order' as const,
      ownerId,
      retainedAmount: '50000',
      receivableBefore: '150000',
      allocatedAmount: '150000',
      adjustment: '-100000',
      refundDue: '100000',
    }));
    const read = vi.fn()
      .mockRejectedValueOnce(new ApiRequestError(404, 'NOT_FOUND', 'This decision could not be matched.'))
      .mockRejectedValue(new ApiRequestError(403, 'FORBIDDEN', 'restricted-desk North Press 150000 City bank'));
    const api = client({ decide, resolve, read });
    renderPanel(api);
    await previewCharge(user, api);
    await user.click(screen.getByRole('button', { name: confirmDecisionLabel }));
    await user.click(await screen.findByRole('button', { name: checkDecisionLabel }));
    const stale = await screen.findByRole('region', { name: 'Cancellation decision' });
    expect(stale).toHaveTextContent(payoutFiguresUnreadableMessage);
    expect(stale).toHaveTextContent('Amount authorized for refund: 100,000 AMD');
    expect(stale).not.toHaveTextContent('restricted-desk');
    expect(stale).not.toHaveTextContent('North Press');
    expect(stale).not.toHaveTextContent('City bank');
    expect(stale).not.toHaveTextContent('Amount paid back');
    expect(stale).not.toHaveTextContent('This refund has not been paid.');
    await user.click(screen.getByRole('button', { name: refreshPayoutFiguresLabel }));
    expect(stale).not.toHaveTextContent('restricted-desk');
    expect(stale).not.toHaveTextContent('North Press');
    expect(decide).toHaveBeenCalledTimes(1);
  });

  it('shows a reopened decision from the work read and sends no preview', async () => {
    const api = client({ read: vi.fn(async () => overpaidRecord) });
    renderPanel(api);
    const saved = await screen.findByRole('region', { name: 'Cancellation decision' });
    expect(saved).toHaveTextContent('Amount authorized for refund: 100,000 AMD');
    expect(saved).toHaveTextContent('Current customer debt: 0 AMD');
    expect(api.preview).not.toHaveBeenCalled();
    expect(api.decide).not.toHaveBeenCalled();
    expect(api.resolve).not.toHaveBeenCalled();
  });

  it('sends a project preview for a project', async () => {
    const user = setupUser();
    const preview = vi.fn(async () => ({ ...overpaidPreview, ownerKind: 'project' as const }));
    const api = client({ preview });
    renderPanel(api, 'project');
    await previewCharge(user, api);
    expect(preview).toHaveBeenCalledWith({ ownerKind: 'project', ownerId, retainedAmount: '50000' });
  });

  it('sends one confirmation when Confirm is clicked twice', async () => {
    const user = setupUser();
    let release: ((value: CancellationDecisionResult) => void) | undefined;
    const decide = vi.fn((body: DecisionBody) => new Promise<CancellationDecisionResult>((resolve) => {
      expect(body.confirmation).toBe('preview-token');
      release = resolve;
    }));
    const api = client({ decide });
    renderPanel(api);
    await previewCharge(user, api);
    fireEvent.click(screen.getByRole('button', { name: confirmDecisionLabel }));
    fireEvent.click(screen.getByRole('button', { name: confirmDecisionLabel }));
    expect(decide).toHaveBeenCalledTimes(1);
    release?.({
      decisionId: overpaidRecord.decisionId,
      ownerKind: 'order',
      ownerId,
      retainedAmount: '50000',
      receivableBefore: '150000',
      allocatedAmount: '150000',
      adjustment: '-100000',
      refundDue: '100000',
    });
    expect(await screen.findByRole('button', { name: checkDecisionLabel })).toBeInTheDocument();
    expect(decide).toHaveBeenCalledTimes(1);
  });

  it('requires a fresh preview after the figures change', async () => {
    const user = setupUser();
    const decide = vi.fn(async () => {
      throw new ApiRequestError(409, 'CONFLICT_RETRY', 'The request conflicted with another change. Try again.');
    });
    const api = client({ decide });
    renderPanel(api);
    await previewCharge(user, api);
    await user.click(screen.getByRole('button', { name: confirmDecisionLabel }));
    expect(await screen.findByRole('alert')).toHaveTextContent(figuresChangedMessage);
    expect(screen.getByRole('textbox', { name: retainChargeLabel })).toHaveValue('50000');
    expect(screen.getByRole('button', { name: confirmDecisionLabel })).toBeDisabled();
  });
});

const director: CurrentUser = {
  id: 'user-1',
  username: 'director',
  roles: ['Director'],
  permissions: [viewWorkPermission, editWorkPermission, viewCustomerMoneyPermission],
};

const workOnly: CurrentUser = {
  ...director,
  permissions: [viewWorkPermission, editWorkPermission],
};

const cancelledOrder: OrderDetail = {
  id: ownerId,
  referenceNumber: 'ORD-2026-000014',
  kind: 'standalone',
  projectId: null,
  projectReferenceNumber: null,
  customer: { kind: 'company', id: 'company-1', name: 'North Press' },
  representative: null,
  orderTypeId: 'type-1',
  orderTypeName: 'Brochure',
  title: 'Reception cover',
  description: 'Cover',
  quantity: 4,
  workState: 'in_production',
  workFinishedAt: null,
  cancelledAt: '2026-10-16T12:00:00.000Z',
  cancellationReason: 'The job was withdrawn.',
  deadline: null,
  isUrgent: false,
  settlementState: 'unavailable',
  derivedStatus: 'cancelled',
  version: 3,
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

function pageClient(): OrderDetailsClient {
  return {
    getOrder: vi.fn(async () => cancelledOrder),
    updateOrder: vi.fn(),
    finishOrder: vi.fn(),
    reopenOrder: vi.fn(),
    cancelOrder: vi.fn(),
    listOrderTypes: vi.fn(async () => [{ id: 'type-1', name: 'Brochure', isActive: true, version: 1 }]),
    listAssignmentCandidates: vi.fn(async () => []),
    uploadImage: vi.fn(),
    searchCompanyContacts: vi.fn(async () => ({ items: [], page: 1, pageSize: 20, total: 0 })),
  };
}

function renderOrder(user: CurrentUser, decisions: CancellationDecisionClient, order: OrderDetail = cancelledOrder) {
  const orders = pageClient();
  orders.getOrder = vi.fn(async () => order);
  render(
    <MemoryRouter initialEntries={[`/orders/${order.id}`]}>
      <Routes>
        <Route path="orders/:orderId" element={<OrderDetailsPage user={user} client={orders} decisionClient={decisions} />} />
        <Route path="orders" element={<div>Orders home</div>} />
      </Routes>
    </MemoryRouter>,
  );
  return orders;
}

describe('Cancellation decision on the order', () => {
  it('hides the decision from a work-only viewer and from a project child', async () => {
    const decisions = client();
    renderOrder(workOnly, decisions);
    expect(await screen.findByText('Reception cover')).toBeInTheDocument();
    expect(screen.queryByRole('textbox', { name: retainChargeLabel })).not.toBeInTheDocument();
    expect(decisions.read).not.toHaveBeenCalled();

    const child: OrderDetail = { ...cancelledOrder, kind: 'project', projectId: 'project-1', projectReferenceNumber: 'PRJ-2026-000001' };
    renderOrder(director, decisions, child);
    expect(await screen.findByText('Payments are managed on the project.')).toBeInTheDocument();
    expect(screen.queryAllByRole('textbox', { name: retainChargeLabel })).toHaveLength(0);
    expect(decisions.read).not.toHaveBeenCalled();
  });

  it('blocks leaving an unresolved decision and does not rewrite the order', async () => {
    const user = setupUser();
    const decide = vi.fn(async () => {
      throw new ApiRequestError(0, 'UNAVAILABLE', 'The server could not be reached.');
    });
    const decisions = client({ decide });
    const orders = renderOrder(director, decisions);
    await previewCharge(user, decisions);
    await user.click(screen.getByRole('button', { name: confirmDecisionLabel }));
    expect(await screen.findByRole('button', { name: checkDecisionLabel })).toBeInTheDocument();
    const link = document.createElement('a');
    link.href = '/orders';
    link.textContent = 'Back to orders';
    document.body.append(link);
    await user.click(link);
    const dialog = await screen.findByRole('dialog', { name: 'Stay on this order' });
    expect(dialog).toHaveTextContent(decisionLockedMessage);
    expect(screen.queryByRole('button', { name: 'Leave' })).not.toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Stay' }));
    expect(screen.getByText('Reception cover')).toBeInTheDocument();
    expect(orders.updateOrder).not.toHaveBeenCalled();
    expect(orders.getOrder).toHaveBeenCalledTimes(1);
    expect(decide).toHaveBeenCalledTimes(1);
    link.remove();
  });
});
