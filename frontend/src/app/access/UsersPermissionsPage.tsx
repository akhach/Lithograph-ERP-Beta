import { useEffect, useId, useRef, useState, type FormEvent, type ReactNode } from 'react';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Checkbox from '@mui/material/Checkbox';
import FormControlLabel from '@mui/material/FormControlLabel';
import Switch from '@mui/material/Switch';
import Typography from '@mui/material/Typography';
import { ApiRequestError, failureMessage, fieldError, type CurrentUser } from '../api/client';
import { PasswordField } from '../auth/PasswordField';
import { passwordRuleMessage } from '../auth/passwordRules';
import { LabeledTextField } from '../../shared/form/LabeledTextField';
import { DetailsActionPanel } from '../../shared/panel/DetailsActionPanel';
import { DataTable, type DataColumn } from '../../shared/table/DataTable';
import { ErrorState, LoadingState } from '../../shared/states/AsyncStates';
import { tokens } from '../../theme/tokens';
import {
  accessClient,
  administerRolesPermission,
  administerUsersPermission,
  type AccessChange,
  type AccessClient,
  type AccessPermission,
  type AccessRoleDetail,
  type AccessRoleSummary,
  type AccessUserDetail,
  type AccessUserSummary,
} from './accessClient';

type Catalog = {
  users: AccessUserSummary[] | null;
  roles: AccessRoleSummary[];
  permissions: AccessPermission[];
  changes: AccessChange[];
};

type PanelState =
  | { kind: 'create-user' }
  | { kind: 'edit-user'; user: AccessUserDetail }
  | { kind: 'create-role' }
  | { kind: 'edit-role'; role: AccessRoleDetail; readOnly: boolean };

type UsersPermissionsPageProps = {
  user: CurrentUser;
  client?: AccessClient;
  onAccessChanged?: () => Promise<void>;
};

export function UsersPermissionsPage({ user, client = accessClient, onAccessChanged }: UsersPermissionsPageProps) {
  const canUsers = user.permissions.includes(administerUsersPermission);
  const canRoles = user.permissions.includes(administerRolesPermission);
  const canView = canUsers || canRoles;
  const [catalog, setCatalog] = useState<Catalog | null>(null);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [actionError, setActionError] = useState<string | null>(null);
  const [panel, setPanel] = useState<PanelState | null>(null);
  const [reload, setReload] = useState(0);
  const mounted = useRef(true);

  useEffect(() => {
    mounted.current = true;
    return () => {
      mounted.current = false;
    };
  }, []);

  useEffect(() => {
    if (!canView) {
      return;
    }
    let cancelled = false;
    void Promise.all([
      canUsers ? client.listUsers() : Promise.resolve(null),
      client.listRoles(),
      client.listPermissions(),
      client.listChanges(),
    ]).then(
      ([users, roles, permissions, changes]) => {
        if (!cancelled) {
          setCatalog({ users, roles, permissions, changes });
          setLoadError(null);
        }
      },
      (error: unknown) => {
        if (!cancelled) {
          setLoadError(explain(error));
        }
      },
    );
    return () => {
      cancelled = true;
    };
  }, [canUsers, canView, client, reload]);

  async function refreshAccess() {
    await onAccessChanged?.();
    if (!mounted.current) {
      return;
    }
    setActionError(null);
    setReload((value) => value + 1);
  }

  async function finishWrite() {
    await refreshAccess();
    if (!mounted.current) {
      return;
    }
    setPanel(null);
  }

  async function openUser(id: string) {
    setActionError(null);
    try {
      const detail = await client.getUser(id);
      setPanel({ kind: 'edit-user', user: detail });
    } catch (error) {
      setActionError(explain(error));
    }
  }

  async function openRole(id: string, readOnly: boolean) {
    setActionError(null);
    try {
      const detail = await client.getRole(id);
      setPanel({ kind: 'edit-role', role: detail, readOnly });
    } catch (error) {
      setActionError(explain(error));
    }
  }

  return (
    <Box sx={{ pt: 2 }}>
      {!canView ? (
        <Typography sx={{ mt: 2, fontSize: tokens.size.body }}>
          You do not have permission to administer users or roles.
        </Typography>
      ) : null}
      {actionError ? (
        <Box sx={{ mt: 2 }}>
          <ErrorState title="The change was not saved" detail={actionError} />
        </Box>
      ) : null}
      {canView && loadError ? (
        <Box sx={{ mt: 2 }}>
          <ErrorState
            title="Users and roles could not be loaded"
            detail={loadError}
            onRetry={() => {
              setLoadError(null);
              setReload((value) => value + 1);
            }}
          />
        </Box>
      ) : null}
      {canView && !catalog && !loadError ? <LoadingState label="Loading users and roles" /> : null}
      {catalog ? (
        <Box
          sx={{
            mt: 2,
            display: 'grid',
            gap: 2,
            alignItems: 'start',
            gridTemplateColumns: panel ? { xs: '1fr', lg: 'minmax(0, 1fr) 400px' } : '1fr',
          }}
        >
          <Box sx={{ display: 'grid', gap: 3 }}>
            {canUsers && catalog.users ? (
              <section>
                <SectionHeading
                  title="Users"
                  detail="Username and password accounts. Email is not collected, and permissions do not come from a job title."
                  action={
                    <Button
                      onClick={() => {
                        setActionError(null);
                        setPanel({ kind: 'create-user' });
                      }}
                    >
                      New user
                    </Button>
                  }
                />
                <DataTable
                  columns={userColumns(openUser)}
                  rows={catalog.users}
                  getRowKey={(row) => row.id}
                  emptyTitle="No users yet."
                />
              </section>
            ) : null}
            <section>
              <SectionHeading
                title="Reusable roles"
                detail="Roles are reusable sets of permissions. They are not job titles and they are not employee records."
                action={
                  canRoles ? (
                    <Button
                      onClick={() => {
                        setActionError(null);
                        setPanel({ kind: 'create-role' });
                      }}
                    >
                      New role
                    </Button>
                  ) : undefined
                }
              />
              <DataTable
                columns={roleColumns((id) => openRole(id, !canRoles), canRoles)}
                rows={catalog.roles}
                getRowKey={(row) => row.id}
                emptyTitle="No roles yet."
              />
            </section>
            <section>
              <SectionHeading
                title="Access changes"
                detail="Who changed access, when, and which assignments changed. Passwords are not recorded."
              />
              <DataTable
                columns={changeColumns(catalog.permissions)}
                rows={catalog.changes}
                getRowKey={(row) => row.id}
                emptyTitle="No access changes yet."
              />
            </section>
          </Box>
          {panel ? (
            <Box sx={{ position: { lg: 'sticky' }, top: 76, maxHeight: { lg: 'calc(100vh - 92px)' }, overflow: 'auto' }}>
              {panel.kind === 'create-user' || panel.kind === 'edit-user' ? (
                <UserEditor
                  key={panel.kind === 'edit-user' ? panel.user.id : 'new-user'}
                  user={panel.kind === 'edit-user' ? panel.user : null}
                  roles={catalog.roles}
                  permissions={catalog.permissions}
                  currentUserId={user.id}
                  client={client}
                  onClose={() => setPanel(null)}
                  onChanged={finishWrite}
                  onReset={refreshAccess}
                />
              ) : (
                <RoleEditor
                  key={panel.kind === 'edit-role' ? panel.role.id : 'new-role'}
                  role={panel.kind === 'edit-role' ? panel.role : null}
                  readOnly={panel.kind === 'edit-role' ? panel.readOnly : false}
                  permissions={catalog.permissions}
                  client={client}
                  onClose={() => setPanel(null)}
                  onChanged={finishWrite}
                />
              )}
            </Box>
          ) : null}
        </Box>
      ) : null}
    </Box>
  );
}

function SectionHeading({ title, detail, action }: { title: string; detail: string; action?: ReactNode }) {
  return (
    <Box sx={{ display: 'flex', alignItems: 'flex-start', justifyContent: 'space-between', gap: 2, mb: 1 }}>
      <Box>
        <Typography component="h2" sx={{ fontSize: 16, fontWeight: 700 }}>
          {title}
        </Typography>
        <Typography sx={{ fontSize: tokens.size.body, color: 'text.secondary' }}>{detail}</Typography>
      </Box>
      {action}
    </Box>
  );
}

function userColumns(openUser: (id: string) => void): DataColumn<AccessUserSummary>[] {
  return [
    { id: 'username', header: 'Username', render: (row) => row.username },
    { id: 'roles', header: 'Roles', render: (row) => (row.roles.length === 0 ? 'None' : row.roles.join(', ')) },
    { id: 'status', header: 'Status', render: (row) => (row.isActive ? 'Active' : 'Inactive') },
    {
      id: 'actions',
      header: 'Actions',
      render: (row) => (
        <Button variant="outlined" onClick={() => openUser(row.id)}>
          {`Edit ${row.username}`}
        </Button>
      ),
    },
  ];
}

function roleColumns(openRole: (id: string) => void, canEdit: boolean): DataColumn<AccessRoleSummary>[] {
  return [
    {
      id: 'name',
      header: 'Role',
      render: (row) => (row.isSystem ? `${row.name} (system)` : row.name),
    },
    { id: 'description', header: 'Description', render: (row) => row.description ?? 'No description' },
    {
      id: 'users',
      header: 'Assigned',
      render: (row) => (row.userCount === 1 ? '1 user' : `${row.userCount} users`),
    },
    {
      id: 'actions',
      header: 'Actions',
      render: (row) => (
        <Button variant="outlined" onClick={() => openRole(row.id)}>
          {canEdit ? `Edit ${row.name}` : `View ${row.name}`}
        </Button>
      ),
    },
  ];
}

function changeColumns(permissions: AccessPermission[]): DataColumn<AccessChange>[] {
  return [
    { id: 'when', header: 'When', render: (row) => formatWhen(row.occurredAt) },
    { id: 'actor', header: 'Actor', render: (row) => row.actorUsername ?? 'System' },
    { id: 'subject', header: 'Subject', render: (row) => subjectLabel(row) },
    { id: 'summary', header: 'Change', render: (row) => readableSummary(row.summary, permissions) },
  ];
}

function subjectLabel(row: AccessChange): string {
  const kind = row.subjectType === 'user' ? 'User' : row.subjectType === 'role' ? 'Role' : 'Record';
  return row.subjectName ? `${kind} ${row.subjectName}` : kind;
}

function readableSummary(summary: string, permissions: AccessPermission[]): string {
  const codes = permissions.map((permission) => permission.code).sort((left, right) => right.length - left.length);
  return codes.reduce((text, code) => {
    const name = permissions.find((permission) => permission.code === code)?.name;
    return name ? text.replaceAll(code, name) : text;
  }, summary);
}

function UserEditor({
  user,
  roles,
  permissions,
  currentUserId,
  client,
  onClose,
  onChanged,
  onReset,
}: {
  user: AccessUserDetail | null;
  roles: AccessRoleSummary[];
  permissions: AccessPermission[];
  currentUserId: string;
  client: AccessClient;
  onClose: () => void;
  onChanged: () => Promise<void>;
  onReset: () => Promise<void>;
}) {
  const usernameId = useId();
  const [username, setUsername] = useState(user?.username ?? '');
  const [isActive, setIsActive] = useState(user?.isActive ?? true);
  const [roleIds, setRoleIds] = useState<string[]>(user?.roles.map((role) => role.id) ?? []);
  const [password, setPassword] = useState('');
  const [confirm, setConfirm] = useState('');
  const [resetPassword, setResetPassword] = useState('');
  const [resetConfirm, setResetConfirm] = useState('');
  const [usernameError, setUsernameError] = useState<string>();
  const [passwordError, setPasswordError] = useState<string>();
  const [confirmError, setConfirmError] = useState<string>();
  const [resetError, setResetError] = useState<string>();
  const [resetNotice, setResetNotice] = useState<string>();
  const [formError, setFormError] = useState<string>();
  const [busy, setBusy] = useState(false);
  const submitting = useRef(false);
  const names = new Map(permissions.map((permission) => [permission.code, permission.name]));

  async function save(event: FormEvent) {
    event.preventDefault();
    if (submitting.current) {
      return;
    }
    const nextUsername = username.trim().length === 0 ? 'Enter a username.' : undefined;
    const nextPassword = user ? undefined : (passwordRuleMessage(password) ?? undefined);
    const nextConfirm = !user && password !== confirm ? 'Enter the same password again.' : undefined;
    setUsernameError(nextUsername);
    setPasswordError(nextPassword);
    setConfirmError(nextConfirm);
    setFormError(undefined);
    if (nextUsername || nextPassword || nextConfirm) {
      return;
    }

    submitting.current = true;
    setBusy(true);
    try {
      if (user) {
        await client.updateUser(user.id, { username: username.trim(), isActive, roleIds });
      } else {
        await client.createUser({ username: username.trim(), password, isActive, roleIds });
      }
      setPassword('');
      setConfirm('');
      await onChanged();
    } catch (error) {
      setUsernameError(fieldError(error, 'username') ?? (error instanceof ApiRequestError && error.code === 'USERNAME_TAKEN' ? error.message : undefined));
      if (!fieldError(error, 'username') && !(error instanceof ApiRequestError && error.code === 'USERNAME_TAKEN')) {
        setFormError(explain(error));
      }
    } finally {
      submitting.current = false;
      setBusy(false);
    }
  }

  async function reset(event: FormEvent) {
    event.preventDefault();
    if (!user || submitting.current) {
      return;
    }
    const nextPassword = passwordRuleMessage(resetPassword) ?? undefined;
    const nextConfirm = resetPassword !== resetConfirm ? 'Enter the same password again.' : undefined;
    setResetError(nextPassword ?? nextConfirm);
    setResetNotice(undefined);
    if (nextPassword || nextConfirm) {
      return;
    }

    submitting.current = true;
    setBusy(true);
    try {
      await client.resetPassword(user.id, resetPassword);
      setResetPassword('');
      setResetConfirm('');
      setResetNotice(
        user.id === currentUserId
          ? 'Password reset. Every session was signed out, including this one.'
          : 'Password reset. Every session for this user was signed out.',
      );
      await onReset();
    } catch (error) {
      setResetError(fieldError(error, 'password') ?? explain(error));
    } finally {
      submitting.current = false;
      setBusy(false);
    }
  }

  return (
    <DetailsActionPanel title={user ? 'User access' : 'New user'} actions={<Button variant="text" onClick={onClose}>Close</Button>}>
      <Box component="form" onSubmit={(event) => void save(event)} noValidate sx={{ display: 'grid', gap: 1.5 }}>
        <LabeledTextField
          id={usernameId}
          label="Username"
          value={username}
          onChange={setUsername}
          error={usernameError}
          required
          autoComplete="off"
          disabled={busy}
        />
        {!user ? (
          <>
            <PasswordField
              id={`${usernameId}-password`}
              label="Password"
              value={password}
              onChange={setPassword}
              error={passwordError}
              autoComplete="new-password"
              disabled={busy}
            />
            <PasswordField
              id={`${usernameId}-confirm`}
              label="Confirm password"
              value={confirm}
              onChange={setConfirm}
              error={confirmError}
              autoComplete="new-password"
              disabled={busy}
            />
          </>
        ) : null}
        <FormControlLabel
          control={<Switch checked={isActive} onChange={(event) => setIsActive(event.target.checked)} disabled={busy} />}
          label="Active"
        />
        <Typography sx={{ fontSize: tokens.size.body, color: 'text.secondary' }}>
          Deactivating an account signs that user out of every session.
        </Typography>
        <Typography component="h3" sx={{ fontSize: tokens.size.body, fontWeight: 700 }}>
          Roles
        </Typography>
        {roles.length === 0 ? <Typography sx={{ fontSize: tokens.size.body }}>No roles are available.</Typography> : null}
        {roles.map((role) => (
          <FormControlLabel
            key={role.id}
            control={
              <Checkbox
                checked={roleIds.includes(role.id)}
                onChange={() => setRoleIds((current) => toggleId(current, role.id))}
                disabled={busy}
              />
            }
            label={role.isSystem ? `${role.name} (system)` : role.name}
          />
        ))}
        {formError ? (
          <Typography role="alert" sx={{ fontSize: tokens.size.body }}>
            {formError}
          </Typography>
        ) : null}
        <Box sx={{ display: 'flex', justifyContent: 'flex-end', gap: 1 }}>
          <Button variant="outlined" type="button" onClick={onClose} disabled={busy}>
            Cancel
          </Button>
          <Button type="submit" disabled={busy}>
            {user ? 'Save user' : 'Create user'}
          </Button>
        </Box>
      </Box>
      {user ? (
        <Box sx={{ mt: 2, pt: 2, borderTop: 1, borderColor: 'divider' }}>
          <Typography component="h3" sx={{ fontSize: tokens.size.body, fontWeight: 700 }}>
            Effective permissions
          </Typography>
          <Typography sx={{ fontSize: tokens.size.body, color: 'text.secondary' }}>
            Read-only. These come from the assigned roles.
          </Typography>
          {user.effectivePermissions.length === 0 ? (
            <Typography sx={{ mt: 1, fontSize: tokens.size.body }}>No permissions.</Typography>
          ) : (
            <Box component="ul" sx={{ my: 1, pl: 2.5 }}>
              {user.effectivePermissions.map((code) => (
                <Typography component="li" key={code} sx={{ fontSize: tokens.size.body }}>
                  {names.get(code) ?? code}
                </Typography>
              ))}
            </Box>
          )}
        </Box>
      ) : null}
      {user ? (
        <Box component="form" onSubmit={(event) => void reset(event)} noValidate sx={{ mt: 2, pt: 2, borderTop: 1, borderColor: 'divider', display: 'grid', gap: 1.5 }}>
          <Typography component="h3" sx={{ fontSize: tokens.size.body, fontWeight: 700 }}>
            Administrator password reset
          </Typography>
          <Typography sx={{ fontSize: tokens.size.body, color: 'text.secondary' }}>
            This replaces the password and signs the user out of every session. It is separate from Change password in the account menu, which is how someone changes their own password.
          </Typography>
          <PasswordField
            id={`${usernameId}-reset`}
            label="New password"
            value={resetPassword}
            onChange={setResetPassword}
            error={resetError}
            autoComplete="new-password"
            disabled={busy}
          />
          <PasswordField
            id={`${usernameId}-reset-confirm`}
            label="Confirm new password"
            value={resetConfirm}
            onChange={setResetConfirm}
            autoComplete="new-password"
            disabled={busy}
          />
          {resetNotice ? (
            <Typography role="status" sx={{ fontSize: tokens.size.body }}>
              {resetNotice}
            </Typography>
          ) : null}
          <Box sx={{ display: 'flex', justifyContent: 'flex-end' }}>
            <Button type="submit" disabled={busy}>
              Reset password
            </Button>
          </Box>
        </Box>
      ) : null}
    </DetailsActionPanel>
  );
}

function RoleEditor({
  role,
  readOnly,
  permissions,
  client,
  onClose,
  onChanged,
}: {
  role: AccessRoleDetail | null;
  readOnly: boolean;
  permissions: AccessPermission[];
  client: AccessClient;
  onClose: () => void;
  onChanged: () => Promise<void>;
}) {
  const nameId = useId();
  const locked = readOnly || Boolean(role?.isSystem);
  const [name, setName] = useState(role?.name ?? '');
  const [description, setDescription] = useState(role?.description ?? '');
  const [permissionIds, setPermissionIds] = useState<string[]>(
    role?.isSystem ? permissions.map((permission) => permission.id) : (role?.permissionIds ?? []),
  );
  const [nameError, setNameError] = useState<string>();
  const [formError, setFormError] = useState<string>();
  const [busy, setBusy] = useState(false);
  const submitting = useRef(false);
  const groups = groupPermissions(permissions);

  async function save(event: FormEvent) {
    event.preventDefault();
    if (readOnly || submitting.current) {
      return;
    }
    const nextName = name.trim().length === 0 ? 'Enter a role name.' : undefined;
    setNameError(nextName);
    setFormError(undefined);
    if (nextName) {
      return;
    }

    submitting.current = true;
    setBusy(true);
    try {
      const body = {
        name: name.trim(),
        description: description.trim().length === 0 ? null : description.trim(),
        permissionIds: role?.isSystem ? permissions.map((permission) => permission.id) : permissionIds,
      };
      if (role) {
        await client.updateRole(role.id, body);
      } else {
        await client.createRole(body);
      }
      await onChanged();
    } catch (error) {
      setNameError(fieldError(error, 'name') ?? (error instanceof ApiRequestError && error.code === 'ROLE_NAME_TAKEN' ? error.message : undefined));
      const named = fieldError(error, 'name') ?? (error instanceof ApiRequestError && error.code === 'ROLE_NAME_TAKEN' ? error.message : undefined);
      if (!named) {
        setFormError(explain(error));
      }
    } finally {
      submitting.current = false;
      setBusy(false);
    }
  }

  async function remove() {
    if (!role || role.isSystem || role.userCount > 0 || submitting.current) {
      return;
    }
    submitting.current = true;
    setBusy(true);
    setFormError(undefined);
    try {
      await client.deleteRole(role.id);
      await onChanged();
    } catch (error) {
      setFormError(explain(error));
    } finally {
      submitting.current = false;
      setBusy(false);
    }
  }

  return (
    <DetailsActionPanel
      title={role ? (readOnly ? role.name : 'Edit role') : 'New role'}
      actions={<Button variant="text" onClick={onClose}>Close</Button>}
    >
      <Box component="form" onSubmit={(event) => void save(event)} noValidate sx={{ display: 'grid', gap: 1.5 }}>
        <LabeledTextField
          id={nameId}
          label="Role name"
          value={name}
          onChange={setName}
          error={nameError}
          required
          disabled={busy || locked}
          autoComplete="off"
        />
        <LabeledTextField
          id={`${nameId}-description`}
          label="Description"
          value={description}
          onChange={setDescription}
          disabled={busy || readOnly}
          autoComplete="off"
        />
        {role?.isSystem ? (
          <Typography sx={{ fontSize: tokens.size.body }}>
            The Director role cannot be renamed, deleted, or lose a permission. It keeps full access.
          </Typography>
        ) : null}
        <Typography component="h3" sx={{ fontSize: tokens.size.body, fontWeight: 700 }}>
          Permissions
        </Typography>
        {groups.map(([module, items]) => (
          <Box key={module}>
            <Typography sx={{ fontSize: tokens.size.body, fontWeight: 700 }}>{moduleLabel(module)}</Typography>
            {items.map((permission) => (
              <FormControlLabel
                key={permission.id}
                control={
                  <Checkbox
                    checked={permissionIds.includes(permission.id)}
                    onChange={() => setPermissionIds((current) => toggleId(current, permission.id))}
                    disabled={busy || locked}
                  />
                }
                label={permission.enforced ? permission.name : `${permission.name}. ${permission.description ?? 'Not used by a screen yet.'}`}
              />
            ))}
          </Box>
        ))}
        {role && !role.isSystem && role.userCount > 0 ? (
          <Typography sx={{ fontSize: tokens.size.body }}>
            {`This role is assigned to ${role.userCount === 1 ? '1 user' : `${role.userCount} users`}. Remove it from those users before deleting it. Their access is not removed automatically.`}
          </Typography>
        ) : null}
        {formError ? (
          <Typography role="alert" sx={{ fontSize: tokens.size.body }}>
            {formError}
          </Typography>
        ) : null}
        <Box sx={{ display: 'flex', justifyContent: 'flex-end', gap: 1, flexWrap: 'wrap' }}>
          {role && !role.isSystem && role.userCount === 0 && !readOnly ? (
            <Button variant="outlined" type="button" onClick={() => void remove()} disabled={busy}>
              Delete role
            </Button>
          ) : null}
          <Button variant="outlined" type="button" onClick={onClose} disabled={busy}>
            Cancel
          </Button>
          {readOnly ? null : (
            <Button type="submit" disabled={busy}>
              {role ? 'Save role' : 'Create role'}
            </Button>
          )}
        </Box>
      </Box>
    </DetailsActionPanel>
  );
}

function toggleId(current: string[], id: string): string[] {
  return current.includes(id) ? current.filter((item) => item !== id) : [...current, id];
}

function groupPermissions(permissions: AccessPermission[]): [string, AccessPermission[]][] {
  const groups = new Map<string, AccessPermission[]>();
  for (const permission of permissions) {
    const items = groups.get(permission.module) ?? [];
    items.push(permission);
    groups.set(permission.module, items);
  }
  return [...groups.entries()];
}

function moduleLabel(module: string): string {
  return module.length === 0 ? module : module.charAt(0).toUpperCase() + module.slice(1);
}

function formatWhen(value: string): string {
  const date = new Date(value);
  if (Number.isNaN(date.getTime())) {
    return value;
  }
  return new Intl.DateTimeFormat(undefined, { dateStyle: 'medium', timeStyle: 'short' }).format(date);
}

function explain(error: unknown): string {
  if (error instanceof ApiRequestError && error.code === 'PRIVILEGE_ESCALATION') {
    return error.message;
  }
  return failureMessage(error);
}
