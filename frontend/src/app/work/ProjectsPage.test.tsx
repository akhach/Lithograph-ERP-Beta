import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router';
import { describe, expect, it, vi } from 'vitest';
import { ThemeProvider } from '@mui/material/styles';
import type { CurrentUser } from '../api/client';
import { theme } from '../../theme/theme';
import { ProjectsPage } from './ProjectsPage';
import { createWorkPermission, viewWorkPermission, type ProjectClient, type ProjectListItem, type ProjectListPage } from './workClient';

const viewer: CurrentUser = { id: 'user-1', username: 'director', roles: ['Director'], permissions: [viewWorkPermission] };
const maker: CurrentUser = { ...viewer, permissions: [viewWorkPermission, createWorkPermission] };

const alpha: ProjectListItem = {
  id: 'project-1',
  referenceNumber: 'PRJ-2026-000001',
  title: 'Alpha',
  customerName: 'North Press',
  deadline: '2026-10-20T14:00:00Z',
  isUrgent: true,
  assigneeName: 'Ben Assignee',
  assigneeInitials: 'BA',
  assigneeColor: 'violet',
  finishedChildCount: 1,
  unfinishedChildCount: 1,
  cancelledChildCount: 1,
  derivedStatus: 'open',
  settlementState: 'unavailable',
};

function page(items: ProjectListItem[], total = items.length, pageNumber = 1): ProjectListPage {
  return { items, page: pageNumber, pageSize: 20, total };
}

function renderProjects(user: CurrentUser, listProjects: ProjectClient['listProjects'] = vi.fn(async () => page([alpha]))) {
  render(
    <ThemeProvider theme={theme}>
      <MemoryRouter>
        <ProjectsPage user={user} client={{ listProjects }} />
      </MemoryRouter>
    </ThemeProvider>,
  );
  return listProjects;
}

describe('Projects list', () => {
  it('hides the list without view permission and the new action without create permission', () => {
    renderProjects({ ...viewer, permissions: [] });
    expect(screen.getByText('You do not have permission to view projects.')).toBeInTheDocument();
    expect(screen.queryByRole('link', { name: 'New project' })).not.toBeInTheDocument();
  });

  it('searches on the server, pages, and links the title without calling settlement paid', async () => {
    const user = userEvent.setup();
    const listProjects = vi.fn<ProjectClient['listProjects']>(async (search, pageNumber) => page(
      search === 'North' && pageNumber === 2
        ? [{ ...alpha, id: 'project-2', title: 'Beta', referenceNumber: 'PRJ-2026-000002' }]
        : [alpha],
      21,
      pageNumber,
    ));
    renderProjects(maker, listProjects);
    expect(await screen.findByRole('link', { name: 'Alpha' })).toHaveAttribute('href', '/projects/project-1');
    expect(screen.getByText('PRJ-2026-000001')).toBeInTheDocument();
    expect(screen.getByText('North Press')).toBeInTheDocument();
    expect(screen.getByText('1 unfinished, 1 finished, 1 cancelled')).toBeInTheDocument();
    expect(screen.getByText('Payment tracking unavailable')).toBeInTheDocument();
    expect(screen.queryByText(/paid/i)).not.toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'New project' })).toHaveAttribute('href', '/projects/new');

    await user.type(screen.getByRole('textbox', { name: 'Search projects' }), 'North');
    expect(listProjects).toHaveBeenLastCalledWith('North', 1, 20);
    await user.click(screen.getByRole('button', { name: 'Next page' }));
    expect(await screen.findByRole('link', { name: 'Beta' })).toHaveAttribute('href', '/projects/project-2');
    expect(listProjects).toHaveBeenCalledWith('North', 2, 20);
  });
});
