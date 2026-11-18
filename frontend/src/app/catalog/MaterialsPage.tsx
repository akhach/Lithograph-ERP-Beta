import { useEffect, useId, useState } from 'react';
import { Link } from 'react-router';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Dialog from '@mui/material/Dialog';
import DialogActions from '@mui/material/DialogActions';
import DialogContent from '@mui/material/DialogContent';
import DialogTitle from '@mui/material/DialogTitle';
import Tab from '@mui/material/Tab';
import Tabs from '@mui/material/Tabs';
import Typography from '@mui/material/Typography';
import { useLeaveGuard } from '../work/useLeaveGuard';
import { PurchasesPage } from '../purchasing/PurchasesPage';
import { SupplierPaymentStayDialog } from '../purchasing/SupplierPaymentDraft';
import { purchaseClient, type PurchaseClient } from '../purchasing/purchaseClient';
import type { AccountsClient } from '../finance/accountClient';
import { SupplierPricesPage } from '../purchasing/SupplierPricesPage';
import { purchasingClient, type PurchasingClient } from '../purchasing/purchasingClient';
import { ApiRequestError, failureMessage, fieldError, type CurrentUser } from '../api/client';
import { ConflictBanner } from '../../shared/conflict/ConflictBanner';
import { DataTable } from '../../shared/table/DataTable';
import { ErrorState, LoadingState } from '../../shared/states/AsyncStates';
import { tokens } from '../../theme/tokens';
import {
  manageParametersPermission,
  materialsClient,
  viewParametersPermission,
  type CatalogPage,
  type CategoryOption,
  type ItemDetail,
  type ItemField,
  type ItemQuery,
  type ItemStoredValue,
  type ItemSummary,
  type ItemValueInput,
  type MaterialsClient,
} from './catalogClient';

type MaterialsPageProps = {
  user: CurrentUser;
  client?: MaterialsClient;
  pricesClient?: PurchasingClient;
  purchasesClient?: PurchaseClient;
  fundingAccounts?: AccountsClient;
  onDirtyChange?: (dirty: boolean) => void;
};

type Draft = {
  versionId: string;
  text: string;
  number: string;
  boolean: '' | 'yes' | 'no';
  width: string;
  height: string;
  choiceId: string;
};

const emptyQuery: ItemQuery = { search: '', kind: 'all', categoryId: null, page: 1, pageSize: 50 };

type PendingLeave = { kind: 'select'; id: string } | { kind: 'create' } | { kind: 'close' };

export function PurchasingPage({ user, client, pricesClient = purchasingClient, purchasesClient = purchaseClient, fundingAccounts }: MaterialsPageProps) {
  const [tab, setTab] = useState<'materials' | 'prices' | 'purchases'>('materials');
  const [draftDirty, setDraftDirty] = useState(false);
  const [lockMessage, setLockMessage] = useState<string | null>(null);
  const [lockAsked, setLockAsked] = useState(false);
  const [pendingTab, setPendingTab] = useState<'materials' | 'prices' | 'purchases' | null>(null);
  const [purchaseFocus, setPurchaseFocus] = useState<string | null>(null);

  function chooseTab(next: 'materials' | 'prices' | 'purchases') {
    if (next === tab) {
      return;
    }
    if (lockMessage) {
      setLockAsked(true);
      return;
    }
    if (draftDirty) {
      setPendingTab(next);
      return;
    }
    setTab(next);
  }

  return (
    <Box sx={{ px: 3, py: 2, display: 'flex', flexDirection: 'column', gap: 2 }}>
      <Box>
        <Typography component="h1" sx={{ fontSize: 20, fontWeight: 700, color: (theme) => theme.palette.brandInk.main }}>
          Purchasing
        </Typography>
        <Typography sx={{ color: 'text.secondary', fontSize: tokens.size.body }}>
          Materials, services, supplier quotations, internal rates, and purchases.
        </Typography>
      </Box>
      <Tabs value={tab} onChange={(_event, value: 'materials' | 'prices' | 'purchases') => chooseTab(value)} aria-label="Purchasing">
        <Tab value="materials" label="Materials & services" />
        <Tab value="prices" label="Supplier prices" />
        <Tab value="purchases" label="Purchases" />
      </Tabs>
      {tab === 'materials' ? <MaterialsPage user={user} client={client} onDirtyChange={setDraftDirty} /> : null}
      {tab === 'prices' ? (
        <SupplierPricesPage
          user={user}
          client={pricesClient}
          onDirtyChange={setDraftDirty}
          onOpenPurchase={(id) => {
            setDraftDirty(false);
            setPurchaseFocus(id);
            setTab('purchases');
          }}
        />
      ) : null}
      {tab === 'purchases' ? (
        <PurchasesPage
          user={user}
          client={purchasesClient}
          fundingAccounts={fundingAccounts}
          focusId={purchaseFocus}
          onDirtyChange={setDraftDirty}
          onLockedChange={setLockMessage}
        />
      ) : null}
      <SupplierPaymentStayDialog message={lockMessage ?? ''} open={lockAsked && lockMessage !== null} onStay={() => setLockAsked(false)} />
      <Dialog open={pendingTab !== null} onClose={() => setPendingTab(null)} transitionDuration={0}>
        <DialogTitle>You have unsaved changes</DialogTitle>
        <DialogContent>
          <Typography sx={{ fontSize: tokens.size.body }}>Leave this draft? Unsaved edits will be discarded.</Typography>
        </DialogContent>
        <DialogActions>
          <Button variant="outlined" onClick={() => setPendingTab(null)}>Stay</Button>
          <Button
            onClick={() => {
              const next = pendingTab;
              setPendingTab(null);
              setDraftDirty(false);
              if (next) {
                setTab(next);
              }
            }}
          >
            Leave
          </Button>
        </DialogActions>
      </Dialog>
    </Box>
  );
}

export function MaterialsPage({ user, client = materialsClient, onDirtyChange }: MaterialsPageProps) {
  const canView = user.permissions.includes(viewParametersPermission) || user.permissions.includes(manageParametersPermission);
  const canManage = user.permissions.includes(manageParametersPermission);
  const [query, setQuery] = useState<ItemQuery>(emptyQuery);
  const [page, setPage] = useState<CatalogPage<ItemSummary> | null>(null);
  const [options, setOptions] = useState<CatalogPage<CategoryOption> | null>(null);
  const [categoryPage, setCategoryPage] = useState(1);
  const [categorySearch, setCategorySearch] = useState('');
  const [loadError, setLoadError] = useState<string | null>(null);
  const [selectedId, setSelectedId] = useState<string | null>(null);
  const [creating, setCreating] = useState(false);
  const [dirty, setDirty] = useState(false);
  const [pending, setPending] = useState<PendingLeave | null>(null);
  useEffect(() => {
    onDirtyChange?.(dirty);
  }, [dirty, onDirtyChange]);
  const [reload, setReload] = useState(0);
  const guard = useLeaveGuard(dirty);

  useEffect(() => {
    if (!canView) {
      return undefined;
    }
    let cancelled = false;
    void client.listItems(query).then(
      (result) => {
        if (!cancelled) {
          setPage(result);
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

  useEffect(() => {
    if (!canView) {
      return undefined;
    }
    let cancelled = false;
    void client.listCategoryOptions(query.kind, categorySearch, true, categoryPage).then(
      (result) => {
        if (!cancelled) {
          setOptions(result);
        }
      },
      () => {
        if (!cancelled) {
          setOptions(null);
        }
      },
    );
    return () => {
      cancelled = true;
    };
  }, [canView, categoryPage, categorySearch, client, query.kind, reload]);

  if (!canView) {
    return <Typography>You do not have permission to view materials and services.</Typography>;
  }

  const start = page && page.total > 0 ? (page.page - 1) * page.pageSize + 1 : 0;
  const end = page ? Math.min(page.page * page.pageSize, page.total) : 0;

  function chooseItem(id: string) {
    if (id === selectedId && !creating) {
      return;
    }
    if (dirty) {
      setPending({ kind: 'select', id });
      return;
    }
    setCreating(false);
    setSelectedId(id);
  }

  function startNewItem() {
    if (dirty) {
      setPending({ kind: 'create' });
      return;
    }
    setSelectedId(null);
    setCreating(true);
  }

  function requestClose(isDirty: boolean) {
    if (isDirty) {
      setPending({ kind: 'close' });
      return;
    }
    setSelectedId(null);
    setCreating(false);
    setDirty(false);
  }

  function stayWithDraft() {
    setPending(null);
    guard.stay();
  }

  function discardAndLeave() {
    const action = pending;
    setPending(null);
    setDirty(false);
    if (guard.pendingTo) {
      guard.leave();
    }
    if (action?.kind === 'select') {
      setCreating(false);
      setSelectedId(action.id);
    } else if (action?.kind === 'create') {
      setSelectedId(null);
      setCreating(true);
    } else if (action?.kind === 'close') {
      setSelectedId(null);
      setCreating(false);
    }
  }

  return (
    <Box sx={{ display: 'flex', flexDirection: 'column', gap: 1.5 }}>
      <Box sx={{ display: 'flex', justifyContent: 'space-between', gap: 1, flexWrap: 'wrap', alignItems: 'center' }}>
        <Typography component="h2" sx={{ fontSize: 16, fontWeight: 700 }}>
          Materials & services
        </Typography>
        <Box sx={{ display: 'flex', gap: 1, flexWrap: 'wrap' }}>
          <Button component={Link} to="/settings/parameters" variant="outlined">
            Add parameter
          </Button>
          {canManage ? (
            <Button variant="contained" onClick={startNewItem}>
              New item
            </Button>
          ) : null}
        </Box>
      </Box>
      <Box sx={{ display: 'flex', gap: 1, flexWrap: 'wrap', alignItems: 'center' }}>
        <Box
          component="input"
          aria-label="Search materials and services"
          value={query.search}
          onChange={(event) => setQuery((current) => ({ ...current, search: event.target.value, page: 1 }))}
          sx={fieldSx}
        />
        {(['all', 'material', 'service'] as const).map((kind) => (
          <Button
            key={kind}
            size="small"
            variant={query.kind === kind ? 'contained' : 'outlined'}
            aria-pressed={query.kind === kind}
            onClick={() => {
              setQuery((current) => ({ ...current, kind, categoryId: null, page: 1 }));
              setCategoryPage(1);
            }}
          >
            {kind === 'all' ? 'All' : kind === 'material' ? 'Materials' : 'Services'}
          </Button>
        ))}
        <Box
          component="input"
          aria-label="Category search"
          value={categorySearch}
          placeholder="Find a category"
          onChange={(event) => {
            setCategorySearch(event.target.value);
            setCategoryPage(1);
          }}
          sx={fieldSx}
        />
        <Box
          component="select"
          aria-label="Category"
          value={query.categoryId ?? ''}
          onChange={(event) => setQuery((current) => ({ ...current, categoryId: event.target.value || null, page: 1 }))}
          sx={fieldSx}
        >
          <option value="">All categories</option>
          {(options?.items ?? []).map((category) => (
            <option key={category.id} value={category.id}>
              {category.name}
            </option>
          ))}
        </Box>
        {options && options.total > options.pageSize ? (
          <Button size="small" disabled={categoryPage * options.pageSize >= options.total} onClick={() => setCategoryPage((current) => current + 1)}>
            Next categories
          </Button>
        ) : null}
        <Box
          component="select"
          aria-label="Page size"
          value={query.pageSize}
          onChange={(event) => setQuery((current) => ({ ...current, pageSize: Number(event.target.value) === 100 ? 100 : 50, page: 1 }))}
          sx={fieldSx}
        >
          <option value={50}>50</option>
          <option value={100}>100</option>
        </Box>
      </Box>
      {loadError ? <ErrorState title="Materials and services could not be loaded." detail={loadError} onRetry={() => setReload((value) => value + 1)} /> : null}
      {page === null && !loadError ? <LoadingState label="Loading materials and services" /> : null}
      {page ? (
        <Box id="materials-workspace" sx={{ display: 'grid', gridTemplateColumns: { xs: '1fr', md: 'minmax(0, 1.1fr) minmax(280px, 0.9fr)' }, gap: 2, alignItems: 'start' }}>
          <Box>
            <DataTable
              columns={[
                {
                  id: 'name',
                  header: 'Name',
                  render: (item) => (
                    <Button size="small" aria-pressed={selectedId === item.id} onClick={() => chooseItem(item.id)}>
                      {item.name}
                    </Button>
                  ),
                },
                { id: 'kind', header: 'Type', render: (item) => (item.kind === 'material' ? 'Material' : 'Service') },
                { id: 'category', header: 'Category', render: (item) => item.categoryName },
              ]}
              rows={page.items}
              getRowKey={(item) => item.id}
              emptyTitle="No materials or services yet."
            />
            {page.total > page.pageSize ? (
              <Box sx={{ display: 'flex', gap: 1, alignItems: 'center', mt: 1, flexWrap: 'wrap' }}>
                <Typography sx={{ fontSize: tokens.size.body }}>{`Showing ${start}–${end} of ${page.total}`}</Typography>
                <Button size="small" disabled={page.page <= 1} onClick={() => setQuery((current) => ({ ...current, page: current.page - 1 }))}>
                  Previous page
                </Button>
                <Button size="small" disabled={page.page * page.pageSize >= page.total} onClick={() => setQuery((current) => ({ ...current, page: current.page + 1 }))}>
                  Next page
                </Button>
              </Box>
            ) : null}
          </Box>
          <Box sx={{ border: 1, borderColor: 'divider', borderRadius: 1, bgcolor: 'background.paper', p: 1 }}>
            {creating && canManage ? (
              <NewItemForm
                key={`${query.kind}:${categorySearch}:${categoryPage}`}
                client={client}
                kind={query.kind}
                onDirtyChange={setDirty}
                onCancel={() => {
                  setCreating(false);
                  setDirty(false);
                }}
                onCreated={(item) => {
                  setDirty(false);
                  setCreating(false);
                  setSelectedId(item.id);
                  setReload((value) => value + 1);
                }}
              />
            ) : selectedId ? (
              <ItemEditor
                key={selectedId}
                client={client}
                itemId={selectedId}
                canManage={canManage}
                onDirtyChange={setDirty}
                onClose={requestClose}
                onSaved={() => {
                  setDirty(false);
                  setReload((value) => value + 1);
                }}
              />
            ) : (
              <Typography sx={{ fontSize: tokens.size.body }}>Select an item to see its values. Parameter definitions stay in Settings.</Typography>
            )}
          </Box>
        </Box>
      ) : null}
      <Dialog open={pending !== null || guard.pendingTo !== null} onClose={stayWithDraft}>
        <DialogTitle>You have unsaved changes</DialogTitle>
        <DialogContent>
          <Typography sx={{ fontSize: tokens.size.body }}>
            Leave these item values? Unsaved edits will be discarded.
          </Typography>
        </DialogContent>
        <DialogActions>
          <Button variant="outlined" onClick={stayWithDraft}>Stay</Button>
          <Button onClick={discardAndLeave}>Leave</Button>
        </DialogActions>
      </Dialog>
    </Box>
  );
}

function NewItemForm({
  client,
  kind,
  onDirtyChange,
  onCancel,
  onCreated,
}: {
  client: MaterialsClient;
  kind: ItemQuery['kind'];
  onDirtyChange: (dirty: boolean) => void;
  onCancel: () => void;
  onCreated: (item: ItemDetail) => void;
}) {
  const [options, setOptions] = useState<CategoryOption[] | null>(null);
  const [name, setName] = useState('');
  const [categoryId, setCategoryId] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const nameId = useId();

  useEffect(() => {
    let cancelled = false;
    void client.listCategoryOptions(kind, '', false, 1).then(
      (result) => {
        if (!cancelled) {
          setOptions(result.items.filter((category) => !category.archived));
        }
      },
      (caught: unknown) => {
        if (!cancelled) {
          setError(failureMessage(caught));
        }
      },
    );
    return () => {
      cancelled = true;
    };
  }, [client, kind]);

  return (
    <Box component="form" onSubmit={(event) => {
      event.preventDefault();
      setBusy(true);
      setError(null);
      void client.createItem(name, categoryId, []).then(onCreated, (caught: unknown) => {
        setError(fieldError(caught, 'values') ?? fieldError(caught, 'name') ?? fieldError(caught, 'categoryId') ?? failureMessage(caught));
      }).finally(() => setBusy(false));
    }} sx={{ display: 'flex', flexDirection: 'column', gap: 1 }}>
      <Typography sx={{ fontWeight: 700, fontSize: tokens.size.body }}>New item</Typography>
      <Box
        component="input"
        id={nameId}
        aria-label="Item name"
        value={name}
        onChange={(event) => {
          const next = event.target.value;
          setName(next);
          onDirtyChange(next.trim() !== '' || categoryId !== '');
        }}
        sx={fieldSx}
      />
      <Box
        component="select"
        aria-label="Category for the new item"
        value={categoryId}
        onChange={(event) => {
          const next = event.target.value;
          setCategoryId(next);
          onDirtyChange(name.trim() !== '' || next !== '');
        }}
        sx={fieldSx}
      >
        <option value="">Choose category</option>
        {(options ?? []).map((category) => (
          <option key={category.id} value={category.id}>{category.name}</option>
        ))}
      </Box>
      {error ? <Typography role="alert" sx={{ color: 'error.main', fontSize: tokens.size.body }}>{error}</Typography> : null}
      <Box sx={{ display: 'flex', gap: 1 }}>
        <Button type="submit" variant="contained" disabled={busy || !categoryId}>Create item</Button>
        <Button type="button" variant="outlined" onClick={onCancel}>Cancel</Button>
      </Box>
    </Box>
  );
}

function ItemEditor({
  client,
  itemId,
  canManage,
  onDirtyChange,
  onClose,
  onSaved,
}: {
  client: MaterialsClient;
  itemId: string;
  canManage: boolean;
  onDirtyChange: (dirty: boolean) => void;
  onClose: (isDirty: boolean) => void;
  onSaved: () => void;
}) {
  const [item, setItem] = useState<ItemDetail | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [conflict, setConflict] = useState(false);
  const [reload, setReload] = useState(0);

  useEffect(() => {
    let cancelled = false;
    void client.getItem(itemId).then(
      (result) => {
        if (!cancelled) {
          setItem(result);
          setError(null);
          setConflict(false);
        }
      },
      (caught: unknown) => {
        if (!cancelled) {
          setError(failureMessage(caught));
        }
      },
    );
    return () => {
      cancelled = true;
    };
  }, [client, itemId, reload]);

  if (!item && !error) {
    return <LoadingState label="Loading item values" />;
  }
  if (!item) {
    return <Typography role="alert">{error}</Typography>;
  }

  return (
    <ItemValueForm
      key={`${item.id}:${item.version}`}
      client={client}
      item={item}
      canManage={canManage}
      conflict={conflict}
      error={error}
      onDirtyChange={onDirtyChange}
      onClose={onClose}
      onConflict={() => setConflict(true)}
      onError={setError}
      onSaved={(saved) => {
        setItem(saved);
        setConflict(false);
        setError(null);
        onSaved();
      }}
      onReload={() => setReload((value) => value + 1)}
    />
  );
}

function ItemValueForm({
  client,
  item,
  canManage,
  conflict,
  error,
  onDirtyChange,
  onClose,
  onConflict,
  onError,
  onSaved,
  onReload,
}: {
  client: MaterialsClient;
  item: ItemDetail;
  canManage: boolean;
  conflict: boolean;
  error: string | null;
  onDirtyChange: (dirty: boolean) => void;
  onClose: (isDirty: boolean) => void;
  onConflict: () => void;
  onError: (message: string | null) => void;
  onSaved: (item: ItemDetail) => void;
  onReload: () => void;
}) {
  const [name, setName] = useState(item.name);
  const [drafts, setDrafts] = useState<Record<string, Draft>>(() => draftsFrom(item));
  const [busy, setBusy] = useState(false);
  const savedDrafts = draftsFrom(item);
  const dirty = name !== item.name || !sameDrafts(drafts, savedDrafts);

  function discard() {
    setName(item.name);
    setDrafts(savedDrafts);
    onError(null);
    onDirtyChange(false);
  }

  function save() {
    setBusy(true);
    onError(null);
    void client.updateItem(item, name, valuesFrom(item, drafts)).then(
      (saved) => onSaved(saved),
      (caught: unknown) => {
        if (caught instanceof ApiRequestError && caught.status === 409) {
          onConflict();
          return;
        }
        onError(fieldError(caught, 'values') ?? fieldError(caught, 'versionId') ?? fieldError(caught, 'choiceId') ?? fieldError(caught, 'number') ?? fieldError(caught, 'text') ?? fieldError(caught, 'width') ?? fieldError(caught, 'categoryId') ?? failureMessage(caught));
      },
    ).finally(() => setBusy(false));
  }

  return (
    <Box sx={{ display: 'flex', flexDirection: 'column', gap: 0.5 }}>
      <Box sx={{ display: 'flex', alignItems: 'center', justifyContent: 'space-between', gap: 1 }}>
        <Typography component="h3" sx={{ fontWeight: 700, fontSize: tokens.size.body }}>{canManage ? 'Edit values' : 'Values'}</Typography>
        <Button size="small" variant="outlined" aria-label="Close" onClick={() => onClose(dirty)}>Close</Button>
      </Box>
      <Typography sx={{ color: 'text.secondary', fontSize: tokens.size.body }}>
        {`${item.kind === 'material' ? 'Material' : 'Service'} · ${item.categoryName}`}
      </Typography>
      {conflict ? <ConflictBanner onReload={onReload} /> : null}
      {canManage ? (
        <Box
          component="input"
          aria-label={`Name for ${item.name}`}
          value={name}
          onChange={(event) => {
            const next = event.target.value;
            setName(next);
            onDirtyChange(next !== item.name || !sameDrafts(drafts, savedDrafts));
          }}
          sx={fieldSx}
        />
      ) : null}
      {item.fields.map((field) => (
        <FieldValues
          key={field.id}
          field={field}
          draft={drafts[field.id]}
          canManage={canManage}
          onChange={(draft) => {
            const next = { ...drafts, [field.id]: draft };
            setDrafts(next);
            onDirtyChange(name !== item.name || !sameDrafts(next, savedDrafts));
          }}
        />
      ))}
      {error ? <Typography role="alert" sx={{ color: 'error.main', fontSize: tokens.size.body }}>{error}</Typography> : null}
      {canManage ? (
        <Box sx={{ display: 'flex', gap: 1, flexWrap: 'wrap' }}>
          <Button variant="contained" disabled={busy || conflict} onClick={save}>Save values</Button>
          <Button variant="outlined" disabled={busy} onClick={discard}>Cancel</Button>
        </Box>
      ) : (
        <Typography sx={{ fontSize: tokens.size.body }}>You can view these values. Changing them needs permission to manage parameters.</Typography>
      )}
    </Box>
  );
}

function FieldValues({
  field,
  draft,
  canManage,
  onChange,
}: {
  field: ItemField;
  draft: Draft | undefined;
  canManage: boolean;
  onChange: (draft: Draft) => void;
}) {
  const saved = field.values.filter((value) => value.readOnly && value.id);
  return (
    <Box sx={{ display: 'flex', flexDirection: 'column' }}>
      <Typography sx={{ fontSize: tokens.size.body, fontWeight: 700 }}>
        {field.archived ? `${field.label} (archived)` : field.label}
        {field.isRequired && !field.archived ? ' *' : ''}
      </Typography>
      {saved.map((value) => (
        <Typography key={value.id} sx={{ fontSize: tokens.size.body }}>
          {`${formatStored(value)} · version ${value.sequence}`}
        </Typography>
      ))}
      {field.archived || !draft ? null : (
        <ValueInputs field={field} draft={draft} disabled={!canManage} onChange={onChange} />
      )}
      {field.archived && saved.length === 0 ? <Typography sx={{ fontSize: tokens.size.body }}>No saved value</Typography> : null}
    </Box>
  );
}

function ValueInputs({
  field,
  draft,
  disabled,
  onChange,
}: {
  field: ItemField;
  draft: Draft;
  disabled: boolean;
  onChange: (draft: Draft) => void;
}) {
  const slot = field.values.find((value) => !value.readOnly);
  const type = slot?.fieldType;
  if (type === 'text') {
    return <Box component="input" aria-label={field.label} disabled={disabled} value={draft.text} onChange={(event) => onChange({ ...draft, text: event.target.value })} sx={fieldSx} />;
  }
  if (type === 'number') {
    return (
      <Box sx={{ display: 'flex', gap: 1, alignItems: 'center' }}>
        <Box component="input" aria-label={field.label} disabled={disabled} value={draft.number} onChange={(event) => onChange({ ...draft, number: event.target.value })} sx={fieldSx} />
        <Typography sx={{ fontSize: tokens.size.body }}>{slot?.unit}</Typography>
      </Box>
    );
  }
  if (type === 'dimensions') {
    return (
      <Box sx={{ display: 'flex', gap: 1, alignItems: 'center', flexWrap: 'wrap' }}>
        <Box component="input" aria-label={`${field.label} width`} disabled={disabled} value={draft.width} onChange={(event) => onChange({ ...draft, width: event.target.value })} sx={fieldSx} />
        <Typography sx={{ fontSize: tokens.size.body }}>×</Typography>
        <Box component="input" aria-label={`${field.label} height`} disabled={disabled} value={draft.height} onChange={(event) => onChange({ ...draft, height: event.target.value })} sx={fieldSx} />
        <Typography sx={{ fontSize: tokens.size.body }}>{slot?.unit}</Typography>
      </Box>
    );
  }
  if (type === 'yes_no') {
    return (
      <Box component="select" aria-label={field.label} disabled={disabled} value={draft.boolean} onChange={(event) => onChange({ ...draft, boolean: event.target.value as Draft['boolean'] })} sx={fieldSx}>
        <option value="">Choose yes or no</option>
        <option value="yes">Yes</option>
        <option value="no">No</option>
      </Box>
    );
  }
  const selectedArchived = field.choices.find((choice) => choice.id === draft.choiceId && choice.archived);
  return (
    <Box component="select" aria-label={field.label} disabled={disabled} value={draft.choiceId} onChange={(event) => onChange({ ...draft, choiceId: event.target.value })} sx={fieldSx}>
      <option value="">Choose</option>
      {selectedArchived ? <option value={selectedArchived.id}>{selectedArchived.label}</option> : null}
      {field.choices.filter((choice) => !choice.archived).map((choice) => (
        <option key={choice.id} value={choice.id}>{choice.label}</option>
      ))}
    </Box>
  );
}

function sameDrafts(left: Record<string, Draft>, right: Record<string, Draft>) {
  const keys = new Set([...Object.keys(left), ...Object.keys(right)]);
  for (const key of keys) {
    const a = left[key];
    const b = right[key];
    if (!a || !b || a.versionId !== b.versionId || a.text !== b.text || a.number !== b.number || a.boolean !== b.boolean || a.width !== b.width || a.height !== b.height || a.choiceId !== b.choiceId) {
      return false;
    }
  }
  return true;
}

function draftsFrom(item: ItemDetail) {
  const drafts: Record<string, Draft> = {};
  for (const field of item.fields) {
    const slot = field.values.find((value) => !value.readOnly);
    if (!slot || field.archived) {
      continue;
    }
    const empty = slot.id === null;
    drafts[field.id] = {
      versionId: slot.versionId,
      text: empty ? (field.defaultText ?? '') : (slot.text ?? ''),
      number: empty ? (field.defaultNumber === null ? '' : String(field.defaultNumber)) : (slot.number === null ? '' : String(slot.number)),
      boolean: empty
        ? (field.defaultBoolean === null ? '' : field.defaultBoolean ? 'yes' : 'no')
        : (slot.boolean === null ? '' : slot.boolean ? 'yes' : 'no'),
      width: empty ? (field.defaultWidth === null ? '' : String(field.defaultWidth)) : (slot.width === null ? '' : String(slot.width)),
      height: empty ? (field.defaultHeight === null ? '' : String(field.defaultHeight)) : (slot.height === null ? '' : String(slot.height)),
      choiceId: empty ? (field.defaultChoiceId ?? '') : (slot.choiceId ?? ''),
    };
  }
  return drafts;
}

function valuesFrom(item: ItemDetail, drafts: Record<string, Draft>): ItemValueInput[] {
  return item.fields.flatMap((field) => {
    const draft = drafts[field.id];
    const slot = field.values.find((value) => !value.readOnly);
    if (!draft || !slot) {
      return [];
    }
    const number = draft.number.trim() ? Number(draft.number) : null;
    const width = draft.width.trim() ? Number(draft.width) : null;
    const height = draft.height.trim() ? Number(draft.height) : null;
    return [{
      fieldId: field.id,
      versionId: draft.versionId,
      text: draft.text.trim() ? draft.text.trim() : null,
      number: number !== null && Number.isFinite(number) ? number : null,
      boolean: draft.boolean === '' ? null : draft.boolean === 'yes',
      width: width !== null && Number.isFinite(width) ? width : null,
      height: height !== null && Number.isFinite(height) ? height : null,
      choiceId: draft.choiceId || null,
    }];
  });
}

function formatStored(value: ItemStoredValue) {
  if (value.text !== null) {
    return value.text;
  }
  if (value.number !== null) {
    return `${value.number} ${value.unit ?? ''}`.trim();
  }
  if (value.boolean !== null) {
    return value.boolean ? 'Yes' : 'No';
  }
  if (value.width !== null && value.height !== null) {
    return `${value.width} × ${value.height} ${value.unit ?? ''}`.trim();
  }
  return value.choiceLabel ?? 'Choice';
}

const fieldSx = {
  boxSizing: 'border-box',
  minHeight: tokens.size.control,
  font: 'inherit',
  fontSize: tokens.size.body,
  px: 0.75,
  border: 1,
  borderColor: 'divider',
  borderRadius: 1,
  bgcolor: 'background.paper',
  color: 'text.primary',
} as const;
