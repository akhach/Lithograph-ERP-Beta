import { useState } from 'react';
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router';
import { ThemeProvider } from '@mui/material/styles';
import { describe, expect, it, vi } from 'vitest';
import { ApiRequestError, type CurrentUser } from '../api/client';
import { accountsClient, viewAccountsPermission, type Account } from '../finance/accountClient';
import type { PurchaseClient, PurchaseDetail, PurchasePriceClient } from '../purchasing/purchaseClient';
import { recordPurchasesPermission, recordSupplierPaymentsPermission, viewActualCostPermission } from '../purchasing/purchaseClient';
import { checkSupplierPaymentLabel, supplierPaymentLockedMessage, uncertainSupplierPaymentMessage } from '../purchasing/supplierPaymentRecovery';
import { theme } from '../../theme/theme';
import { OrderCostSections, ProjectCostSections } from './JobCosts';
import { viewEstimatedCostPermission, type JobCostClient, type JobCostLine, type OrderActualCost, type ProjectActualCost, type WorkSupplierSettlement } from './jobCostClient';
import { viewWorkPermission } from './workClient';

vi.mock('../finance/accountClient', async () => {
  const actual = await vi.importActual<typeof import('../finance/accountClient')>('../finance/accountClient');
  return {
    ...actual,
    accountsClient: {
      ...actual.accountsClient,
      list: vi.fn(async () => ({
        accounts: [],
        currency: 'AMD',
        balanceTotal: '0',
        page: 1,
        pageSize: 100,
        totalCount: 0,
      })),
    },
  };
});

const orderId = 'aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa';
const projectId = 'bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb';

const restricted: CurrentUser = {
  id: 'user-1',
  username: 'seller',
  roles: ['Seller'],
  permissions: [viewWorkPermission, 'calculation.use', 'sales.view_selling_price', 'purchasing.view_supplier_prices'],
};

const recorder: CurrentUser = {
  id: 'user-2',
  username: 'recorder',
  roles: [],
  permissions: [viewWorkPermission, recordPurchasesPermission],
};

const costReader: CurrentUser = {
  id: 'user-3',
  username: 'costs',
  roles: ['Director'],
  permissions: [viewWorkPermission, viewEstimatedCostPermission, viewActualCostPermission, recordPurchasesPermission],
};

const payer: CurrentUser = {
  id: 'user-4',
  username: 'payer',
  roles: [],
  permissions: [viewWorkPermission, viewActualCostPermission, recordPurchasesPermission, recordSupplierPaymentsPermission, viewAccountsPermission],
};

const cash: Account = {
  id: 'cash-1',
  name: 'Petty cash',
  kind: 'cash',
  currency: 'AMD',
  openingAmount: '100000',
  openingOn: '2026-10-01',
  balance: '100000',
  recordedAt: '2026-10-01T00:00:00Z',
  responsibleEmployee: null,
};

const projectCost: ProjectActualCost = {
  currency: 'AMD',
  directTotal: '20000',
  childTotal: '240000',
  total: '260000',
  page: 1,
  pageSize: 50,
  totalCount: 3,
  lines: [
    {
      allocationId: 'direct-1',
      purchaseId: 'purchase-1',
      supplierName: 'Board mill',
      purchasedOn: '2026-10-15',
      amount: '20000',
      scope: 'direct',
      orderId: null,
      orderReference: null,
      orderTitle: null,
    },
    {
      allocationId: 'child-1',
      purchaseId: 'purchase-1',
      supplierName: 'Board mill',
      purchasedOn: '2026-10-15',
      amount: '140000',
      scope: 'child',
      orderId: 'child-1',
      orderReference: 'ORD-1',
      orderTitle: 'Banner one',
    },
    {
      allocationId: 'child-2',
      purchaseId: 'purchase-1',
      supplierName: 'Board mill',
      purchasedOn: '2026-10-15',
      amount: '100000',
      scope: 'child',
      orderId: 'child-2',
      orderReference: 'ORD-2',
      orderTitle: 'Banner two',
    },
  ],
};

const emptySettlement: WorkSupplierSettlement = { currency: 'AMD', purchases: [] };

const orderCost: OrderActualCost = {
  currency: 'AMD',
  total: '140000',
  page: 1,
  pageSize: 50,
  totalCount: 1,
  lines: [projectCost.lines[1]],
};

function costs(): JobCostClient {
  return {
    orderEstimate: vi.fn(async () => ({ status: 'undesignated' as const, resultSequence: 1, orderTypeName: 'Poster' })),
    projectEstimate: vi.fn(async () => ({ status: 'not_derived' as const })),
    orderActual: vi.fn(async () => orderCost),
    projectActual: vi.fn(async () => projectCost),
    orderSettlement: vi.fn(async () => emptySettlement),
    projectSettlement: vi.fn(async () => emptySettlement),
  };
}

function purchases(create: PurchaseClient['create'] = vi.fn(async () => ({ id: 'purchase-new' }) as never)): PurchaseClient {
  return {
    list: vi.fn(),
    get: vi.fn(),
    create,
    resolve: vi.fn(),
    listSuppliers: vi.fn(async () => ({
      items: [{ id: 'supplier-1', name: 'Board mill', active: true }],
      page: 1,
      pageSize: 50,
      total: 1,
    })),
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

const prices: PurchasePriceClient = {
  getByLine: vi.fn(),
  save: vi.fn(),
  resolve: vi.fn(),
};

function renderOrder(user: CurrentUser, client: JobCostClient, purchaseClient = purchases()) {
  return render(
    <ThemeProvider theme={theme}>
      <OrderCostSections user={user} orderId={orderId} costs={client} purchases={purchaseClient} prices={prices} />
    </ThemeProvider>,
  );
}

describe('Job cost sections', () => {
  it('keeps estimated and actual costs hidden from calculator, selling-price, and supplier-price access', () => {
    const client = costs();
    renderOrder(restricted, client);

    expect(screen.getByText('You do not have permission to view estimated costs.')).toBeInTheDocument();
    expect(screen.getByText('You do not have permission to view actual costs.')).toBeInTheDocument();
    expect(screen.queryByText(/140,000|AMD|Poster|undesignated/)).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Add purchase' })).not.toBeInTheDocument();
    expect(client.orderEstimate).not.toHaveBeenCalled();
    expect(client.orderActual).not.toHaveBeenCalled();
  });

  it('shows a saved estimated total with its sequence and unit, including zero', async () => {
    const saved = costs();
    saved.orderEstimate = vi.fn(async () => ({
      status: 'saved' as const,
      resultSequence: 2,
      orderTypeName: 'Poster',
      amount: '12.125',
      unit: 'USD',
    }));
    const first = renderOrder(costReader, saved);
    expect(await screen.findByText('Saved calculation 2. Estimated cost: 12.125 USD.')).toBeInTheDocument();
    expect(screen.getByText('Allocated cost: 140,000 AMD.')).toBeInTheDocument();
    first.unmount();

    const zero = costs();
    zero.orderEstimate = vi.fn(async () => ({
      status: 'saved' as const,
      resultSequence: 3,
      orderTypeName: 'Poster',
      amount: '0',
      unit: null,
    }));
    const second = renderOrder(costReader, zero);
    expect(await screen.findByText('Saved calculation 3. Estimated cost: 0.')).toBeInTheDocument();
    second.unmount();

    const unavailable = costs();
    unavailable.orderEstimate = vi.fn(async () => ({
      status: 'unavailable' as const,
      resultSequence: 4,
      orderTypeName: 'Poster',
      amount: null,
      unit: null,
    }));
    renderOrder(costReader, unavailable);
    expect(await screen.findByText(/missing or has an error. This is not zero/)).toBeInTheDocument();
    expect(screen.queryByText(/Estimated cost: 0/)).not.toBeInTheDocument();
  });

  it('shows a project breakdown without copying a purchase total onto the job', async () => {
    const client = costs();
    render(
      <ThemeProvider theme={theme}>
        <ProjectCostSections user={costReader} projectId={projectId} costs={client} purchases={purchases()} prices={prices} />
      </ThemeProvider>,
    );

    expect(await screen.findByText('Direct costs: 20,000 AMD.')).toBeInTheDocument();
    expect(screen.getByText('Child-order costs: 240,000 AMD.')).toBeInTheDocument();
    expect(screen.getByText('Actual cost: 260,000 AMD.')).toBeInTheDocument();
    expect(screen.getByText(/Direct\. Board mill/)).toBeInTheDocument();
    expect(screen.getByText(/Child order ORD-1 Banner one/)).toBeInTheDocument();
    expect(screen.queryByText(/290,000|30,000|50,000/)).not.toBeInTheDocument();
    expect(screen.getByText(/No project estimated-cost output is designated/)).toBeInTheDocument();
    expect(screen.queryByText(/margin|profit/i)).not.toBeInTheDocument();
  });

  it('records a purchase from the order without allocating it or dropping the unsaved draft', async () => {
    const user = userEvent.setup();
    const client = costs();
    const create = vi.fn<PurchaseClient['create']>(async () => ({ id: 'purchase-new' }) as never);
    const purchaseClient = purchases(create);

    function Harness() {
      const [title, setTitle] = useState('Reception cover');
      return (
        <ThemeProvider theme={theme}>
          <input aria-label="Order title" value={title} onChange={(event) => setTitle(event.target.value)} />
          <OrderCostSections user={recorder} orderId={orderId} costs={client} purchases={purchaseClient} prices={prices} />
        </ThemeProvider>
      );
    }

    render(
      <MemoryRouter>
        <Harness />
      </MemoryRouter>,
    );
    const title = screen.getByRole('textbox', { name: 'Order title' });
    await user.clear(title);
    await user.type(title, 'Unsaved banner');
    expect(screen.getByText('You do not have permission to view actual costs.')).toBeInTheDocument();
    expect(client.orderActual).not.toHaveBeenCalled();

    await user.click(screen.getByRole('button', { name: 'Add purchase' }));
    expect(screen.getByText('Recording this purchase does not allocate its cost to this order. Allocation stays a separate step.')).toBeInTheDocument();
    expect(screen.getByRole('textbox', { name: 'Order title', hidden: true })).toHaveValue('Unsaved banner');
    expect(screen.queryByText(/Paid now|warehouse/i)).not.toBeInTheDocument();

    await user.selectOptions(screen.getByRole('combobox', { name: 'Supplier' }), 'supplier-1');
    await user.type(screen.getByRole('textbox', { name: 'What the quantity measures for line 1' }), 'sheet');
    await user.type(screen.getByRole('textbox', { name: 'Quantity for line 1' }), '1');
    await user.type(screen.getByRole('textbox', { name: 'What one unit price applies to for line 1' }), 'sheet');
    await user.type(screen.getByRole('textbox', { name: 'Unit price for line 1' }), '50000');
    await user.type(screen.getByRole('textbox', { name: 'Supplier line total for line 1' }), '50000');
    await user.click(screen.getByRole('button', { name: 'Save' }));

    await waitFor(() => expect(create).toHaveBeenCalledTimes(1));
    const body = create.mock.calls[0][0];
    expect(JSON.stringify(body)).not.toContain('allocation');
    expect(body.lines).toEqual([expect.objectContaining({ lineTotal: '50000' })]);
    expect(await screen.findByText('The purchase was recorded. Its cost is not allocated to this job.')).toBeInTheDocument();
    expect(screen.getByRole('textbox', { name: 'Order title', hidden: true })).toHaveValue('Unsaved banner');
    expect(client.orderActual).not.toHaveBeenCalled();
    expect(purchaseClient.allocate).not.toHaveBeenCalled();
  });

  it('asks before dismissing a dirty new purchase and drops only that draft', async () => {
    const user = userEvent.setup();
    const client = costs();
    render(
      <Harness kind="order" user={recorder} client={client} purchaseClient={purchases()} />,
    );
    const title = await retitle(user, 'Order title');

    await user.click(screen.getByRole('button', { name: 'Add purchase' }));
    const measure = await screen.findByRole('textbox', { name: 'What the quantity measures for line 1' });
    await user.type(measure, 'sheet');
    await user.keyboard('{Escape}');
    await stayOnPrompt(user);
    expect(screen.getByRole('textbox', { name: 'What the quantity measures for line 1' })).toHaveValue('sheet');
    expect(title).toHaveValue('Unsaved banner');

    clickBackdrop();
    await stayOnPrompt(user);
    expect(screen.getByRole('textbox', { name: 'What the quantity measures for line 1' })).toHaveValue('sheet');

    await user.click(screen.getByRole('button', { name: 'Close' }));
    await leavePrompt(user);
    expect(screen.queryByRole('heading', { name: 'New purchase' })).not.toBeInTheDocument();
    expect(screen.queryByRole('dialog', { name: 'You have unsaved changes' })).not.toBeInTheDocument();
    expect(title).toHaveValue('Unsaved banner');

    await user.click(screen.getByRole('button', { name: 'Add purchase' }));
    expect(await screen.findByRole('textbox', { name: 'What the quantity measures for line 1' })).toHaveValue('');
    expect(screen.queryByRole('dialog', { name: 'Stay on this purchase' })).not.toBeInTheDocument();
    await user.keyboard('{Escape}');
    expect(screen.queryByRole('heading', { name: 'New purchase' })).not.toBeInTheDocument();
    expect(screen.queryByRole('dialog', { name: 'You have unsaved changes' })).not.toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'Add purchase' }));
    expect(await screen.findByRole('heading', { name: 'New purchase' })).toBeInTheDocument();
    clickBackdrop();
    expect(screen.queryByRole('heading', { name: 'New purchase' })).not.toBeInTheDocument();
    expect(title).toHaveValue('Unsaved banner');
  });

  it('asks before dismissing a dirty purchase opened from an order', async () => {
    const user = userEvent.setup();
    const { api } = twoPurchases();
    const client = costs();
    client.orderActual = vi.fn(async () => orderWithTwoPurchases());
    render(<Harness kind="order" user={costReader} client={client} purchaseClient={api} />);
    const title = await retitle(user, 'Order title');

    await openPurchase(user, 'Board mill');
    await editCorrection(user, 'Board was short');
    await user.keyboard('{Escape}');
    await stayOnPrompt(user);
    expect(screen.getByRole('textbox', { name: 'Correction reason' })).toHaveValue('Board was short');
    expect(title).toHaveValue('Unsaved banner');

    clickBackdrop();
    await stayOnPrompt(user);
    expect(screen.getByRole('textbox', { name: 'Correction reason' })).toHaveValue('Board was short');
    expect(screen.getByRole('heading', { name: 'Purchase' })).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'Close' }));
    await leavePrompt(user);
    expect(screen.queryByRole('heading', { name: 'Purchase' })).not.toBeInTheDocument();
    expect(screen.queryByText('Board was short')).not.toBeInTheDocument();
    expect(api.correct).not.toHaveBeenCalled();
    expect(title).toHaveValue('Unsaved banner');

    await openPurchase(user, 'Ink mill');
    expect(screen.getByText('Supplier: Ink mill')).toBeInTheDocument();
    expect(screen.queryByRole('textbox', { name: 'Correction reason' })).not.toBeInTheDocument();
    expect(screen.queryByRole('dialog', { name: 'You have unsaved changes' })).not.toBeInTheDocument();
    expect(screen.queryByRole('dialog', { name: 'Stay on this purchase' })).not.toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Close' }));
    expect(screen.queryByRole('heading', { name: 'Purchase' })).not.toBeInTheDocument();
    expect(screen.queryByRole('dialog', { name: 'You have unsaved changes' })).not.toBeInTheDocument();
    expect(title).toHaveValue('Unsaved banner');
  });

  it('asks before dismissing a dirty purchase opened from a project', async () => {
    const user = userEvent.setup();
    const { api } = twoPurchases();
    const client = costs();
    client.projectActual = vi.fn(async () => projectWithTwoPurchases());
    render(<Harness kind="project" user={costReader} client={client} purchaseClient={api} />);
    const title = await retitle(user, 'Project title');

    await openPurchase(user, 'Board mill');
    await editCorrection(user, 'Project roll was short');
    await user.keyboard('{Escape}');
    await stayOnPrompt(user);
    expect(screen.getByRole('textbox', { name: 'Correction reason' })).toHaveValue('Project roll was short');
    expect(title).toHaveValue('Unsaved banner');

    clickBackdrop();
    await leavePrompt(user);
    expect(screen.queryByRole('heading', { name: 'Purchase' })).not.toBeInTheDocument();
    expect(screen.queryByText('Project roll was short')).not.toBeInTheDocument();
    expect(api.correct).not.toHaveBeenCalled();
    expect(title).toHaveValue('Unsaved banner');

    await openPurchase(user, 'Ink mill');
    expect(screen.getByText('Supplier: Ink mill')).toBeInTheDocument();
    expect(screen.queryByRole('textbox', { name: 'Correction reason' })).not.toBeInTheDocument();
    expect(screen.queryByRole('dialog', { name: 'Stay on this purchase' })).not.toBeInTheDocument();
    await user.keyboard('{Escape}');
    expect(screen.queryByRole('heading', { name: 'Purchase' })).not.toBeInTheDocument();
    expect(screen.queryByRole('dialog', { name: 'You have unsaved changes' })).not.toBeInTheDocument();
    expect(title).toHaveValue('Unsaved banner');
  });

  it('keeps an unresolved supplier payment when every dismissal path is used', async () => {
    const user = userEvent.setup();
    const record = vi.fn(async () => {
      throw new ApiRequestError(0, 'NETWORK', 'The server could not be reached.');
    });
    const resolve = vi.fn(async () => {
      throw new ApiRequestError(404, 'NOT_FOUND', 'This supplier payment could not be matched.');
    });
    const { api } = twoPurchases();
    api.recordSupplierPayment = record;
    api.resolveSupplierPayment = resolve;
    vi.mocked(accountsClient.list).mockResolvedValue({
      accounts: [cash],
      currency: 'AMD',
      balanceTotal: '100000',
      page: 1,
      pageSize: 100,
      totalCount: 1,
    });
    const client = costs();
    client.orderActual = vi.fn(async () => orderWithTwoPurchases());
    render(<Harness kind="order" user={payer} client={client} purchaseClient={api} />);
    const title = await retitle(user, 'Order title');

    await openPurchase(user, 'Board mill');
    await screen.findByRole('option', { name: 'Petty cash (cash)' });
    await user.selectOptions(screen.getByRole('combobox', { name: 'Funding account' }), cash.id);
    await user.type(screen.getByRole('textbox', { name: 'Amount' }), '60000');
    await user.type(screen.getByLabelText('Business date'), '2026-11-18');
    await user.click(screen.getByRole('button', { name: 'Record supplier payment' }));
    expect(await screen.findByText(uncertainSupplierPaymentMessage)).toBeInTheDocument();
    expect(record).toHaveBeenCalledTimes(1);

    screen.getByRole('dialog').focus();
    await user.keyboard('{Escape}');
    await stayOnPayment(user);
    expect(screen.getByRole('textbox', { name: 'Amount' })).toHaveValue('60000');
    expect(screen.getByRole('button', { name: checkSupplierPaymentLabel })).toBeEnabled();
    expect(title).toHaveValue('Unsaved banner');

    clickBackdrop();
    await stayOnPayment(user);
    await user.click(screen.getByRole('button', { name: 'Close' }));
    await stayOnPayment(user);
    expect(record).toHaveBeenCalledTimes(1);
    expect(resolve).not.toHaveBeenCalled();
    expect(screen.getByRole('heading', { name: 'Purchase' })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Leave' })).not.toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: checkSupplierPaymentLabel }));
    expect(resolve).toHaveBeenCalledTimes(1);
    expect(record).toHaveBeenCalledTimes(1);
    expect(screen.getByRole('textbox', { name: 'Amount' })).toHaveValue('60000');
    expect(screen.getByRole('button', { name: checkSupplierPaymentLabel })).toBeEnabled();
    expect(title).toHaveValue('Unsaved banner');
  });

  it('shows one purchase remainder on the project and does not assign it to an order', async () => {
    const shared: WorkSupplierSettlement = {
      currency: 'AMD',
      purchases: [{
        purchaseId: 'purchase-shared',
        supplierName: 'Paper mill',
        purchasedOn: '2026-10-15',
        payable: '100000',
        directPayments: '50000',
        advanceApplied: '20000',
        remaining: '30000',
        allocatedToThisWork: '100000',
      }],
    };
    const client = costs();
    client.projectSettlement = vi.fn(async () => shared);
    render(
      <ThemeProvider theme={theme}>
        <ProjectCostSections user={costReader} projectId={projectId} costs={client} purchases={purchases()} prices={prices} />
      </ThemeProvider>,
    );

    expect(await screen.findByRole('heading', { name: 'Supplier settlement' })).toBeInTheDocument();
    expect(screen.getByText('Cost allocated to this project: 100,000 AMD.')).toBeInTheDocument();
    expect(screen.getAllByText('Remaining on the whole purchase: 30,000 AMD.')).toHaveLength(1);
    expect(screen.getByText('This remainder belongs to the whole purchase. It is not assigned to this project.')).toBeInTheDocument();
    expect(screen.getByText('Supplier payable: 100,000 AMD.')).toBeInTheDocument();
    expect(screen.getByText('Direct payments still in effect: 50,000 AMD.')).toBeInTheDocument();
    expect(screen.getByText('Advance still applied: 20,000 AMD.')).toBeInTheDocument();
    expect(screen.queryByText(/owes 30,000|18,000|12,000/)).not.toBeInTheDocument();
  });

  it('keeps the order cost and the purchase remainder as different figures', async () => {
    const client = costs();
    client.orderSettlement = vi.fn(async () => ({
      currency: 'AMD',
      purchases: [{
        purchaseId: 'purchase-shared',
        supplierName: 'Paper mill',
        purchasedOn: '2026-10-15',
        payable: '100000',
        directPayments: '50000',
        advanceApplied: '20000',
        remaining: '30000',
        allocatedToThisWork: '60000',
      }],
    }));
    renderOrder(costReader, client);

    expect(await screen.findByText('Cost allocated to this order: 60,000 AMD.')).toBeInTheDocument();
    expect(screen.getByText('Remaining on the whole purchase: 30,000 AMD.')).toBeInTheDocument();
    expect(screen.getByText('This remainder belongs to the whole purchase. It is not assigned to this order.')).toBeInTheDocument();
    expect(screen.getByText('Allocated cost: 140,000 AMD.')).toBeInTheDocument();
  });

  it('shows purchase figures without a work-cost amount when actual cost is hidden', async () => {
    const client = costs();
    client.orderSettlement = vi.fn(async () => ({
      currency: 'AMD',
      purchases: [{
        purchaseId: 'purchase-shared',
        supplierName: 'Paper mill',
        purchasedOn: '2026-10-15',
        payable: '100000',
        directPayments: '50000',
        advanceApplied: '20000',
        remaining: '30000',
      }],
    }));
    renderOrder(recorder, client);

    expect(await screen.findByText('Remaining on the whole purchase: 30,000 AMD.')).toBeInTheDocument();
    expect(screen.queryByText(/Cost allocated to this order/)).not.toBeInTheDocument();
    expect(screen.getByText('You do not have permission to view actual costs.')).toBeInTheDocument();
    expect(client.orderActual).not.toHaveBeenCalled();
    expect(client.orderSettlement).toHaveBeenCalledWith(orderId);
  });

  it('hides the settlement card from a work viewer who cannot read a purchase', () => {
    const client = costs();
    renderOrder(restricted, client);

    expect(screen.queryByRole('heading', { name: 'Supplier settlement' })).not.toBeInTheDocument();
    expect(screen.queryByText('No purchase is allocated to this work.')).not.toBeInTheDocument();
    expect(client.orderSettlement).not.toHaveBeenCalled();
  });

  it('does not treat a job with no purchase as a zero remainder', async () => {
    const client = costs();
    renderOrder(recorder, client);

    expect(await screen.findByText('No purchase is allocated to this work.')).toBeInTheDocument();
    expect(screen.queryByText(/Remaining on the whole purchase/)).not.toBeInTheDocument();
    expect(screen.queryByText('0 AMD')).not.toBeInTheDocument();
  });

  it('shows zero only when the purchase itself has nothing remaining', async () => {
    const client = costs();
    client.orderSettlement = vi.fn(async () => ({
      currency: 'AMD',
      purchases: [{
        purchaseId: 'purchase-paid',
        supplierName: 'Paper mill',
        purchasedOn: '2026-10-15',
        payable: '100000',
        directPayments: '100000',
        advanceApplied: '0',
        remaining: '0',
        allocatedToThisWork: '60000',
      }],
    }));
    renderOrder(costReader, client);

    expect(await screen.findByText('Remaining on the whole purchase: 0 AMD.')).toBeInTheDocument();
    expect(screen.getByText('Advance still applied: 0 AMD.')).toBeInTheDocument();
    expect(screen.queryByText('No purchase is allocated to this work.')).not.toBeInTheDocument();
  });
});

function Harness({
  kind,
  user,
  client,
  purchaseClient,
}: {
  kind: 'order' | 'project';
  user: CurrentUser;
  client: JobCostClient;
  purchaseClient: PurchaseClient;
}) {
  const [title, setTitle] = useState('Reception cover');
  const label = kind === 'order' ? 'Order title' : 'Project title';
  return (
    <ThemeProvider theme={theme}>
      <MemoryRouter>
        <input aria-label={label} value={title} onChange={(event) => setTitle(event.target.value)} />
        {kind === 'order' ? (
          <OrderCostSections user={user} orderId={orderId} costs={client} purchases={purchaseClient} prices={prices} />
        ) : (
          <ProjectCostSections user={user} projectId={projectId} costs={client} purchases={purchaseClient} prices={prices} />
        )}
      </MemoryRouter>
    </ThemeProvider>
  );
}

function purchaseDetail(id: string, supplierName: string): PurchaseDetail {
  return {
    id,
    supplierId: 'supplier-1',
    supplierName,
    supplierActive: true,
    purchasedOn: '2026-10-15',
    currency: 'AMD',
    supplierTotal: '100000',
    taxState: 'unconfirmed',
    recoverableAmount: null,
    actualCost: '100000',
    unallocatedAmount: '100000',
    allocationSequence: 0,
    allocatedAmount: '0',
    allocations: [],
    correctionSequence: 0,
    originalSupplierTotal: '100000',
    originalTaxState: 'unconfirmed',
    originalRecoverableAmount: null,
    originalActualCost: '100000',
    corrections: [],
    lines: [{
      id: `${id}-line`,
      sortOrder: 1,
      specifications: 'Boards',
      quantityUnit: 'sheet',
      priceBasis: 'per sheet',
      quantity: '1',
      unitPrice: '100000',
      referenceAmount: '100000',
      lineTotal: '100000',
      discrepancyReason: null,
    }],
    recordedAt: '2026-10-15T12:00:00Z',
    payable: { obligationId: `${id}-payable`, amount: '100000', currency: 'AMD' },
    appliedAmount: '0',
    remainingAmount: '100000',
    payments: [],
  };
}

function costLine(purchaseId: string, supplierName: string): JobCostLine {
  return {
    allocationId: `${purchaseId}-allocation`,
    purchaseId,
    supplierName,
    purchasedOn: '2026-10-15',
    amount: '20000',
    scope: 'direct',
    orderId: null,
    orderReference: null,
    orderTitle: null,
  };
}

function orderWithTwoPurchases(): OrderActualCost {
  return {
    currency: 'AMD',
    total: '40000',
    page: 1,
    pageSize: 50,
    totalCount: 2,
    lines: [costLine('purchase-1', 'Board mill'), costLine('purchase-2', 'Ink mill')],
  };
}

function projectWithTwoPurchases(): ProjectActualCost {
  return {
    currency: 'AMD',
    directTotal: '40000',
    childTotal: '0',
    total: '40000',
    page: 1,
    pageSize: 50,
    totalCount: 2,
    lines: [costLine('purchase-1', 'Board mill'), costLine('purchase-2', 'Ink mill')],
  };
}

function twoPurchases() {
  const board = purchaseDetail('purchase-1', 'Board mill');
  const ink = purchaseDetail('purchase-2', 'Ink mill');
  const api = purchases();
  api.get = vi.fn(async (id: string) => (id === ink.id ? ink : board));
  return { board, ink, api };
}

async function retitle(user: ReturnType<typeof userEvent.setup>, label: string) {
  const title = screen.getByRole('textbox', { name: label });
  await user.clear(title);
  await user.type(title, 'Unsaved banner');
  return title;
}

async function openPurchase(user: ReturnType<typeof userEvent.setup>, supplierName: string) {
  await user.click(await screen.findByRole('button', { name: `Open purchase for ${supplierName}` }));
  expect(await screen.findByRole('heading', { name: 'Purchase' })).toBeInTheDocument();
  expect(screen.getAllByText(`Supplier: ${supplierName}`).length).toBeGreaterThan(0);
}

async function editCorrection(user: ReturnType<typeof userEvent.setup>, reason: string) {
  await user.click(screen.getByRole('button', { name: 'Correct purchase' }));
  await user.type(screen.getByRole('textbox', { name: 'Correction reason' }), reason);
}

async function stayOnPrompt(user: ReturnType<typeof userEvent.setup>) {
  const prompt = await screen.findByRole('dialog', { name: 'You have unsaved changes' });
  expect(screen.getAllByRole('dialog', { name: 'You have unsaved changes' })).toHaveLength(1);
  await user.click(within(prompt).getByRole('button', { name: 'Stay' }));
  expect(screen.queryByRole('dialog', { name: 'You have unsaved changes' })).not.toBeInTheDocument();
}

async function leavePrompt(user: ReturnType<typeof userEvent.setup>) {
  const prompt = await screen.findByRole('dialog', { name: 'You have unsaved changes' });
  expect(screen.getAllByRole('dialog', { name: 'You have unsaved changes' })).toHaveLength(1);
  expect(within(prompt).getByRole('button', { name: 'Leave' })).toBeInTheDocument();
  await user.click(within(prompt).getByRole('button', { name: 'Leave' }));
}

async function stayOnPayment(user: ReturnType<typeof userEvent.setup>) {
  const prompt = await screen.findByRole('dialog', { name: 'Stay on this purchase' });
  expect(screen.getAllByRole('dialog', { name: 'Stay on this purchase' })).toHaveLength(1);
  expect(prompt).toHaveTextContent(supplierPaymentLockedMessage);
  expect(within(prompt).queryByRole('button', { name: 'Leave' })).not.toBeInTheDocument();
  await user.click(within(prompt).getByRole('button', { name: 'Stay' }));
  expect(screen.queryByRole('dialog', { name: 'Stay on this purchase' })).not.toBeInTheDocument();
}

function clickBackdrop() {
  const backdrop = document.querySelector('.MuiBackdrop-root');
  if (!(backdrop instanceof HTMLElement)) {
    throw new Error('Purchase dialog backdrop was not found.');
  }
  fireEvent.click(backdrop);
}
