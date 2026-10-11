import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import CssBaseline from '@mui/material/CssBaseline';
import { ThemeProvider } from '@mui/material/styles';
import type { CurrentUser } from '../api/client';
import { AccountMenu } from '../shell/AccountMenu';
import { theme } from '../../theme/theme';
import { suggestInitials } from './initials';
import {
  createEmployeesPermission,
  deactivateEmployeesPermission,
  editEmployeesPermission,
  linkLoginPermission,
  viewEmployeesPermission,
  type Employee,
  type EmployeesClient,
} from './employeesClient';
import { EmployeesPage } from './EmployeesPage';

const aram: Employee = {
  id: 'employee-aram',
  fullName: 'Aram Khachatryan',
  initials: 'AK',
  avatarColor: 'orange',
  isActive: true,
  userId: null,
  username: null,
  userIsActive: null,
};

const director: CurrentUser = {
  id: 'user-director',
  username: 'director',
  roles: ['Director'],
  permissions: [
    viewEmployeesPermission,
    createEmployeesPermission,
    editEmployeesPermission,
    deactivateEmployeesPermission,
    linkLoginPermission,
  ],
};

function client(): EmployeesClient {
  return {
    list: vi.fn(async () => [aram]),
    create: vi.fn(async () => aram),
    update: vi.fn(async () => aram),
    listLoginAccounts: vi.fn(async () => [
      { id: 'user-director', username: 'director', isActive: true, linked: false },
      { id: 'user-taken', username: 'taken', isActive: false, linked: true },
    ]),
  };
}

function renderPage(user: CurrentUser, api: EmployeesClient = client()) {
  render(
    <ThemeProvider theme={theme}>
      <CssBaseline />
      <EmployeesPage user={user} client={api} />
    </ThemeProvider>,
  );
  return api;
}

describe('employees', () => {
  it('suggests initials from the four current names', () => {
    expect(suggestInitials('Aram Khachatryan')).toBe('AK');
    expect(suggestInitials('Samvel Martirosyan')).toBe('SM');
    expect(suggestInitials('Artyom Tsaturyan')).toBe('AT');
    expect(suggestInitials('Suren Gasparyan')).toBe('SG');
  });

  it('lists an employee without an id, position, or email', async () => {
    renderPage(director);

    expect(await screen.findByRole('heading', { name: 'Employees' })).toBeInTheDocument();
    expect(screen.getByText('Manage employees and their optional login accounts.')).toBeInTheDocument();
    expect(screen.getByText('Aram Khachatryan')).toBeInTheDocument();
    expect(screen.getByText('AK')).toBeInTheDocument();
    expect(screen.getByText('No login')).toBeInTheDocument();
    expect(screen.queryByText('employee-aram')).not.toBeInTheDocument();
    expect(screen.queryByRole('columnheader', { name: 'Position' })).not.toBeInTheDocument();
    expect(screen.queryByLabelText(/email/i)).not.toBeInTheDocument();
  });

  it('filters through the client and keeps Close and Cancel reachable', async () => {
    const user = userEvent.setup();
    const api = renderPage(director);
    await screen.findByRole('button', { name: 'Edit Aram Khachatryan' });

    await user.type(screen.getByLabelText('Search employees'), 'Suren');
    await waitFor(() => expect(api.list).toHaveBeenCalledWith({ search: 'Suren', status: 'active' }));

    await user.click(screen.getByRole('button', { name: 'New employee' }));
    expect(await screen.findByRole('heading', { name: 'New employee' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Close' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Cancel' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Create employee' })).toBeInTheDocument();
    await user.type(screen.getByLabelText(/^Full name/), 'Aram Khachatryan');
    expect(screen.getByLabelText(/^Initials/)).toHaveValue('AK');
    await user.clear(screen.getByLabelText(/^Initials/));
    await user.type(screen.getByLabelText(/^Initials/), 'SG');
    await user.type(screen.getByLabelText(/^Full name/), ' updated');
    expect(screen.getByLabelText(/^Initials/)).toHaveValue('SG');

    await user.click(screen.getByRole('button', { name: 'Cancel' }));
    expect(screen.queryByRole('button', { name: 'Create employee' })).not.toBeInTheDocument();
  });

  it('shows both statuses and does not offer taken logins or user administration', async () => {
    const user = userEvent.setup();
    const api = renderPage(director);
    await screen.findByRole('button', { name: 'Edit Aram Khachatryan' });
    await user.click(screen.getByRole('button', { name: 'Edit Aram Khachatryan' }));

    expect(await screen.findByLabelText('Linked login')).toBeInTheDocument();
    expect(screen.getByText(/Changing one status does not change the other/)).toBeInTheDocument();
    await user.click(screen.getByLabelText('Linked login'));
    expect(screen.getByRole('option', { name: 'taken (already linked)' })).toHaveAttribute('aria-disabled', 'true');
    expect(screen.queryByRole('link', { name: /user access/i })).not.toBeInTheDocument();
    expect(api.listLoginAccounts).toHaveBeenCalled();
  });

  it('does not load employees or login accounts without permission', () => {
    const api = client();
    renderPage({ ...director, permissions: [] }, api);

    expect(screen.getByText('You do not have permission to view employees.')).toBeInTheDocument();
    expect(api.list).not.toHaveBeenCalled();
    expect(api.listLoginAccounts).not.toHaveBeenCalled();
  });

  it('uses the linked employee initials in the shell', () => {
    render(
      <ThemeProvider theme={theme}>
        <AccountMenu
          user={{ ...director, employee: { initials: 'AK', avatarColor: 'orange', fullName: 'Aram Khachatryan' } }}
          onLogout={async () => undefined}
          onChangePassword={async () => undefined}
        />
      </ThemeProvider>,
    );

    expect(screen.getByRole('button', { name: 'Signed in as director' })).toHaveTextContent('AK');
  });
});
