import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { MemoryRouter, Route, Routes } from 'react-router';
import CssBaseline from '@mui/material/CssBaseline';
import { ThemeProvider } from '@mui/material/styles';
import { ApiRequestError, type CurrentUser } from '../api/client';
import { useCalculatorPermission, type OrderCalculatorClient } from '../calculation/orderCalculatorClient';
import { theme } from '../../theme/theme';
import { OrderDetailsPage } from './OrderDetailsPage';
import { checkPriceLabel, priceLockedMessage, retryPriceLabel, uncertainPriceUncheckedMessage } from './priceApprovalRecovery';
import {
  cancelWorkPermission,
  editWorkPermission,
  finishWorkPermission,
  reopenWorkPermission,
  uploadFilesPermission,
  viewWorkPermission,
  type OrderDetail,
  type OrderDetailsClient,
} from './workClient';

// The default delay of 0 still queues one timer per character. If the long
// approval test is stopped at the suite limit, those timers type into the next test.
function setupUser() {
  return userEvent.setup({ delay: null });
}

const orderId = 'aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa';

const editor: CurrentUser = {
  id: 'user-1',
  username: 'director',
  roles: ['Director'],
  permissions: [viewWorkPermission, editWorkPermission, finishWorkPermission, reopenWorkPermission, cancelWorkPermission, uploadFilesPermission],
};

const reader: CurrentUser = { ...editor, permissions: [viewWorkPermission] };

const description = `${'Երկար հայերեն նկարագրություն։ '.repeat(8)}English specification for the reception cover.`;

const order: OrderDetail = {
  id: orderId,
  referenceNumber: 'ORD-2026-000014',
  kind: 'project',
  projectId: 'cccccccc-cccc-4ccc-8ccc-cccccccccccc',
  projectReferenceNumber: 'PRJ-2026-000004',
  customer: { kind: 'company', id: 'company-1', name: 'Գոհար Մկրտչյան' },
  representative: null,
  orderTypeId: 'type-1',
  orderTypeName: 'Brochure',
  title: 'Reception cover',
  description,
  quantity: 4,
  workState: 'in_production',
  workFinishedAt: null,
  cancelledAt: null,
  cancellationReason: null,
  deadline: null,
  isUrgent: true,
  settlementState: 'not_applicable',
  derivedStatus: 'in_production',
  version: 3,
  team: [
    { role: 'owner', employeeId: 'emp-1', employeeName: 'Ani Owner', employeeIsActive: true, initials: 'AO', avatarColor: 'orange' },
    { role: 'assignee', employeeId: 'emp-2', employeeName: 'Ben Assignee', employeeIsActive: true, initials: 'BA', avatarColor: 'violet' },
    { role: 'participant', employeeId: 'emp-3', employeeName: 'Cara Participant', employeeIsActive: true, initials: 'CP', avatarColor: 'teal' },
    { role: 'observer', employeeId: 'emp-5', employeeName: 'Davit Inactive', employeeIsActive: false, initials: 'DI', avatarColor: 'pink' },
  ],
  activity: Array.from({ length: 6 }, (_, index) => ({
    id: `activity-${index}`,
    actorUserId: 'user-1',
    actorName: 'director',
    action: index === 0 ? 'created' : 'updated',
    summary: index === 0 ? 'Created ORD-2026-000014.' : `Updated the order, note ${index}.`,
    at: '2026-10-11T10:00:00.000Z',
  })),
  folders: [
    { id: 'folder-1', label: 'Artwork', folderPath: '\\\\SERVER\\Orders\\2026-0148', fileName: 'reception-cut.cdr', sortOrder: 0 },
  ],
  timeZone: 'Asia/Yerevan',
  defaultDeadlineTime: '18:00',
  images: [],
  checklist: [],
};

function detailsClient(overrides: Partial<OrderDetailsClient> = {}): OrderDetailsClient {
  return {
    getOrder: vi.fn(async () => order),
    updateOrder: vi.fn(async () => ({ ...order, version: order.version + 1 })),
    finishOrder: vi.fn(async () => ({ ...order, workFinishedAt: '2026-10-11T12:00:00.000Z', version: order.version + 1 })),
    reopenOrder: vi.fn(),
    cancelOrder: vi.fn(),
    listOrderTypes: vi.fn(async () => [{ id: order.orderTypeId, name: order.orderTypeName, isActive: true, version: 1 }]),
    listAssignmentCandidates: vi.fn(async () => [
      { id: 'emp-1', fullName: 'Ani Owner', initials: 'AO', avatarColor: 'orange' },
      { id: 'emp-2', fullName: 'Ben Assignee', initials: 'BA', avatarColor: 'violet' },
      { id: 'emp-3', fullName: 'Cara Participant', initials: 'CP', avatarColor: 'teal' },
      { id: 'emp-4', fullName: 'Eva Observer', initials: 'EO', avatarColor: 'blue' },
    ]),
    uploadImage: vi.fn(async () => ({ id: 'file-1', mediaType: 'image/png', width: 8, height: 4 })),
    agreePrice: vi.fn(),
    searchCompanyContacts: vi.fn(async () => ({ items: [{ id: 'contact-1', name: 'Nareh Desk' }], page: 1, pageSize: 20, total: 1 })),
    ...overrides,
  };
}

const priceNote = 'Save or discard order changes before approving a price.';

function approvable(overrides: Partial<OrderDetail> = {}): OrderDetail {
  return {
    ...order,
    kind: 'standalone',
    projectId: null,
    projectReferenceNumber: null,
    settlementState: 'unavailable',
    canApprovePrice: true,
    ...overrides,
  };
}

async function chooseTax(user: ReturnType<typeof userEvent.setup>, label: string) {
  await user.click(screen.getByRole('combobox', { name: 'Tax treatment' }));
  await user.click(screen.getByRole('option', { name: label }));
}

async function enterPrice(user: ReturnType<typeof userEvent.setup>, reason = 'Cover reprint') {
  await user.type(screen.getByRole('textbox', { name: 'Agreed amount' }), '150000');
  await chooseTax(user, 'Includes tax');
  await user.type(screen.getByRole('textbox', { name: 'Reason' }), reason);
}

function acceptanceCalculator(): OrderCalculatorClient {
  const saved = {
    orderId: order.id,
    resultId: 'result-1',
    sequence: 1,
    isCurrent: true,
    orderTypeId: order.orderTypeId,
    orderTypeName: order.orderTypeName,
    previousType: false,
    templateVersionId: 'version-1',
    engineMajor: 3,
    engineMinor: 0,
    engineVersion: '3.0',
    calculatedAt: '2026-10-15T00:00:00Z',
    fields: [{
      fieldId: 'price-1',
      key: 'price',
      label: 'Selling price',
      role: 'calculated',
      state: 'value',
      value: '150000',
      unit: 'AMD',
      code: null,
      message: null,
      provenance: null,
      rate: null,
      agreedPriceEligible: true,
    }],
  };
  return {
    loadOrder: vi.fn(async () => ({
      orderId: order.id,
      orderTypeId: order.orderTypeId,
      templateId: 'template-1',
      templateVersionId: 'version-1',
      engineMajor: 3,
      engineMinor: 0,
      engineVersion: '3.0',
      fields: [{ fieldId: 'width-1', key: 'width', label: 'Width', role: 'input', kind: 'number', unit: null, inputDecimalPlaces: 2, rateSourceKind: null, rateBasis: null }],
    })),
    loadOrderType: vi.fn(),
    evaluateOrder: vi.fn(async () => ({
      orderCalculation: true,
      orderId: order.id,
      orderTypeId: order.orderTypeId,
      templateId: 'template-1',
      templateVersionId: 'version-1',
      engineMajor: 3,
      engineMinor: 0,
      engineVersion: '3.0',
      fields: [],
    })),
    evaluateOrderType: vi.fn(),
    quotations: vi.fn(),
    internalRates: vi.fn(),
    purchasePrices: vi.fn(),
    save: vi.fn(),
    history: vi.fn(async () => ({
      items: [{
        sequence: 1,
        isCurrent: true,
        orderTypeId: order.orderTypeId,
        orderTypeName: order.orderTypeName,
        previousType: false,
        templateVersionId: 'version-1',
        engineMajor: 3,
        engineMinor: 0,
        engineVersion: '3.0',
        calculatedAt: '2026-10-15T00:00:00Z',
      }],
      page: 1,
      pageSize: 50,
      total: 1,
      latestSequence: 1,
    })),
    read: vi.fn(async () => saved),
  };
}

function renderDetails(user: CurrentUser, client: OrderDetailsClient, entry = `/orders/${order.id}`, calculatorClient?: OrderCalculatorClient) {
  return render(
    <ThemeProvider theme={theme}>
      <CssBaseline />
      <MemoryRouter initialEntries={[entry]}>
        <Routes>
          <Route path="orders/:orderId" element={<OrderDetailsPage user={user} client={client} calculatorClient={calculatorClient} />} />
          <Route path="/" element={<div>Orders home</div>} />
        </Routes>
      </MemoryRouter>
    </ThemeProvider>,
  );
}

describe('Order details workspace', () => {
  beforeEach(() => {
    sessionStorage.clear();
  });

  it('shows the full workspace without prices, checklist items, or images', async () => {
    const user = setupUser();
    const writeText = vi.fn().mockResolvedValue(undefined);
    Object.defineProperty(navigator, 'clipboard', { configurable: true, value: { writeText } });
    const client = detailsClient();
    renderDetails(editor, client);

    expect(await screen.findByRole('heading', { name: order.customer.name })).toBeInTheDocument();
    expect(screen.getByText('Project PRJ-2026-000004')).toBeInTheDocument();
    expect(screen.queryByRole('link', { name: /PRJ-2026-000004/ })).not.toBeInTheDocument();
    expect(screen.getByText('You do not have permission to use the calculator.')).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'Customer payments' })).toBeInTheDocument();
    expect(screen.getByText('Payments are managed on the project.')).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'Estimated cost' })).toBeInTheDocument();
    expect(screen.getByText('You do not have permission to view estimated costs.')).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'Actual costs' })).toBeInTheDocument();
    expect(screen.getByText('You do not have permission to view actual costs.')).toBeInTheDocument();
    expect(screen.getAllByText('Financial information not available yet')).toHaveLength(1);
    expect(screen.getByText('No checklist items.')).toBeInTheDocument();
    expect(screen.getByLabelText('Checklist progress')).toHaveTextContent('0 of 0');
    expect(screen.getByText('No images yet. Paste an image here.')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Add images' })).toBeInTheDocument();
    expect(screen.queryByText(/Record payment|0\.00|Paid/)).not.toBeInTheDocument();
    expect(screen.getByText('Updated the order, note 5.')).toBeInTheDocument();
    expect(screen.getByRole('img', { name: 'Ani Owner' })).toBeInTheDocument();
    expect(screen.getByRole('img', { name: 'Cara Participant' })).toBeInTheDocument();
    expect(screen.getByRole('img', { name: 'Davit Inactive' })).toBeInTheDocument();

    const columns = document.querySelectorAll('[data-scroll="details-column"]');
    expect(columns).toHaveLength(3);
    const header = document.querySelector('[data-header="order"]');
    expect(header?.querySelector('[data-scroll="details-column"]')).toBeNull();
    for (const column of columns) {
      expect(column.getAttribute('aria-label')).toBeTruthy();
    }

    const descriptionBox = screen.getByRole('textbox', { name: 'Description' });
    expect(descriptionBox).toHaveValue(description);
    expect(descriptionBox).toHaveStyle({ overflow: 'hidden', resize: 'none' });

    expect(screen.queryByRole('combobox', { name: 'Owner' })).not.toBeInTheDocument();
    const title = screen.getByRole('textbox', { name: 'Order title' });
    await user.click(screen.getByRole('button', { name: 'Edit owner' }));
    const ownerList = screen.getByRole('listbox', { name: 'Owner' });
    ownerList.focus();
    expect(ownerList).toHaveFocus();
    expect(within(ownerList).getByRole('option', { name: 'Ani Owner' })).toBeInTheDocument();
    await user.keyboard('{Escape}');
    expect(screen.queryByRole('listbox', { name: 'Owner' })).not.toBeInTheDocument();
    expect(title).toHaveValue('Reception cover');
    expect(screen.queryByRole('button', { name: 'Discard' })).not.toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'Edit participants' }));
    const participant = screen.getByRole('checkbox', { name: 'Cara Participant' });
    participant.focus();
    expect(participant).toHaveFocus();
    await user.keyboard('{Escape}');
    expect(screen.queryByRole('checkbox', { name: 'Cara Participant' })).not.toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Edit observers' }));
    expect(screen.getByRole('checkbox', { name: 'Davit Inactive (inactive)' })).toBeChecked();
    await user.keyboard('{Escape}');
    await user.click(screen.getByRole('button', { name: 'Edit owner' }));
    await user.keyboard('{ArrowUp}{Enter}');
    expect(screen.getByRole('button', { name: 'Add owner' })).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Discard' }));
    expect(screen.getByRole('button', { name: 'Edit owner' })).toBeInTheDocument();

    const folderPath = screen.getByTitle('\\\\SERVER\\Orders\\2026-0148');
    expect(folderPath).toHaveTextContent('\\\\SERVER\\Orders\\2026-0148');
    await user.click(screen.getByRole('button', { name: 'Copy folder path for Artwork' }));
    expect(writeText).toHaveBeenCalledWith('\\\\SERVER\\Orders\\2026-0148');
    expect(screen.getByText('Folder path copied. Explorer was not opened.')).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Edit Artwork' }));
    const pathField = screen.getByRole('textbox', { name: 'Folder path for Artwork' });
    pathField.focus();
    expect(pathField).toHaveValue('\\\\SERVER\\Orders\\2026-0148');
    await user.keyboard('{Escape}');
    expect(screen.queryByRole('textbox', { name: 'Folder path for Artwork' })).not.toBeInTheDocument();
    expect(screen.getByRole('textbox', { name: 'Order title' })).toHaveValue('Reception cover');
  });

  it('keeps the customer-payments placeholder on a standalone order', async () => {
    const standalone: OrderDetail = {
      ...order,
      kind: 'standalone',
      projectId: null,
      projectReferenceNumber: null,
      settlementState: 'unavailable',
    };
    renderDetails(editor, detailsClient({ getOrder: vi.fn(async () => standalone) }));
    expect(await screen.findByText('Standalone')).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'Customer payments' })).toBeInTheDocument();
    expect(screen.getByText('You do not have permission to view estimated costs.')).toBeInTheDocument();
    expect(screen.getByText('You do not have permission to view actual costs.')).toBeInTheDocument();
    expect(screen.getAllByText('Financial information not available yet')).toHaveLength(2);
    expect(screen.queryByText('Payments are managed on the project.')).not.toBeInTheDocument();
    expect(screen.queryByText(/Record payment|0\.00|Paid/)).not.toBeInTheDocument();
    expect(screen.queryByRole('heading', { name: 'Agreed price' })).not.toBeInTheDocument();
  });

  it('shows the settlement label in customer payments without an amount', async () => {
    const settled: OrderDetail = {
      ...order,
      kind: 'standalone',
      projectId: null,
      projectReferenceNumber: null,
      settlementState: 'settled',
      derivedStatus: 'completed',
    };
    renderDetails(reader, detailsClient({ getOrder: vi.fn(async () => settled) }));
    expect(await screen.findByRole('heading', { name: 'Customer payments' })).toBeInTheDocument();
    const payments = screen.getByRole('region', { name: 'Customer payments' });
    expect(within(payments).getByText('Settled')).toBeInTheDocument();
    expect(within(payments).queryByText('Financial information not available yet')).not.toBeInTheDocument();
    expect(screen.getByText('Financial information not available yet')).toBeInTheDocument();
    expect(screen.queryByText(/150,000|AMD/)).not.toBeInTheDocument();
  });

  it('blocks price approval while the title, quantity, or description is unsaved', async () => {
    const user = setupUser();
    const agreePrice = vi.fn();
    renderDetails(editor, detailsClient({ getOrder: vi.fn(async () => approvable()), agreePrice }));
    expect(await screen.findByRole('button', { name: 'Approve price' })).toBeEnabled();
    expect(screen.getByRole('combobox', { name: 'Tax treatment' })).toHaveTextContent('Choose tax treatment');
    expect(screen.queryByText(priceNote)).not.toBeInTheDocument();

    const title = screen.getByRole('textbox', { name: 'Order title' });
    await user.type(title, ' extra');
    expect(screen.getByRole('button', { name: 'Approve price' })).toBeDisabled();
    expect(screen.getByText(priceNote)).toBeInTheDocument();
    expect(agreePrice).not.toHaveBeenCalled();
    await user.click(screen.getByRole('button', { name: 'Discard' }));
    expect(screen.getByRole('button', { name: 'Approve price' })).toBeEnabled();
    expect(screen.queryByText(priceNote)).not.toBeInTheDocument();

    const quantity = screen.getByRole('textbox', { name: 'Quantity' });
    await user.clear(quantity);
    await user.type(quantity, '9');
    expect(screen.getByRole('button', { name: 'Approve price' })).toBeDisabled();
    expect(screen.getByText(priceNote)).toBeInTheDocument();
    expect(agreePrice).not.toHaveBeenCalled();
    await user.click(screen.getByRole('button', { name: 'Discard' }));
    expect(quantity).toHaveValue('4');
    expect(screen.getByRole('button', { name: 'Approve price' })).toBeEnabled();

    const descriptionBox = screen.getByRole('textbox', { name: 'Description' });
    await user.type(descriptionBox, ' more');
    expect(screen.getByRole('button', { name: 'Approve price' })).toBeDisabled();
    expect(screen.getByText(priceNote)).toBeInTheDocument();
    expect(agreePrice).not.toHaveBeenCalled();
    await user.click(screen.getByRole('button', { name: 'Discard' }));
    expect(descriptionBox).toHaveValue(description);
    expect(screen.getByRole('button', { name: 'Approve price' })).toBeEnabled();
    expect(screen.queryByText(priceNote)).not.toBeInTheDocument();
  });

  it('keeps the entered price through a save and approves the returned order version', async () => {
    const user = setupUser();
    const standalone = approvable();
    const saved = approvable({ quantity: 9, version: 7 });
    const approved: OrderDetail = {
      ...saved,
      agreedPrice: {
        sequence: 1,
        amount: 150000,
        currency: 'AMD',
        taxTreatment: 'includes_tax',
        cancellationTreatmentPending: false,
        history: [{
          id: 'price-1',
          sequence: 1,
          amount: 150000,
          currency: 'AMD',
          taxTreatment: 'includes_tax',
          reason: 'Cover reprint',
          agreedAt: '2026-10-11T12:00:00.000Z',
        }],
      },
    };
    const updateOrder = vi.fn(async () => saved);
    const agreePrice = vi.fn(async () => approved);
    renderDetails(editor, detailsClient({
      getOrder: vi.fn(async () => standalone),
      updateOrder,
      agreePrice,
    }));
    const quantity = await screen.findByRole('textbox', { name: 'Quantity' });
    await user.clear(quantity);
    await user.type(quantity, '9');
    await enterPrice(user);
    expect(screen.getByRole('button', { name: 'Approve price' })).toBeDisabled();
    expect(screen.getByText(priceNote)).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Save' }));
    await waitFor(() => expect(screen.getByRole('button', { name: 'Approve price' })).toBeEnabled());
    expect(updateOrder).toHaveBeenCalledWith(orderId, expect.objectContaining({ quantity: 9, version: 3 }));
    expect(agreePrice).not.toHaveBeenCalled();
    expect(screen.getByRole('textbox', { name: 'Agreed amount' })).toHaveValue('150000');
    expect(screen.getByRole('combobox', { name: 'Tax treatment' })).toHaveTextContent('Includes tax');
    expect(screen.getByRole('textbox', { name: 'Reason' })).toHaveValue('Cover reprint');
    expect(screen.getByRole('textbox', { name: 'Quantity' })).toHaveValue('9');
    expect(screen.queryByText(priceNote)).not.toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Approve price' }));
    expect(await screen.findByText('150,000 AMD')).toBeInTheDocument();
    expect(agreePrice).toHaveBeenCalledTimes(1);
    expect(agreePrice).toHaveBeenCalledWith(orderId, expect.objectContaining({
      expectedSequence: 0,
      expectedOrderVersion: 7,
      amount: 150000,
      currency: 'AMD',
      taxTreatment: 'includes_tax',
      reason: 'Cover reprint',
    }), expect.any(String));
    expect(screen.getByText('You do not have permission to view estimated costs.')).toBeInTheDocument();
    expect(screen.getByText('You do not have permission to view actual costs.')).toBeInTheDocument();
    expect(screen.getAllByText('Financial information not available yet')).toHaveLength(2);
  });

  it('shows the credit release before confirmation and keeps the entered price when that release is stale', async () => {
    const user = setupUser();
    const priced = approvable({
      agreedPrice: {
        sequence: 1,
        amount: 150000,
        currency: 'AMD',
        taxTreatment: 'includes_tax',
        cancellationTreatmentPending: false,
        history: [{
          id: 'price-1',
          sequence: 1,
          amount: 150000,
          currency: 'AMD',
          taxTreatment: 'includes_tax',
          reason: 'First price',
          agreedAt: '2026-10-11T12:00:00.000Z',
        }],
      },
    });
    const plan = {
      currentAmount: 150000,
      proposedAmount: 100000,
      currency: 'AMD',
      allocatedAmount: 120000,
      excessAmount: 20000,
      customerName: 'North Press',
      statement: 'The excess will remain as unapplied credit for this customer. No refund will be recorded.',
      noMovement: 'No money moves.',
      releases: [{ receiptId: 'receipt-1', accountName: 'City bank', amount: 20000, postingSequence: 2 }],
      confirmation: 'token-1',
    };
    const refreshed = {
      ...plan,
      excessAmount: 25000,
      confirmation: 'token-2',
      releases: [{ receiptId: 'receipt-1', accountName: 'City bank', amount: 25000, postingSequence: 2 }],
    };
    const approved = approvable({
      ...priced,
      agreedPrice: {
        ...priced.agreedPrice!,
        sequence: 2,
        amount: 100000,
        history: [
          priced.agreedPrice!.history[0],
          { ...priced.agreedPrice!.history[0], id: 'price-2', sequence: 2, amount: 100000, reason: 'Reduce the agreed price' },
        ],
      },
    });
    const previewOrderCredit = vi.fn()
      .mockResolvedValueOnce(plan)
      .mockResolvedValueOnce(plan)
      .mockResolvedValueOnce(refreshed);
    const agreePrice = vi.fn()
      .mockRejectedValueOnce(new ApiRequestError(400, 'VALIDATION_FAILED', 'Review it again.', {
        creditConfirmed: ['This credit release changed. Review it again before approving the price.'],
      }))
      .mockResolvedValueOnce(approved);
    renderDetails(editor, detailsClient({
      getOrder: vi.fn(async () => priced),
      previewOrderCredit,
      agreePrice,
    }));
    await screen.findByRole('heading', { name: 'Agreed price' });
    await user.type(screen.getByRole('textbox', { name: 'Agreed amount' }), '100000');
    await chooseTax(user, 'Includes tax');
    await user.type(screen.getByRole('textbox', { name: 'Reason' }), 'Reduce the agreed price');
    await user.click(screen.getByRole('button', { name: 'Approve price' }));
    const panel = await screen.findByRole('region', { name: 'Unapplied credit' });
    expect(agreePrice).not.toHaveBeenCalled();
    expect(within(panel).getByText('Release 20,000 AMD from City bank')).toBeInTheDocument();
    expect(within(panel).getByText('Customer: North Press')).toBeInTheDocument();
    expect(within(panel).getByText(plan.statement)).toBeInTheDocument();
    expect(within(panel).getByText(plan.noMovement)).toBeInTheDocument();
    const quantity = screen.getByRole('textbox', { name: 'Quantity' });
    await user.clear(quantity);
    await user.type(quantity, '9');
    expect(screen.getByRole('button', { name: 'Confirm price reduction' })).toBeDisabled();
    expect(within(panel).getByText('Release 20,000 AMD from City bank')).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Discard' }));
    expect(screen.getByRole('textbox', { name: 'Agreed amount' })).toHaveValue('100000');
    expect(screen.getByRole('textbox', { name: 'Reason' })).toHaveValue('Reduce the agreed price');
    await user.click(within(screen.getByRole('region', { name: 'Unapplied credit' })).getByRole('button', { name: 'Cancel' }));
    expect(screen.queryByRole('region', { name: 'Unapplied credit' })).not.toBeInTheDocument();
    expect(screen.getByRole('textbox', { name: 'Agreed amount' })).toHaveValue('100000');
    expect(screen.getByRole('combobox', { name: 'Tax treatment' })).toHaveTextContent('Includes tax');
    expect(screen.getByRole('textbox', { name: 'Reason' })).toHaveValue('Reduce the agreed price');
    await user.click(screen.getByRole('button', { name: 'Approve price' }));
    await user.click(await screen.findByRole('button', { name: 'Confirm price reduction' }));
    expect(await screen.findByText('Release 25,000 AMD from City bank')).toBeInTheDocument();
    expect(screen.getByRole('alert')).toHaveTextContent('This credit release changed. Review it again before approving the price.');
    expect(screen.getByRole('textbox', { name: 'Agreed amount' })).toHaveValue('100000');
    expect(screen.getByRole('textbox', { name: 'Reason' })).toHaveValue('Reduce the agreed price');
    const key = agreePrice.mock.calls[0]?.[2];
    expect(agreePrice).toHaveBeenCalledWith(orderId, expect.objectContaining({
      amount: 100000,
      taxTreatment: 'includes_tax',
      reason: 'Reduce the agreed price',
      creditConfirmation: 'token-1',
    }), key);
    await user.click(screen.getByRole('button', { name: 'Confirm price reduction' }));
    await waitFor(() => expect(agreePrice).toHaveBeenCalledTimes(2));
    expect(agreePrice).toHaveBeenLastCalledWith(orderId, expect.objectContaining({ creditConfirmation: 'token-2' }), key);
    expect(previewOrderCredit).toHaveBeenCalledTimes(3);
  });

  it('keeps the original price approval when the response is lost', async () => {
    const user = setupUser();
    const priced = approvable({
      agreedPrice: {
        sequence: 1,
        amount: 150000,
        currency: 'AMD',
        taxTreatment: 'includes_tax',
        cancellationTreatmentPending: false,
        history: [{
          id: 'price-1',
          sequence: 1,
          amount: 150000,
          currency: 'AMD',
          taxTreatment: 'includes_tax',
          reason: 'First price',
          agreedAt: '2026-10-11T12:00:00.000Z',
        }],
      },
    });
    const approved = approvable({
      version: 4,
      title: 'Reception cover',
      agreedPrice: {
        sequence: 2,
        amount: 100000,
        currency: 'AMD',
        taxTreatment: 'includes_tax',
        cancellationTreatmentPending: false,
        history: [
          priced.agreedPrice!.history[0],
          { ...priced.agreedPrice!.history[0], id: 'price-2', sequence: 2, amount: 100000, reason: 'Reduce the agreed price' },
        ],
      },
    });
    const plan = {
      currentAmount: 150000,
      proposedAmount: 100000,
      currency: 'AMD',
      allocatedAmount: 120000,
      excessAmount: 20000,
      customerName: 'North Press',
      statement: 'The excess will remain as unapplied credit for this customer. No refund will be recorded.',
      noMovement: 'No money moves.',
      releases: [{ receiptId: 'receipt-1', accountName: 'City bank', amount: 20000, postingSequence: 2 }],
      confirmation: 'token-1',
    };
    const previewOrderCredit = vi.fn(async () => plan);
    const agreePrice = vi.fn()
      .mockRejectedValueOnce(new TypeError('Failed to fetch'))
      .mockResolvedValueOnce(approved);
    const resolvePriceApproval = vi.fn()
      .mockRejectedValueOnce(new ApiRequestError(403, 'FORBIDDEN', 'You do not have permission for this action.'))
      .mockResolvedValueOnce({ versionId: 'price-2', orderId: 'another-order', projectId: null, sequence: 2 });
    renderDetails(editor, detailsClient({
      getOrder: vi.fn(async () => priced),
      previewOrderCredit,
      agreePrice,
      resolvePriceApproval,
    }));
    await screen.findByRole('heading', { name: 'Agreed price' });
    await user.type(screen.getByRole('textbox', { name: 'Agreed amount' }), '100000');
    await chooseTax(user, 'Includes tax');
    await user.type(screen.getByRole('textbox', { name: 'Reason' }), 'Reduce the agreed price');
    await user.click(screen.getByRole('button', { name: 'Approve price' }));
    await user.click(await screen.findByRole('button', { name: 'Confirm price reduction' }));
    expect(await screen.findByRole('button', { name: retryPriceLabel })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: checkPriceLabel })).toBeInTheDocument();
    expect(screen.getByText(priceLockedMessage)).toBeInTheDocument();
    expect(screen.getByRole('textbox', { name: 'Agreed amount' })).toBeDisabled();
    expect(screen.getByRole('textbox', { name: 'Reason' })).toBeDisabled();
    fireEvent.change(screen.getByRole('textbox', { name: 'Order title' }), { target: { value: 'Reception cover revised' } });
    await user.click(screen.getByRole('button', { name: checkPriceLabel }));
    expect(await screen.findByText(uncertainPriceUncheckedMessage)).toBeInTheDocument();
    expect(screen.getByRole('button', { name: checkPriceLabel })).toBeInTheDocument();
    expect(agreePrice).toHaveBeenCalledTimes(1);
    await user.click(screen.getByRole('button', { name: checkPriceLabel }));
    expect(await screen.findByText('This price was not approved. Retry the original approval. A new approval was not sent.')).toBeInTheDocument();
    expect(screen.getAllByText('150,000 AMD').length).toBeGreaterThan(0);
    expect(screen.queryByText('100,000 AMD')).not.toBeInTheDocument();
    const key = agreePrice.mock.calls[0]?.[2];
    expect(agreePrice).toHaveBeenCalledWith(orderId, expect.objectContaining({
      amount: 100000,
      creditConfirmation: 'token-1',
    }), key);
    await user.click(screen.getByRole('button', { name: retryPriceLabel }));
    expect((await screen.findAllByText('100,000 AMD')).length).toBeGreaterThan(0);
    expect(agreePrice).toHaveBeenCalledTimes(2);
    expect(agreePrice).toHaveBeenLastCalledWith(orderId, expect.objectContaining({
      amount: 100000,
      reason: 'Reduce the agreed price',
      creditConfirmation: 'token-1',
    }), key);
    expect(previewOrderCredit).toHaveBeenCalledTimes(1);
    expect(screen.getByRole('textbox', { name: 'Order title' })).toHaveValue('Reception cover revised');
    expect(screen.getByRole('button', { name: 'Discard and reload' })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: checkPriceLabel })).not.toBeInTheDocument();
  });

  it('does not approve after a failed or conflicting save until the order is loaded again', async () => {
    const user = setupUser();
    const failedAgree = vi.fn(async () => approvable({ version: 6 }));
    const failed = renderDetails(editor, detailsClient({
      getOrder: vi.fn()
        .mockResolvedValueOnce(approvable())
        .mockResolvedValueOnce(approvable({ version: 6 })),
      updateOrder: vi.fn(async () => {
        throw new ApiRequestError(500, 'UNAVAILABLE', 'The order could not be saved.');
      }),
      agreePrice: failedAgree,
    }));
    const quantity = await screen.findByRole('textbox', { name: 'Quantity' });
    await user.clear(quantity);
    await user.type(quantity, '9');
    await enterPrice(user, 'Held during the failed save');
    await user.click(screen.getByRole('button', { name: 'Save' }));
    expect(await screen.findByText('The order could not be saved.')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Approve price' })).toBeDisabled();
    expect(screen.getByText(priceNote)).toBeInTheDocument();
    expect(screen.getByRole('textbox', { name: 'Agreed amount' })).toHaveValue('150000');
    expect(screen.getByRole('combobox', { name: 'Tax treatment' })).toHaveTextContent('Includes tax');
    expect(screen.getByRole('textbox', { name: 'Reason' })).toHaveValue('Held during the failed save');
    expect(failedAgree).not.toHaveBeenCalled();
    fireEvent.change(quantity, { target: { value: '4' } });
    expect(screen.getByRole('button', { name: 'Approve price' })).toBeDisabled();
    expect(screen.getByText(priceNote)).toBeInTheDocument();
    expect(failedAgree).not.toHaveBeenCalled();
    await user.click(screen.getByRole('button', { name: 'Discard' }));
    expect(await screen.findByRole('textbox', { name: 'Agreed amount' })).toHaveValue('');
    await enterPrice(user, 'After the failed save');
    await user.click(screen.getByRole('button', { name: 'Approve price' }));
    await waitFor(() => expect(failedAgree).toHaveBeenCalledTimes(1));
    expect(failedAgree).toHaveBeenCalledWith(orderId, expect.objectContaining({
      expectedOrderVersion: 6,
      amount: 150000,
      taxTreatment: 'includes_tax',
      reason: 'After the failed save',
    }), expect.any(String));
    failed.unmount();
    sessionStorage.clear();

    const agreePrice = vi.fn(async () => approvable({ version: 8 }));
    const updateOrder = vi.fn(async () => {
      throw new ApiRequestError(409, 'CONCURRENCY_CONFLICT', 'This record was changed by someone else. Reload and try again.');
    });
    renderDetails(editor, detailsClient({
      getOrder: vi.fn()
        .mockResolvedValueOnce(approvable())
        .mockResolvedValueOnce(approvable({ version: 8 })),
      updateOrder,
      agreePrice,
    }));
    const nextQuantity = await screen.findByRole('textbox', { name: 'Quantity' });
    await user.clear(nextQuantity);
    await user.type(nextQuantity, '9');
    await enterPrice(user, 'Held during the conflict');
    await user.click(screen.getByRole('button', { name: 'Save' }));
    expect(await screen.findByRole('button', { name: 'Discard and reload' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Approve price' })).toBeDisabled();
    expect(screen.getByText(priceNote)).toBeInTheDocument();
    expect(screen.getByRole('textbox', { name: 'Agreed amount' })).toHaveValue('150000');
    expect(screen.getByRole('combobox', { name: 'Tax treatment' })).toHaveTextContent('Includes tax');
    expect(screen.getByRole('textbox', { name: 'Reason' })).toHaveValue('Held during the conflict');
    expect(agreePrice).not.toHaveBeenCalled();
    fireEvent.change(screen.getByRole('textbox', { name: 'Quantity' }), { target: { value: '4' } });
    expect(screen.getByRole('button', { name: 'Approve price' })).toBeDisabled();
    expect(updateOrder).toHaveBeenCalledWith(orderId, expect.objectContaining({ version: 3 }));
    await user.click(screen.getByRole('button', { name: 'Discard and reload' }));
    expect(await screen.findByRole('textbox', { name: 'Agreed amount' })).toHaveValue('');
    await enterPrice(user, 'After the conflict');
    await user.click(screen.getByRole('button', { name: 'Approve price' }));
    await waitFor(() => expect(agreePrice).toHaveBeenCalledTimes(1));
    expect(agreePrice).toHaveBeenCalledWith(orderId, expect.objectContaining({
      expectedOrderVersion: 8,
      amount: 150000,
      taxTreatment: 'includes_tax',
      reason: 'After the conflict',
    }), expect.any(String));
  });

  it('shows a priced order without an approval form when the caller cannot approve', async () => {
    const standalone: OrderDetail = {
      ...order,
      kind: 'standalone',
      projectId: null,
      projectReferenceNumber: null,
      settlementState: 'unavailable',
      canApprovePrice: false,
      agreedPrice: {
        sequence: 2,
        amount: 80000,
        currency: 'AMD',
        taxTreatment: 'no_tax',
        cancellationTreatmentPending: true,
        history: [{
          id: 'price-2',
          sequence: 2,
          amount: 80000,
          currency: 'AMD',
          taxTreatment: 'no_tax',
          reason: 'Corrected after review',
          agreedAt: '2026-10-11T12:00:00.000Z',
        }],
      },
    };
    renderDetails(reader, detailsClient({ getOrder: vi.fn(async () => standalone) }));
    expect(await screen.findByText('80,000 AMD')).toBeInTheDocument();
    expect(screen.getByText('No tax charged')).toBeInTheDocument();
    expect(screen.getByText('Corrected after review')).toBeInTheDocument();
    expect(screen.getByRole('status', { name: 'Cancellation treatment is pending.' })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Approve price' })).not.toBeInTheDocument();
    expect(screen.queryByText(/Record payment|Paid/)).not.toBeInTheDocument();
  });

  it('uses the company default deadline time and clears the deadline', async () => {
    renderDetails(editor, detailsClient());
    const date = await screen.findByLabelText('Deadline date');
    fireEvent.change(date, { target: { value: '2026-10-11' } });
    expect(screen.getByLabelText('Deadline time')).toHaveValue('18:00');
    fireEvent.change(date, { target: { value: '' } });
    expect(screen.getByLabelText('Deadline time')).toHaveValue('');
  });

  it('requires save or discard before work completion and before leaving', async () => {
    const user = setupUser();
    const client = detailsClient();
    renderDetails(editor, client);
    const title = await screen.findByRole('textbox', { name: 'Order title' });
    await user.type(title, ' extra');
    expect(screen.getByRole('button', { name: 'Finish work' })).toBeDisabled();
    expect(screen.getByRole('button', { name: 'Cancel order' })).toBeDisabled();
    expect(client.finishOrder).not.toHaveBeenCalled();
    await user.click(screen.getByRole('link', { name: 'Orders' }));
    expect(await screen.findByRole('dialog', { name: 'You have unsaved changes' })).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Stay' }));
    expect(await screen.findByRole('textbox', { name: 'Order title' })).toHaveValue('Reception cover extra');
    expect(screen.queryByText('Orders home')).not.toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Discard' }));
    expect(screen.getByRole('textbox', { name: 'Order title' })).toHaveValue('Reception cover');
    expect(screen.getByRole('button', { name: 'Finish work' })).toBeEnabled();
  });

  it('keeps the draft when a save is stale and after the page is opened again', async () => {
    const user = setupUser();
    const updateOrder = vi.fn(async () => {
      throw new ApiRequestError(409, 'CONCURRENCY_CONFLICT', 'This record was changed by someone else. Reload and try again.');
    });
    const client = detailsClient({ updateOrder });
    const first = renderDetails(editor, client);
    const title = await screen.findByRole('textbox', { name: 'Order title' });
    await user.type(title, ' kept');
    await user.click(screen.getByRole('button', { name: 'Save' }));
    expect(await screen.findByRole('button', { name: 'Discard and reload' })).toBeInTheDocument();
    expect(screen.getByRole('textbox', { name: 'Order title' })).toHaveValue('Reception cover kept');
    expect(updateOrder).toHaveBeenCalledWith(order.id, expect.objectContaining({
      title: 'Reception cover kept',
      version: 3,
      folders: [expect.objectContaining({ folderPath: '\\\\SERVER\\Orders\\2026-0148', fileName: 'reception-cut.cdr' })],
      images: [],
    }));
    await vi.waitFor(() => expect(sessionStorage.getItem(`order-draft:${order.id}`)).toBeTruthy());
    first.unmount();
    renderDetails(editor, detailsClient());
    expect(await screen.findByRole('textbox', { name: 'Order title' })).toHaveValue('Reception cover kept');
  });

  it('lets a read-only user inspect details without edit controls', async () => {
    const client = detailsClient();
    renderDetails(reader, client);
    expect(await screen.findByRole('heading', { name: order.customer.name })).toBeInTheDocument();
    expect(screen.queryByRole('textbox', { name: 'Order title' })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Save' })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Edit owner' })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Edit Artwork' })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Add images' })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Add checklist item' })).not.toBeInTheDocument();
    expect(screen.getByText('No images yet.')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Copy folder path for Artwork' })).toBeInTheDocument();
    const descriptionBox = screen.getByRole('textbox', { name: 'Description' });
    fireEvent.paste(descriptionBox, {
      clipboardData: {
        items: [{ kind: 'file', type: 'image/png', getAsFile: () => new File([new Uint8Array([1])], 'shot.png', { type: 'image/png' }) }],
      },
    });
    expect(client.uploadImage).not.toHaveBeenCalled();
    expect(client.listAssignmentCandidates).not.toHaveBeenCalled();
    expect(screen.queryByRole('button', { name: 'Choose contact' })).not.toBeInTheDocument();
  });

  it('keeps an inactive contact visible and saves a new company contact', async () => {
    const user = setupUser();
    const inactive = {
      ...order,
      representative: { kind: 'contact', id: 'contact-old', name: 'Old Desk', isActive: false, linkedToCustomer: true },
    };
    const updateOrder = vi.fn(async () => ({ ...inactive, version: inactive.version + 1, representative: { kind: 'contact', id: 'contact-1', name: 'Nareh Desk', isActive: true, linkedToCustomer: true } }));
    const client = detailsClient({
      getOrder: vi.fn(async () => inactive),
      updateOrder,
    });
    renderDetails(editor, client);
    expect(await screen.findByText('Contact person Old Desk')).toBeInTheDocument();
    expect(screen.getByText('This contact is inactive.')).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Change contact' }));
    await user.click(await screen.findByRole('button', { name: 'Select Nareh Desk' }));
    await user.click(screen.getByRole('button', { name: 'Save' }));
    expect(updateOrder).toHaveBeenCalledWith(order.id, expect.objectContaining({ representativeContactId: 'contact-1' }));
  });

  it('keeps a newer order draft when an acceptance response arrives', async () => {
    const user = setupUser();
    const calculatorUser = { ...editor, permissions: [...editor.permissions, useCalculatorPermission] };
    let release: ((saved: OrderDetail) => void) | undefined;
    const acceptCalculationPrice = vi.fn(() => new Promise<OrderDetail>((resolve) => {
      release = resolve;
    }));
    const server = approvable({
      version: 4,
      title: 'Reception cover',
      agreedPrice: {
        sequence: 1,
        amount: 150000,
        currency: 'AMD',
        taxTreatment: 'includes_tax',
        cancellationTreatmentPending: false,
        history: [],
      },
    });
    renderDetails(calculatorUser, detailsClient({
      getOrder: vi.fn(async () => approvable()),
      acceptCalculationPrice,
      resolvePriceApproval: vi.fn(),
    }), `/orders/${order.id}`, acceptanceCalculator());
    const title = await screen.findByRole('textbox', { name: 'Order title' });
    const form = await screen.findByRole('form', { name: 'Accept saved calculation' });
    await user.click(within(form).getByRole('combobox', { name: 'Tax treatment' }));
    await user.click(screen.getByRole('option', { name: 'Includes tax' }));
    fireEvent.submit(form);
    await waitFor(() => expect(acceptCalculationPrice).toHaveBeenCalledTimes(1));
    fireEvent.change(title, { target: { value: 'Reception cover revised' } });
    release?.(server);
    expect(await screen.findByText('150,000 AMD')).toBeInTheDocument();
    expect(screen.getByRole('textbox', { name: 'Order title' })).toHaveValue('Reception cover revised');
    expect(screen.getByRole('button', { name: 'Discard and reload' })).toBeInTheDocument();
  });

  it('keeps a newer order draft when a lost acceptance is recovered', async () => {
    const user = setupUser();
    const calculatorUser = { ...editor, permissions: [...editor.permissions, useCalculatorPermission] };
    const server = approvable({
      version: 4,
      title: 'Reception cover',
      agreedPrice: {
        sequence: 1,
        amount: 150000,
        currency: 'AMD',
        taxTreatment: 'includes_tax',
        cancellationTreatmentPending: false,
        history: [],
      },
    });
    const resolvePriceApproval = vi.fn(async () => ({
      versionId: 'price-1',
      orderId: order.id,
      projectId: null,
      sequence: 1,
    }));
    renderDetails(calculatorUser, detailsClient({
      getOrder: vi.fn()
        .mockResolvedValueOnce(approvable())
        .mockResolvedValueOnce(server),
      acceptCalculationPrice: vi.fn(async () => {
        throw new TypeError('Failed to fetch');
      }),
      resolvePriceApproval,
    }), `/orders/${order.id}`, acceptanceCalculator());
    const form = await screen.findByRole('form', { name: 'Accept saved calculation' });
    await user.click(within(form).getByRole('combobox', { name: 'Tax treatment' }));
    await user.click(screen.getByRole('option', { name: 'Includes tax' }));
    await user.click(within(form).getByRole('button', { name: 'Accept as agreed price' }));
    fireEvent.change(await screen.findByRole('textbox', { name: 'Order title' }), { target: { value: 'Reception cover revised' } });
    await user.click(screen.getByRole('button', { name: 'Check whether the price was approved' }));
    expect(await screen.findByText('150,000 AMD')).toBeInTheDocument();
    expect(resolvePriceApproval).toHaveBeenCalledTimes(1);
    expect(screen.getByRole('textbox', { name: 'Order title' })).toHaveValue('Reception cover revised');
    expect(screen.getByRole('button', { name: 'Discard and reload' })).toBeInTheDocument();
  });

  it('returns to the partner history that opened the order', async () => {
    const back = '/partners/contacts/contact-1?view=personal&q=card&page=2';
    renderDetails(reader, detailsClient(), `/orders/${order.id}?historyReturn=${encodeURIComponent(back)}`);
    expect(await screen.findByRole('link', { name: 'History' })).toHaveAttribute('href', back);
    expect(screen.queryByRole('link', { name: 'Orders' })).not.toBeInTheDocument();
  });
});
