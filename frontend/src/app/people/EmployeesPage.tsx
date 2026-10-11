import { useEffect, useId, useState, type FormEvent } from 'react';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import FormControlLabel from '@mui/material/FormControlLabel';
import MenuItem from '@mui/material/MenuItem';
import Switch from '@mui/material/Switch';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import { fieldError, failureMessage, type CurrentUser } from '../api/client';
import { LabeledTextField } from '../../shared/form/LabeledTextField';
import { DetailsActionPanel } from '../../shared/panel/DetailsActionPanel';
import { DataTable, type DataColumn } from '../../shared/table/DataTable';
import { ErrorState, LoadingState } from '../../shared/states/AsyncStates';
import { InitialsAvatar } from '../../shared/avatar/InitialsAvatar';
import { tokens } from '../../theme/tokens';
import { avatarColor, avatarColorChoices } from './avatarColors';
import {
  createEmployeesPermission,
  deactivateEmployeesPermission,
  editEmployeesPermission,
  employeesClient,
  linkLoginPermission,
  viewEmployeesPermission,
  type Employee,
  type EmployeeQuery,
  type EmployeesClient,
  type EmployeeWrite,
  type LoginAccountChoice,
} from './employeesClient';
import { suggestInitials } from './initials';

type EmployeesPageProps = {
  user: CurrentUser;
  client?: EmployeesClient;
  onAccessChanged?: () => Promise<void>;
};

export function EmployeesPage({ user, client = employeesClient, onAccessChanged }: EmployeesPageProps) {
  const canView = user.permissions.includes(viewEmployeesPermission);
  const canCreate = user.permissions.includes(createEmployeesPermission);
  const canEdit = user.permissions.includes(editEmployeesPermission);
  const canDeactivate = user.permissions.includes(deactivateEmployeesPermission);
  const canLink = user.permissions.includes(linkLoginPermission);
  const [query, setQuery] = useState<EmployeeQuery>({ search: '', status: 'active' });
  const [employees, setEmployees] = useState<Employee[] | null>(null);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [actionError, setActionError] = useState<string | null>(null);
  const [panel, setPanel] = useState<Employee | 'new' | null>(null);
  const [reload, setReload] = useState(0);

  useEffect(() => {
    if (!canView) {
      return;
    }
    let cancelled = false;
    void client.list(query).then(
      (rows) => {
        if (!cancelled) {
          setEmployees(rows);
          setLoadError(null);
        }
      },
      (error: unknown) => {
        if (!cancelled) {
          setLoadError(failureMessage(error));
        }
      },
    );
    return () => {
      cancelled = true;
    };
  }, [canView, client, query, reload]);

  if (!canView) {
    return (
      <Typography sx={{ mt: 2, fontSize: tokens.size.body }}>
        You do not have permission to view employees.
      </Typography>
    );
  }

  const emptyTitle = query.search.trim().length === 0 && query.status === 'all'
    ? 'No employees yet.'
    : query.status === 'active' && query.search.trim().length === 0
      ? 'No active employees.'
      : 'No employees match.';

  return (
    <Box sx={{ pt: 2 }}>
      <Box sx={{ display: 'flex', alignItems: 'flex-start', justifyContent: 'space-between', gap: 2, mb: 1 }}>
        <Box>
          <Typography component="h2" sx={{ fontSize: 16, fontWeight: 700 }}>
            Employees
          </Typography>
          <Typography sx={{ fontSize: tokens.size.body, color: 'text.secondary' }}>
            Manage employees and their optional login accounts.
          </Typography>
        </Box>
        {canCreate ? (
          <Button variant="contained" onClick={() => { setActionError(null); setPanel('new'); }}>
            New employee
          </Button>
        ) : null}
      </Box>
      <Box sx={{ display: 'flex', flexWrap: 'wrap', gap: 1.5, mb: 2 }}>
        <TextField
          label="Search employees"
          value={query.search}
          onChange={(event) => setQuery((current) => ({ ...current, search: event.target.value }))}
          size="small"
          sx={{ minWidth: 240, flex: '1 1 240px' }}
        />
        <TextField
          select
          label="Status"
          value={query.status}
          onChange={(event) => setQuery((current) => ({ ...current, status: event.target.value as EmployeeQuery['status'] }))}
          size="small"
          sx={{ minWidth: 160 }}
        >
          <MenuItem value="active">Active</MenuItem>
          <MenuItem value="inactive">Inactive</MenuItem>
          <MenuItem value="all">All</MenuItem>
        </TextField>
      </Box>
      {actionError ? <ErrorState title="The employee could not be opened." detail={actionError} /> : null}
      {loadError ? (
        <ErrorState title="Employees could not be loaded." detail={loadError} onRetry={() => setReload((value) => value + 1)} />
      ) : employees === null ? (
        <LoadingState label="Loading employees" />
      ) : (
        <Box sx={{ display: 'grid', gridTemplateColumns: { lg: panel ? 'minmax(0, 1fr) 360px' : '1fr' }, gap: 2, alignItems: 'start' }}>
          <DataTable
            columns={employeeColumns((employee) => {
              setActionError(null);
              setPanel(employee);
            })}
            rows={employees}
            getRowKey={(row) => row.id}
            emptyTitle={emptyTitle}
          />
          {panel ? (
            <Box sx={{ position: { lg: 'sticky' }, top: 76, maxHeight: { lg: 'calc(100vh - 92px)' }, overflow: 'auto' }}>
              <EmployeeEditor
                key={panel === 'new' ? 'new' : panel.id}
                employee={panel === 'new' ? null : panel}
                canEdit={canEdit || panel === 'new'}
                canDeactivate={canDeactivate || panel === 'new'}
                canLink={canLink}
                canSave={panel === 'new' ? canCreate : canEdit || canDeactivate || canLink}
                client={client}
                onClose={() => setPanel(null)}
                onSaved={async () => {
                  setPanel(null);
                  setReload((value) => value + 1);
                  await onAccessChanged?.();
                }}
              />
            </Box>
          ) : null}
        </Box>
      )}
    </Box>
  );
}

function employeeColumns(open: (employee: Employee) => void): DataColumn<Employee>[] {
  return [
    {
      id: 'employee',
      header: 'Employee',
      render: (row) => (
        <Box sx={{ display: 'flex', alignItems: 'center', gap: 1 }}>
          <InitialsAvatar initials={row.initials} color={avatarColor(row.avatarColor)} label={row.fullName} />
          <span>{row.fullName}</span>
        </Box>
      ),
    },
    { id: 'login', header: 'Login', render: (row) => row.username ?? 'None' },
    { id: 'employeeStatus', header: 'Employee status', render: (row) => (row.isActive ? 'Active' : 'Inactive') },
    {
      id: 'loginStatus',
      header: 'Login status',
      render: (row) => (row.username === null ? 'No login' : row.userIsActive ? 'Active' : 'Inactive'),
    },
    {
      id: 'actions',
      header: 'Actions',
      render: (row) => (
        <Button variant="outlined" onClick={() => open(row)}>
          {`Edit ${row.fullName}`}
        </Button>
      ),
    },
  ];
}

function EmployeeEditor({
  employee,
  canEdit,
  canDeactivate,
  canLink,
  canSave,
  client,
  onClose,
  onSaved,
}: {
  employee: Employee | null;
  canEdit: boolean;
  canDeactivate: boolean;
  canLink: boolean;
  canSave: boolean;
  client: EmployeesClient;
  onClose: () => void;
  onSaved: () => Promise<void>;
}) {
  const nameId = useId();
  const [fullName, setFullName] = useState(employee?.fullName ?? '');
  const [initials, setInitials] = useState(employee?.initials ?? '');
  const [initialsEdited, setInitialsEdited] = useState(employee !== null && employee.initials !== suggestInitials(employee.fullName));
  const [color, setColor] = useState(employee?.avatarColor ?? 'orange');
  const [isActive, setIsActive] = useState(employee?.isActive ?? true);
  const [userId, setUserId] = useState(employee?.userId ?? '');
  const [accounts, setAccounts] = useState<LoginAccountChoice[] | null>(null);
  const [nameError, setNameError] = useState<string>();
  const [initialsError, setInitialsError] = useState<string>();
  const [formError, setFormError] = useState<string>();
  const [busy, setBusy] = useState(false);

  useEffect(() => {
    if (!canLink) {
      return;
    }
    let cancelled = false;
    void client.listLoginAccounts().then(
      (rows) => {
        if (!cancelled) {
          setAccounts(rows);
        }
      },
      (error: unknown) => {
        if (!cancelled) {
          setFormError(failureMessage(error));
        }
      },
    );
    return () => {
      cancelled = true;
    };
  }, [canLink, client]);

  function changeName(value: string) {
    setFullName(value);
    if (!initialsEdited) {
      setInitials(suggestInitials(value));
    }
  }

  async function save(event: FormEvent) {
    event.preventDefault();
    if (busy) {
      return;
    }
    const nextName = fullName.trim().length === 0 ? 'Enter the full name.' : undefined;
    const nextInitials = /^[A-Za-z]{1,2}$/.test(initials.trim()) ? undefined : 'Enter one or two letters.';
    setNameError(nextName);
    setInitialsError(nextInitials);
    setFormError(undefined);
    if (nextName || nextInitials) {
      return;
    }
    const body: EmployeeWrite = {
      fullName: fullName.trim(),
      initials: initials.trim().toUpperCase(),
      avatarColor: color,
      isActive,
      userId: userId || null,
    };
    setBusy(true);
    try {
      if (employee) {
        await client.update(employee.id, body);
      } else {
        await client.create(body);
      }
      await onSaved();
    } catch (error) {
      setNameError(fieldError(error, 'fullName') ?? undefined);
      setInitialsError(fieldError(error, 'initials') ?? undefined);
      setFormError(fieldError(error, 'userId') ?? fieldError(error, 'avatarColor') ?? failureMessage(error));
      setBusy(false);
    }
  }

  const selected = accounts?.find((account) => account.id === userId);
  const loginActive = selected ? selected.isActive : employee?.userId === userId ? employee.userIsActive : null;

  return (
    <DetailsActionPanel title={employee ? 'Employee' : 'New employee'} actions={<Button variant="text" onClick={onClose}>Close</Button>}>
      <Box component="form" onSubmit={(event) => void save(event)} noValidate sx={{ display: 'grid', gap: 1.5 }}>
        <LabeledTextField id={nameId} label="Full name" value={fullName} onChange={changeName} error={nameError} required disabled={!canEdit || busy} autoComplete="off" />
        <LabeledTextField
          id={`${nameId}-initials`}
          label="Initials"
          value={initials}
          onChange={(value) => {
            setInitialsEdited(true);
            setInitials(value.toUpperCase());
          }}
          error={initialsError}
          required
          disabled={!canEdit || busy}
          autoComplete="off"
        />
        <Typography sx={{ fontSize: tokens.size.body, color: 'text.secondary' }}>
          Suggested from the name. You can change them.
        </Typography>
        <Typography component="h3" id={`${nameId}-color`} sx={{ fontSize: tokens.size.body, fontWeight: 700 }}>
          Avatar color
        </Typography>
        <Box role="radiogroup" aria-labelledby={`${nameId}-color`} sx={{ display: 'flex', flexWrap: 'wrap', gap: 1, alignItems: 'center' }}>
          <InitialsAvatar initials={initials || '?'} color={avatarColor(color)} label="Avatar preview" />
          {avatarColorChoices.map((choice) => (
            <Box
              key={choice.key}
              component="button"
              type="button"
              role="radio"
              aria-checked={color === choice.key}
              aria-label={choice.label}
              disabled={!canEdit || busy}
              onClick={() => setColor(choice.key)}
              sx={{
                width: tokens.size.avatar,
                height: tokens.size.avatar,
                minWidth: tokens.size.avatar,
                borderRadius: '50%',
                border: '2px solid',
                borderColor: (theme) => (color === choice.key ? theme.palette.brandInk.main : 'transparent'),
                bgcolor: choice.hex,
                p: 0,
                cursor: 'pointer',
              }}
            />
          ))}
        </Box>
        <FormControlLabel
          control={<Switch checked={isActive} onChange={(event) => setIsActive(event.target.checked)} disabled={!canDeactivate || busy} />}
          label="Active"
        />
        {canLink ? (
          <TextField
            select
            label="Linked login"
            value={userId}
            onChange={(event) => setUserId(event.target.value)}
            size="small"
            disabled={busy || accounts === null}
            helperText={accounts === null ? 'Loading login accounts' : 'Optional. Linking does not change permissions.'}
          >
            <MenuItem value="">No login account</MenuItem>
            {(accounts ?? []).map((account) => (
              <MenuItem key={account.id} value={account.id} disabled={account.linked && account.id !== employee?.userId}>
                {account.linked && account.id !== employee?.userId ? `${account.username} (already linked)` : account.username}
              </MenuItem>
            ))}
          </TextField>
        ) : (
          <Typography sx={{ fontSize: tokens.size.body }}>
            {employee?.username ? `Login: ${employee.username}` : 'No login account.'}
          </Typography>
        )}
        <Typography sx={{ fontSize: tokens.size.body }}>
          {userId
            ? `Employee: ${isActive ? 'Active' : 'Inactive'}. Login: ${loginActive === null ? 'not loaded' : loginActive ? 'Active' : 'Inactive'}.`
            : 'No login account. The employee can exist without one.'}
          {' '}Changing one status does not change the other.
        </Typography>
        {formError ? (
          <Typography role="alert" sx={{ fontSize: tokens.size.body, color: 'error.main' }}>
            {formError}
          </Typography>
        ) : null}
        <Box sx={{ display: 'flex', justifyContent: 'flex-end', gap: 1 }}>
          <Button type="button" variant="outlined" onClick={onClose} disabled={busy}>Cancel</Button>
          {canSave ? (
            <Button type="submit" variant="contained" disabled={busy}>
              {employee ? 'Save employee' : 'Create employee'}
            </Button>
          ) : null}
        </Box>
      </Box>
    </DetailsActionPanel>
  );
}
