import { useEffect, useId, useState, type FormEvent } from 'react';
import { Link } from 'react-router';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Checkbox from '@mui/material/Checkbox';
import FormControlLabel from '@mui/material/FormControlLabel';
import MenuItem from '@mui/material/MenuItem';
import Switch from '@mui/material/Switch';
import Tab from '@mui/material/Tab';
import Tabs from '@mui/material/Tabs';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import { ApiRequestError, fieldError, failureMessage, type CurrentUser } from '../api/client';
import { LabeledTextField } from '../../shared/form/LabeledTextField';
import { DetailsActionPanel } from '../../shared/panel/DetailsActionPanel';
import { DataTable, type DataColumn } from '../../shared/table/DataTable';
import { ErrorState, LoadingState } from '../../shared/states/AsyncStates';
import { ConflictBanner } from '../../shared/conflict/ConflictBanner';
import { tokens } from '../../theme/tokens';
import { CompanySelect } from './CompanySelect';
import {
  createPartnersPermission,
  deactivatePartnersPermission,
  editPartnersPermission,
  partnerEmailError,
  partnersClient,
  viewPartnersPermission,
  type CompanyWrite,
  type ContactWrite,
  type PartnerCompany,
  type PartnerContact,
  type PartnerPage,
  type PartnerQuery,
  type PartnerStage,
  type PartnersClient,
} from './partnersClient';

type PartnersPageProps = {
  user: CurrentUser;
  client?: PartnersClient;
};

type Panel =
  | { kind: 'company'; record: PartnerCompany | null; session: number }
  | { kind: 'contact'; record: PartnerContact | null; session: number };

const emptyQuery: PartnerQuery = { search: '', role: 'all', stage: 'all', active: 'active', page: 1 };

export function PartnersPage({ user, client = partnersClient }: PartnersPageProps) {
  const canView = user.permissions.includes(viewPartnersPermission);
  const canCreate = user.permissions.includes(createPartnersPermission);
  const canEdit = user.permissions.includes(editPartnersPermission);
  const canDeactivate = user.permissions.includes(deactivatePartnersPermission);
  const [tab, setTab] = useState<'companies' | 'contacts'>('companies');
  const [query, setQuery] = useState<PartnerQuery>(emptyQuery);
  const [companies, setCompanies] = useState<PartnerPage<PartnerCompany> | null>(null);
  const [contacts, setContacts] = useState<PartnerPage<PartnerContact> | null>(null);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [panel, setPanel] = useState<Panel | null>(null);
  const [reload, setReload] = useState(0);

  useEffect(() => {
    if (!canView) {
      return;
    }
    let cancelled = false;
    const request = tab === 'companies' ? client.listCompanies(query) : client.listContacts(query);
    void request.then(
      (page) => {
        if (cancelled) {
          return;
        }
        setLoadError(null);
        if (tab === 'companies') {
          setCompanies(page as PartnerPage<PartnerCompany>);
        } else {
          setContacts(page as PartnerPage<PartnerContact>);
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
  }, [canView, client, query, reload, tab]);

  if (!canView) {
    return (
      <Box sx={{ px: 3, py: 2 }}>
        <PageTitle />
        <Typography sx={{ mt: 1, fontSize: tokens.size.body }}>
          You do not have permission to view business partners.
        </Typography>
      </Box>
    );
  }

  const page = tab === 'companies' ? companies : contacts;
  const emptyTitle = query.search.trim().length === 0 && query.role === 'all' && query.stage === 'all' && query.active === 'active' && !query.companyId && !query.independent
    ? `No ${tab} yet.`
    : `No ${tab} match.`;

  function patchQuery(next: Partial<PartnerQuery>) {
    setQuery((current) => ({ ...current, ...next, page: 1 }));
  }

  return (
    <Box sx={{ px: 3, py: 2 }}>
      <Box sx={{ display: 'flex', alignItems: 'flex-start', justifyContent: 'space-between', gap: 2, flexWrap: 'wrap' }}>
        <Box>
          <PageTitle />
          <Typography sx={{ mt: 0.5, fontSize: tokens.size.body, color: 'text.secondary' }}>
            Companies and contacts are separate records. A contact can stand alone or represent a company.
          </Typography>
        </Box>
        {canCreate ? (
          <Button
            variant="contained"
            onClick={() => setPanel({ kind: tab === 'companies' ? 'company' : 'contact', record: null, session: Date.now() })}
          >
            {tab === 'companies' ? 'New company' : 'New contact'}
          </Button>
        ) : null}
      </Box>
      <Tabs
        value={tab}
        onChange={(_, value: 'companies' | 'contacts') => {
          setTab(value);
          setPanel(null);
          setLoadError(null);
          setQuery((current) => ({ ...current, page: 1, companyId: undefined, independent: false }));
        }}
        sx={{ mt: 1, mb: 2 }}
      >
        <Tab value="companies" label="Companies" />
        <Tab value="contacts" label="Contacts" />
      </Tabs>
      <Box sx={{ display: 'flex', flexWrap: 'wrap', gap: 1.5, mb: 2, alignItems: 'center' }}>
        <TextField
          label={tab === 'companies' ? 'Search companies' : 'Search contacts'}
          value={query.search}
          onChange={(event) => patchQuery({ search: event.target.value })}
          size="small"
          sx={{ minWidth: 220, flex: '1 1 220px' }}
        />
        <TextField select label="Role" value={query.role} onChange={(event) => patchQuery({ role: event.target.value as PartnerQuery['role'] })} size="small" sx={{ minWidth: 140 }}>
          <MenuItem value="all">All roles</MenuItem>
          <MenuItem value="client">Client</MenuItem>
          <MenuItem value="supplier">Supplier</MenuItem>
        </TextField>
        <TextField select label="Stage" value={query.stage} onChange={(event) => patchQuery({ stage: event.target.value as PartnerQuery['stage'] })} size="small" sx={{ minWidth: 150 }}>
          <MenuItem value="all">All stages</MenuItem>
          <MenuItem value="potential">Potential</MenuItem>
          <MenuItem value="established">Established</MenuItem>
        </TextField>
        <TextField select label="Sort" value="name" onChange={() => undefined} size="small" sx={{ minWidth: 140 }}>
          <MenuItem value="name">Name A–Z</MenuItem>
        </TextField>
        <FormControlLabel
          control={<Switch checked={query.active === 'active'} onChange={(event) => patchQuery({ active: event.target.checked ? 'active' : 'all' })} />}
          label="Active only"
        />
        {tab === 'contacts' ? (
          <CompanySelect
            mode="filter"
            client={client}
            selectedId={query.companyId ?? ''}
            independent={query.independent ?? false}
            onSelect={(selection) => patchQuery({
              independent: selection.independent,
              companyId: selection.id || undefined,
            })}
          />
        ) : null}
      </Box>
      {tab === 'contacts' ? (
        <Typography sx={{ mb: 2, fontSize: tokens.size.body, color: 'text.secondary' }}>
          Roles describe this contact&apos;s own relationship. They are not copied from a company.
        </Typography>
      ) : null}
      {loadError ? (
        <ErrorState title="Business partners could not be loaded." detail={loadError} onRetry={() => setReload((value) => value + 1)} />
      ) : page === null ? (
        <LoadingState label={tab === 'companies' ? 'Loading companies' : 'Loading contacts'} />
      ) : (
        <Box sx={{ display: 'grid', gridTemplateColumns: { lg: panel ? 'minmax(0, 1fr) 360px' : '1fr' }, gap: 2, alignItems: 'start' }}>
          {tab === 'companies' && companies ? (
            <DataTable
              columns={companyColumns((record) => setPanel({ kind: 'company', record, session: 0 }))}
              rows={companies.items}
              getRowKey={(row) => row.id}
              emptyTitle={emptyTitle}
            />
          ) : null}
          {tab === 'contacts' && contacts ? (
            <DataTable
              columns={contactColumns((record) => setPanel({ kind: 'contact', record, session: 0 }))}
              rows={contacts.items}
              getRowKey={(row) => row.id}
              emptyTitle={emptyTitle}
            />
          ) : null}
          {panel ? (
            <Box sx={{ position: { lg: 'sticky' }, top: 76, maxHeight: { lg: 'calc(100vh - 92px)' }, overflow: 'auto' }}>
              <PartnerEditor
                key={panel.record?.id ?? `${panel.kind}-${panel.session}`}
                panel={panel}
                canEdit={canEdit || panel.record === null}
                canDeactivate={canDeactivate || panel.record === null}
                canSave={panel.record === null ? canCreate : canEdit || canDeactivate}
                client={client}
                onClose={() => setPanel(null)}
                onSaved={() => {
                  setPanel(null);
                  setReload((value) => value + 1);
                }}
              />
            </Box>
          ) : null}
          <Pager page={page} onPage={(next) => setQuery((current) => ({ ...current, page: next }))} />
        </Box>
      )}
    </Box>
  );
}

function PageTitle() {
  return (
    <Typography component="h1" sx={{ fontSize: 20, fontWeight: 700, color: (theme) => theme.palette.brandInk.main }}>
      Business partners
    </Typography>
  );
}

function Pager({ page, onPage }: { page: PartnerPage<unknown>; onPage: (page: number) => void }) {
  const pageCount = Math.max(1, Math.ceil(page.total / page.pageSize));
  if (page.total === 0) {
    return null;
  }
  const start = (page.page - 1) * page.pageSize + 1;
  const end = Math.min(page.page * page.pageSize, page.total);
  return (
    <Box sx={{ gridColumn: '1 / -1', display: 'flex', alignItems: 'center', justifyContent: 'space-between', gap: 2, flexWrap: 'wrap' }}>
      <Typography sx={{ fontSize: tokens.size.body }}>
        {`Showing ${start}–${end} of ${page.total}`}
      </Typography>
      <Box sx={{ display: 'flex', gap: 1 }}>
        <Button variant="outlined" disabled={page.page <= 1} onClick={() => onPage(page.page - 1)}>Previous</Button>
        <Button variant="outlined" disabled={page.page >= pageCount} onClick={() => onPage(page.page + 1)}>Next</Button>
      </Box>
    </Box>
  );
}

function companyColumns(open: (company: PartnerCompany) => void): DataColumn<PartnerCompany>[] {
  return [
    {
      id: 'company',
      header: 'Company',
      render: (row) => (
        <Box sx={{ display: 'flex', alignItems: 'baseline', gap: 1, flexWrap: 'wrap' }}>
          <Box component={Link} to={`/partners/companies/${row.id}`} aria-label={`Open ${row.name}`} sx={{ fontWeight: 700, color: 'inherit', overflowWrap: 'anywhere' }}>
            {row.name}
          </Box>
          <Button variant="text" aria-label={`Edit ${row.name}`} onClick={() => open(row)} sx={{ p: 0, minWidth: 0, textTransform: 'none' }}>
            Edit
          </Button>
          {row.isActive ? null : <InactiveMark />}
        </Box>
      ),
    },
    { id: 'roles', header: 'Relationship roles', render: (row) => <RoleMarks isClient={row.isClient} isSupplier={row.isSupplier} /> },
    { id: 'stage', header: 'Stage', render: (row) => stageLabel(row.stage) },
    { id: 'main', header: 'Main contact', render: (row) => row.mainContactName ?? 'None' },
    { id: 'phone', header: 'Phone', render: (row) => row.phone ?? 'None' },
    { id: 'email', header: 'Email', render: (row) => row.email ?? 'None' },
  ];
}

function contactColumns(open: (contact: PartnerContact) => void): DataColumn<PartnerContact>[] {
  return [
    {
      id: 'contact',
      header: 'Contact',
      render: (row) => (
        <Box sx={{ display: 'flex', alignItems: 'baseline', gap: 1, flexWrap: 'wrap' }}>
          <Box component={Link} to={`/partners/contacts/${row.id}`} aria-label={`Open ${row.name}`} sx={{ fontWeight: 700, color: 'inherit', overflowWrap: 'anywhere' }}>
            {row.name}
          </Box>
          <Button variant="text" aria-label={`Edit ${row.name}`} onClick={() => open(row)} sx={{ p: 0, minWidth: 0, textTransform: 'none' }}>
            Edit
          </Button>
          {row.isActive ? null : <InactiveMark />}
        </Box>
      ),
    },
    { id: 'company', header: 'Company', render: (row) => row.companyName ?? 'None' },
    { id: 'roles', header: 'Relationship roles', render: (row) => <RoleMarks isClient={row.isClient} isSupplier={row.isSupplier} /> },
    { id: 'stage', header: 'Stage', render: (row) => stageLabel(row.stage) },
    { id: 'phone', header: 'Phone', render: (row) => row.phone ?? 'None' },
    { id: 'email', header: 'Email', render: (row) => row.email ?? 'None' },
  ];
}

function InactiveMark() {
  return <Typography component="span" sx={{ fontSize: tokens.size.body, color: 'text.secondary' }}>Inactive</Typography>;
}

function RoleMarks({ isClient, isSupplier }: { isClient: boolean; isSupplier: boolean }) {
  if (!isClient && !isSupplier) {
    return <span>None</span>;
  }
  return (
    <Box sx={{ display: 'flex', gap: 0.5, flexWrap: 'wrap' }}>
      {isClient ? <RoleText label="Client" /> : null}
      {isSupplier ? <RoleText label="Supplier" /> : null}
    </Box>
  );
}

function RoleText({ label }: { label: string }) {
  const supplier = label === 'Supplier';
  return (
    <Box
      component="span"
      sx={{
        px: 0.75,
        py: 0.25,
        borderRadius: 1,
        bgcolor: supplier ? '#F3EDE4' : '#E8EEF7',
        color: supplier ? '#6B4E2E' : '#1C3D6E',
      }}
    >
      {label}
    </Box>
  );
}

function stageLabel(stage: PartnerStage) {
  return stage === 'established' ? 'Established' : 'Potential';
}

function PartnerEditor({
  panel,
  canEdit,
  canDeactivate,
  canSave,
  client,
  onClose,
  onSaved,
}: {
  panel: Panel;
  canEdit: boolean;
  canDeactivate: boolean;
  canSave: boolean;
  client: PartnersClient;
  onClose: () => void;
  onSaved: () => void;
}) {
  const nameId = useId();
  const creating = panel.record === null;
  const [idempotencyKey] = useState(() => crypto.randomUUID());
  const initial = panel.record;
  const [name, setName] = useState(initial?.name ?? '');
  const [phone, setPhone] = useState(initial?.phone ?? '');
  const [email, setEmail] = useState(initial?.email ?? '');
  const [isClient, setIsClient] = useState(initial?.isClient ?? false);
  const [isSupplier, setIsSupplier] = useState(initial?.isSupplier ?? false);
  const [stage, setStage] = useState<PartnerStage>(initial?.stage ?? 'potential');
  const [isActive, setIsActive] = useState(initial?.isActive ?? true);
  const [companyId, setCompanyId] = useState(panel.kind === 'contact' ? panel.record?.companyId ?? '' : '');
  const [isRepresentative, setIsRepresentative] = useState(panel.kind === 'contact' ? panel.record?.isRepresentative ?? false : false);
  const [version, setVersion] = useState(initial?.version ?? 1);
  const [nameError, setNameError] = useState<string>();
  const [emailError, setEmailError] = useState<string>();
  const [formError, setFormError] = useState<string>();
  const [conflict, setConflict] = useState(false);
  const [busy, setBusy] = useState(false);

  const linkedCompany = panel.kind === 'contact' && panel.record?.companyId
    ? {
        id: panel.record.companyId,
        name: panel.record.companyName ?? 'Linked company',
        isActive: panel.record.companyIsActive !== false,
      }
    : null;

  function apply(record: PartnerCompany | PartnerContact) {
    setName(record.name);
    setPhone(record.phone ?? '');
    setEmail(record.email ?? '');
    setIsClient(record.isClient);
    setIsSupplier(record.isSupplier);
    setStage(record.stage);
    setIsActive(record.isActive);
    setVersion(record.version);
    if ('companyId' in record) {
      setCompanyId(record.companyId ?? '');
      setIsRepresentative(record.isRepresentative);
    }
  }

  async function reload() {
    if (!panel.record) {
      return;
    }
    setBusy(true);
    try {
      const fresh = panel.kind === 'company'
        ? await client.getCompany(panel.record.id)
        : await client.getContact(panel.record.id);
      apply(fresh);
      setConflict(false);
      setFormError(undefined);
    } catch (error) {
      setFormError(failureMessage(error));
    } finally {
      setBusy(false);
    }
  }

  async function save(event: FormEvent) {
    event.preventDefault();
    if (busy) {
      return;
    }
    const nextNameError = name.trim().length === 0 ? 'Enter the name.' : undefined;
    const nextEmailError = partnerEmailError(email);
    setNameError(nextNameError);
    setEmailError(nextEmailError);
    if (nextNameError || nextEmailError) {
      return;
    }
    setFormError(undefined);
    setConflict(false);
    const shared: CompanyWrite = {
      name,
      phone: phone.length === 0 ? null : phone,
      email: email.length === 0 ? null : email,
      isClient,
      isSupplier,
      stage,
      isActive,
      version: creating ? undefined : version,
    };
    setBusy(true);
    try {
      if (panel.kind === 'company') {
        if (creating) {
          await client.createCompany(shared, idempotencyKey);
        } else if (panel.record) {
          await client.updateCompany(panel.record.id, shared);
        }
      } else {
        const body: ContactWrite = { ...shared, companyId: companyId || null, isRepresentative: Boolean(companyId) && isRepresentative };
        if (creating) {
          await client.createContact(body, idempotencyKey);
        } else if (panel.record) {
          await client.updateContact(panel.record.id, body);
        }
      }
      onSaved();
    } catch (error) {
      setNameError(fieldError(error, 'name') ?? undefined);
      setEmailError(fieldError(error, 'email') ?? undefined);
      setFormError(
        fieldError(error, 'phone')
        ?? fieldError(error, 'stage')
        ?? fieldError(error, 'companyId')
        ?? fieldError(error, 'isRepresentative')
        ?? fieldError(error, 'idempotencyKey')
        ?? failureMessage(error),
      );
      setConflict(error instanceof ApiRequestError && error.code === 'CONCURRENCY_CONFLICT');
      setBusy(false);
    }
  }

  const title = panel.kind === 'company'
    ? creating ? 'New company' : 'Company'
    : creating ? 'New contact' : 'Contact';

  return (
    <DetailsActionPanel title={title} actions={<Button variant="text" onClick={onClose}>Close</Button>}>
      <Box component="form" onSubmit={(event) => void save(event)} noValidate sx={{ display: 'grid', gap: 1.5 }}>
        {conflict ? <ConflictBanner onReload={() => void reload()} /> : null}
        <LabeledTextField id={nameId} label="Name" value={name} onChange={setName} error={nameError} required disabled={!canEdit || busy} autoComplete="off" />
        <LabeledTextField id={`${nameId}-phone`} label="Phone" value={phone} onChange={setPhone} disabled={!canEdit || busy} autoComplete="off" />
        <LabeledTextField
          id={`${nameId}-email`}
          label="Email"
          value={email}
          onChange={(value) => {
            setEmail(value);
            setEmailError(undefined);
          }}
          error={emailError}
          disabled={!canEdit || busy}
          autoComplete="off"
        />
        {panel.kind === 'contact' ? (
          <CompanySelect
            mode="link"
            client={client}
            selectedId={companyId}
            pinned={linkedCompany}
            disabled={!canEdit || busy}
            onSelect={(selection) => {
              setCompanyId(selection.id);
              if (!selection.id) {
                setIsRepresentative(false);
              }
            }}
          />
        ) : null}
        <FormControlLabel control={<Checkbox checked={isClient} onChange={(event) => setIsClient(event.target.checked)} disabled={!canEdit || busy} />} label="Client" />
        <FormControlLabel control={<Checkbox checked={isSupplier} onChange={(event) => setIsSupplier(event.target.checked)} disabled={!canEdit || busy} />} label="Supplier" />
        {panel.kind === 'contact' ? (
          <FormControlLabel
            control={<Checkbox checked={isRepresentative} onChange={(event) => setIsRepresentative(event.target.checked)} disabled={!canEdit || busy || companyId.length === 0} />}
            label="Representative"
          />
        ) : null}
        <TextField select label="Stage" value={stage} disabled={!canEdit || busy} onChange={(event) => setStage(event.target.value as PartnerStage)} size="small">
          <MenuItem value="potential">Potential</MenuItem>
          <MenuItem value="established">Established</MenuItem>
        </TextField>
        <FormControlLabel
          control={<Switch checked={isActive} onChange={(event) => setIsActive(event.target.checked)} disabled={!canDeactivate || busy} />}
          label="Active"
        />
        <Typography sx={{ fontSize: tokens.size.body, color: 'text.secondary' }}>
          {panel.kind === 'company'
            ? 'Roles belong to this company. They are not copied to its contacts.'
            : 'A representative is not a personal client unless this contact is also marked Client.'}
        </Typography>
        {formError && !conflict ? <Typography sx={{ fontSize: tokens.size.body, color: 'error.main' }}>{formError}</Typography> : null}
        <Box sx={{ display: 'flex', justifyContent: 'flex-end', gap: 1 }}>
          <Button type="button" variant="outlined" onClick={onClose} disabled={busy}>Cancel</Button>
          {canSave ? (
            <Button type="submit" variant="contained" disabled={busy}>Save</Button>
          ) : null}
        </Box>
      </Box>
    </DetailsActionPanel>
  );
}
