import { useEffect, useState } from 'react';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Dialog from '@mui/material/Dialog';
import DialogActions from '@mui/material/DialogActions';
import DialogContent from '@mui/material/DialogContent';
import DialogTitle from '@mui/material/DialogTitle';
import Typography from '@mui/material/Typography';
import { ApiRequestError, failureMessage, fieldError, type CurrentUser } from '../api/client';
import { useLeaveGuard } from '../work/useLeaveGuard';
import { ConflictBanner } from '../../shared/conflict/ConflictBanner';
import { DataTable } from '../../shared/table/DataTable';
import { ErrorState, LoadingState } from '../../shared/states/AsyncStates';
import { formatStoredDecimal } from '../../shared/money/formatStoredDecimal';
import { tokens } from '../../theme/tokens';
import { PurchasePricesSection } from './PurchasePricesSection';
import { recordPurchasesPermission, viewActualCostPermission } from './purchaseClient';
import { manageParametersPermission, viewParametersPermission } from '../catalog/catalogClient';
import { viewPartnersPermission } from '../partners/partnersClient';
import {
  currencies,
  manageSupplierPricesPermission,
  presentPrice,
  priceSummary,
  purchasingClient,
  rangeLabel,
  supplierLabel,
  taxLabel,
  validityLabel,
  viewSupplierPricesPermission,
  type InternalRateDetail,
  type InternalRateSummary,
  type InternalRateVersion,
  type ItemOption,
  type PurchasingClient,
  type PurchasingPage,
  type QuotationDetail,
  type QuotationDraft,
  type QuotationQuery,
  type QuotationSummary,
  type QuotationVersion,
  type RateDraft,
  type RateQuery,
  type SupplierOption,
} from './purchasingClient';

type SupplierPricesPageProps = {
  user: CurrentUser;
  client?: PurchasingClient;
  onDirtyChange?: (dirty: boolean) => void;
  onOpenPurchase?: (purchaseId: string) => void;
};

type PriceView = 'quotations' | 'rates' | 'purchases';

type Panel =
  | { kind: 'none' }
  | { kind: 'add-quotation' }
  | { kind: 'quotation'; id: string }
  | { kind: 'add-rate' }
  | { kind: 'rate'; id: string };

type Pending = { kind: 'panel'; panel: Panel } | { kind: 'view'; view: PriceView } | { kind: 'close' } | { kind: 'purchase'; id: string };

const emptyQuotationQuery: QuotationQuery = { search: '', supplierId: null, itemId: null, page: 1, pageSize: 50 };
const emptyRateQuery: RateQuery = { search: '', kind: 'all', page: 1, pageSize: 50 };

const emptyQuotationDraft: QuotationDraft = {
  supplierId: '',
  itemId: null,
  specifications: '',
  priceBasis: '',
  quotedBatchQuantity: '',
  quantityFrom: '',
  quantityTo: '',
  amount: '',
  currency: '',
  taxTreatment: '',
  quotedOn: '',
  validFrom: '',
  validTo: '',
  inclusions: '',
  exclusions: '',
  notes: '',
};

const emptyRateDraft: RateDraft = {
  kind: '',
  name: '',
  priceBasis: '',
  amount: '',
  currency: '',
  recordedOn: '',
  validFrom: '',
  validTo: '',
  notes: '',
};

const batchHelp = 'A batch total is the amount for the quoted batch. A unit rate is the amount for the recorded basis. They are not converted into each other.';

const editorScrollSx = {
  position: { md: 'sticky' },
  top: 0,
  zIndex: 1,
  bgcolor: 'background.paper',
  pb: 1,
};

export function SupplierPricesPage({ user, client = purchasingClient, onDirtyChange, onOpenPurchase }: SupplierPricesPageProps) {
  const canRead = user.permissions.includes(viewSupplierPricesPermission) || user.permissions.includes(manageSupplierPricesPermission);
  const canManage = user.permissions.includes(manageSupplierPricesPermission);
  const canOpenPurchase = user.permissions.includes(viewActualCostPermission) || user.permissions.includes(recordPurchasesPermission);
  const canChooseSuppliers = user.permissions.includes(viewPartnersPermission);
  const canChooseItems = user.permissions.includes(viewParametersPermission) || user.permissions.includes(manageParametersPermission);
  const [view, setView] = useState<PriceView>('quotations');
  const [quotationQuery, setQuotationQuery] = useState<QuotationQuery>(emptyQuotationQuery);
  const [rateQuery, setRateQuery] = useState<RateQuery>(emptyRateQuery);
  const [quotations, setQuotations] = useState<PurchasingPage<QuotationSummary> | null>(null);
  const [rates, setRates] = useState<PurchasingPage<InternalRateSummary> | null>(null);
  const [supplierOptions, setSupplierOptions] = useState<PurchasingPage<SupplierOption> | null>(null);
  const [itemOptions, setItemOptions] = useState<PurchasingPage<ItemOption> | null>(null);
  const [supplierPage, setSupplierPage] = useState(1);
  const [itemPage, setItemPage] = useState(1);
  const [supplierSearch, setSupplierSearch] = useState('');
  const [itemSearch, setItemSearch] = useState('');
  const [loadError, setLoadError] = useState<string | null>(null);
  const [panel, setPanel] = useState<Panel>({ kind: 'none' });
  const [draftDirty, setDraftDirty] = useState(false);
  const [pending, setPending] = useState<Pending | null>(null);
  const [reload, setReload] = useState(0);
  const guard = useLeaveGuard(draftDirty);

  useEffect(() => {
    onDirtyChange?.(draftDirty);
  }, [draftDirty, onDirtyChange]);

  useEffect(() => {
    if (!canRead || view !== 'quotations') {
      return undefined;
    }
    let cancelled = false;
    void client.listQuotations(quotationQuery).then(
      (result) => {
        if (!cancelled) {
          setQuotations(result);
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
  }, [canRead, client, quotationQuery, reload, view]);

  useEffect(() => {
    if (!canRead || view !== 'rates') {
      return undefined;
    }
    let cancelled = false;
    void client.listInternalRates(rateQuery).then(
      (result) => {
        if (!cancelled) {
          setRates(result);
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
  }, [canRead, client, rateQuery, reload, view]);

  useEffect(() => {
    if (!canRead || !canChooseSuppliers || view !== 'quotations') {
      return undefined;
    }
    let cancelled = false;
    void client.listSupplierOptions(supplierSearch, true, supplierPage).then(
      (result) => {
        if (!cancelled) {
          setSupplierOptions(result);
        }
      },
      () => undefined,
    );
    return () => {
      cancelled = true;
    };
  }, [canChooseSuppliers, canRead, client, supplierPage, supplierSearch, view]);

  useEffect(() => {
    if (!canRead || !canChooseItems || view !== 'quotations') {
      return undefined;
    }
    let cancelled = false;
    void client.listItemOptions(itemSearch, itemPage).then(
      (result) => {
        if (!cancelled) {
          setItemOptions(result);
        }
      },
      () => undefined,
    );
    return () => {
      cancelled = true;
    };
  }, [canChooseItems, canRead, client, itemPage, itemSearch, view]);

  if (!canRead) {
    return <Typography>You do not have permission to view supplier prices.</Typography>;
  }

  function request(next: Pending) {
    if (draftDirty) {
      setPending(next);
      return;
    }
    apply(next);
  }

  function closePanel(dirty: boolean) {
    if (dirty) {
      setPending({ kind: 'close' });
      return;
    }
    setDraftDirty(false);
    setPanel({ kind: 'none' });
  }

  function apply(next: Pending | null) {
    if (!next || next.kind === 'close') {
      setPanel({ kind: 'none' });
      return;
    }
    if (next.kind === 'view') {
      setPanel({ kind: 'none' });
      setView(next.view);
      return;
    }
    if (next.kind === 'purchase') {
      onOpenPurchase?.(next.id);
      return;
    }
    setPanel(next.panel);
  }

  function stay() {
    setPending(null);
    guard.stay();
  }

  function leave() {
    const action = pending;
    setPending(null);
    setDraftDirty(false);
    if (guard.pendingTo) {
      guard.leave();
    }
    apply(action);
  }

  const quotationStart = quotations ? (quotations.page - 1) * quotations.pageSize + 1 : 0;
  const quotationEnd = quotations ? Math.min(quotations.page * quotations.pageSize, quotations.total) : 0;
  const rateStart = rates ? (rates.page - 1) * rates.pageSize + 1 : 0;
  const rateEnd = rates ? Math.min(rates.page * rates.pageSize, rates.total) : 0;

  return (
    <Box sx={{ display: 'flex', flexDirection: 'column', gap: 1.5 }}>
      <Box sx={{ display: 'flex', justifyContent: 'space-between', gap: 1, flexWrap: 'wrap', alignItems: 'center' }}>
        <Typography component="h2" sx={{ fontSize: 16, fontWeight: 700 }}>
          Supplier prices
        </Typography>
        <Box sx={{ display: 'flex', gap: 1, flexWrap: 'wrap' }}>
          <Button size="small" variant={view === 'quotations' ? 'contained' : 'outlined'} aria-pressed={view === 'quotations'} onClick={() => request({ kind: 'view', view: 'quotations' })}>
            Quotations
          </Button>
          <Button size="small" variant={view === 'rates' ? 'contained' : 'outlined'} aria-pressed={view === 'rates'} onClick={() => request({ kind: 'view', view: 'rates' })}>
            Internal rates
          </Button>
          <Button size="small" variant={view === 'purchases' ? 'contained' : 'outlined'} aria-pressed={view === 'purchases'} onClick={() => request({ kind: 'view', view: 'purchases' })}>
            Purchase prices
          </Button>
          {canManage && view === 'quotations' ? (
            <Button variant="contained" onClick={() => request({ kind: 'panel', panel: { kind: 'add-quotation' } })}>
              Add quotation
            </Button>
          ) : null}
          {canManage && view === 'rates' ? (
            <Button variant="contained" onClick={() => request({ kind: 'panel', panel: { kind: 'add-rate' } })}>
              Add internal rate
            </Button>
          ) : null}
        </Box>
      </Box>
      {view === 'quotations' ? (
        <Typography sx={{ color: 'text.secondary', fontSize: tokens.size.body }}>
          Recording a quotation keeps the supplier’s amount and basis. It does not create a cost or a payable, and it does not rank overlapping quotations. {batchHelp}
        </Typography>
      ) : null}
      {view === 'rates' ? (
        <Typography sx={{ color: 'text.secondary', fontSize: tokens.size.body }}>
          Machine and labor rates are separate from supplier quotations. They have a currency and a price basis, and no supplier or supplier tax treatment.
        </Typography>
      ) : null}
      {view === 'purchases' ? (
        <PurchasePricesSection
          client={client}
          canManage={canManage}
          canOpenPurchase={canOpenPurchase}
          onOpenPurchase={onOpenPurchase ? (id) => request({ kind: 'purchase', id }) : undefined}
          onDirtyChange={setDraftDirty}
        />
      ) : null}
      {view === 'quotations' ? (
        <Box sx={{ display: 'flex', gap: 1, flexWrap: 'wrap', alignItems: 'center' }}>
          <FilterField label="Search quotations" value={quotationQuery.search} onChange={(value) => setQuotationQuery((current) => ({ ...current, search: value, page: 1 }))} />
          {canChooseSuppliers ? (
            <>
              <FilterField label="Find a supplier" value={supplierSearch} onChange={(value) => { setSupplierSearch(value); setSupplierPage(1); }} />
              <SelectField
                label="Filter by supplier"
                value={quotationQuery.supplierId ?? ''}
                onChange={(value) => setQuotationQuery((current) => ({ ...current, supplierId: value || null, page: 1 }))}
                emptyLabel="All suppliers"
                options={(supplierOptions?.items ?? []).map((option) => ({ id: option.id, label: supplierLabel(option.name, option.active) }))}
              />
              {supplierOptions && supplierOptions.total > supplierOptions.page * supplierOptions.pageSize ? (
                <Button size="small" onClick={() => setSupplierPage((current) => current + 1)}>Next suppliers</Button>
              ) : null}
            </>
          ) : null}
          {canChooseItems ? (
            <>
              <FilterField label="Find an item" value={itemSearch} onChange={(value) => { setItemSearch(value); setItemPage(1); }} />
              <SelectField
                label="Filter by item"
                value={quotationQuery.itemId ?? ''}
                onChange={(value) => setQuotationQuery((current) => ({ ...current, itemId: value || null, page: 1 }))}
                emptyLabel="All items"
                options={(itemOptions?.items ?? []).map((option) => ({ id: option.id, label: option.name }))}
              />
              {itemOptions && itemOptions.total > itemOptions.page * itemOptions.pageSize ? (
                <Button size="small" onClick={() => setItemPage((current) => current + 1)}>Next items</Button>
              ) : null}
            </>
          ) : null}
          <PageSize value={quotationQuery.pageSize} onChange={(pageSize) => setQuotationQuery((current) => ({ ...current, pageSize, page: 1 }))} />
        </Box>
      ) : view === 'rates' ? (
        <Box sx={{ display: 'flex', gap: 1, flexWrap: 'wrap', alignItems: 'center' }}>
          <FilterField label="Search internal rates" value={rateQuery.search} onChange={(value) => setRateQuery((current) => ({ ...current, search: value, page: 1 }))} />
          {(['all', 'machine', 'labor'] as const).map((kind) => (
            <Button key={kind} size="small" variant={rateQuery.kind === kind ? 'contained' : 'outlined'} aria-pressed={rateQuery.kind === kind} onClick={() => setRateQuery((current) => ({ ...current, kind, page: 1 }))}>
              {kind === 'all' ? 'All rates' : kind === 'machine' ? 'Machine' : 'Labor'}
            </Button>
          ))}
          <PageSize value={rateQuery.pageSize} onChange={(pageSize) => setRateQuery((current) => ({ ...current, pageSize, page: 1 }))} />
        </Box>
      ) : null}
      {loadError ? <ErrorState title="Supplier prices could not be loaded." detail={loadError} onRetry={() => setReload((value) => value + 1)} /> : null}
      {view === 'purchases' ? null : <Box sx={{ display: 'grid', gridTemplateColumns: { xs: '1fr', md: 'minmax(0, 1.2fr) minmax(300px, 0.8fr)' }, gap: 2, alignItems: 'start' }}>
        <Box>
          {view === 'quotations' && quotations === null && !loadError ? <LoadingState label="Loading quotations" /> : null}
          {view === 'rates' && rates === null && !loadError ? <LoadingState label="Loading internal rates" /> : null}
          {view === 'quotations' && quotations ? (
            <>
              <DataTable
                columns={[
                  {
                    id: 'supplier',
                    header: 'Quotation',
                    render: (row) => (
                      <Box sx={{ display: 'flex', flexDirection: 'column', alignItems: 'flex-start', gap: 0.5 }}>
                        <Button variant="text" aria-pressed={panel.kind === 'quotation' && panel.id === row.id} onClick={() => request({ kind: 'panel', panel: { kind: 'quotation', id: row.id } })} sx={textButtonSx}>
                          {quotationName(row)}
                        </Button>
                        <Typography sx={{ fontSize: tokens.size.body }}>
                          {`Item: ${row.itemName ?? row.specifications ?? 'Specification not recorded'}. Source: Quotation. Quoted ${row.quotedOn}. ${rangeLabel(row.quantityFrom, row.quantityTo)}.`}
                        </Typography>
                      </Box>
                    ),
                  },
                  {
                    id: 'amount',
                    header: 'Amount',
                    render: (row) => <PriceFacts amount={row.amount} currency={row.currency} basis={row.priceBasis} batch={row.quotedBatchQuantity} />,
                  },
                  { id: 'tax', header: 'Tax treatment', render: (row) => taxLabel(row.taxTreatment) },
                  { id: 'validity', header: 'Validity', render: (row) => validityLabel(row.validFrom, row.validTo) },
                ]}
                rows={quotations.items}
                getRowKey={(row) => row.id}
                emptyTitle="No supplier quotations yet."
              />
              {quotations.total > quotations.pageSize ? (
                <Pager start={quotationStart} end={quotationEnd} total={quotations.total} page={quotations.page} pageSize={quotations.pageSize} onPage={(page) => setQuotationQuery((current) => ({ ...current, page }))} />
              ) : null}
            </>
          ) : null}
          {view === 'rates' && rates ? (
            <>
              <DataTable
                columns={[
                  {
                    id: 'name',
                    header: 'Rate',
                    render: (row) => (
                      <Button variant="text" aria-pressed={panel.kind === 'rate' && panel.id === row.id} onClick={() => request({ kind: 'panel', panel: { kind: 'rate', id: row.id } })} sx={textButtonSx}>
                        {row.name}
                      </Button>
                    ),
                  },
                  { id: 'kind', header: 'Kind', render: (row) => (row.kind === 'machine' ? 'Machine' : 'Labor') },
                  { id: 'amount', header: 'Amount', render: (row) => <PriceFacts amount={row.amount} currency={row.currency} basis={row.priceBasis} batch={null} /> },
                  { id: 'validity', header: 'Validity', render: (row) => validityLabel(row.validFrom, row.validTo) },
                ]}
                rows={rates.items}
                getRowKey={(row) => row.id}
                emptyTitle="No internal rates yet."
              />
              {rates.total > rates.pageSize ? (
                <Pager start={rateStart} end={rateEnd} total={rates.total} page={rates.page} pageSize={rates.pageSize} onPage={(page) => setRateQuery((current) => ({ ...current, page }))} />
              ) : null}
            </>
          ) : null}
        </Box>
        <Box sx={{ border: 1, borderColor: 'divider', borderRadius: 1, bgcolor: 'background.paper', p: 1, position: { md: 'sticky' }, top: 76, maxHeight: { md: 'calc(100vh - 92px)' }, overflow: 'auto' }}>
          {panel.kind === 'add-quotation' ? (
            <QuotationEditor
              key="add-quotation"
              client={client}
              mode="add"
              canManage={canManage}
              canChooseSuppliers={canChooseSuppliers}
              canChooseItems={canChooseItems}
              onDirtyChange={setDraftDirty}
              onClose={closePanel}
              onSaved={() => {
                setDraftDirty(false);
                setPanel({ kind: 'none' });
                setReload((value) => value + 1);
              }}
            />
          ) : null}
          {panel.kind === 'quotation' ? (
            <QuotationEditor
              key={panel.id}
              client={client}
              mode="revise"
              quotationId={panel.id}
              canManage={canManage}
              canChooseSuppliers={canChooseSuppliers}
              canChooseItems={canChooseItems}
              onDirtyChange={setDraftDirty}
              onClose={closePanel}
              onSaved={() => {
                setDraftDirty(false);
                setReload((value) => value + 1);
              }}
            />
          ) : null}
          {panel.kind === 'add-rate' ? (
            <RateEditor
              key="add-rate"
              client={client}
              mode="add"
              canManage={canManage}
              onDirtyChange={setDraftDirty}
              onClose={closePanel}
              onSaved={() => {
                setDraftDirty(false);
                setPanel({ kind: 'none' });
                setReload((value) => value + 1);
              }}
            />
          ) : null}
          {panel.kind === 'rate' ? (
            <RateEditor
              key={panel.id}
              client={client}
              mode="revise"
              rateId={panel.id}
              canManage={canManage}
              onDirtyChange={setDraftDirty}
              onClose={closePanel}
              onSaved={() => {
                setDraftDirty(false);
                setReload((value) => value + 1);
              }}
            />
          ) : null}
          {panel.kind === 'none' ? (
            <Typography sx={{ fontSize: tokens.size.body }}>
              {view === 'quotations'
                ? 'Add a quotation or select one to revise it. A revision keeps the earlier version. Another quotation stays separate.'
                : 'Add an internal rate or select one to revise it. A revision keeps the earlier version.'}
            </Typography>
          ) : null}
        </Box>
      </Box>}
      <Dialog open={pending !== null || guard.pendingTo !== null} onClose={stay}>
        <DialogTitle>You have unsaved changes</DialogTitle>
        <DialogContent>
          <Typography sx={{ fontSize: tokens.size.body }}>Leave this draft? Unsaved edits will be discarded.</Typography>
        </DialogContent>
        <DialogActions>
          <Button variant="outlined" onClick={stay}>Stay</Button>
          <Button onClick={leave}>Leave</Button>
        </DialogActions>
      </Dialog>
    </Box>
  );
}

function QuotationEditor({
  client,
  mode,
  quotationId,
  canManage,
  canChooseSuppliers,
  canChooseItems,
  onDirtyChange,
  onClose,
  onSaved,
}: {
  client: PurchasingClient;
  mode: 'add' | 'revise';
  quotationId?: string;
  canManage: boolean;
  canChooseSuppliers: boolean;
  canChooseItems: boolean;
  onDirtyChange: (dirty: boolean) => void;
  onClose: (dirty: boolean) => void;
  onSaved: () => void;
}) {
  const [detail, setDetail] = useState<QuotationDetail | null>(null);
  const [versions, setVersions] = useState<QuotationVersion[] | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [tick, setTick] = useState(0);

  useEffect(() => {
    if (mode === 'add') {
      return undefined;
    }
    let cancelled = false;
    void Promise.all([client.getQuotation(quotationId!), client.listQuotationVersions(quotationId!, 1)]).then(
      ([loaded, history]) => {
        if (!cancelled) {
          setDetail(loaded);
          setVersions(history.items);
          setError(null);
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
  }, [client, mode, quotationId, tick]);

  if (mode === 'revise' && error) {
    return <ErrorState title="This quotation could not be opened." detail={error} onRetry={() => setTick((value) => value + 1)} />;
  }
  if (mode === 'revise' && (!detail || !versions)) {
    return <LoadingState label="Loading quotation" />;
  }

  return (
    <QuotationForm
      key={detail ? `${detail.id}:${detail.version}` : 'new'}
      client={client}
      mode={mode}
      canManage={canManage}
      canChooseSuppliers={canChooseSuppliers}
      canChooseItems={canChooseItems}
      detail={detail}
      versions={versions ?? []}
      initial={detail ? draftFromQuotation(detail) : emptyQuotationDraft}
      onDirtyChange={onDirtyChange}
      onClose={onClose}
      onSaved={() => {
        onSaved();
        setTick((value) => value + 1);
      }}
    />
  );
}

function QuotationForm({
  client,
  mode,
  canManage,
  canChooseSuppliers,
  canChooseItems,
  detail,
  versions,
  initial,
  onDirtyChange,
  onClose,
  onSaved,
}: {
  client: PurchasingClient;
  mode: 'add' | 'revise';
  canManage: boolean;
  canChooseSuppliers: boolean;
  canChooseItems: boolean;
  detail: QuotationDetail | null;
  versions: QuotationVersion[];
  initial: QuotationDraft;
  onDirtyChange: (dirty: boolean) => void;
  onClose: (dirty: boolean) => void;
  onSaved: () => void;
}) {
  const [baseline] = useState(initial);
  const [draft, setDraft] = useState(initial);
  const [suppliers, setSuppliers] = useState<SupplierOption[]>([]);
  const [supplierPage, setSupplierPage] = useState(1);
  const [supplierTotal, setSupplierTotal] = useState(0);
  const [items, setItems] = useState<ItemOption[]>([]);
  const [itemPage, setItemPage] = useState(1);
  const [itemTotal, setItemTotal] = useState(0);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<unknown>(null);
  const [conflict, setConflict] = useState(false);
  const dirty = JSON.stringify(draft) !== JSON.stringify(baseline);

  useEffect(() => {
    onDirtyChange(dirty);
    return () => onDirtyChange(false);
  }, [dirty, onDirtyChange]);

  useEffect(() => {
    if (mode !== 'add' || !canChooseSuppliers) {
      return undefined;
    }
    let cancelled = false;
    void client.listSupplierOptions('', false, supplierPage).then(
      (result) => {
        if (!cancelled) {
          setSuppliers(result.items);
          setSupplierTotal(result.total);
        }
      },
      () => undefined,
    );
    return () => {
      cancelled = true;
    };
  }, [canChooseSuppliers, client, mode, supplierPage]);

  useEffect(() => {
    if (mode !== 'add' || !canChooseItems) {
      return undefined;
    }
    let cancelled = false;
    void client.listItemOptions('', itemPage).then(
      (result) => {
        if (!cancelled) {
          setItems(result.items);
          setItemTotal(result.total);
        }
      },
      () => undefined,
    );
    return () => {
      cancelled = true;
    };
  }, [canChooseItems, client, itemPage, mode]);

  function update<K extends keyof QuotationDraft>(key: K, value: QuotationDraft[K]) {
    setDraft((current) => ({ ...current, [key]: value }));
  }

  async function save() {
    setBusy(true);
    setConflict(false);
    setError(null);
    try {
      if (mode === 'add') {
        await client.createQuotation(draft);
      } else if (detail) {
        await client.reviseQuotation(detail.id, detail.version, draft);
      }
      onDirtyChange(false);
      onSaved();
    } catch (caught) {
      if (caught instanceof ApiRequestError && caught.status === 409) {
        setConflict(true);
      }
      setError(caught);
    } finally {
      setBusy(false);
    }
  }

  const shownAmount = draft.amount.trim() && draft.currency && draft.priceBasis.trim()
    ? presentPrice(draft.amount.trim(), draft.currency, draft.priceBasis.trim(), draft.quotedBatchQuantity.trim() || null)
    : null;
  const locked = !canManage;

  return (
    <Box sx={{ display: 'flex', flexDirection: 'column', gap: 1 }}>
      <Box sx={editorScrollSx}>
        <Box sx={{ display: 'flex', justifyContent: 'space-between', gap: 1, alignItems: 'center' }}>
          <Typography component="h3" sx={{ fontSize: 16, fontWeight: 700 }}>
            {mode === 'add' ? 'Add quotation' : canManage ? 'Revise quotation' : 'Quotation'}
          </Typography>
          <Button size="small" variant="outlined" aria-label="Close" onClick={() => onClose(dirty)}>Close</Button>
        </Box>
        <Typography sx={{ fontSize: tokens.size.body, color: 'text.secondary', mt: 1 }}>
          {mode === 'add'
            ? 'This adds a separate quotation. It does not change a quotation already listed.'
            : canManage
              ? 'Saving adds a new version of this quotation. Earlier versions stay in the history below, and other quotations are left as they are.'
              : 'Earlier versions stay in the history below.'}
        </Typography>
        {canManage ? (
          <Box sx={{ display: 'flex', gap: 1, flexWrap: 'wrap', mt: 1 }}>
            <Button variant="contained" disabled={busy} onClick={() => void save()}>
              {mode === 'add' ? 'Save quotation' : 'Save revision'}
            </Button>
            <Button
              variant="outlined"
              disabled={busy}
              onClick={() => {
                if (mode === 'add') {
                  onClose(false);
                  return;
                }
                setDraft(baseline);
                setError(null);
              }}
            >
              Cancel
            </Button>
          </Box>
        ) : null}
        {conflict ? <ConflictBanner onReload={onSaved} /> : null}
        {error ? <FormError error={error} /> : null}
      </Box>
      {mode === 'add' ? (
        <>
          {canChooseSuppliers ? (
            <>
              <SelectField
                label="Supplier"
                value={draft.supplierId}
                onChange={(value) => update('supplierId', value)}
                emptyLabel="Choose a supplier"
                options={suppliers.map((option) => ({ id: option.id, label: option.name }))}
                disabled={locked}
              />
              {supplierTotal > supplierPage * 50 ? <Button size="small" onClick={() => setSupplierPage((current) => current + 1)}>More suppliers</Button> : null}
            </>
          ) : (
            <Typography sx={{ fontSize: tokens.size.body }}>You need permission to view business partners before choosing a supplier.</Typography>
          )}
          {canChooseItems ? (
            <>
              <SelectField
                label="Item"
                value={draft.itemId ?? ''}
                onChange={(value) => update('itemId', value || null)}
                emptyLabel="No catalog item"
                options={items.map((option) => ({ id: option.id, label: option.name }))}
                disabled={locked}
              />
              {itemTotal > itemPage * 50 ? <Button size="small" onClick={() => setItemPage((current) => current + 1)}>More items</Button> : null}
            </>
          ) : (
            <Typography sx={{ fontSize: tokens.size.body }}>You need permission to view materials and services before choosing an item. A specification can still identify the quotation.</Typography>
          )}
        </>
      ) : detail ? (
        <Typography sx={{ fontSize: tokens.size.body }}>
          {`Supplier: ${supplierLabel(detail.supplierName, detail.supplierActive)}. Item: ${detail.itemName ?? 'No catalog item'}.`}
        </Typography>
      ) : null}
      <TextField label="Specifications" value={draft.specifications} onChange={(value) => update('specifications', value)} disabled={locked} />
      <Typography sx={{ fontSize: tokens.size.body }}>Source: Quotation</Typography>
      <TextField label="Price basis" value={draft.priceBasis} onChange={(value) => update('priceBasis', value)} disabled={locked} />
      <TextField label="Quoted batch quantity" value={draft.quotedBatchQuantity} onChange={(value) => update('quotedBatchQuantity', value)} disabled={locked} />
      <Typography sx={{ fontSize: tokens.size.body, color: 'text.secondary' }}>
        Leave the batch quantity empty when the amount is a unit rate. A quantity here means the amount is the batch total.
      </Typography>
      <TextField label="Quantity range start" value={draft.quantityFrom} onChange={(value) => update('quantityFrom', value)} disabled={locked} />
      <TextField label="Quantity range end" value={draft.quantityTo} onChange={(value) => update('quantityTo', value)} disabled={locked} />
      <Typography sx={{ fontSize: tokens.size.body, color: 'text.secondary' }}>
        A missing range bound means that bound was not recorded. It does not mean an unlimited range.
      </Typography>
      <TextField label="Amount" value={draft.amount} onChange={(value) => update('amount', value)} disabled={locked} />
      <SelectField
        label="Currency"
        value={draft.currency}
        onChange={(value) => update('currency', value)}
        emptyLabel="Choose a currency"
        options={currencies.map((currency) => ({ id: currency, label: currency }))}
        disabled={locked}
      />
      <Typography sx={{ fontSize: tokens.size.body, color: 'text.secondary' }}>
        The amount stays in the selected currency. It is not converted to AMD.
      </Typography>
      {shownAmount ? <PriceFacts amount={draft.amount.trim()} currency={draft.currency} basis={draft.priceBasis.trim()} batch={draft.quotedBatchQuantity.trim() || null} /> : null}
      <SelectField
        label="Tax treatment"
        value={draft.taxTreatment}
        onChange={(value) => update('taxTreatment', value)}
        emptyLabel="Choose tax treatment"
        options={[
          { id: 'included', label: 'Included' },
          { id: 'excluded', label: 'Excluded' },
          { id: 'unknown', label: 'Unknown' },
        ]}
        disabled={locked}
      />
      <Typography sx={{ fontSize: tokens.size.body, color: 'text.secondary' }}>
        Unknown is not zero tax. This screen does not add or subtract tax.
      </Typography>
      <TextField label="Quoted on" type="date" value={draft.quotedOn} onChange={(value) => update('quotedOn', value)} disabled={locked} />
      <TextField label="Valid from" type="date" value={draft.validFrom} onChange={(value) => update('validFrom', value)} disabled={locked} />
      <TextField label="Valid to" type="date" value={draft.validTo} onChange={(value) => update('validTo', value)} disabled={locked} />
      <Typography sx={{ fontSize: tokens.size.body, color: 'text.secondary' }}>
        Validity dates are inclusive. A missing date means validity was not recorded.
      </Typography>
      <TextField label="Inclusions" value={draft.inclusions} onChange={(value) => update('inclusions', value)} disabled={locked} />
      <TextField label="Exclusions" value={draft.exclusions} onChange={(value) => update('exclusions', value)} disabled={locked} />
      <TextField label="Notes" value={draft.notes} onChange={(value) => update('notes', value)} disabled={locked} />
      {mode === 'revise' && versions.length > 0 ? (
        <Box sx={{ display: 'flex', flexDirection: 'column', gap: 0.5 }}>
          <Typography sx={{ fontSize: tokens.size.body, fontWeight: 700 }}>History</Typography>
          {versions.map((version) => (
            <Typography key={version.id} sx={{ fontSize: tokens.size.body }}>
              {`${version.isCurrent ? 'Current version' : 'Earlier version'} ${version.sequence}. ${priceSummary(presentPrice(version.amount, version.currency, version.priceBasis, version.quotedBatchQuantity))} Tax: ${taxLabel(version.taxTreatment)}. ${validityLabel(version.validFrom, version.validTo)}. Source: Quotation.`}
            </Typography>
          ))}
        </Box>
      ) : null}
    </Box>
  );
}

function RateEditor({
  client,
  mode,
  rateId,
  canManage,
  onDirtyChange,
  onClose,
  onSaved,
}: {
  client: PurchasingClient;
  mode: 'add' | 'revise';
  rateId?: string;
  canManage: boolean;
  onDirtyChange: (dirty: boolean) => void;
  onClose: (dirty: boolean) => void;
  onSaved: () => void;
}) {
  const [detail, setDetail] = useState<InternalRateDetail | null>(null);
  const [versions, setVersions] = useState<InternalRateVersion[] | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [tick, setTick] = useState(0);

  useEffect(() => {
    if (mode === 'add') {
      return undefined;
    }
    let cancelled = false;
    void Promise.all([client.getInternalRate(rateId!), client.listInternalRateVersions(rateId!, 1)]).then(
      ([loaded, history]) => {
        if (!cancelled) {
          setDetail(loaded);
          setVersions(history.items);
          setError(null);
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
  }, [client, mode, rateId, tick]);

  if (mode === 'revise' && error) {
    return <ErrorState title="This rate could not be opened." detail={error} onRetry={() => setTick((value) => value + 1)} />;
  }
  if (mode === 'revise' && (!detail || !versions)) {
    return <LoadingState label="Loading internal rate" />;
  }

  return (
    <RateForm
      key={detail ? `${detail.id}:${detail.version}` : 'new-rate'}
      client={client}
      mode={mode}
      canManage={canManage}
      detail={detail}
      versions={versions ?? []}
      initial={detail ? draftFromRate(detail) : emptyRateDraft}
      onDirtyChange={onDirtyChange}
      onClose={onClose}
      onSaved={() => {
        onSaved();
        setTick((value) => value + 1);
      }}
    />
  );
}

function RateForm({
  client,
  mode,
  canManage,
  detail,
  versions,
  initial,
  onDirtyChange,
  onClose,
  onSaved,
}: {
  client: PurchasingClient;
  mode: 'add' | 'revise';
  canManage: boolean;
  detail: InternalRateDetail | null;
  versions: InternalRateVersion[];
  initial: RateDraft;
  onDirtyChange: (dirty: boolean) => void;
  onClose: (dirty: boolean) => void;
  onSaved: () => void;
}) {
  const [baseline] = useState(initial);
  const [draft, setDraft] = useState(initial);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<unknown>(null);
  const [conflict, setConflict] = useState(false);
  const dirty = JSON.stringify(draft) !== JSON.stringify(baseline);

  useEffect(() => {
    onDirtyChange(dirty);
    return () => onDirtyChange(false);
  }, [dirty, onDirtyChange]);

  function update<K extends keyof RateDraft>(key: K, value: RateDraft[K]) {
    setDraft((current) => ({ ...current, [key]: value }));
  }

  async function save() {
    setBusy(true);
    setConflict(false);
    setError(null);
    try {
      if (mode === 'add') {
        await client.createInternalRate(draft);
      } else if (detail) {
        await client.reviseInternalRate(detail.id, detail.version, draft);
      }
      onDirtyChange(false);
      onSaved();
    } catch (caught) {
      if (caught instanceof ApiRequestError && caught.status === 409) {
        setConflict(true);
      }
      setError(caught);
    } finally {
      setBusy(false);
    }
  }

  const locked = !canManage;

  return (
    <Box sx={{ display: 'flex', flexDirection: 'column', gap: 1 }}>
      <Box sx={editorScrollSx}>
        <Box sx={{ display: 'flex', justifyContent: 'space-between', gap: 1, alignItems: 'center' }}>
          <Typography component="h3" sx={{ fontSize: 16, fontWeight: 700 }}>
            {mode === 'add' ? 'Add internal rate' : canManage ? 'Revise internal rate' : 'Internal rate'}
          </Typography>
          <Button size="small" variant="outlined" aria-label="Close" onClick={() => onClose(dirty)}>Close</Button>
        </Box>
        <Typography sx={{ fontSize: tokens.size.body, color: 'text.secondary', mt: 1 }}>
          This rate has no supplier and no supplier tax treatment. The amount stays in the selected currency.
        </Typography>
        {canManage ? (
          <Box sx={{ display: 'flex', gap: 1, flexWrap: 'wrap', mt: 1 }}>
            <Button variant="contained" disabled={busy} onClick={() => void save()}>
              {mode === 'add' ? 'Save internal rate' : 'Save rate revision'}
            </Button>
            <Button
              variant="outlined"
              disabled={busy}
              onClick={() => {
                if (mode === 'add') {
                  onClose(false);
                  return;
                }
                setDraft(baseline);
                setError(null);
              }}
            >
              Cancel
            </Button>
          </Box>
        ) : null}
        {conflict ? <ConflictBanner onReload={onSaved} /> : null}
        {error ? <FormError error={error} /> : null}
      </Box>
      {mode === 'add' ? (
        <SelectField
          label="Kind"
          value={draft.kind}
          onChange={(value) => update('kind', value)}
          emptyLabel="Choose machine or labor"
          options={[
            { id: 'machine', label: 'Machine' },
            { id: 'labor', label: 'Labor' },
          ]}
          disabled={locked}
        />
      ) : (
        <Typography sx={{ fontSize: tokens.size.body }}>{detail?.kind === 'labor' ? 'Kind: Labor' : 'Kind: Machine'}</Typography>
      )}
      <TextField label="Name" value={draft.name} onChange={(value) => update('name', value)} disabled={locked} />
      <TextField label="Price basis" value={draft.priceBasis} onChange={(value) => update('priceBasis', value)} disabled={locked} />
      <TextField label="Amount" value={draft.amount} onChange={(value) => update('amount', value)} disabled={locked} />
      <SelectField
        label="Currency"
        value={draft.currency}
        onChange={(value) => update('currency', value)}
        emptyLabel="Choose a currency"
        options={currencies.map((currency) => ({ id: currency, label: currency }))}
        disabled={locked}
      />
      {draft.amount.trim() && draft.currency && draft.priceBasis.trim() ? (
        <PriceFacts amount={draft.amount.trim()} currency={draft.currency} basis={draft.priceBasis.trim()} batch={null} />
      ) : null}
      <TextField label="Recorded on" type="date" value={draft.recordedOn} onChange={(value) => update('recordedOn', value)} disabled={locked} />
      <TextField label="Valid from" type="date" value={draft.validFrom} onChange={(value) => update('validFrom', value)} disabled={locked} />
      <TextField label="Valid to" type="date" value={draft.validTo} onChange={(value) => update('validTo', value)} disabled={locked} />
      <Typography sx={{ fontSize: tokens.size.body, color: 'text.secondary' }}>
        Validity dates are inclusive. A missing date means validity was not recorded.
      </Typography>
      <TextField label="Notes" value={draft.notes} onChange={(value) => update('notes', value)} disabled={locked} />
      {mode === 'revise' && versions.length > 0 ? (
        <Box sx={{ display: 'flex', flexDirection: 'column', gap: 0.5 }}>
          <Typography sx={{ fontSize: tokens.size.body, fontWeight: 700 }}>History</Typography>
          {versions.map((version) => (
            <Typography key={version.id} sx={{ fontSize: tokens.size.body }}>
              {`${version.isCurrent ? 'Current version' : 'Earlier version'} ${version.sequence}. ${priceSummary(presentPrice(version.amount, version.currency, version.priceBasis, null))}`}
            </Typography>
          ))}
        </Box>
      ) : null}
    </Box>
  );
}

function FilterField({ label, value, onChange }: { label: string; value: string; onChange: (value: string) => void }) {
  return (
    <Box component="label" sx={{ display: 'flex', flexDirection: 'column', gap: 0.25, fontSize: tokens.size.body, fontWeight: 600 }}>
      {label}
      <Box component="input" aria-label={label} value={value} onChange={(event) => onChange(event.target.value)} sx={{ ...fieldSx, minWidth: 180 }} />
    </Box>
  );
}

function TextField({ label, value, onChange, type = 'text', disabled = false }: { label: string; value: string; onChange: (value: string) => void; type?: string; disabled?: boolean }) {
  return (
    <Box component="label" sx={{ display: 'flex', flexDirection: 'column', gap: 0.5, fontSize: tokens.size.body, fontWeight: 600 }}>
      {label}
      <Box component="input" type={type} value={value} disabled={disabled} onChange={(event) => onChange(event.target.value)} sx={fieldSx} />
    </Box>
  );
}

function SelectField({
  label,
  value,
  onChange,
  emptyLabel,
  options,
  disabled = false,
}: {
  label: string;
  value: string;
  onChange: (value: string) => void;
  emptyLabel: string;
  options: { id: string; label: string }[];
  disabled?: boolean;
}) {
  return (
    <Box component="label" sx={{ display: 'flex', flexDirection: 'column', gap: 0.5, fontSize: tokens.size.body, fontWeight: 600 }}>
      {label}
      <Box component="select" aria-label={label} value={value} disabled={disabled} onChange={(event) => onChange(event.target.value)} sx={fieldSx}>
        <option value="">{emptyLabel}</option>
        {options.map((option) => (
          <option key={option.id} value={option.id}>{option.label}</option>
        ))}
      </Box>
    </Box>
  );
}

function PageSize({ value, onChange }: { value: 50 | 100; onChange: (value: 50 | 100) => void }) {
  return (
    <Box component="label" sx={{ display: 'flex', flexDirection: 'column', gap: 0.25, fontSize: tokens.size.body, fontWeight: 600 }}>
      Page size
      <Box component="select" aria-label="Page size" value={value} onChange={(event) => onChange(Number(event.target.value) === 100 ? 100 : 50)} sx={fieldSx}>
        <option value={50}>50</option>
        <option value={100}>100</option>
      </Box>
    </Box>
  );
}

function Pager({
  start,
  end,
  total,
  page,
  pageSize,
  onPage,
}: {
  start: number;
  end: number;
  total: number;
  page: number;
  pageSize: number;
  onPage: (page: number) => void;
}) {
  return (
    <Box sx={{ display: 'flex', gap: 1, alignItems: 'center', mt: 1, flexWrap: 'wrap' }}>
      <Typography sx={{ fontSize: tokens.size.body }}>{`Showing ${start}–${end} of ${total}`}</Typography>
      <Button size="small" disabled={page <= 1} onClick={() => onPage(page - 1)}>Previous page</Button>
      <Button size="small" disabled={page * pageSize >= total} onClick={() => onPage(page + 1)}>Next page</Button>
    </Box>
  );
}

function FormError({ error }: { error: unknown }) {
  const fields = ['supplierId', 'itemId', 'specifications', 'priceBasis', 'quotedBatchQuantity', 'quantityFrom', 'quantityTo', 'amount', 'currency', 'taxTreatment', 'quotedOn', 'validFrom', 'validTo', 'inclusions', 'exclusions', 'notes', 'kind', 'name', 'recordedOn'];
  const messages = fields.map((field) => fieldError(error, field)).filter((message): message is string => Boolean(message));
  if (messages.length === 0) {
    return <Typography role="alert" sx={{ fontSize: tokens.size.body }}>{failureMessage(error)}</Typography>;
  }
  return (
    <Box role="alert" sx={{ display: 'flex', flexDirection: 'column', gap: 0.5 }}>
      {messages.map((message) => (
        <Typography key={message} sx={{ fontSize: tokens.size.body }}>{message}</Typography>
      ))}
    </Box>
  );
}

function draftFromQuotation(detail: QuotationDetail): QuotationDraft {
  const current = detail.current;
  return {
    supplierId: detail.supplierId,
    itemId: detail.itemId,
    specifications: current.specifications ?? '',
    priceBasis: current.priceBasis,
    quotedBatchQuantity: current.quotedBatchQuantity ?? '',
    quantityFrom: current.quantityFrom ?? '',
    quantityTo: current.quantityTo ?? '',
    amount: current.amount,
    currency: current.currency,
    taxTreatment: current.taxTreatment,
    quotedOn: current.quotedOn,
    validFrom: current.validFrom ?? '',
    validTo: current.validTo ?? '',
    inclusions: current.inclusions ?? '',
    exclusions: current.exclusions ?? '',
    notes: current.notes ?? '',
  };
}

function draftFromRate(detail: InternalRateDetail): RateDraft {
  const current = detail.current;
  return {
    kind: detail.kind,
    name: current.name,
    priceBasis: current.priceBasis,
    amount: current.amount,
    currency: current.currency,
    recordedOn: current.recordedOn,
    validFrom: current.validFrom ?? '',
    validTo: current.validTo ?? '',
    notes: current.notes ?? '',
  };
}

function quotationName(row: QuotationSummary) {
  const subject = row.itemName ?? row.specifications ?? 'No item';
  const batch = row.quotedBatchQuantity ? `, batch ${formatStoredDecimal(row.quotedBatchQuantity)}` : '';
  return `${supplierLabel(row.supplierName, row.supplierActive)}, ${subject}${batch}`;
}

function PriceFacts({ amount, currency, basis, batch }: { amount: string; currency: string; basis: string; batch: string | null }) {
  const presentation = presentPrice(amount, currency, basis, batch);
  return (
    <Box sx={{ display: 'flex', flexDirection: 'column', alignItems: 'flex-start', gap: 0.25 }}>
      <Typography sx={{ fontSize: tokens.size.body }}>{presentation.amountText}</Typography>
      {presentation.quantityText ? <Typography sx={{ fontSize: tokens.size.body }}>{presentation.quantityText}</Typography> : null}
      {presentation.basisText ? <Typography sx={{ fontSize: tokens.size.body }}>{presentation.basisText}</Typography> : null}
    </Box>
  );
}

const textButtonSx = { p: 0, minWidth: 0, justifyContent: 'flex-start', textAlign: 'left', textTransform: 'none', fontWeight: 600 };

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
