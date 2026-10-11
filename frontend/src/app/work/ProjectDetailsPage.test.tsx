import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter, Route, Routes } from 'react-router';
import { describe, expect, it, vi } from 'vitest';
import { ThemeProvider } from '@mui/material/styles';
import { ApiRequestError, type CurrentUser } from '../api/client';
import { theme } from '../../theme/theme';
import { ProjectDetailsPage } from './ProjectDetailsPage';
import {
  cancelWorkPermission,
  createWorkPermission,
  editWorkPermission,
  finishWorkPermission,
  uploadFilesPermission,
  viewWorkPermission,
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

function renderProject(client: Partial<ProjectClient> = {}) {
  const api = {
    listProjects: vi.fn(),
    getProject: vi.fn(async () => project),
    listProjectOrders: vi.fn(async () => orders),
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
      <MemoryRouter initialEntries={['/projects/project-1?view=gallery&q=cover&page=2']}>
        <Routes>
          <Route path="/projects/:projectId" element={<ProjectDetailsPage user={director} client={api} />} />
        </Routes>
      </MemoryRouter>
    </ThemeProvider>,
  );
  return api;
}

describe('Project details', () => {
  it('keeps the full workspace, child return state, and separate progress counts', async () => {
    const user = userEvent.setup();
    const api = renderProject();
    expect(await screen.findByRole('heading', { name: 'North Press' })).toBeInTheDocument();
    expect(screen.getByRole('textbox', { name: 'Project title' })).toHaveValue('Lobby refresh');
    expect(screen.getByText('PRJ-2026-000004')).toBeInTheDocument();
    expect(screen.getByText('Project pricing not available yet')).toBeInTheDocument();
    expect(screen.getByText('Shared customer payments not available yet')).toBeInTheDocument();
    expect(screen.getAllByText('Project costs not available yet')).toHaveLength(2);
    expect(screen.queryByRole('checkbox', { name: /paid/i })).not.toBeInTheDocument();
    expect(screen.getByText('1 unfinished, 1 finished, 1 cancelled')).toBeInTheDocument();
    expect(screen.getByText('1 of 2 non-cancelled orders finished (50%). Cancelled orders are not in this percentage.')).toBeInTheDocument();
    expect(screen.getByText('Work progress is not payment or full completion.')).toBeInTheDocument();
    expect(screen.getByText('This project has cancelled orders. Finishing it waits until cancelled-order completion is decided.')).toBeInTheDocument();
    expect(screen.getByText('Finish the open orders in this project before finishing the project.')).toBeInTheDocument();

    const cover = screen.getByRole('article', { name: 'Cover' });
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
    expect(within(screen.getByRole('article', { name: 'Cover' })).queryByRole('img', { name: 'First saved preview' })).not.toBeInTheDocument();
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
});
