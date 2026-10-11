import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { MemoryRouter, Route, Routes } from 'react-router';
import CssBaseline from '@mui/material/CssBaseline';
import { ThemeProvider } from '@mui/material/styles';
import { ApiRequestError, type CurrentUser } from '../api/client';
import { theme } from '../../theme/theme';
import { draftFromOrder } from './orderDraft';
import { OrderDetailsPage } from './OrderDetailsPage';
import { editWorkPermission, uploadFilesPermission, viewWorkPermission, type OrderDetail, type OrderDetailsClient } from './workClient';

const orderId = 'bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb';

const editor: CurrentUser = {
  id: 'user-1',
  username: 'director',
  roles: ['Director'],
  permissions: [viewWorkPermission, editWorkPermission, uploadFilesPermission],
};

const reader: CurrentUser = { ...editor, permissions: [viewWorkPermission] };

const checklistOrder: OrderDetail = {
  id: orderId,
  referenceNumber: 'ORD-2026-000021',
  kind: 'standalone',
  projectId: null,
  projectReferenceNumber: null,
  customer: { kind: 'company', id: 'company-1', name: 'North Press' },
  representative: null,
  orderTypeId: 'type-1',
  orderTypeName: 'Brochure',
  title: 'Poster',
  description: null,
  quantity: 1,
  workState: 'in_production',
  workFinishedAt: null,
  cancelledAt: null,
  cancellationReason: null,
  deadline: null,
  isUrgent: false,
  settlementState: 'unavailable',
  derivedStatus: 'in_production',
  version: 4,
  team: [],
  activity: [],
  folders: [],
  timeZone: 'Asia/Yerevan',
  defaultDeadlineTime: '18:00',
  images: [],
  checklist: [
    {
      id: 'item-parent',
      parentId: null,
      sortOrder: 0,
      text: 'Prepare plates',
      completed: false,
      notes: 'Cyan then black',
      folderPath: '\\\\SERVER\\Jobs',
      fileName: 'cover.cdr',
      assignees: [{ employeeId: 'emp-1', fullName: 'Ani Owner', initials: 'AO', avatarColor: 'orange', isActive: true }],
    },
    {
      id: 'item-child',
      parentId: 'item-parent',
      sortOrder: 0,
      text: 'Print proof',
      completed: false,
      notes: null,
      folderPath: null,
      fileName: null,
      assignees: [],
    },
    {
      id: 'item-sibling',
      parentId: null,
      sortOrder: 1,
      text: 'Pack the finished posters for the long middle-column example',
      completed: false,
      notes: null,
      folderPath: null,
      fileName: null,
      assignees: [{ employeeId: 'emp-5', fullName: 'Davit Inactive', initials: 'DI', avatarColor: 'pink', isActive: false }],
    },
  ],
};

function detailsClient(overrides: Partial<OrderDetailsClient> = {}): OrderDetailsClient {
  return {
    getOrder: vi.fn(async () => checklistOrder),
    updateOrder: vi.fn(async () => ({ ...checklistOrder, version: checklistOrder.version + 1 })),
    finishOrder: vi.fn(),
    reopenOrder: vi.fn(),
    cancelOrder: vi.fn(),
    listOrderTypes: vi.fn(async () => [{ id: checklistOrder.orderTypeId, name: checklistOrder.orderTypeName, isActive: true, version: 1 }]),
    listAssignmentCandidates: vi.fn(async () => [
      { id: 'emp-1', fullName: 'Ani Owner', initials: 'AO', avatarColor: 'orange' },
      { id: 'emp-4', fullName: 'Eva Observer', initials: 'EO', avatarColor: 'blue' },
    ]),
    uploadImage: vi.fn(),
    searchCompanyContacts: vi.fn(async () => ({ items: [], page: 1, pageSize: 20, total: 0 })),
    ...overrides,
  };
}

function renderDetails(user: CurrentUser, client: OrderDetailsClient) {
  return render(
    <ThemeProvider theme={theme}>
      <CssBaseline />
      <MemoryRouter initialEntries={[`/orders/${checklistOrder.id}`]}>
        <Routes>
          <Route path="orders/:orderId" element={<OrderDetailsPage user={user} client={client} />} />
        </Routes>
      </MemoryRouter>
    </ThemeProvider>,
  );
}

describe('Order checklist', () => {
  beforeEach(() => {
    sessionStorage.clear();
  });

  it('toggles completion without expanding and expands without completing', async () => {
    const user = userEvent.setup();
    renderDetails(editor, detailsClient());
    expect(await screen.findByLabelText('Checklist progress')).toHaveTextContent('0 of 3');
    expect(screen.queryByText('Print proof')).not.toBeInTheDocument();
    expect(screen.getByRole('img', { name: 'Ani Owner' })).toBeInTheDocument();
    expect(screen.getByRole('img', { name: 'Davit Inactive (inactive)' })).toBeInTheDocument();

    const parent = screen.getByRole('checkbox', { name: 'Completed: Prepare plates' });
    parent.focus();
    await user.keyboard(' ');
    expect(parent).toBeChecked();
    expect(screen.queryByRole('textbox', { name: 'Notes for Prepare plates' })).not.toBeInTheDocument();
    expect(screen.getByLabelText('Checklist progress')).toHaveTextContent('1 of 3');

    const details = screen.getByRole('button', { name: 'Details for Prepare plates' });
    details.focus();
    await user.keyboard('{Enter}');
    expect(details).toHaveAttribute('aria-expanded', 'true');
    expect(parent).toBeChecked();
    expect(screen.getByRole('textbox', { name: 'Notes for Prepare plates' })).toHaveValue('Cyan then black');
    expect(screen.getByText('Print proof')).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'Details for Print proof' }));
    expect(screen.getByRole('checkbox', { name: 'Completed: Print proof' })).not.toBeChecked();
    expect(parent).toBeChecked();
    await user.click(screen.getByRole('checkbox', { name: 'Completed: Print proof' }));
    expect(screen.getByRole('checkbox', { name: 'Completed: Print proof' })).toBeChecked();
    expect(parent).toBeChecked();
    expect(details).toHaveAttribute('aria-expanded', 'true');
    expect(screen.getByLabelText('Checklist progress')).toHaveTextContent('2 of 3');
    expect(screen.getByText('Pack the finished posters for the long middle-column example')).toBeInTheDocument();
  });

  it('copies the folder path only and warns before removing a subtree', async () => {
    const user = userEvent.setup();
    const writeText = vi.fn().mockResolvedValue(undefined);
    Object.defineProperty(navigator, 'clipboard', { configurable: true, value: { writeText } });
    const updateOrder = vi.fn<OrderDetailsClient['updateOrder']>(async () => ({
      ...checklistOrder,
      version: checklistOrder.version + 1,
      checklist: [],
    }));
    renderDetails(editor, detailsClient({ updateOrder }));
    await user.click(await screen.findByRole('button', { name: 'Details for Prepare plates' }));
    await user.click(screen.getByRole('button', { name: 'Copy folder path for Prepare plates' }));
    expect(writeText).toHaveBeenCalledWith('\\\\SERVER\\Jobs');
    expect(writeText.mock.calls[0]?.[0]).not.toContain('cover.cdr');
    expect(screen.getByText('Folder path copied. Explorer was not opened.')).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'Remove Prepare plates' }));
    const dialog = await screen.findByRole('dialog', { name: 'Remove checklist items' });
    expect(within(dialog).getByText(/every nested item/)).toBeInTheDocument();
    await user.click(within(dialog).getByRole('button', { name: 'Cancel' }));
    expect(await screen.findByRole('button', { name: 'Details for Prepare plates' })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Discard' })).not.toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'Remove Prepare plates' }));
    await user.click(screen.getByRole('button', { name: 'Remove subtree' }));
    expect(await screen.findByRole('button', { name: 'Details for Pack the finished posters for the long middle-column example' })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Details for Prepare plates' })).not.toBeInTheDocument();
    expect(screen.queryByText('Print proof')).not.toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Discard' })).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Discard' }));
    await user.click(await screen.findByRole('button', { name: 'Details for Prepare plates' }));
    await user.click(screen.getByRole('button', { name: 'Remove Prepare plates' }));
    await user.click(screen.getByRole('button', { name: 'Remove subtree' }));
    await user.click(await screen.findByRole('button', { name: 'Save' }));
    expect(updateOrder).toHaveBeenCalledWith(checklistOrder.id, expect.objectContaining({
      checklist: [expect.objectContaining({ id: 'item-sibling', text: 'Pack the finished posters for the long middle-column example' })],
    }));
    const saved = updateOrder.mock.calls[0]?.[1];
    expect(saved?.checklist).toHaveLength(1);
  });

  it('keeps checklist edits in the draft when the save is stale', async () => {
    const user = userEvent.setup();
    const updateOrder = vi.fn(async () => {
      throw new ApiRequestError(409, 'CONCURRENCY_CONFLICT', 'This record was changed by someone else. Reload and try again.');
    });
    renderDetails(editor, detailsClient({ updateOrder }));
    await user.click(await screen.findByRole('checkbox', { name: 'Completed: Prepare plates' }));
    await user.click(screen.getByRole('button', { name: 'Save' }));
    expect(await screen.findByRole('button', { name: 'Discard and reload' })).toBeInTheDocument();
    expect(screen.getByRole('checkbox', { name: 'Completed: Prepare plates' })).toBeChecked();
    expect(updateOrder).toHaveBeenCalledWith(checklistOrder.id, expect.objectContaining({
      version: 4,
      checklist: expect.arrayContaining([
        expect.objectContaining({ id: 'item-parent', completed: true }),
        expect.objectContaining({ id: 'item-child', completed: false, parentId: 'item-parent' }),
      ]),
    }));
  });

  it('lets a read-only user inspect a nested item without changing it', async () => {
    const user = userEvent.setup();
    const client = detailsClient();
    renderDetails(reader, client);
    expect(await screen.findByLabelText('Checklist progress')).toHaveTextContent('0 of 3');
    expect(screen.queryByRole('button', { name: 'Add checklist item' })).not.toBeInTheDocument();
    const parent = screen.getByRole('checkbox', { name: 'Completed: Prepare plates' });
    expect(parent).toBeDisabled();
    await user.click(screen.getByRole('button', { name: 'Details for Prepare plates' }));
    expect(screen.getByText('Cyan then black')).toBeInTheDocument();
    expect(screen.getByText('\\\\SERVER\\Jobs')).toBeInTheDocument();
    expect(screen.getByText('cover.cdr')).toBeInTheDocument();
    expect(screen.getByText('Ani Owner')).toBeInTheDocument();
    expect(screen.getByText('Print proof')).toBeInTheDocument();
    expect(parent).not.toBeChecked();
    expect(client.listAssignmentCandidates).not.toHaveBeenCalled();
    expect(client.updateOrder).not.toHaveBeenCalled();
  });

  it('keeps a saved checklist when an older draft has no checklist', async () => {
    const held = draftFromOrder(checklistOrder);
    const stored = { ...held, title: 'Held title' };
    delete (stored as { checklist?: unknown }).checklist;
    sessionStorage.setItem(`order-draft:${checklistOrder.id}`, JSON.stringify({ version: checklistOrder.version, draft: stored }));
    renderDetails(editor, detailsClient());
    expect(await screen.findByRole('textbox', { name: 'Order title' })).toHaveValue('Held title');
    expect(screen.getByRole('button', { name: 'Details for Prepare plates' })).toBeInTheDocument();
    expect(screen.getByLabelText('Checklist progress')).toHaveTextContent('0 of 3');
  });
});
