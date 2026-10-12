import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { MemoryRouter, useLocation } from 'react-router';
import CssBaseline from '@mui/material/CssBaseline';
import { ThemeProvider } from '@mui/material/styles';
import { ApiRequestError, type CurrentUser } from '../api/client';
import { theme } from '../../theme/theme';
import { moveMessages } from './movePlan';
import { OrdersPage } from './OrdersPage';
import {
  createWorkPermission,
  editWorkPermission,
  viewWorkPermission,
  type OrderDetail,
  type OrderListGroup,
  type OrderListItem,
  type OrderListPage,
  type OrderQuery,
  type WorkClient,
} from './workClient';

const viewer: CurrentUser = {
  id: '00000000-0000-0000-0000-000000000001',
  username: 'director',
  roles: ['Director'],
  permissions: [viewWorkPermission],
};

const denied: CurrentUser = { ...viewer, permissions: [] };
const editor: CurrentUser = { ...viewer, permissions: [viewWorkPermission, editWorkPermission] };

const testClock = {
  serverNow: '2026-10-11T08:00:00.000Z',
  timeZone: 'Asia/Yerevan',
  defaultDeadlineTime: '18:00',
};

const poster: OrderListItem = {
  id: 'aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa',
  recordType: 'order',
  referenceNumber: 'ORD-2026-000014',
  title: 'Գարնանային կատալոգի կազմը երկար վերնագրով',
  clientName: 'Գոհար Մկրտչյան',
  derivedStatus: 'awaiting_payment',
  deadline: '2026-10-16T14:00:00Z',
  isUrgent: true,
  assignee: { initials: 'NC', avatarColor: 'teal', fullName: 'Nareh Clerk' },
  projectTitle: null,
  projectReferenceNumber: null,
  settlementState: 'unavailable',
  subsection: null,
  overdue: false,
  previewFileId: null,
  version: 1,
};

const child: OrderListItem = {
  id: 'bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb',
  recordType: 'order',
  referenceNumber: 'ORD-2026-000002',
  title: 'Cover',
  clientName: 'North Press',
  derivedStatus: 'in_production',
  deadline: null,
  isUrgent: false,
  assignee: null,
  projectTitle: 'Spring catalog',
  projectReferenceNumber: 'PRJ-2026-000001',
  settlementState: 'not_applicable',
  subsection: null,
  overdue: false,
  previewFileId: null,
  version: 1,
};

const project: OrderListItem = {
  id: 'cccccccc-cccc-4ccc-8ccc-cccccccccccc',
  recordType: 'project',
  referenceNumber: 'PRJ-2026-000004',
  title: 'Spring catalog',
  clientName: 'North Press',
  derivedStatus: 'open',
  deadline: '2026-10-20T14:00:00Z',
  isUrgent: false,
  assignee: { initials: 'LC', avatarColor: 'violet', fullName: 'Linked Clerk' },
  projectTitle: null,
  projectReferenceNumber: null,
  settlementState: 'not_priced',
  subsection: null,
  overdue: false,
  previewFileId: null,
  version: 1,
};

function emptyGroups(ids: string[]): OrderListGroup[] {
  return ids.map((id) => ({ id, total: 0, items: [] }));
}

function deadlinePage(
  query: OrderQuery,
  urgent: OrderListItem[],
  none: OrderListItem[],
  urgentTotal = urgent.length,
  assignment: OrderListPage['assignment'] = 'ready',
): OrderListPage {
  return {
    ...testClock,
    items: [],
    page: query.page,
    pageSize: query.pageSize,
    total: urgentTotal + none.length,
    assignment,
    groupBy: 'deadline',
    groups: [
      { id: 'urgent', total: urgentTotal, items: query.page === 1 ? urgent : [] },
      ...emptyGroups(['past_deadline', 'today', 'next_7_days', 'later']),
      { id: 'no_deadline', total: none.length, items: query.page === 1 ? none : [] },
    ],
  };
}

function pageOf(
  items: OrderListItem[],
  query: OrderQuery,
  total = items.length,
  assignment: OrderListPage['assignment'] = 'ready',
): OrderListPage {
  if (!query.inProgress) {
    return { ...testClock, items, page: query.page, pageSize: query.pageSize, total, assignment, groupBy: null, groups: null };
  }
  if (query.groupBy === 'status') {
    return {
      ...testClock,
      items: [],
      page: query.page,
      pageSize: query.pageSize,
      total: items.length,
      assignment,
      groupBy: 'status',
      groups: [
        ...emptyGroups(['needs_clarification', 'pricing', 'in_production', 'on_hold']),
        { id: 'awaiting_payment', total: items.length, items },
      ],
    };
  }
  return deadlinePage(query, items.filter((item) => item.isUrgent), items.filter((item) => !item.isUrgent), total, assignment);
}

function LocationProbe() {
  const location = useLocation();
  return <div data-testid="location">{`${location.pathname}${location.search}`}</div>;
}

function renderOrders(user: CurrentUser, client: WorkClient, path = '/') {
  return render(
    <ThemeProvider theme={theme}>
      <CssBaseline />
      <MemoryRouter initialEntries={[path]}>
        <OrdersPage user={user} client={client} />
        <LocationProbe />
      </MemoryRouter>
    </ThemeProvider>,
  );
}

describe('Orders dashboard', () => {
  beforeEach(() => {
    sessionStorage.clear();
  });
  it('refuses the dashboard without view permission and has no New order control', () => {
    const listOrders = vi.fn();
    renderOrders(denied, { listOrders });

    expect(screen.getByRole('heading', { name: 'Orders' })).toBeInTheDocument();
    expect(screen.getByText('You do not have permission to view orders.')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'New order' })).not.toBeInTheDocument();
    expect(screen.queryByRole('link', { name: 'New order' })).not.toBeInTheDocument();
    expect(listOrders).not.toHaveBeenCalled();
  });

  it('offers New order only to someone who can create work', async () => {
    const listOrders = vi.fn(async (query: OrderQuery) => deadlinePage(query, [poster], [], 1));
    renderOrders({ ...viewer, permissions: [viewWorkPermission, createWorkPermission] }, { listOrders });
    expect(await screen.findByRole('link', { name: 'New order' })).toHaveAttribute('href', '/orders/new');
  });

  it('shows deadline columns, keeps filters when the view changes, and resets the page when search changes', async () => {
    const user = userEvent.setup();
    const calls: OrderQuery[] = [];
    const listOrders = vi.fn(async (query: OrderQuery) => {
      calls.push(query);
      return deadlinePage(query, [poster], [child], 60);
    });
    renderOrders(viewer, { listOrders });

    expect(await screen.findByRole('article', { name: poster.title })).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'Urgent' })).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'Past deadline' })).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'Today' })).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'Next 7 days' })).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'Later' })).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'No deadline' })).toBeInTheDocument();
    expect(screen.queryByRole('heading', { name: 'Needs clarification' })).not.toBeInTheDocument();
    const card = screen.getByRole('article', { name: poster.title });
    expect(within(card).getByText('No image yet')).toBeInTheDocument();
    expect(within(card).getByText('Գոհար Մկրտչյան')).toBeInTheDocument();
    expect(within(card).getByText('Awaiting payment')).toBeInTheDocument();
    expect(within(card).getByText('Payment tracking unavailable')).toBeInTheDocument();
    expect(within(card).getByRole('img', { name: 'Urgent' })).toBeInTheDocument();
    expect(within(card).getByText('ORD-2026-000014')).toBeInTheDocument();
    expect(within(card).getByRole('img', { name: 'Nareh Clerk' })).toBeInTheDocument();
    expect(screen.queryByText('Paid')).not.toBeInTheDocument();
    expect(screen.queryByText('Completed')).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'New order' })).not.toBeInTheDocument();
    expect(screen.getByRole('group', { name: 'Group by' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Deadline' })).toHaveAttribute('aria-pressed', 'true');
    expect(screen.getByRole('switch', { name: 'In progress' })).toBeChecked();
    expect(screen.getByRole('switch', { name: 'Assigned to me' })).not.toBeChecked();
    expect(document.querySelectorAll('[data-scroll="column"]')).toHaveLength(6);

    const beforeView = calls.length;
    await user.click(screen.getByRole('button', { name: 'List' }));
    expect(calls).toHaveLength(beforeView);
    expect(screen.getByRole('region', { name: 'Grouped list' })).toHaveAttribute('data-scroll', 'page');
    expect(document.querySelectorAll('[data-scroll="column"]')).toHaveLength(0);
    expect(screen.getAllByRole('columnheader', { name: 'Project' })).toHaveLength(1);
    expect(screen.getAllByRole('columnheader', { name: 'Deadline' })).toHaveLength(1);
    expect(screen.getAllByRole('columnheader', { name: 'Assignee' })).toHaveLength(1);
    expect(screen.getByRole('combobox', { name: 'Items per group' })).toBeInTheDocument();
    expect(screen.getByText('50 means up to 50 entries in each group.')).toBeInTheDocument();
    expect(screen.getByText('Standalone')).toBeInTheDocument();
    expect(screen.getByText('Spring catalog')).toBeInTheDocument();
    expect(screen.queryByText('No image yet')).not.toBeInTheDocument();
    expect(calls.at(-1)?.page).toBe(1);
    await user.click(screen.getByRole('button', { name: 'Next' }));
    expect(calls.at(-1)?.page).toBe(2);
    expect(screen.getByRole('textbox', { name: 'Search orders' })).toHaveValue('');

    await user.type(screen.getByRole('textbox', { name: 'Search orders' }), 'Գոհար');
    expect(calls.at(-1)).toMatchObject({ search: 'Գոհար', page: 1, inProgress: true, pageSize: 50, groupBy: 'deadline' });
    await user.click(screen.getByRole('button', { name: 'Gallery' }));
    expect(screen.getByRole('textbox', { name: 'Search orders' })).toHaveValue('Գոհար');
    expect(screen.getByRole('switch', { name: 'In progress' })).toBeChecked();
    expect(calls.at(-1)?.page).toBe(1);

    await user.click(screen.getByRole('button', { name: 'Status' }));
    expect(calls.at(-1)).toMatchObject({ search: 'Գոհար', page: 1, pageSize: 50, groupBy: 'status', inProgress: true });
  });

  it('scrolls only the hovered gallery column', async () => {
    const listOrders = vi.fn(async (query: OrderQuery) => deadlinePage(query, [poster], [child]));
    renderOrders(viewer, { listOrders });
    const urgent = await screen.findByRole('region', { name: 'Urgent cards' });
    const today = screen.getByRole('region', { name: 'Today cards' });
    urgent.dispatchEvent(new WheelEvent('wheel', { deltaY: 36, cancelable: true }));
    expect(urgent.scrollTop).toBe(36);
    expect(today.scrollTop).toBe(0);
  });

  it('restores a gallery column scroll position after leaving the dashboard', async () => {
    const listOrders = vi.fn(async (query: OrderQuery) => deadlinePage(query, [poster], [child]));
    const first = renderOrders(viewer, { listOrders });
    const urgent = await screen.findByRole('region', { name: 'Urgent cards' });
    urgent.dispatchEvent(new WheelEvent('wheel', { deltaY: 36, cancelable: true }));
    first.unmount();
    renderOrders(viewer, { listOrders });
    expect((await screen.findByRole('region', { name: 'Urgent cards' })).scrollTop).toBe(36);
  });

  it('opens order cards and list titles, and keeps project entries off the order route', async () => {
    const user = userEvent.setup();
    const listOrders = vi.fn(async (query: OrderQuery) => deadlinePage(query, [poster, project], []));
    renderOrders(viewer, { listOrders });
    const orderLink = await screen.findByRole('link', { name: poster.title });
    expect(orderLink).toHaveAttribute('href', `/orders/${poster.id}`);
    const projectCard = screen.getByRole('article', { name: `Project ${project.title}` });
    expect(within(projectCard).getByRole('link', { name: project.title })).toHaveAttribute('href', `/projects/${project.id}`);

    await user.click(screen.getByRole('button', { name: 'List' }));
    expect(screen.getByRole('link', { name: poster.title })).toHaveAttribute('href', `/orders/${poster.id}`);
    expect(screen.getByRole('link', { name: project.title })).toHaveAttribute('href', `/projects/${project.id}`);
  });

  it('keeps search, filters, grouping and page in the address', async () => {
    const listOrders = vi.fn(async (query: OrderQuery) => deadlinePage(query, [poster], [], 60));
    renderOrders(viewer, { listOrders }, '/?search=Cover&groupBy=status&view=list&page=2');
    await vi.waitFor(() => expect(listOrders).toHaveBeenCalled());
    expect(listOrders).toHaveBeenCalledWith(expect.objectContaining({
      search: 'Cover',
      groupBy: 'status',
      page: 2,
      inProgress: true,
    }));
    expect(screen.getByTestId('location')).toHaveTextContent('search=Cover');
    expect(screen.getByTestId('location')).toHaveTextContent('groupBy=status');
    expect(screen.getByTestId('location')).toHaveTextContent('page=2');
    expect(screen.getByTestId('location')).toHaveTextContent('view=list');
  });

  it('refreshes grouping when the window regains focus and keeps the search', async () => {
    const user = userEvent.setup();
    const listOrders = vi.fn(async (query: OrderQuery) => deadlinePage(query, [poster], []));
    renderOrders(viewer, { listOrders });
    await screen.findByRole('article', { name: poster.title });
    await user.type(screen.getByRole('textbox', { name: 'Search orders' }), 'Գ');
    const before = listOrders.mock.calls.length;
    window.dispatchEvent(new Event('focus'));
    await screen.findByRole('article', { name: poster.title });
    expect(listOrders.mock.calls.length).toBeGreaterThan(before);
    expect(listOrders.mock.calls.at(-1)?.[0]).toMatchObject({ search: 'Գ', page: 1, groupBy: 'deadline' });
    expect(screen.getByRole('textbox', { name: 'Search orders' })).toHaveValue('Գ');
  });

  it('hides grouping when In progress is off and keeps that list ungrouped', async () => {
    const user = userEvent.setup();
    const listOrders = vi.fn(async (query: OrderQuery) => pageOf([poster, child], query));
    renderOrders(viewer, { listOrders });
    await screen.findByRole('heading', { name: 'Urgent' });
    await user.click(screen.getByRole('switch', { name: 'In progress' }));
    expect(await screen.findByRole('article', { name: poster.title })).toBeInTheDocument();
    expect(screen.queryByRole('group', { name: 'Group by' })).not.toBeInTheDocument();
    expect(screen.getByRole('combobox', { name: 'Page size' })).toBeInTheDocument();
    expect(screen.queryByText('50 means up to 50 entries in each group.')).not.toBeInTheDocument();
    expect(screen.queryByRole('heading', { name: 'Past deadline' })).not.toBeInTheDocument();
    expect(listOrders.mock.calls.at(-1)?.[0].inProgress).toBe(false);
    expect(listOrders.mock.calls.at(-1)?.[0].pageSize).toBe(50);
    const calls = listOrders.mock.calls.length;
    window.dispatchEvent(new Event('focus'));
    expect(listOrders.mock.calls.length).toBe(calls);
  });

  it('labels each settlement state and leaves project children unlabeled', async () => {
    const user = userEvent.setup();
    const priced = { ...poster, id: 'dddddddd-dddd-4ddd-8ddd-dddddddddddd', title: 'No price', isUrgent: false, settlementState: 'not_priced', derivedStatus: 'awaiting_payment' };
    const due = { ...poster, id: 'eeeeeeee-eeee-4eee-8eee-eeeeeeeeeeee', title: 'Balance due', isUrgent: false, settlementState: 'outstanding', derivedStatus: 'awaiting_payment' };
    const settled = { ...poster, id: 'ffffffff-ffff-4fff-8fff-ffffffffffff', title: 'Balance settled', isUrgent: false, settlementState: 'settled', derivedStatus: 'completed' };
    const listOrders = vi.fn(async (query: OrderQuery) => {
      if (!query.inProgress) {
        return pageOf([priced, due, settled, child], query);
      }
      return {
        ...testClock,
        items: [],
        page: query.page,
        pageSize: query.pageSize,
        total: 2,
        assignment: 'ready' as const,
        groupBy: 'status' as const,
        groups: [
          ...emptyGroups(['needs_clarification', 'pricing', 'in_production', 'on_hold']),
          { id: 'awaiting_payment', total: 2, items: [{ ...project, agreedTotal: 260000, agreedCurrency: 'AMD' }, priced] },
        ],
      };
    });
    renderOrders(viewer, { listOrders });
    const projectCard = await screen.findByRole('article', { name: 'Project Spring catalog' });
    expect(within(projectCard).getByText('260,000 AMD')).toBeInTheDocument();
    expect(screen.getAllByText('Price not set').length).toBeGreaterThan(0);
    expect(screen.getByText('Open')).toBeInTheDocument();
    expect(screen.queryByText('Paid')).not.toBeInTheDocument();
    expect(screen.queryByText('Completed')).not.toBeInTheDocument();
    await user.click(screen.getByRole('switch', { name: 'In progress' }));
    expect(await screen.findByText('Payment outstanding')).toBeInTheDocument();
    expect(screen.getByText('Settled')).toBeInTheDocument();
    expect(screen.getByText('Price not set')).toBeInTheDocument();
    const childCard = screen.getByRole('article', { name: 'Cover' });
    expect(within(childCard).queryByText('Payment tracking unavailable')).not.toBeInTheDocument();
    expect(within(childCard).queryByText('Price not set')).not.toBeInTheDocument();
    expect(screen.queryByText('Paid')).not.toBeInTheDocument();
  });

  it('shows overdue text for unfinished passed deadlines and distinguishes an empty page from no matches', async () => {
    const overdue = {
      ...child,
      id: 'dddddddd-dddd-4ddd-8ddd-dddddddddddd',
      title: 'Urgent overdue cover',
      deadline: '2026-10-10T04:00:00Z',
      isUrgent: true,
      overdue: true,
      derivedStatus: 'in_production',
      settlementState: 'unavailable',
    };
    const finished = {
      ...poster,
      title: 'Finished poster awaiting settlement',
      overdue: false,
      isUrgent: true,
      subsection: 'payment_pending',
    };
    const listOrders = vi.fn(async (query: OrderQuery) => ({
      ...testClock,
      items: [],
      page: query.page,
      pageSize: query.pageSize,
      total: 82,
      assignment: 'ready' as const,
      groupBy: 'deadline' as const,
      groups: [
        { id: 'urgent', total: 1, items: [overdue] },
        { id: 'past_deadline', total: 0, items: [] },
        { id: 'today', total: 0, items: [] },
        { id: 'next_7_days', total: 0, items: [] },
        { id: 'later', total: 80, items: [] },
        { id: 'no_deadline', total: 1, items: [finished] },
      ],
    }));
    renderOrders(viewer, { listOrders });
    const urgent = await screen.findByRole('article', { name: overdue.title });
    expect(within(urgent).getByText('Overdue')).toBeInTheDocument();
    expect(within(urgent).getByRole('img', { name: 'Urgent' })).toBeInTheDocument();
    const pending = screen.getByRole('article', { name: finished.title });
    expect(within(pending).queryByText('Overdue')).not.toBeInTheDocument();
    expect(within(pending).getByText('Payment tracking unavailable')).toBeInTheDocument();
    expect(screen.getAllByText('No matches').length).toBeGreaterThan(0);
    expect(screen.getByText('No items on this page')).toBeInTheDocument();
    expect(screen.queryByText('Paid')).not.toBeInTheDocument();
  });

  it('explains an unlinked Assigned to me filter instead of listing every order', async () => {
    const user = userEvent.setup();
    const listOrders = vi.fn(async (query: OrderQuery) => pageOf(
      query.assignedToMe ? [] : [poster],
      query,
      query.assignedToMe ? 0 : 1,
      query.assignedToMe ? 'unlinked' : 'ready',
    ));
    renderOrders(viewer, { listOrders });

    expect(await screen.findByRole('article', { name: poster.title })).toBeInTheDocument();
    await user.click(screen.getByRole('switch', { name: 'Assigned to me' }));
    expect(await screen.findByText('Assigned to me needs an employee link.')).toBeInTheDocument();
    expect(screen.getByText('This login is not linked to an employee, so there are no assigned orders to show.')).toBeInTheDocument();
    expect(screen.queryByRole('article', { name: poster.title })).not.toBeInTheDocument();
  });

  it('shows one lazy order image and leaves the list and project cards image-free', async () => {
    const user = userEvent.setup();
    const pictured = { ...poster, previewFileId: 'file-1' };
    const picturedProject = { ...project, previewFileId: 'file-2' };
    const listOrders = vi.fn(async (query: OrderQuery) => deadlinePage(query, [pictured], [picturedProject]));
    renderOrders(viewer, { listOrders });
    const card = await screen.findByRole('article', { name: pictured.title });
    const image = card.querySelector('img[src="/api/files/file-1/content"]');
    expect(image).not.toBeNull();
    expect(image).toHaveAttribute('loading', 'lazy');
    expect(image).toHaveStyle({ objectFit: 'contain' });
    expect(within(card).queryByText('No image yet')).not.toBeInTheDocument();
    const projectCard = screen.getByRole('article', { name: 'Project Spring catalog' });
    expect(projectCard.querySelector('img[src="/api/files/file-2/content"]')).toBeNull();
    expect(within(projectCard).queryByText('No image yet')).not.toBeInTheDocument();
    image?.dispatchEvent(new Event('error'));
    expect(await screen.findByText('Image unavailable')).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'List' }));
    expect(document.querySelector('img[src="/api/files/file-1/content"]')).toBeNull();
    expect(screen.queryByText('No image yet')).not.toBeInTheDocument();
  });

  it('keeps a drag from opening the order and still opens it on the next click', async () => {
    const user = userEvent.setup();
    const listOrders = vi.fn(async (query: OrderQuery) => deadlinePage(query, [poster], []));
    renderOrders(viewer, { listOrders });
    const card = await screen.findByRole('article', { name: poster.title });
    fireEvent.dragStart(card);
    await user.click(within(card).getByRole('link', { name: poster.title }));
    expect(screen.getByTestId('location')).not.toHaveTextContent('/orders/');
    await user.click(within(card).getByRole('link', { name: poster.title }));
    expect(screen.getByTestId('location')).toHaveTextContent(`/orders/${poster.id}`);
  });
});

describe('Dashboard move', () => {
  beforeEach(() => {
    sessionStorage.clear();
  });

  function movingClient(listOrders: WorkClient['listOrders'], extra: Partial<WorkClient> = {}): WorkClient {
    return {
      listOrders,
      moveOrder: vi.fn(async () => ({
        id: child.id,
        version: 2,
        deadline: null,
        isUrgent: false,
        workState: 'on_hold',
        changed: true,
      })),
      getOrder: vi.fn(),
      ...extra,
    };
  }

  function statusPage(query: OrderQuery): OrderListPage {
    return {
      ...testClock,
      items: [],
      page: query.page,
      pageSize: query.pageSize,
      total: 2,
      assignment: 'ready',
      groupBy: 'status',
      groups: [
        { id: 'needs_clarification', total: 0, items: [] },
        { id: 'pricing', total: 0, items: [] },
        { id: 'in_production', total: 1, items: [child] },
        { id: 'on_hold', total: 0, items: [] },
        { id: 'awaiting_payment', total: 2, items: [poster, project] },
      ],
    };
  }

  it('hides Move from a reader and from project, finished, and payment cards', async () => {
    const user = userEvent.setup();
    const finished = { ...poster, title: 'Finished poster', isUrgent: false, subsection: 'payment_pending' as const };
    const listOrders = vi.fn(async (query: OrderQuery) => deadlinePage(query, [poster, project], [child, finished]));
    const reader = renderOrders(viewer, movingClient(listOrders));
    await screen.findByRole('article', { name: 'Cover' });
    expect(screen.queryByRole('button', { name: /^Move / })).not.toBeInTheDocument();
    reader.unmount();

    renderOrders(editor, movingClient(listOrders));
    expect(await screen.findByRole('button', { name: 'Move Cover' })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: `Move ${poster.title}` })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Move Finished poster' })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Move Spring catalog' })).not.toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'List' }));
    expect(screen.getByRole('button', { name: 'Move Cover' })).toBeInTheDocument();
  });

  it('moves by keyboard with only the status command and leaves the current group alone', async () => {
    const user = userEvent.setup();
    const listOrders = vi.fn(async (query: OrderQuery) => statusPage(query));
    const client = movingClient(listOrders);
    renderOrders(editor, client, '/?groupBy=status');
    const button = await screen.findByRole('button', { name: 'Move Cover' });
    button.focus();
    await user.keyboard('{Enter}');
    await user.click(await screen.findByRole('menuitem', { name: 'In production, already in this group' }));
    expect(client.moveOrder).not.toHaveBeenCalled();
    expect(screen.getByRole('status')).toHaveTextContent('Already in this group.');

    button.focus();
    await user.keyboard('{Enter}');
    const hold = await screen.findByRole('menuitem', { name: 'On hold' });
    hold.focus();
    await user.keyboard('{Enter}');
    await screen.findByText('Moved Cover.');
    expect(client.moveOrder).toHaveBeenCalledTimes(1);
    expect(client.moveOrder).toHaveBeenCalledWith(child.id, {
      version: 1,
      mode: 'status',
      target: 'on_hold',
      deadline: null,
    });
    expect(Object.keys((client.moveOrder as ReturnType<typeof vi.fn>).mock.calls[0][1])).toEqual(['version', 'mode', 'target', 'deadline']);
  });

  it('cancels a deadline picker without saving and sends a chosen next-7 deadline', async () => {
    const user = userEvent.setup();
    const listOrders = vi.fn(async (query: OrderQuery) => deadlinePage(query, [], [child]));
    const client = movingClient(listOrders);
    renderOrders(editor, client);
    await user.click(await screen.findByRole('button', { name: 'Move Cover' }));
    await user.click(await screen.findByRole('menuitem', { name: 'Next 7 days' }));
    expect(await screen.findByRole('dialog', { name: 'Move Cover to Next 7 days' })).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Cancel' }));
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    expect(client.moveOrder).not.toHaveBeenCalled();

    await user.click(screen.getByRole('button', { name: 'Move Cover' }));
    await user.click(await screen.findByRole('menuitem', { name: 'Next 7 days' }));
    await user.click(await screen.findByRole('button', { name: 'Move here' }));
    await screen.findByText('Moved Cover.');
    expect(client.moveOrder).toHaveBeenCalledWith(child.id, {
      version: 1,
      mode: 'deadline',
      target: 'next_7_days',
      deadline: '2026-10-12T14:00:00.000Z',
    });
  });

  it('applies Today when the preserved time remains and asks for a remaining time when it has passed', async () => {
    const user = userEvent.setup();
    const listOrders = vi.fn(async (query: OrderQuery) => deadlinePage(query, [], [child]));
    const client = movingClient(listOrders);
    const first = renderOrders(editor, client);
    await user.click(await screen.findByRole('button', { name: 'Move Cover' }));
    await user.click(await screen.findByRole('menuitem', { name: 'Today' }));
    await screen.findByText('Moved Cover.');
    expect(client.moveOrder).toHaveBeenCalledWith(child.id, {
      version: 1,
      mode: 'deadline',
      target: 'today',
      deadline: null,
    });
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    first.unmount();

    const evening = vi.fn(async (query: OrderQuery) => ({
      ...deadlinePage(query, [], [child]),
      serverNow: '2026-10-11T15:00:00.000Z',
    }));
    const laterClient = movingClient(evening);
    renderOrders(editor, laterClient);
    await user.click(await screen.findByRole('button', { name: 'Move Cover' }));
    await user.click(await screen.findByRole('menuitem', { name: 'Today' }));
    expect(await screen.findByRole('dialog', { name: 'Move Cover to Today' })).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Move here' }));
    expect(screen.getByRole('alert')).toHaveTextContent(moveMessages.stayInToday);
    expect(laterClient.moveOrder).not.toHaveBeenCalled();
    fireEvent.change(screen.getByLabelText('Deadline time'), { target: { value: '20:00' } });
    await user.click(screen.getByRole('button', { name: 'Move here' }));
    await screen.findByText('Moved Cover.');
    expect(laterClient.moveOrder).toHaveBeenCalledWith(child.id, {
      version: 1,
      mode: 'deadline',
      target: 'today',
      deadline: '2026-10-11T16:00:00.000Z',
    });
  });

  it('drops a card on a valid column and rejects payment targets without calling the server', async () => {
    const listOrders = vi.fn(async (query: OrderQuery) => statusPage(query));
    const client = movingClient(listOrders);
    renderOrders(editor, client, '/?groupBy=status');
    const card = await screen.findByRole('article', { name: 'Cover' });
    const dataTransfer = { effectAllowed: 'move', dropEffect: 'none', setData: vi.fn() };
    fireEvent.dragStart(card, { dataTransfer });
    fireEvent.drop(screen.getByRole('region', { name: 'Awaiting payment cards' }), { dataTransfer });
    expect(await screen.findByRole('alert')).toHaveTextContent(moveMessages.awaitingPayment);
    expect(client.moveOrder).not.toHaveBeenCalled();

    fireEvent.dragStart(card, { dataTransfer });
    expect(screen.getAllByText('Drop here').length).toBeGreaterThan(0);
    expect(screen.getAllByText('Not a move target').length).toBeGreaterThan(0);
    fireEvent.drop(screen.getByRole('region', { name: 'On hold cards' }), { dataTransfer });
    await screen.findByText('Moved Cover.');
    expect(client.moveOrder).toHaveBeenCalledWith(child.id, {
      version: 1,
      mode: 'status',
      target: 'on_hold',
      deadline: null,
    });
  });

  it('rejects a drop on Work finished · Payment pending', async () => {
    const finished = { ...child, id: 'dddddddd-dddd-4ddd-8ddd-dddddddddddd', title: 'Finished poster', subsection: 'payment_pending', derivedStatus: 'awaiting_payment' };
    const listOrders = vi.fn(async (query: OrderQuery) => deadlinePage(query, [], [child, finished]));
    const client = movingClient(listOrders);
    renderOrders(editor, client);
    const card = await screen.findByRole('article', { name: 'Cover' });
    const dataTransfer = { effectAllowed: 'move', dropEffect: 'none', setData: vi.fn() };
    fireEvent.dragStart(card, { dataTransfer });
    fireEvent.drop(screen.getByRole('region', { name: 'Work finished · Payment pending' }), { dataTransfer });
    expect(await screen.findByRole('alert')).toHaveTextContent(moveMessages.paymentPending);
    expect(client.moveOrder).not.toHaveBeenCalled();
  });

  it('keeps the open card in place while a refresh arrives during a drag', async () => {
    const renamed = { ...child, title: 'Changed cover' };
    const listOrders = vi.fn(async (query: OrderQuery) => deadlinePage(query, [], listOrders.mock.calls.length > 1 ? [renamed] : [child]));
    renderOrders(editor, movingClient(listOrders));
    const card = await screen.findByRole('article', { name: 'Cover' });
    fireEvent.dragStart(card, { dataTransfer: { effectAllowed: 'move', setData: vi.fn() } });
    window.dispatchEvent(new Event('focus'));
    await waitFor(() => expect(listOrders.mock.calls.length).toBeGreaterThan(1));
    expect(screen.getByRole('article', { name: 'Cover' })).toBeInTheDocument();
    expect(screen.queryByRole('article', { name: 'Changed cover' })).not.toBeInTheDocument();
    fireEvent.dragEnd(card);
    expect(await screen.findByRole('article', { name: 'Changed cover' })).toBeInTheDocument();
  });

  it('treats a lost response as saved when the order already matches, and does not post again', async () => {
    const user = userEvent.setup();
    const listOrders = vi.fn(async (query: OrderQuery) => statusPage(query));
    const moveOrder = vi.fn(async () => {
      throw new ApiRequestError(0, 'NETWORK', 'lost');
    });
    const getOrder = vi.fn(async () => ({
      version: 2,
      deadline: null,
      isUrgent: false,
      workState: 'on_hold',
    } as OrderDetail));
    renderOrders(editor, { listOrders, moveOrder, getOrder }, '/?groupBy=status');
    await user.click(await screen.findByRole('button', { name: 'Move Cover' }));
    await user.click(await screen.findByRole('menuitem', { name: 'On hold' }));
    expect(await screen.findByText('Moved Cover.')).toBeInTheDocument();
    expect(moveOrder).toHaveBeenCalledTimes(1);
    expect(getOrder).toHaveBeenCalledTimes(1);
  });

  it('explains a stale update, refreshes, and does not retry that version', async () => {
    const user = userEvent.setup();
    const listOrders = vi.fn(async (query: OrderQuery) => statusPage(query));
    const moveOrder = vi.fn(async () => {
      throw new ApiRequestError(409, 'CONCURRENCY_CONFLICT', moveMessages.conflict);
    });
    const getOrder = vi.fn();
    renderOrders(editor, { listOrders, moveOrder, getOrder }, '/?groupBy=status');
    await screen.findByRole('button', { name: 'Move Cover' });
    const before = listOrders.mock.calls.length;
    await user.click(screen.getByRole('button', { name: 'Move Cover' }));
    await user.click(await screen.findByRole('menuitem', { name: 'On hold' }));
    expect(await screen.findByRole('alert')).toHaveTextContent(moveMessages.conflict);
    expect(moveOrder).toHaveBeenCalledTimes(1);
    expect(getOrder).not.toHaveBeenCalled();
    await waitFor(() => expect(listOrders.mock.calls.length).toBeGreaterThan(before));
  });

  it('does not post again when a check cannot confirm the move', async () => {
    const user = userEvent.setup();
    const listOrders = vi.fn(async (query: OrderQuery) => statusPage(query));
    const moveOrder = vi.fn(async () => {
      throw new ApiRequestError(0, 'NETWORK', 'lost');
    });
    const getOrder = vi.fn(async () => {
      throw new ApiRequestError(0, 'NETWORK', 'lost');
    });
    renderOrders(editor, { listOrders, moveOrder, getOrder }, '/?groupBy=status');
    await user.click(await screen.findByRole('button', { name: 'Move Cover' }));
    await user.click(await screen.findByRole('menuitem', { name: 'On hold' }));
    expect(await screen.findByText(moveMessages.unconfirmed)).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Check the move' }));
    await waitFor(() => expect(getOrder.mock.calls.length).toBeGreaterThan(1));
    expect(screen.getByText(moveMessages.unconfirmed)).toBeInTheDocument();
    expect(moveOrder).toHaveBeenCalledTimes(1);
  });
});
