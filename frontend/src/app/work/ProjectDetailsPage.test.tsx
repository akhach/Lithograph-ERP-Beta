import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter, Route, Routes } from 'react-router';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { ThemeProvider } from '@mui/material/styles';
import { ApiRequestError, type CurrentUser } from '../api/client';
import { theme } from '../../theme/theme';
import { ProjectDetailsPage } from './ProjectDetailsPage';
import { checkPriceLabel, priceNotApprovedMessage, retryPriceLabel } from './priceApprovalRecovery';
import {
  cancelWorkPermission,
  createWorkPermission,
  editWorkPermission,
  finishWorkPermission,
  uploadFilesPermission,
  viewWorkPermission,
  type ProjectAgreedPriceInput,
  type ProjectClient,
  type ProjectDetail,
  type ProjectOrderPage,
} from './workClient';

const director: CurrentUser = {
  id: 'user-1',
  username: 'director',
  roles: ['Director'],
  permissions: [viewWorkPermission, createWorkPermission, editWorkPermission, finishWorkPermission, cancelWorkPermission, uploadFilesPermission],
};

const project: ProjectDetail = {
  id: 'project-1',
  referenceNumber: 'PRJ-2026-000004',
  customer: { kind: 'company', id: 'company-1', name: 'North Press' },
  representative: null,
  title: 'Lobby refresh',
  description: 'Refresh the lobby signs.',
  deadline: '2026-10-20T14:00:00Z',
  isUrgent: true,
  workFinishedAt: null,
  cancelledAt: null,
  cancellationReason: null,
  settlementState: 'unavailable',
  derivedStatus: 'open',
  version: 3,
  team: [{ role: 'assignee', employeeId: 'emp-1', employeeName: 'Ben Assignee', employeeIsActive: true, initials: 'BA', avatarColor: 'violet' }],
  activity: [],
  images: [],
  folders: [{ id: 'folder-1', label: 'Art', folderPath: '\\\\SERVER\\Jobs', fileName: 'cover.cdr', sortOrder: 0 }],
  timeZone: 'Asia/Yerevan',
  defaultDeadlineTime: '18:00',
  finishedChildCount: 1,
  unfinishedChildCount: 1,
  cancelledChildCount: 1,
};

const orders: ProjectOrderPage = {
  items: [
    {
      id: 'order-1',
      referenceNumber: 'ORD-2026-000008',
      title: 'Cover',
      workState: 'in_production',
      derivedStatus: 'in_production',
      assigneeName: 'Ben Assignee',
      assigneeInitials: 'BA',
      assigneeColor: 'violet',
      previewFileId: 'file-1',
    },
    {
      id: 'order-2',
      referenceNumber: 'ORD-2026-000009',
      title: 'Insert',
      workState: 'needs_clarification',
      derivedStatus: 'needs_clarification',
      assigneeName: null,
      assigneeInitials: null,
      assigneeColor: null,
      previewFileId: null,
    },
  ],
  page: 1,
  pageSize: 20,
  total: 41,
  finishedCount: 1,
  unfinishedCount: 1,
  cancelledCount: 1,
};

function renderProject(
  client: Partial<ProjectClient> = {},
  detail: ProjectDetail = project,
  page: ProjectOrderPage = orders,
  entry = '/projects/project-1?view=gallery&q=cover&page=2',
) {
  const api = {
    listProjects: vi.fn(),
    getProject: vi.fn(async () => detail),
    listProjectOrders: vi.fn(async () => page),
    createProject: vi.fn(),
    resolveProjectCreation: vi.fn(),
    updateProject: vi.fn(),
    finishProject: vi.fn(async () => project),
    reopenProject: vi.fn(),
    cancelProject: vi.fn(),
    listAssignmentCandidates: vi.fn(async () => []),
    searchCompanyContacts: vi.fn(async () => ({ items: [], page: 1, pageSize: 20, total: 0 })),
    uploadImage: vi.fn(),
    readClock: vi.fn(),
    ...client,
  };
  render(
    <ThemeProvider theme={theme}>
      <MemoryRouter initialEntries={[entry]}>
        <Routes>
          <Route path="/projects/:projectId" element={<ProjectDetailsPage user={director} client={api} />} />
        </Routes>
      </MemoryRouter>
    </ThemeProvider>,
  );
  return api;
}

describe('Project details', () => {
  beforeEach(() => {
    sessionStorage.clear();
  });

  it('keeps the full workspace, child return state, and separate progress counts', async () => {
    const user = userEvent.setup();
    const api = renderProject();
    expect(await screen.findByRole('heading', { name: 'North Press' })).toBeInTheDocument();
    expect(screen.getByRole('textbox', { name: 'Project title' })).toHaveValue('Lobby refresh');
    expect(screen.getByText('PRJ-2026-000004')).toBeInTheDocument();
    expect(screen.getByText('Project pricing not available yet')).toBeInTheDocument();
    expect(screen.getByText('Shared customer payments not available yet')).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'Estimated cost' })).toBeInTheDocument();
    expect(screen.getByText('You do not have permission to view estimated costs.')).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'Actual costs' })).toBeInTheDocument();
    expect(screen.getByText('You do not have permission to view actual costs.')).toBeInTheDocument();
    expect(screen.getAllByText('Project costs not available yet')).toHaveLength(1);
    expect(screen.queryByRole('checkbox', { name: /paid/i })).not.toBeInTheDocument();
    expect(screen.getByText('1 unfinished, 1 finished, 1 cancelled')).toBeInTheDocument();
    expect(screen.getByText('1 of 2 non-cancelled orders finished (50%). Cancelled orders are not in this percentage.')).toBeInTheDocument();
    expect(screen.getByText('Work progress is not payment or full completion.')).toBeInTheDocument();
    expect(screen.getByText('Cannot finish: this project has unfinished and cancelled orders.')).toBeInTheDocument();
    expect(screen.queryByText('This project has cancelled orders. Finishing it waits until cancelled-order completion is decided.')).not.toBeInTheDocument();
    expect(screen.queryByText('Finish the open orders in this project before finishing the project.')).not.toBeInTheDocument();
    expect(screen.queryByText('Cancelling this project does not cancel its orders. Finishing it does not finish them.')).not.toBeInTheDocument();
    const details = screen.getByRole('button', { name: 'Details' });
    expect(details).toHaveAttribute('aria-expanded', 'false');
    details.focus();
    await user.keyboard('{Enter}');
    expect(details).toHaveAttribute('aria-expanded', 'true');
    expect(screen.getByRole('region', { name: 'Project action details' })).toBeInTheDocument();
    expect(screen.getByText('This project has cancelled orders. Finishing it waits until cancelled-order completion is decided.')).toBeInTheDocument();
    expect(screen.getByText('Finish the open orders in this project before finishing the project.')).toBeInTheDocument();
    expect(screen.getByText('Cancelling this project does not cancel its orders. Finishing it does not finish them.')).toBeInTheDocument();
    await user.keyboard(' ');
    expect(details).toHaveAttribute('aria-expanded', 'false');

    const search = screen.getByRole('textbox', { name: 'Search project orders' });
    expect(search).toHaveAttribute('placeholder', 'Search project orders…');
    expect(search).toHaveValue('cover');

    const cover = screen.getByRole('article', { name: 'Cover' });
    expect(within(cover).queryByText('Ben Assignee')).not.toBeInTheDocument();
    const assignee = within(cover).getByRole('img', { name: 'Ben Assignee' });
    await user.hover(assignee);
    expect(await screen.findByRole('tooltip')).toHaveTextContent('Ben Assignee');
    assignee.focus();
    expect(await screen.findByRole('tooltip')).toHaveTextContent('Ben Assignee');
    expect(within(cover).getByRole('img', { name: 'First saved preview' })).toHaveAttribute('src', '/api/files/file-1/content');
    expect(within(cover).queryByText(/paid|payment/i)).not.toBeInTheDocument();
    expect(within(cover).getByRole('link', { name: 'Cover' })).toHaveAttribute(
      'href',
      '/orders/order-1?projectReturn=%2Fprojects%2Fproject-1%3Fview%3Dgallery%26q%3Dcover%26page%3D2',
    );
    expect(screen.getByRole('link', { name: 'New order' })).toHaveAttribute(
      'href',
      '/orders/new?project=project-1&projectReturn=%2Fprojects%2Fproject-1%3Fview%3Dgallery%26q%3Dcover%26page%3D2',
    );

    await user.click(screen.getByRole('button', { name: 'List' }));
    const listed = screen.getByRole('article', { name: 'Cover' });
    expect(within(listed).queryByRole('img', { name: 'First saved preview' })).not.toBeInTheDocument();
    expect(within(listed).getByText('Ben Assignee')).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Next page' }));
    expect(api.listProjectOrders).toHaveBeenCalledWith('project-1', 'cover', 3, 20);
  });

  it('keeps the draft when a save is stale and explains a blocked finish', async () => {
    const user = userEvent.setup();
    const api = renderProject({
      updateProject: vi.fn(async () => {
        throw new ApiRequestError(409, 'CONCURRENCY_CONFLICT', 'This record was changed by someone else. Reload and try again.');
      }),
      finishProject: vi.fn(async () => {
        throw new ApiRequestError(400, 'VALIDATION_FAILED', 'Finish the open orders in this project before finishing the project.', { projectId: ['Finish the open orders in this project before finishing the project.'] });
      }),
    });
    const title = await screen.findByRole('textbox', { name: 'Project title' });
    await user.clear(title);
    await user.type(title, 'Lobby signs');
    await user.click(screen.getByRole('button', { name: 'Save' }));
    expect(await screen.findByText('Someone else saved this record. Your changes were not applied.')).toBeInTheDocument();
    expect(title).toHaveValue('Lobby signs');
    await user.click(screen.getByRole('button', { name: 'Discard' }));
    expect(await screen.findByDisplayValue('Lobby refresh')).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Finish work' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('Finish the open orders in this project before finishing the project.');
    expect(api.finishProject).toHaveBeenCalledWith('project-1', 3);
  });

  it('names only the unfinished-order blocker and omits the cancelled explanation', async () => {
    const user = userEvent.setup();
    renderProject(
      {},
      { ...project, finishedChildCount: 0, unfinishedChildCount: 2, cancelledChildCount: 0 },
      { ...orders, finishedCount: 0, unfinishedCount: 2, cancelledCount: 0 },
    );
    expect(await screen.findByText('Cannot finish: this project has unfinished orders.')).toBeInTheDocument();
    await user.keyboard('{Tab}');
    const details = screen.getByRole('button', { name: 'Details' });
    details.focus();
    await user.keyboard('{Enter}');
    expect(screen.getByText('Finish the open orders in this project before finishing the project.')).toBeInTheDocument();
    expect(screen.queryByText('This project has cancelled orders. Finishing it waits until cancelled-order completion is decided.')).not.toBeInTheDocument();
    expect(screen.getByText('Cancelling this project does not cancel its orders. Finishing it does not finish them.')).toBeInTheDocument();
  });

  it('blocks project price approval until a separate approval after save', async () => {
    const user = userEvent.setup();
    const note = 'Save or discard project changes before approving a price.';
    const approvable = { ...project, canApprovePrice: true };
    const saved = { ...approvable, title: 'Lobby signs', version: 7 };
    const agreeProjectPrice = vi.fn(async () => saved);
    const updateProject = vi.fn(async () => saved);
    renderProject({ agreeProjectPrice, updateProject }, approvable);
    const title = await screen.findByRole('textbox', { name: 'Project title' });
    await user.clear(title);
    await user.type(title, 'Lobby signs');
    expect(screen.getByRole('button', { name: 'Approve price' })).toBeDisabled();
    expect(screen.getByText(note)).toBeInTheDocument();
    await user.type(screen.getByRole('textbox', { name: 'Agreed amount' }), '180000');
    await user.click(screen.getByRole('combobox', { name: 'Tax treatment' }));
    await user.click(screen.getByRole('option', { name: 'Includes tax' }));
    await user.type(screen.getByRole('textbox', { name: 'Reason' }), 'Install included');
    await user.click(screen.getByRole('button', { name: 'Save' }));
    expect(agreeProjectPrice).not.toHaveBeenCalled();
    expect(screen.getByRole('textbox', { name: 'Agreed amount' })).toHaveValue('180000');
    expect(screen.getByRole('button', { name: 'Approve price' })).toBeEnabled();
    await user.click(screen.getByRole('button', { name: 'Approve price' }));
    expect(agreeProjectPrice).toHaveBeenCalledWith('project-1', expect.objectContaining({
      expectedSequence: 0,
      expectedProjectVersion: 7,
      amount: 180000,
      currency: 'AMD',
      taxTreatment: 'includes_tax',
      reason: 'Install included',
    }), expect.any(String));
  });

  it('does not approve a project price after a failed save until the project is loaded again', async () => {
    const user = userEvent.setup();
    const note = 'Save or discard project changes before approving a price.';
    const approvable = { ...project, canApprovePrice: true };
    const agreeProjectPrice = vi.fn();
    const updateProject = vi.fn(async () => {
      throw new ApiRequestError(500, 'INTERNAL_ERROR', 'The save could not be confirmed.');
    });
    const api = renderProject({
      agreeProjectPrice,
      updateProject,
      getProject: vi.fn()
        .mockResolvedValueOnce(approvable)
        .mockResolvedValueOnce({ ...approvable, version: 6 }),
    }, approvable);
    const title = await screen.findByRole('textbox', { name: 'Project title' });
    await user.clear(title);
    await user.type(title, 'Lobby signs');
    await user.type(screen.getByRole('textbox', { name: 'Agreed amount' }), '180000');
    await user.click(screen.getByRole('combobox', { name: 'Tax treatment' }));
    await user.click(screen.getByRole('option', { name: 'No tax charged' }));
    await user.click(screen.getByRole('button', { name: 'Save' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('The save could not be confirmed.');
    expect(screen.queryByText('Someone else saved this record. Your changes were not applied.')).not.toBeInTheDocument();
    await user.clear(title);
    await user.type(title, 'Lobby refresh');
    expect(screen.getByRole('button', { name: 'Approve price' })).toBeDisabled();
    expect(screen.getByText(note)).toBeInTheDocument();
    expect(agreeProjectPrice).not.toHaveBeenCalled();
    await user.click(screen.getByRole('button', { name: 'Discard' }));
    expect(await screen.findByDisplayValue('Lobby refresh')).toBeInTheDocument();
    await user.type(screen.getByRole('textbox', { name: 'Agreed amount' }), '90000');
    await user.click(screen.getByRole('combobox', { name: 'Tax treatment' }));
    await user.click(screen.getByRole('option', { name: 'No tax charged' }));
    await user.click(screen.getByRole('button', { name: 'Approve price' }));
    expect(agreeProjectPrice).toHaveBeenCalledWith('project-1', expect.objectContaining({
      expectedProjectVersion: 6,
      amount: 90000,
    }), expect.any(String));
    expect(api.getProject).toHaveBeenCalledTimes(2);
  });

  it('recovers a lost project price without a second approval or losing the draft', async () => {
    const user = userEvent.setup({ delay: null });
    const approvable = { ...project, canApprovePrice: true };
    const approved = {
      ...approvable,
      version: 4,
      title: 'Lobby refresh',
      agreedPrice: {
        sequence: 1,
        amount: 180000,
        currency: 'AMD',
        taxTreatment: 'includes_tax',
        cancellationTreatmentPending: false,
        history: [{
          id: 'price-1',
          sequence: 1,
          amount: 180000,
          currency: 'AMD',
          taxTreatment: 'includes_tax',
          reason: 'Install included',
          agreedAt: '2026-10-11T12:00:00.000Z',
        }],
      },
    };
    const agreeProjectPrice = vi.fn<(
      projectId: string,
      body: ProjectAgreedPriceInput,
      idempotencyKey: string,
    ) => Promise<ProjectDetail>>()
      .mockRejectedValueOnce(new TypeError('Failed to fetch'));
    const resolvePriceApproval = vi.fn()
      .mockRejectedValueOnce(new TypeError('Failed to fetch'))
      .mockResolvedValueOnce({ versionId: 'price-1', orderId: null, projectId: 'other-project', sequence: 1 })
      .mockResolvedValueOnce({ versionId: 'price-1', orderId: null, projectId: 'project-1', sequence: 1 });
    renderProject({
      agreeProjectPrice,
      resolvePriceApproval,
      getProject: vi.fn()
        .mockResolvedValueOnce(approvable)
        .mockResolvedValueOnce(approved),
    }, approvable);
    await screen.findByRole('heading', { name: 'Agreed price' });
    await user.type(screen.getByRole('textbox', { name: 'Agreed amount' }), '180000');
    await user.click(screen.getByRole('combobox', { name: 'Tax treatment' }));
    await user.click(screen.getByRole('option', { name: 'Includes tax' }));
    await user.type(screen.getByRole('textbox', { name: 'Reason' }), 'Install included');
    await user.click(screen.getByRole('button', { name: 'Approve price' }));
    expect(await screen.findByRole('button', { name: retryPriceLabel })).toBeInTheDocument();
    const title = screen.getByRole('textbox', { name: 'Project title' });
    await user.clear(title);
    await user.type(title, 'Lobby signs');
    await user.click(screen.getByRole('button', { name: checkPriceLabel }));
    expect(await screen.findByRole('button', { name: checkPriceLabel })).toBeEnabled();
    expect(agreeProjectPrice).toHaveBeenCalledTimes(1);
    await user.click(screen.getByRole('button', { name: checkPriceLabel }));
    expect(await screen.findByText(priceNotApprovedMessage)).toBeInTheDocument();
    expect(screen.queryByText('180,000 AMD')).not.toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: checkPriceLabel }));
    expect((await screen.findAllByText('180,000 AMD')).length).toBeGreaterThan(0);
    expect(agreeProjectPrice).toHaveBeenCalledTimes(1);
    const key = agreeProjectPrice.mock.calls[0]?.[2];
    expect(agreeProjectPrice).toHaveBeenCalledWith('project-1', expect.objectContaining({
      expectedProjectVersion: 3,
      amount: 180000,
      taxTreatment: 'includes_tax',
      reason: 'Install included',
      creditConfirmation: null,
    }), key);
    expect(screen.getByRole('textbox', { name: 'Project title' })).toHaveValue('Lobby signs');
    expect(screen.getByRole('button', { name: 'Discard and reload' })).toBeInTheDocument();
  });

  it('leaves the project price form editable when approval is rejected', async () => {
    const user = userEvent.setup({ delay: null });
    const approvable = { ...project, canApprovePrice: true };
    const agreeProjectPrice = vi.fn()
      .mockRejectedValueOnce(new ApiRequestError(400, 'VALIDATION_FAILED', 'Enter a whole AMD amount from 1 to 999,999,999,999.', {
        amount: ['Enter a whole AMD amount from 1 to 999,999,999,999.'],
      }))
      .mockResolvedValueOnce({ ...approvable, version: 4 });
    renderProject({ agreeProjectPrice }, approvable);
    await screen.findByRole('heading', { name: 'Agreed price' });
    await user.type(screen.getByRole('textbox', { name: 'Agreed amount' }), '180000');
    await user.click(screen.getByRole('combobox', { name: 'Tax treatment' }));
    await user.click(screen.getByRole('option', { name: 'No tax charged' }));
    await user.click(screen.getByRole('button', { name: 'Approve price' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('Enter a whole AMD amount from 1 to 999,999,999,999.');
    expect(screen.queryByRole('button', { name: checkPriceLabel })).not.toBeInTheDocument();
    expect(screen.getByRole('textbox', { name: 'Agreed amount' })).toBeEnabled();
    expect(screen.getByRole('button', { name: 'Approve price' })).toBeEnabled();
    const key = agreeProjectPrice.mock.calls[0]?.[2];
    await user.click(screen.getByRole('button', { name: 'Approve price' }));
    await waitFor(() => expect(agreeProjectPrice).toHaveBeenCalledTimes(2));
    expect(agreeProjectPrice).toHaveBeenLastCalledWith('project-1', expect.objectContaining({ amount: 180000 }), key);
  });

  it('shows a known project settlement in customer payments', async () => {
    renderProject({}, { ...project, settlementState: 'outstanding' });
    const payments = await screen.findByRole('region', { name: 'Customer payments' });
    expect(within(payments).getByText('Payment outstanding')).toBeInTheDocument();
    expect(screen.queryByText('Shared customer payments not available yet')).not.toBeInTheDocument();
    expect(screen.queryByText(/AMD|40,000/)).not.toBeInTheDocument();
  });

  it('returns to the partner history that opened the project', async () => {
    const back = '/partners/companies/company-1?q=lobby&page=2&expanded=project-1';
    renderProject({}, project, orders, `/projects/project-1?historyReturn=${encodeURIComponent(back)}`);
    expect(await screen.findByRole('link', { name: 'History' })).toHaveAttribute('href', back);
  });
});
