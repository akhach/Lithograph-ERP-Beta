import { fireEvent, render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { MemoryRouter, Route, Routes } from 'react-router';
import CssBaseline from '@mui/material/CssBaseline';
import { ThemeProvider } from '@mui/material/styles';
import { ApiRequestError, type CurrentUser } from '../api/client';
import { theme } from '../../theme/theme';
import { OrderDetailsPage } from './OrderDetailsPage';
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
    searchCompanyContacts: vi.fn(async () => ({ items: [{ id: 'contact-1', name: 'Nareh Desk' }], page: 1, pageSize: 20, total: 1 })),
    ...overrides,
  };
}

function renderDetails(user: CurrentUser, client: OrderDetailsClient) {
  return render(
    <ThemeProvider theme={theme}>
      <CssBaseline />
      <MemoryRouter initialEntries={[`/orders/${order.id}`]}>
        <Routes>
          <Route path="orders/:orderId" element={<OrderDetailsPage user={user} client={client} />} />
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
    const user = userEvent.setup();
    const writeText = vi.fn().mockResolvedValue(undefined);
    Object.defineProperty(navigator, 'clipboard', { configurable: true, value: { writeText } });
    const client = detailsClient();
    renderDetails(editor, client);

    expect(await screen.findByRole('heading', { name: order.customer.name })).toBeInTheDocument();
    expect(screen.getByText('Project PRJ-2026-000004')).toBeInTheDocument();
    expect(screen.queryByRole('link', { name: /PRJ-2026-000004/ })).not.toBeInTheDocument();
    expect(screen.getByText('Calculator not available yet')).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'Customer payments' })).toBeInTheDocument();
    expect(screen.getByText('Payments are managed on the project.')).toBeInTheDocument();
    expect(screen.getAllByText('Financial information not available yet')).toHaveLength(2);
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
    expect(screen.getAllByText('Financial information not available yet')).toHaveLength(3);
    expect(screen.queryByText('Payments are managed on the project.')).not.toBeInTheDocument();
    expect(screen.queryByText(/Record payment|0\.00|Paid/)).not.toBeInTheDocument();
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
    const user = userEvent.setup();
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
    const user = userEvent.setup();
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
    const user = userEvent.setup();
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
});
