import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import CssBaseline from '@mui/material/CssBaseline';
import { ThemeProvider } from '@mui/material/styles';
import type { CurrentUser } from '../api/client';
import { theme } from '../../theme/theme';
import {
  administerRolesPermission,
  administerUsersPermission,
  type AccessClient,
  type AccessPermission,
  type AccessRoleDetail,
  type AccessRoleSummary,
  type AccessUserDetail,
  type AccessUserSummary,
} from './accessClient';
import { UsersPermissionsPage } from './UsersPermissionsPage';

const selling: AccessPermission = {
  id: 'perm-selling',
  code: 'sales.view_selling_price',
  name: 'View selling prices',
  module: 'sales',
  sensitivityClass: 'selling_price',
  enforced: false,
  description: 'Not used by a screen yet.',
};

const usersPermission: AccessPermission = {
  id: 'perm-users',
  code: administerUsersPermission,
  name: 'Administer users',
  module: 'access',
  sensitivityClass: null,
  enforced: true,
  description: 'Create accounts, assign roles, activate or deactivate, and reset passwords.',
};

const directorRole: AccessRoleSummary = {
  id: 'role-director',
  name: 'Director',
  description: 'Full access',
  isSystem: true,
  userCount: 1,
};

const clerkRole: AccessRoleSummary = {
  id: 'role-clerk',
  name: 'Clerk',
  description: 'Limited access',
  isSystem: false,
  userCount: 1,
};

const clerk: AccessUserSummary = {
  id: 'user-clerk',
  username: 'clerk',
  isActive: true,
  roles: ['Clerk'],
};

const clerkDetail: AccessUserDetail = {
  id: 'user-clerk',
  username: 'clerk',
  isActive: true,
  roles: [{ id: clerkRole.id, name: 'Clerk', isSystem: false }],
  effectivePermissions: [selling.code],
};

const directorDetail: AccessUserDetail = {
  id: 'user-director',
  username: 'director',
  isActive: true,
  roles: [{ id: directorRole.id, name: 'Director', isSystem: true }],
  effectivePermissions: [administerUsersPermission, administerRolesPermission],
};

const admin: CurrentUser = {
  id: 'user-director',
  username: 'director',
  roles: ['Director'],
  permissions: [administerUsersPermission, administerRolesPermission],
};

function roleDetail(role: AccessRoleSummary): AccessRoleDetail {
  return {
    ...role,
    permissionIds: role.isSystem ? [selling.id, usersPermission.id] : [selling.id],
  };
}

function client(): AccessClient {
  return {
    listUsers: vi.fn(async () => [clerk, { id: directorDetail.id, username: 'director', isActive: true, roles: ['Director'] }]),
    getUser: vi.fn(async (id: string) => (id === directorDetail.id ? directorDetail : clerkDetail)),
    createUser: vi.fn(async () => clerkDetail),
    updateUser: vi.fn(async () => clerkDetail),
    resetPassword: vi.fn(async () => undefined),
    listRoles: vi.fn(async () => [directorRole, clerkRole]),
    getRole: vi.fn(async (id: string) => roleDetail(id === directorRole.id ? directorRole : clerkRole)),
    createRole: vi.fn(async () => roleDetail(clerkRole)),
    updateRole: vi.fn(async () => roleDetail(clerkRole)),
    deleteRole: vi.fn(async () => undefined),
    listPermissions: vi.fn(async () => [usersPermission, selling]),
    listChanges: vi.fn(async () => []),
  };
}

function renderPage(user: CurrentUser, api: AccessClient = client()) {
  render(
    <ThemeProvider theme={theme}>
      <CssBaseline />
      <UsersPermissionsPage user={user} client={api} />
    </ThemeProvider>,
  );
  return api;
}

describe('users and permissions', () => {
  it('lists users and roles without employee or email fields', async () => {
    renderPage(admin);

    expect(await screen.findByRole('heading', { name: 'Users' })).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'Reusable roles' })).toBeInTheDocument();
    expect(screen.getByText('clerk')).toBeInTheDocument();
    expect(screen.getAllByText('Clerk').length).toBeGreaterThan(0);
    expect(screen.queryByRole('columnheader', { name: 'Employee' })).not.toBeInTheDocument();
    expect(screen.queryByLabelText(/email/i)).not.toBeInTheDocument();
    expect(screen.queryByLabelText(/linked employee/i)).not.toBeInTheDocument();
  });

  it('gives the new-user panel Close and Cancel', async () => {
    const user = userEvent.setup();
    renderPage(admin);
    await screen.findByRole('heading', { name: 'Users' });

    await user.click(screen.getByRole('button', { name: 'New user' }));
    expect(screen.getByRole('button', { name: 'Close' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Cancel' })).toBeInTheDocument();
    expect(screen.queryByLabelText(/email/i)).not.toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'Cancel' }));
    expect(screen.queryByRole('button', { name: 'Create user' })).not.toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'New user' }));
    await user.click(screen.getByRole('button', { name: 'Close' }));
    expect(screen.queryByRole('heading', { name: 'New user' })).not.toBeInTheDocument();
  });

  it('shows effective permissions as read-only and separates administrator reset', async () => {
    const user = userEvent.setup();
    const api = renderPage(admin);
    await screen.findByRole('button', { name: 'Edit clerk' });
    await user.click(screen.getByRole('button', { name: 'Edit clerk' }));

    expect(await screen.findByRole('heading', { name: 'Effective permissions' })).toBeInTheDocument();
    expect(screen.getByText('View selling prices')).toBeInTheDocument();
    expect(screen.queryByRole('checkbox', { name: /View selling prices/ })).not.toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'Administrator password reset' })).toBeInTheDocument();
    expect(screen.getByText(/account menu/)).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Change password' })).not.toBeInTheDocument();
    expect(screen.queryByLabelText(/^Current password/)).not.toBeInTheDocument();

    await user.type(screen.getByLabelText(/^New password/), 'Test-Clerk-2');
    await user.type(screen.getByLabelText(/^Confirm new password/), 'Test-Clerk-2');
    await user.click(screen.getByRole('button', { name: 'Reset password' }));

    expect(await screen.findByText('Password reset. Every session for this user was signed out.')).toBeInTheDocument();
    expect(api.resetPassword).toHaveBeenCalledWith('user-clerk', 'Test-Clerk-2');
  });

  it('refuses to delete an assigned role and protects Director', async () => {
    const user = userEvent.setup();
    renderPage(admin);
    await screen.findByRole('button', { name: 'Edit Clerk' });

    await user.click(screen.getByRole('button', { name: 'Edit Clerk' }));
    expect(await screen.findByText(/not removed automatically/)).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Delete role' })).not.toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'Close' }));
    await user.click(screen.getByRole('button', { name: 'Edit Director' }));
    expect(await screen.findByText(/cannot be renamed, deleted, or lose a permission/)).toBeInTheDocument();
    expect(screen.getByLabelText(/^Role name/)).toBeDisabled();
    expect(screen.queryByRole('button', { name: 'Delete role' })).not.toBeInTheDocument();
    expect(screen.getByRole('checkbox', { name: /Not used by a screen yet/ })).toBeDisabled();
  });

  it('names the history subject and replaces a known permission code', async () => {
    const api = client();
    api.listChanges = vi.fn(async () => [
      {
        id: 'change-1',
        occurredAt: '2026-10-10T18:00:00Z',
        actorUsername: 'director',
        subjectType: 'user',
        subjectId: 'user-clerk',
        subjectName: 'clerk',
        action: 'user.created',
        summary: 'Created user clerk. Permissions: sales.view_selling_price.',
      },
      {
        id: 'change-2',
        occurredAt: '2026-10-10T18:05:00Z',
        actorUsername: 'director',
        subjectType: 'role',
        subjectId: 'role-gone',
        subjectName: null,
        action: 'role.deleted',
        summary: 'Deleted unassigned role Former.',
      },
    ]);
    renderPage(admin, api);

    expect(await screen.findByRole('cell', { name: 'User clerk' })).toBeInTheDocument();
    expect(screen.getByText('Created user clerk. Permissions: View selling prices.')).toBeInTheDocument();
    expect(screen.getByRole('cell', { name: 'Role' })).toBeInTheDocument();
    expect(screen.getByText('Deleted unassigned role Former.')).toBeInTheDocument();
    expect(screen.queryByText(/sales\.view_selling_price/)).not.toBeInTheDocument();
  });

  it('does not call the administration API without permission', () => {
    const api = client();
    renderPage({ ...admin, permissions: [] }, api);

    expect(screen.getByText('You do not have permission to administer users or roles.')).toBeInTheDocument();
    expect(api.listUsers).not.toHaveBeenCalled();
    expect(api.listRoles).not.toHaveBeenCalled();
  });

  it('creates a username and password account', async () => {
    const user = userEvent.setup();
    const api = renderPage(admin);
    await screen.findByRole('button', { name: 'New user' });
    await user.click(screen.getByRole('button', { name: 'New user' }));
    await user.type(screen.getByLabelText(/^Username/), 'newclerk');
    await user.type(screen.getByLabelText(/^Password/), 'Test-Clerk-1');
    await user.type(screen.getByLabelText(/^Confirm password/), 'Test-Clerk-1');
    const panel = screen.getByRole('region', { name: 'New user' });
    await user.click(within(panel).getByRole('checkbox', { name: 'Clerk' }));
    await user.click(screen.getByRole('button', { name: 'Create user' }));

    await waitFor(() => expect(api.createUser).toHaveBeenCalledWith({
      username: 'newclerk',
      password: 'Test-Clerk-1',
      isActive: true,
      roleIds: ['role-clerk'],
    }));
  });
});
