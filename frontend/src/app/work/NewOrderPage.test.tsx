import { StrictMode } from 'react';
import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { MemoryRouter, Route, Routes, useLocation } from 'react-router';
import CssBaseline from '@mui/material/CssBaseline';
import { ThemeProvider } from '@mui/material/styles';
import { ApiRequestError, type CurrentUser } from '../api/client';
import { readCalculatorDraft } from '../calculation/orderCalculatorDraft';
import { useCalculatorPermission, type CalculatorDefinition, type OrderCalculatorClient } from '../calculation/orderCalculatorClient';
import { theme } from '../../theme/theme';
import type { QuickClientApi } from '../partners/partnersClient';
import { NewOrderPage } from './NewOrderPage';
import { readHeldDraft } from './orderDraft';
import { takeCreateNotice } from './orderCreateRecovery';
import { clearNewOrder } from './newOrderState';
import {
  createWorkPermission,
  manageOrderTypesPermission,
  uploadFilesPermission,
  viewWorkPermission,
  type EligibleProject,
  type NewOrderClient,
  type OrderCreate,
  type OrderDetail,
  type ProjectDetail,
} from './workClient';

const creator: CurrentUser = {
  id: 'user-1',
  username: 'director',
  roles: ['Director'],
  permissions: [viewWorkPermission, createWorkPermission, uploadFilesPermission, manageOrderTypesPermission],
};

const ani = { id: 'emp-1', fullName: 'Ani Owner', initials: 'AO', avatarColor: 'orange' };
const brochure = { id: 'type-1', name: 'Brochure', isActive: true, version: 1 };

const alpha: EligibleProject = {
  id: 'project-1',
  referenceNumber: 'PRJ-2026-000001',
  title: 'Alpha',
  customer: { kind: 'company', id: 'company-1', name: 'North Press' },
  workFinished: false,
  team: [{ role: 'owner', employeeId: ani.id, employeeName: ani.fullName, employeeIsActive: true, initials: 'AO', avatarColor: 'orange' }],
};

const beta: EligibleProject = {
  ...alpha,
  id: 'project-2',
  referenceNumber: 'PRJ-2026-000002',
  title: 'Beta',
  customer: { kind: 'company', id: 'company-2', name: 'South Press' },
  team: [
    alpha.team[0],
    { role: 'assignee', employeeId: 'emp-9', employeeName: 'Davit Former', employeeIsActive: false, initials: 'DF', avatarColor: 'pink' },
  ],
};

function workApi(overrides: Partial<NewOrderClient> = {}): NewOrderClient {
  return {
    getOrder: vi.fn(),
    updateOrder: vi.fn(),
    finishOrder: vi.fn(),
    reopenOrder: vi.fn(),
    cancelOrder: vi.fn(),
    listOrderTypes: vi.fn(async () => [brochure]),
    listAssignmentCandidates: vi.fn(async () => [ani]),
    uploadImage: vi.fn(),
    readClock: vi.fn(async () => ({ timeZone: 'Asia/Yerevan', defaultDeadlineTime: '18:00' })),
    searchProjects: vi.fn(async (_search: string, page: number) => ({
      items: [page === 1 ? alpha : beta],
      page,
      pageSize: 1,
      total: 2,
    })),
    createOrder: vi.fn(async () => ({ id: 'order-1', version: 1 }) as OrderDetail),
    resolveOrderCreation: vi.fn(async () => {
      throw new ApiRequestError(404, 'NOT_FOUND', 'This save could not be matched to an order.');
    }),
    getProject: vi.fn(),
    searchCompanyContacts: vi.fn(async () => ({ items: [], page: 1, pageSize: 20, total: 0 })),
    ...overrides,
  };
}

function partnersApi(create: QuickClientApi['create']): QuickClientApi {
  return {
    create,
    searchClients: vi.fn(async () => ({ items: [], page: 1, pageSize: 20, total: 0 })),
  };
}

async function dialogClosed(name: string) {
  await waitFor(() => expect(screen.queryByRole('dialog', { name })).not.toBeInTheDocument());
}

function LocationProbe() {
  const location = useLocation();
  return <div data-testid="location">{`${location.pathname}${location.search}`}</div>;
}

function renderNew(user: CurrentUser, client: NewOrderClient, partners?: QuickClientApi, path = '/orders/new', calculatorClient?: OrderCalculatorClient) {
  return render(
    <StrictMode>
    <ThemeProvider theme={theme}>
      <CssBaseline />
      <MemoryRouter initialEntries={[path]}>
        <Routes>
          <Route path="/orders/new" element={<NewOrderPage user={user} client={client} partners={partners} projectPageSize={1} calculatorClient={calculatorClient} />} />
          <Route path="/orders/:orderId" element={<LocationProbe />} />
          <Route path="/" element={<LocationProbe />} />
        </Routes>
      </MemoryRouter>
    </ThemeProvider>
    </StrictMode>,
  );
}

describe('New order', () => {
  beforeEach(() => {
    sessionStorage.clear();
    clearNewOrder();
  });

  it('opens with the requested project selected and copies only its active team', async () => {
    const user = userEvent.setup();
    const createOrder = vi.fn<(body: OrderCreate) => Promise<OrderDetail>>(async () => ({ id: 'order-1', version: 1 }) as OrderDetail);
    const client = workApi({
      createOrder,
      getProject: vi.fn(async () => ({
        id: beta.id,
        referenceNumber: beta.referenceNumber,
        title: beta.title,
        customer: beta.customer,
        representative: null,
        description: null,
        deadline: null,
        isUrgent: false,
        workFinishedAt: null,
        cancelledAt: null,
        cancellationReason: null,
        settlementState: 'unavailable',
        derivedStatus: 'open',
        version: 1,
        team: beta.team,
        activity: [],
        images: [],
        folders: [],
        timeZone: 'Asia/Yerevan',
        defaultDeadlineTime: '18:00',
        finishedChildCount: 0,
        unfinishedChildCount: 0,
        cancelledChildCount: 0,
      } satisfies ProjectDetail)),
    });
    renderNew(creator, client, undefined, '/orders/new?project=project-2&projectReturn=%2Fprojects%2Fproject-2%3Fview%3Dlist%26q%3Dcover%26page%3D2');
    expect(await screen.findByText('PRJ-2026-000002 Beta. Client South Press')).toBeInTheDocument();
    expect(screen.getByText('Inactive people on the project team were not copied.')).toBeInTheDocument();
    expect(screen.queryByText('Davit Former')).not.toBeInTheDocument();
    await user.selectOptions(screen.getByRole('combobox', { name: 'Order type' }), brochure.id);
    await user.click(screen.getByRole('button', { name: 'Create order' }));
    expect(await screen.findByTestId('location')).toHaveTextContent('/orders/order-1?projectReturn=%2Fprojects%2Fproject-2%3Fview%3Dlist%26q%3Dcover%26page%3D2');
    const body = createOrder.mock.calls[0][0];
    expect(body.projectId).toBe('project-2');
    expect(body.team).toEqual([{ role: 'owner', employeeId: ani.id }]);
  });

  it('hides the workspace without create permission', () => {
    renderNew({ ...creator, permissions: [viewWorkPermission] }, workApi());
    expect(screen.getByText('You do not have permission to create orders.')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Create order' })).not.toBeInTheDocument();
  });

  it('explains an empty order-type list and keeps the draft when validation fails', async () => {
    const user = userEvent.setup();
    const client = workApi({ listOrderTypes: vi.fn(async () => []) });
    renderNew(creator, client);
    expect(await screen.findByText(/An order type must be configured/)).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Order types' })).toHaveAttribute('href', '/settings/order-types');
    expect(screen.queryByText(/Create the order or cancel it/)).not.toBeInTheDocument();
    await user.type(screen.getByRole('textbox', { name: 'Order title' }), 'Reception cover');
    expect(screen.getByText(/Create the order or cancel it/)).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Create order' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('Choose a client.');
    expect(screen.getByRole('textbox', { name: 'Order title' })).toHaveValue('Reception cover');
    expect(client.createOrder).not.toHaveBeenCalled();
  });

  it('keeps the draft when a quick client is created and when a project replacement is cancelled', async () => {
    const user = userEvent.setup();
    const create = vi.fn<QuickClientApi['create']>(async () => ({
      outcome: 'created',
      party: { kind: 'company', id: 'company-new', name: 'Fresh Press', isActive: true },
      representative: null,
    }));
    const client = workApi();
    renderNew(creator, client, partnersApi(create));
    await screen.findByRole('button', { name: 'Create order' });
    await user.type(screen.getByRole('textbox', { name: 'Order title' }), 'Reception cover');
    await user.click(screen.getByRole('button', { name: 'Add checklist item' }));
    await user.type(screen.getByRole('textbox', { name: 'Item text for New item' }), 'Prepare plates');
    await user.type(screen.getByLabelText('Deadline date'), '2026-10-20');
    expect(screen.getByLabelText('Deadline time')).toHaveValue('18:00');

    await user.click(screen.getByRole('button', { name: 'New client' }));
    await user.type(screen.getByRole('textbox', { name: 'Company name' }), 'Fresh Press');
    await user.click(screen.getByRole('combobox', { name: 'Stage' }));
    await user.click(await screen.findByRole('option', { name: 'Potential' }));
    await user.click(screen.getByRole('button', { name: 'Create & select' }));
    expect(await screen.findByText('Client Fresh Press')).toBeInTheDocument();
    expect(screen.getByRole('textbox', { name: 'Order title' })).toHaveValue('Reception cover');
    expect(screen.getByRole('textbox', { name: 'Item text for Prepare plates' })).toHaveValue('Prepare plates');
    expect(screen.getByLabelText('Deadline date')).toHaveValue('2026-10-20');

    await user.click(screen.getByRole('button', { name: 'Project order' }));
    await user.click(screen.getByRole('button', { name: 'Choose project' }));
    expect(await screen.findByRole('button', { name: 'PRJ-2026-000001 Alpha' })).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Next page' }));
    await user.click(await screen.findByRole('button', { name: 'PRJ-2026-000002 Beta' }));
    expect(await screen.findByRole('dialog', { name: 'Replace client and team' })).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Keep current choices' }));
    await dialogClosed('Replace client and team');
    await user.click(screen.getByRole('button', { name: 'Close' }));
    await dialogClosed('Choose a project');
    await user.click(screen.getByRole('button', { name: 'Standalone' }));
    expect(screen.getByText('Client Fresh Press')).toBeInTheDocument();
    expect(screen.queryByText('Client South Press')).not.toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'Project order' }));
    await user.click(screen.getByRole('button', { name: 'Choose project' }));
    await user.click(screen.getByRole('button', { name: 'Next page' }));
    await user.click(await screen.findByRole('button', { name: 'PRJ-2026-000002 Beta' }));
    await user.click(screen.getByRole('button', { name: 'Replace' }));
    await dialogClosed('Replace client and team');
    expect(screen.getByText(/Client South Press/)).toBeInTheDocument();
    expect(screen.getByText('Inactive people on the project team were not copied.')).toBeInTheDocument();
    expect(screen.getByText('Payments are managed on the project.')).toBeInTheDocument();
    expect(screen.getByRole('textbox', { name: 'Order title' })).toHaveValue('Reception cover');
  }, 15000);

  it('retries the same save key and stops after that key was used for a different order', async () => {
    const user = userEvent.setup();
    const north = { kind: 'company' as const, id: 'company-1', name: 'North Press', isActive: true };
    const keys: string[] = [];
    const createOrder = vi.fn(async (body: OrderCreate, key: string) => {
      keys.push(key);
      if (keys.length === 1) {
        throw new TypeError('network down');
      }
      if (body.title === 'Changed after send') {
        throw new ApiRequestError(422, 'IDEMPOTENCY_KEY_REUSED', 'This idempotency key was already used for a different request.');
      }
      return { id: 'order-9', version: 1 } as OrderDetail;
    });
    renderNew(creator, workApi({ createOrder }), {
      create: vi.fn(),
      searchClients: vi.fn(async () => ({ items: [north], page: 1, pageSize: 20, total: 1 })),
    });
    await screen.findByRole('button', { name: 'Create order' });
    await user.type(screen.getByRole('textbox', { name: 'Order title' }), 'Reception cover');
    await user.selectOptions(screen.getByRole('combobox', { name: 'Order type' }), brochure.id);
    await user.click(screen.getByRole('button', { name: 'Choose client' }));
    await user.click(await screen.findByRole('button', { name: 'Select company North Press' }));
    await dialogClosed('Choose a client');
    await user.click(screen.getByRole('button', { name: 'Create order' }));
    expect(await screen.findByText(/The order may still be saving/)).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Retry the original save' }));
    expect(await screen.findByTestId('location')).toHaveTextContent('/orders/order-9');
    expect(keys[0]).toBe(keys[1]);
    expect(createOrder).toHaveBeenCalledTimes(2);
    const sent = createOrder.mock.calls[1][0];
    expect(sent.customerId).toBe('company-1');
    expect(sent.projectId).toBeNull();
    expect(sent.workState).toBe('needs_clarification');
    expect(sent.title).toBe('Reception cover');
  });

  it('keeps every field when cancel is declined and warns before leaving', async () => {
    const user = userEvent.setup();
    renderNew(creator, workApi());
    await screen.findByRole('button', { name: 'Create order' });
    await user.type(screen.getByRole('textbox', { name: 'Order title' }), 'Reception cover');
    await user.click(screen.getByRole('button', { name: 'Cancel' }));
    expect(await screen.findByRole('dialog', { name: 'Cancel this new order' })).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Keep editing' }));
    await dialogClosed('Cancel this new order');
    expect(screen.getByRole('textbox', { name: 'Order title' })).toHaveValue('Reception cover');
    await user.click(screen.getByRole('link', { name: 'Orders' }));
    expect(await screen.findByRole('dialog', { name: 'You have unsaved changes' })).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Stay' }));
    await dialogClosed('You have unsaved changes');
    expect(screen.getByRole('textbox', { name: 'Order title' })).toHaveValue('Reception cover');
    await user.click(screen.getByRole('button', { name: 'Cancel' }));
    await user.click(screen.getByRole('button', { name: 'Discard draft' }));
    expect(await screen.findByTestId('location')).toHaveTextContent('/');
  });

  it('shows an honest empty project search', async () => {
    const user = userEvent.setup();
    const searchProjects = vi.fn(async (search: string) => ({
      items: search.length === 0 ? [alpha] : [],
      page: 1,
      pageSize: 1,
      total: search.length === 0 ? 1 : 0,
    }));
    renderNew(creator, workApi({ searchProjects }));
    await screen.findByRole('button', { name: 'Create order' });
    await user.click(screen.getByRole('button', { name: 'Project order' }));
    await user.click(screen.getByRole('button', { name: 'Choose project' }));
    expect(await screen.findByRole('button', { name: 'PRJ-2026-000001 Alpha' })).toBeInTheDocument();
    await user.type(screen.getByRole('textbox', { name: 'Find a project' }), 'Missing');
    expect(await screen.findByText('No open project matches that search.')).toBeInTheDocument();
  });

  it('creates the corrected draft after a definite rejection with the same key', async () => {
    const user = userEvent.setup();
    const north = { kind: 'company' as const, id: 'company-1', name: 'North Press', isActive: true };
    const keys: string[] = [];
    const titles: string[] = [];
    const createOrder = vi.fn(async (body: OrderCreate, key: string) => {
      keys.push(key);
      titles.push(body.title);
      if (titles.length === 1) {
        throw new ApiRequestError(400, 'VALIDATION_FAILED', 'Enter a title.');
      }
      return { id: 'order-9', version: 1 } as OrderDetail;
    });
    renderNew(creator, workApi({ createOrder }), {
      create: vi.fn(),
      searchClients: vi.fn(async () => ({ items: [north], page: 1, pageSize: 20, total: 1 })),
    });
    await screen.findByRole('button', { name: 'Create order' });
    await user.selectOptions(screen.getByRole('combobox', { name: 'Order type' }), brochure.id);
    await user.click(screen.getByRole('button', { name: 'Choose client' }));
    await user.click(await screen.findByRole('button', { name: 'Select company North Press' }));
    await dialogClosed('Choose a client');
    await user.click(screen.getByRole('button', { name: 'Create order' }));
    expect(await screen.findByText('Enter a title.')).toBeInTheDocument();
    await user.type(screen.getByRole('textbox', { name: 'Order title' }), 'Reception cover');
    await user.click(screen.getByRole('button', { name: 'Create order' }));
    expect(await screen.findByTestId('location')).toHaveTextContent('/orders/order-9');
    expect(keys[0]).toBe(keys[1]);
    expect(titles).toEqual(['', 'Reception cover']);
  });

  it('retries the original save after an edit and keeps the later draft', async () => {
    const user = userEvent.setup();
    const north = { kind: 'company' as const, id: 'company-1', name: 'North Press', isActive: true };
    const titles: string[] = [];
    const createOrder = vi.fn(async (body: OrderCreate) => {
      titles.push(body.title);
      if (titles.length === 1) {
        throw new TypeError('network down');
      }
      return { id: 'order-9', version: 1 } as OrderDetail;
    });
    renderNew(creator, workApi({ createOrder }), {
      create: vi.fn(),
      searchClients: vi.fn(async () => ({ items: [north], page: 1, pageSize: 20, total: 1 })),
    });
    await screen.findByRole('button', { name: 'Create order' });
    await user.type(screen.getByRole('textbox', { name: 'Order title' }), 'Reception cover');
    await user.selectOptions(screen.getByRole('combobox', { name: 'Order type' }), brochure.id);
    await user.click(screen.getByRole('button', { name: 'Choose client' }));
    await user.click(await screen.findByRole('button', { name: 'Select company North Press' }));
    await dialogClosed('Choose a client');
    await user.click(screen.getByRole('button', { name: 'Create order' }));
    expect(await screen.findByRole('button', { name: 'Retry the original save' })).toBeInTheDocument();
    await user.type(screen.getByRole('textbox', { name: 'Order title' }), ' extra');
    await user.click(screen.getByRole('button', { name: 'Retry the original save' }));
    expect(await screen.findByTestId('location')).toHaveTextContent('/orders/order-9');
    expect(titles).toEqual(['Reception cover', 'Reception cover']);
    expect(readHeldDraft('order-9')?.draft.title).toBe('Reception cover extra');
    expect(createOrder).toHaveBeenCalledTimes(2);
  });

  it('does not send an edited draft when the original save key was reused', async () => {
    const user = userEvent.setup();
    const north = { kind: 'company' as const, id: 'company-1', name: 'North Press', isActive: true };
    const keys: string[] = [];
    const titles: string[] = [];
    const createOrder = vi.fn(async (body: OrderCreate, key: string) => {
      keys.push(key);
      titles.push(body.title);
      if (titles.length === 1) {
        throw new TypeError('network down');
      }
      throw new ApiRequestError(422, 'IDEMPOTENCY_KEY_REUSED', 'This idempotency key was already used for a different request.');
    });
    const resolveOrderCreation = vi.fn(async () => ({ id: 'order-9', referenceNumber: 'ORD-2026-000004', version: 2 }));
    renderNew(creator, workApi({ createOrder, resolveOrderCreation }), {
      create: vi.fn(),
      searchClients: vi.fn(async () => ({ items: [north], page: 1, pageSize: 20, total: 1 })),
    });
    await screen.findByRole('button', { name: 'Create order' });
    await user.type(screen.getByRole('textbox', { name: 'Order title' }), 'Reception cover');
    await user.selectOptions(screen.getByRole('combobox', { name: 'Order type' }), brochure.id);
    await user.click(screen.getByRole('button', { name: 'Choose client' }));
    await user.click(await screen.findByRole('button', { name: 'Select company North Press' }));
    await dialogClosed('Choose a client');
    await user.click(screen.getByRole('button', { name: 'Create order' }));
    await user.type(screen.getByRole('textbox', { name: 'Order title' }), ' extra');
    await user.click(await screen.findByRole('button', { name: 'Retry the original save' }));
    expect(await screen.findByTestId('location')).toHaveTextContent('/orders/order-9');
    expect(titles).toEqual(['Reception cover', 'Reception cover']);
    expect(keys[0]).toBe(keys[1]);
    expect(createOrder).toHaveBeenCalledTimes(2);
    expect(resolveOrderCreation).toHaveBeenCalledTimes(1);
    expect(resolveOrderCreation).toHaveBeenCalledWith(keys[0]);
    expect(readHeldDraft('order-9')?.draft.title).toBe('Reception cover extra');
    expect(takeCreateNotice('order-9')).toMatch(/ORD-2026-000004/);
  });

  it('stops after a reused key when the saved order cannot be matched', async () => {
    const user = userEvent.setup();
    const north = { kind: 'company' as const, id: 'company-1', name: 'North Press', isActive: true };
    const titles: string[] = [];
    const createOrder = vi.fn(async (body: OrderCreate) => {
      titles.push(body.title);
      throw new ApiRequestError(422, 'IDEMPOTENCY_KEY_REUSED', 'This idempotency key was already used for a different request.');
    });
    const resolveOrderCreation = vi.fn(async () => {
      throw new ApiRequestError(404, 'NOT_FOUND', 'This save could not be matched to an order.');
    });
    renderNew(creator, workApi({ createOrder, resolveOrderCreation }), {
      create: vi.fn(),
      searchClients: vi.fn(async () => ({ items: [north], page: 1, pageSize: 20, total: 1 })),
    });
    await screen.findByRole('button', { name: 'Create order' });
    await user.type(screen.getByRole('textbox', { name: 'Order title' }), 'Reception cover');
    await user.selectOptions(screen.getByRole('combobox', { name: 'Order type' }), brochure.id);
    await user.click(screen.getByRole('button', { name: 'Choose client' }));
    await user.click(await screen.findByRole('button', { name: 'Select company North Press' }));
    await dialogClosed('Choose a client');
    await user.click(screen.getByRole('button', { name: 'Create order' }));
    expect(await screen.findByText('The saved order could not be found. Recovery did not succeed.')).toBeInTheDocument();
    expect(screen.getByRole('textbox', { name: 'Order title' })).toHaveValue('Reception cover');
    expect(screen.getByRole('button', { name: 'Create order' })).toBeDisabled();
    expect(screen.queryByRole('button', { name: 'Retry the original save' })).not.toBeInTheDocument();
    expect(createOrder).toHaveBeenCalledTimes(1);
    expect(resolveOrderCreation).toHaveBeenCalledTimes(1);
    expect(titles).toEqual(['Reception cover']);
  });

  it('treats a different 422 as a rejection instead of a reused key', async () => {
    const user = userEvent.setup();
    const north = { kind: 'company' as const, id: 'company-1', name: 'North Press', isActive: true };
    const titles: string[] = [];
    const createOrder = vi.fn(async (body: OrderCreate) => {
      titles.push(body.title);
      if (titles.length === 1) {
        throw new ApiRequestError(422, 'UNSUPPORTED_OWNER', 'This image cannot be attached to that kind of record.');
      }
      return { id: 'order-9', version: 1 } as OrderDetail;
    });
    const resolveOrderCreation = vi.fn();
    renderNew(creator, workApi({ createOrder, resolveOrderCreation }), {
      create: vi.fn(),
      searchClients: vi.fn(async () => ({ items: [north], page: 1, pageSize: 20, total: 1 })),
    });
    await screen.findByRole('button', { name: 'Create order' });
    await user.selectOptions(screen.getByRole('combobox', { name: 'Order type' }), brochure.id);
    await user.click(screen.getByRole('button', { name: 'Choose client' }));
    await user.click(await screen.findByRole('button', { name: 'Select company North Press' }));
    await dialogClosed('Choose a client');
    await user.click(screen.getByRole('button', { name: 'Create order' }));
    expect(await screen.findByText('This image cannot be attached to that kind of record.')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Create order' })).toBeEnabled();
    await user.type(screen.getByRole('textbox', { name: 'Order title' }), 'Reception cover');
    await user.click(screen.getByRole('button', { name: 'Create order' }));
    expect(await screen.findByTestId('location')).toHaveTextContent('/orders/order-9');
    expect(titles).toEqual(['', 'Reception cover']);
    expect(resolveOrderCreation).not.toHaveBeenCalled();
  });

  it('selects a quick-created representative without clearing the draft', async () => {
    const user = userEvent.setup();
    const create = vi.fn<QuickClientApi['create']>(async () => ({
      outcome: 'created' as const,
      party: { kind: 'company' as const, id: 'company-new', name: 'Fresh Press', isActive: true },
      representative: { kind: 'contact' as const, id: 'contact-new', name: 'Ani Rep', isActive: true },
    }));
    renderNew(creator, workApi(), partnersApi(create));
    await screen.findByRole('button', { name: 'Create order' });
    await user.type(screen.getByRole('textbox', { name: 'Order title' }), 'Reception cover');
    await user.click(screen.getByRole('button', { name: 'Add checklist item' }));
    await user.type(screen.getByRole('textbox', { name: 'Item text for New item' }), 'Prepare plates');
    await user.type(screen.getByLabelText('Deadline date'), '2026-10-20');
    await user.click(screen.getByRole('button', { name: 'New client' }));
    await user.type(screen.getByRole('textbox', { name: 'Company name' }), 'Fresh Press');
    await user.type(screen.getByRole('textbox', { name: 'Representative name' }), 'Ani Rep');
    await user.click(screen.getByRole('combobox', { name: 'Stage' }));
    await user.click(await screen.findByRole('option', { name: 'Potential' }));
    await user.click(screen.getByRole('button', { name: 'Create & select' }));
    expect(await screen.findByText('Client Fresh Press')).toBeInTheDocument();
    expect(screen.getByText('Contact person Ani Rep')).toBeInTheDocument();
    expect(screen.getByRole('textbox', { name: 'Order title' })).toHaveValue('Reception cover');
    expect(screen.getByRole('textbox', { name: 'Item text for Prepare plates' })).toHaveValue('Prepare plates');
    expect(screen.getByLabelText('Deadline date')).toHaveValue('2026-10-20');
  });

  it('evaluates an unsaved order without creating a calculation, then keeps a compatible draft', async () => {
    const user = userEvent.setup();
    const poster = { id: 'type-2', name: 'Poster', isActive: true, version: 1 };
    const evaluateOrderType = vi.fn(async () => ({
      orderCalculation: true,
      orderId: null,
      orderTypeId: brochure.id,
      templateId: 'template-1',
      templateVersionId: 'version-1',
      engineMajor: 3,
      engineMinor: 0,
      engineVersion: '3.0',
      fields: [],
    }));
    const save = vi.fn();
    const calculator = calculatorApi(evaluateOrderType, save);
    const createOrder = vi.fn<(body: OrderCreate) => Promise<OrderDetail>>(async () => ({
      id: 'order-9',
      version: 1,
      orderTypeId: brochure.id,
    }) as OrderDetail);
    const client = workApi({
      createOrder,
      listOrderTypes: vi.fn(async () => [brochure, poster]),
      getProject: vi.fn(async () => ({
        id: beta.id,
        referenceNumber: beta.referenceNumber,
        title: beta.title,
        customer: beta.customer,
        representative: null,
        description: null,
        deadline: null,
        isUrgent: false,
        workFinishedAt: null,
        cancelledAt: null,
        cancellationReason: null,
        settlementState: 'unavailable',
        derivedStatus: 'open',
        version: 1,
        team: beta.team,
        activity: [],
        images: [],
        folders: [],
        timeZone: 'Asia/Yerevan',
        defaultDeadlineTime: '18:00',
        finishedChildCount: 0,
        unfinishedChildCount: 0,
        cancelledChildCount: 0,
      } satisfies ProjectDetail)),
    });
    renderNew(
      { ...creator, permissions: [...creator.permissions, useCalculatorPermission] },
      client,
      undefined,
      '/orders/new?project=project-2',
      calculator,
    );
    await screen.findByText('PRJ-2026-000002 Beta. Client South Press');
    await user.selectOptions(screen.getByRole('combobox', { name: 'Order type' }), brochure.id);
    const width = await screen.findByRole('textbox', { name: 'Width' });
    await user.type(width, '2.5');
    await waitFor(() => expect(evaluateOrderType).toHaveBeenCalled());
    await user.selectOptions(screen.getByRole('combobox', { name: 'Order type' }), poster.id);
    expect(await screen.findByRole('dialog', { name: 'Change order type' })).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Keep current choices' }));
    await dialogClosed('Change order type');
    expect(screen.getByRole('combobox', { name: 'Order type' })).toHaveValue(brochure.id);
    expect(screen.getByRole('textbox', { name: 'Width' })).toHaveValue('2.5');
    await user.click(screen.getByRole('button', { name: 'Create order' }));
    expect(await screen.findByTestId('location')).toHaveTextContent('/orders/order-9');
    expect(save).not.toHaveBeenCalled();
    expect(readCalculatorDraft('order-9')?.inputs['width-1']).toBe('2.5');
  });

  it('clears calculator entries only after the order type change is confirmed', async () => {
    const user = userEvent.setup();
    const poster = { id: 'type-2', name: 'Poster', isActive: true, version: 1 };
    const calculator = calculatorApi(vi.fn(async () => ({
      orderCalculation: true,
      orderId: null,
      orderTypeId: brochure.id,
      templateId: 'template-1',
      templateVersionId: 'version-1',
      engineMajor: 3,
      engineMinor: 0,
      engineVersion: '3.0',
      fields: [],
    })), vi.fn());
    renderNew(
      { ...creator, permissions: [...creator.permissions, useCalculatorPermission] },
      workApi({ listOrderTypes: vi.fn(async () => [brochure, poster]) }),
      undefined,
      '/orders/new',
      calculator,
    );
    await user.selectOptions(await screen.findByRole('combobox', { name: 'Order type' }), brochure.id);
    await user.type(await screen.findByRole('textbox', { name: 'Width' }), '2.5');
    await user.selectOptions(screen.getByRole('combobox', { name: 'Order type' }), poster.id);
    await user.click(await screen.findByRole('button', { name: 'Change type' }));
    expect(await screen.findByText('Entries that do not belong to this order type were not copied.')).toBeInTheDocument();
    expect(screen.queryByRole('textbox', { name: 'Width' })).not.toBeInTheDocument();
    await dialogClosed('Change order type');
    expect(screen.getByRole('combobox', { name: 'Order type' })).toHaveValue(poster.id);
  });
});

function calculatorDefinition(typeId: string): CalculatorDefinition {
  const poster = typeId === 'type-2';
  return {
    orderId: null,
    orderTypeId: typeId,
    templateId: poster ? 'template-2' : 'template-1',
    templateVersionId: poster ? 'version-2' : 'version-1',
    engineMajor: 3,
    engineMinor: 0,
    engineVersion: '3.0',
    fields: poster
      ? [{ fieldId: 'copies-1', key: 'copies', label: 'Copies', role: 'input', kind: 'number', unit: null, inputDecimalPlaces: 0, rateSourceKind: null, rateBasis: null }]
      : [{ fieldId: 'width-1', key: 'width', label: 'Width', role: 'input', kind: 'number', unit: null, inputDecimalPlaces: 2, rateSourceKind: null, rateBasis: null }],
  };
}

function calculatorApi(
  evaluateOrderType: OrderCalculatorClient['evaluateOrderType'],
  save: OrderCalculatorClient['save'],
): OrderCalculatorClient {
  return {
    loadOrder: vi.fn(),
    loadOrderType: vi.fn(async (typeId: string) => calculatorDefinition(typeId)),
    evaluateOrder: vi.fn(),
    evaluateOrderType,
    quotations: vi.fn(async () => ({ items: [], page: 1, pageSize: 50, total: 0 })),
    internalRates: vi.fn(async () => ({ items: [], page: 1, pageSize: 50, total: 0 })),
    purchasePrices: vi.fn(async () => ({ items: [], page: 1, pageSize: 50, total: 0 })),
    save,
    history: vi.fn(),
    read: vi.fn(),
  };
}
