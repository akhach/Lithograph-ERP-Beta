import { useCallback, useEffect, useImperativeHandle, useRef, useState, type Ref } from 'react';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Dialog from '@mui/material/Dialog';
import DialogActions from '@mui/material/DialogActions';
import DialogContent from '@mui/material/DialogContent';
import DialogTitle from '@mui/material/DialogTitle';
import Typography from '@mui/material/Typography';
import { ApiRequestError, failureMessage, type CurrentUser } from '../api/client';
import { useLeaveGuard } from '../work/useLeaveGuard';
import { formatStoredDecimal } from '../../shared/money/formatStoredDecimal';
import { DataTable } from '../../shared/table/DataTable';
import { ErrorState, LoadingState } from '../../shared/states/AsyncStates';
import { tokens } from '../../theme/tokens';
import { decimalsDiffer, multiplyDecimals, subtractWhole, sumWhole } from './decimalText';
import { AllocationSection } from './AllocationDraft';
import { CorrectionSection } from './CorrectionDraft';
import { PurchasePriceEditor } from './PurchasePriceDraft';
import { type Account, type AccountsClient, accountsClient, viewAccountsPermission } from '../finance/accountClient';
import { manageSupplierPricesPermission } from './purchasingClient';
import { supplierAdvanceClient, canApplySupplierAdvance, canReleaseSupplierAdvance, type SupplierAdvanceClient } from '../finance/supplierAdvanceClient';
import { canApplyExpenseAdvance, expenseAdvanceClient, type ExpenseAdvanceClient } from '../finance/expenseAdvanceClient';
import { ExpenseAdvanceApplicationForm } from '../finance/ExpenseAdvanceStaff';
import { canConfirmPersonalContribution, personalContributionClient, type PersonalContribution, type PersonalContributionClient } from '../finance/personalContributionClient';
import { PersonalContributionForm } from '../finance/PersonalContributionForm';
import { SupplierAdvanceSection } from './SupplierAdvanceDraft';
import { SupplierPaymentSection, SupplierPaymentStayDialog } from './SupplierPaymentDraft';
import { SupplierPaymentCorrectionDraft } from './SupplierPaymentCorrectionDraft';
import { canCorrectSupplierPayment } from './supplierPaymentCorrectionRecovery';
import { refreshPurchaseDetailsLabel, supplierPaymentCheckpoint, supplierPaymentMeaning } from './supplierPaymentRecovery';
import { viewWorkPermission } from '../work/workClient';
import {
  allocatePurchaseCostsPermission,
  purchaseClient,
  purchasePriceClient,
  recordPurchasesPermission,
  recordSupplierPaymentsPermission,
  taxRecoveryLabel,
  viewActualCostPermission,
  type PurchaseClient,
  type PurchaseCreate,
  type PurchasePriceClient,
  type PurchaseDetail,
  type PurchaseSummary,
  type PurchaseSupplier,
} from './purchaseClient';
import {
  checkPurchaseLabel,
  classifyPurchaseFailure,
  purchaseLockedMessage,
  purchasePermissionHeldMessage,
  purchaseRecordedRefreshMessage,
  purchaseStillUnconfirmedMessage,
  purchaseRefreshLockedMessage,
  reusedMissingMessage,
  reusedUncheckedMessage,
  savingPurchaseLabel,
  uncertainPaidPurchaseMessage,
  uncertainPurchaseMessage,
  uncertainUncheckedMessage,
} from './purchaseRecovery';

type PurchasesPageProps = {
  user: CurrentUser;
  client?: PurchaseClient;
  priceClient?: PurchasePriceClient;
  fundingAccounts?: AccountsClient;
  advances?: SupplierAdvanceClient;
  expenseAdvances?: ExpenseAdvanceClient;
  personalContributions?: PersonalContributionClient;
  focusId?: string | null;
  onDirtyChange?: (dirty: boolean) => void;
  onLockedChange?: (message: string | null) => void;
};

type LineDraft = {
  specifications: string;
  quantityUnit: string;
  priceBasis: string;
  quantity: string;
  unitPrice: string;
  lineTotal: string;
  confirmDiscrepancy: boolean;
  discrepancyReason: string;
};

type Draft = {
  supplierId: string;
  purchasedOn: string;
  taxState: 'unconfirmed' | 'confirmed';
  recoverableAmount: string;
  lines: LineDraft[];
  paidNow: boolean;
  paymentAccountId: string;
  paymentAmount: string;
  paymentDate: string;
};

const fieldSx = {
  boxSizing: 'border-box',
  width: '100%',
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

export function PurchasesPage({
  user,
  client = purchaseClient,
  priceClient = purchasePriceClient,
  fundingAccounts = accountsClient,
  advances = supplierAdvanceClient,
  expenseAdvances = expenseAdvanceClient,
  personalContributions = personalContributionClient,
  focusId = null,
  onDirtyChange,
  onLockedChange,
}: PurchasesPageProps) {
  const canRead = user.permissions.includes(viewActualCostPermission) || user.permissions.includes(recordPurchasesPermission);
  const canSavePrice = canRead && user.permissions.includes(manageSupplierPricesPermission);
  const canRecord = user.permissions.includes(recordPurchasesPermission);
  const canConfirm = user.roles.includes('Director');
  const canAllocate = user.permissions.includes(allocatePurchaseCostsPermission) && user.permissions.includes(viewWorkPermission);
  const canPay = user.permissions.includes(recordSupplierPaymentsPermission)
    && user.permissions.includes(viewAccountsPermission)
    && canRead;
  const canCorrectPayment = canCorrectSupplierPayment(user);
  const canApplyAdvance = canApplySupplierAdvance(user);
  const canReleaseAdvance = canReleaseSupplierAdvance(user);
  const canApplyExpense = canApplyExpenseAdvance(user);
  const canConfirmPersonal = canConfirmPersonalContribution(user);
  const [search, setSearch] = useState('');
  const [page, setPage] = useState(1);
  const [rows, setRows] = useState<PurchaseSummary[] | null>(null);
  const [total, setTotal] = useState(0);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [reload, setReload] = useState(0);
  const [creating, setCreating] = useState(false);
  const [opened, setOpened] = useState<PurchaseDetail | null>(null);
  const [personalResult, setPersonalResult] = useState<PersonalContribution | null>(null);
  const [funding, setFunding] = useState<Account[]>([]);
  const [draftDirty, setDraftDirty] = useState(false);
  const [lockMessage, setLockMessage] = useState<string | null>(null);
  const [blocked, setBlocked] = useState(false);
  const [pendingOpen, setPendingOpen] = useState<string | null>(null);

  useEffect(() => {
    onDirtyChange?.(draftDirty);
  }, [draftDirty, onDirtyChange]);

  useEffect(() => {
    onLockedChange?.(lockMessage);
  }, [lockMessage, onLockedChange]);

  useEffect(() => {
    if (!canPay && !canCorrectPayment) {
      return undefined;
    }
    let cancelled = false;
    void fundingAccounts.list('', 100).then(
      (list) => {
        if (!cancelled) {
          setFunding(list.accounts);
        }
      },
      () => {
        if (!cancelled) {
          setFunding([]);
        }
      },
    );
    return () => {
      cancelled = true;
    };
  }, [canCorrectPayment, canPay, fundingAccounts]);

  useEffect(() => {
    if (!canRead || !focusId) {
      return undefined;
    }
    let cancelled = false;
    void client.get(focusId).then(
      (detail) => {
        if (!cancelled) {
          setOpened(detail);
          setCreating(false);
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
  }, [canRead, client, focusId]);

  useEffect(() => {
    if (!canRead) {
      return undefined;
    }
    let cancelled = false;
    void client.list(search, page).then(
      (result) => {
        if (!cancelled) {
          setRows(result.items);
          setTotal(result.total);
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
  }, [canRead, client, page, reload, search]);

  if (!canRead) {
    return <Typography sx={{ fontSize: tokens.size.body }}>You do not have permission to view purchases.</Typography>;
  }

  return (
    <Box sx={{ display: 'flex', flexDirection: 'column', gap: 1.5 }}>
      <Box sx={{ display: 'flex', justifyContent: 'space-between', gap: 1, flexWrap: 'wrap', alignItems: 'center' }}>
        <Box
          component="input"
          aria-label="Search purchases"
          value={search}
          onChange={(event) => {
            setSearch(event.target.value);
            setPage(1);
          }}
          sx={{ ...fieldSx, maxWidth: 280 }}
        />
        {canRecord ? (
          <Button variant="contained" onClick={requestNew}>
            New purchase
          </Button>
        ) : null}
      </Box>
      {loadError ? <ErrorState title="Purchases could not be loaded." detail={loadError} onRetry={() => setReload((value) => value + 1)} /> : null}
      {rows === null && !loadError ? <LoadingState label="Loading purchases" /> : null}
      {rows ? (
        <Box sx={{ display: 'grid', gridTemplateColumns: { xs: '1fr', md: 'minmax(0, 1.1fr) minmax(280px, 0.9fr)' }, gap: 2, alignItems: 'start' }}>
          <Box>
            <DataTable
              columns={[
                {
                  id: 'supplier',
                  header: 'Supplier',
                  render: (row) => (
                    <Button size="small" sx={{ p: 0, minWidth: 0, textTransform: 'none', fontWeight: 600 }} onClick={() => void open(row.id)}>
                      {row.supplierActive ? row.supplierName : `${row.supplierName} (inactive)`}
                    </Button>
                  ),
                },
                { id: 'date', header: 'Date', render: (row) => row.purchasedOn },
                { id: 'supplierTotal', header: 'Supplier total', render: (row) => money(row.supplierTotal) },
                { id: 'actual', header: 'Actual cost', render: (row) => money(row.actualCost) },
                { id: 'tax', header: 'Recoverable tax', render: (row) => taxRecoveryLabel(row.taxState, row.recoverableAmount) },
                { id: 'unallocated', header: 'Unallocated', render: (row) => money(row.unallocatedAmount) },
              ]}
              rows={rows}
              getRowKey={(row) => row.id}
              emptyTitle="No purchases yet."
            />
            {total > 50 ? (
              <Box sx={{ display: 'flex', gap: 1, alignItems: 'center', mt: 1, flexWrap: 'wrap' }}>
                <Typography sx={{ fontSize: tokens.size.body }}>{`Showing ${(page - 1) * 50 + 1}–${Math.min(page * 50, total)} of ${total}`}</Typography>
                <Button size="small" disabled={page <= 1} onClick={() => setPage((current) => current - 1)}>Previous page</Button>
                <Button size="small" disabled={page * 50 >= total} onClick={() => setPage((current) => current + 1)}>Next page</Button>
              </Box>
            ) : null}
          </Box>
          <Box sx={{ border: 1, borderColor: 'divider', borderRadius: 1, bgcolor: 'background.paper', p: 1 }}>
          {creating ? (
            <PurchaseDraftPanel
              client={client}
              canConfirm={canConfirm}
              canPay={canPay}
              accounts={funding}
              onDirtyChange={setDraftDirty}
              onLockedChange={setLockMessage}
              onClose={() => setCreating(false)}
              onPosted={(detail) => {
                setCreating(false);
                setOpened(detail);
                setReload((value) => value + 1);
              }}
            />
          ) : null}
          {!creating && opened ? (
            <PurchaseDetails
              key={`${opened.id}:${opened.allocationSequence}:${opened.correctionSequence}:${opened.appliedAmount}`}
              client={client}
              detail={opened}
              canAllocate={canAllocate}
              canCorrect={canConfirm}
              canCorrectPayment={canCorrectPayment}
              canPay={canPay}
              canApplyAdvance={canApplyAdvance}
              canReleaseAdvance={canReleaseAdvance}
              canApplyExpense={canApplyExpense}
              canConfirmPersonal={canConfirmPersonal}
              advances={advances}
              expenseAdvances={expenseAdvances}
              personalContributions={personalContributions}
              personalResult={personalResult?.purchaseId === opened.id ? personalResult : null}
              onPersonalRecorded={setPersonalResult}
              accounts={funding}
              canSavePrice={canSavePrice}
              priceClient={priceClient}
              onDirtyChange={setDraftDirty}
              onLockedChange={setLockMessage}
              onClose={() => {
                setDraftDirty(false);
                setLockMessage(null);
                setPersonalResult(null);
                setOpened(null);
              }}
              onAllocated={(detail) => {
                setOpened((current) => (current?.id === detail.id ? detail : current));
                setReload((value) => value + 1);
              }}
            />
          ) : null}
          {!creating && !opened ? (
            <Typography sx={{ fontSize: tokens.size.body, color: 'text.secondary' }}>
              {canRecord ? 'Select a purchase, or record a new one.' : 'Select a purchase.'}
            </Typography>
          ) : null}
          </Box>
        </Box>
      ) : null}
      <SupplierPaymentStayDialog message={lockMessage ?? ''} open={blocked && lockMessage !== null} onStay={() => setBlocked(false)} />
      <Dialog open={pendingOpen !== null} onClose={() => setPendingOpen(null)} transitionDuration={0}>
        <DialogTitle>You have unsaved changes</DialogTitle>
        <DialogContent>
          <Typography sx={{ fontSize: tokens.size.body }}>Leave this draft? Unsaved edits will be discarded.</Typography>
        </DialogContent>
        <DialogActions>
          <Button variant="outlined" onClick={() => setPendingOpen(null)}>Stay</Button>
          <Button
            onClick={() => {
              const id = pendingOpen;
              setPendingOpen(null);
              setCreating(false);
              setDraftDirty(false);
              if (id === '__new__') {
                setOpened(null);
                setCreating(true);
              } else if (id) {
                void load(id);
              } else {
                setOpened(null);
              }
            }}
          >
            Leave
          </Button>
        </DialogActions>
      </Dialog>
    </Box>
  );

  function requestNew() {
    if (lockMessage) {
      setBlocked(true);
      return;
    }
    if (draftDirty) {
      setPendingOpen('__new__');
      return;
    }
    setOpened(null);
    setCreating(true);
  }

  async function open(id: string) {
    if (lockMessage) {
      setBlocked(true);
      return;
    }
    if (draftDirty) {
      setPendingOpen(id);
      return;
    }
    await load(id);
  }

  async function load(id: string) {
    try {
      setOpened(await client.get(id));
      setCreating(false);
      setLoadError(null);
    } catch (error) {
      setLoadError(failureMessage(error));
    }
  }
}

export function PurchaseDraftPanel({
  client,
  canConfirm,
  canPay = false,
  accounts = [],
  onDirtyChange,
  onLockedChange,
  onClose,
  onPosted,
  contextNote = null,
  closeRef,
}: {
  client: PurchaseClient;
  canConfirm: boolean;
  canPay?: boolean;
  accounts?: Account[];
  onDirtyChange: (dirty: boolean) => void;
  onLockedChange?: (message: string | null) => void;
  onClose: () => void;
  onPosted: (detail: PurchaseDetail) => void;
  contextNote?: string | null;
  closeRef?: Ref<PurchaseCloseHandle | null>;
}) {
  const [draft, setDraft] = useState<Draft>(() => emptyDraft());
  const [baseline] = useState(() => JSON.stringify(emptyDraft()));
  const [suppliers, setSuppliers] = useState<PurchaseSupplier[]>([]);
  const [supplierPage, setSupplierPage] = useState(1);
  const [supplierCount, setSupplierCount] = useState(0);
  const [error, setError] = useState<string | null>(null);
  const [submitting, setSubmitting] = useState(false);
  const [uncertain, setUncertain] = useState(false);
  const [permissionHeld, setPermissionHeld] = useState(false);
  const [reused, setReused] = useState(false);
  const [checking, setChecking] = useState(false);
  const [recordedId, setRecordedId] = useState<string | null>(null);
  const [pendingLeave, setPendingLeave] = useState(false);
  const keyRef = useRef(crypto.randomUUID());
  const pending = useRef<PurchaseCreate | null>(null);
  const inflight = useRef(false);
  const dirty = JSON.stringify(draft) !== baseline;
  const locked = submitting || uncertain || permissionHeld || reused || checking || recordedId !== null;
  const holdMessage = recordedId !== null
    ? purchaseRefreshLockedMessage
    : locked
      ? purchaseLockedMessage
      : null;
  const guard = useLeaveGuard(dirty || holdMessage !== null);
  const funding = accounts.filter((account) => account.currency === 'AMD');

  useEffect(() => {
    onDirtyChange(holdMessage === null && dirty);
  }, [dirty, holdMessage, onDirtyChange]);

  useEffect(() => () => onDirtyChange(false), [onDirtyChange]);

  useEffect(() => {
    onLockedChange?.(holdMessage);
    return () => onLockedChange?.(null);
  }, [holdMessage, onLockedChange]);

  useEffect(() => {
    let cancelled = false;
    void client.listSuppliers('', supplierPage).then(
      (result) => {
        if (!cancelled) {
          setSuppliers(result.items);
          setSupplierCount(result.total);
        }
      },
      () => undefined,
    );
    return () => {
      cancelled = true;
    };
  }, [client, supplierPage]);

  const supplierTotal = sumWhole(draft.lines.map((line) => line.lineTotal.trim()));
  const actualCost = supplierTotal === null
    ? null
    : draft.taxState === 'confirmed' && canConfirm
      ? subtractWhole(supplierTotal, draft.recoverableAmount.trim())
      : supplierTotal;

  async function save() {
    if (inflight.current || checking || reused || permissionHeld || recordedId) {
      return;
    }
    const body = pending.current ?? build();
    if (!body) {
      return;
    }
    inflight.current = true;
    pending.current = body;
    setSubmitting(true);
    setError(null);
    try {
      const created = await client.create(body, keyRef.current);
      pending.current = null;
      setUncertain(false);
      setPermissionHeld(false);
      onPosted(created);
    } catch (caught) {
      if (body.payment && caught instanceof ApiRequestError && caught.status === 403) {
        setPermissionHeld(true);
        setUncertain(false);
        setReused(false);
        setError(purchasePermissionHeldMessage);
        return;
      }
      const kind = classifyPurchaseFailure(caught);
      if (kind === 'uncertain') {
        setUncertain(true);
        setError(body.payment ? uncertainPaidPurchaseMessage : uncertainPurchaseMessage);
        return;
      }
      if (kind === 'reused') {
        setReused(true);
        setUncertain(false);
        await lookup(true);
        return;
      }
      pending.current = null;
      setUncertain(false);
      setPermissionHeld(false);
      setReused(false);
      keyRef.current = crypto.randomUUID();
      setError(explain(caught));
    } finally {
      inflight.current = false;
      setSubmitting(false);
    }
  }

  async function showRecorded(purchaseId: string) {
    try {
      const fresh = await client.get(purchaseId);
      if (fresh.id !== purchaseId) {
        setRecordedId(purchaseId);
        setUncertain(false);
        setPermissionHeld(false);
        setError(purchaseRecordedRefreshMessage);
        return;
      }
      pending.current = null;
      setRecordedId(null);
      setUncertain(false);
      setPermissionHeld(false);
      onPosted(fresh);
    } catch {
      setRecordedId(purchaseId);
      setUncertain(false);
      setPermissionHeld(false);
      setError(purchaseRecordedRefreshMessage);
    }
  }

  async function refreshDetails() {
    if (!recordedId || inflight.current) {
      return;
    }
    inflight.current = true;
    setChecking(true);
    setError(null);
    try {
      const fresh = await client.get(recordedId);
      if (fresh.id !== recordedId) {
        setError(purchaseRecordedRefreshMessage);
        return;
      }
      pending.current = null;
      setRecordedId(null);
      onPosted(fresh);
    } catch {
      setError(purchaseRecordedRefreshMessage);
    } finally {
      inflight.current = false;
      setChecking(false);
    }
  }

  async function lookup(fromReused: boolean) {
    setChecking(true);
    setError(null);
    try {
      const found = await client.resolve(keyRef.current);
      await showRecorded(found.id);
    } catch (caught) {
      if (caught instanceof ApiRequestError && caught.status === 403) {
        setPermissionHeld(true);
        setError(purchasePermissionHeldMessage);
        return;
      }
      if (caught instanceof ApiRequestError && caught.status === 404) {
        setError(fromReused ? reusedMissingMessage : purchaseStillUnconfirmedMessage);
        return;
      }
      setError(fromReused ? reusedUncheckedMessage : uncertainUncheckedMessage);
    } finally {
      setChecking(false);
    }
  }

  function build(): PurchaseCreate | null {
    if (!draft.supplierId) {
      setError('Choose a supplier.');
      return null;
    }
    if (!draft.purchasedOn) {
      setError('Enter the purchase date.');
      return null;
    }
    const lines = [];
    for (const line of draft.lines) {
      const quantityUnit = line.quantityUnit.trim();
      const priceBasis = line.priceBasis.trim();
      if (!quantityUnit) {
        setError('Enter what the quantity measures.');
        return null;
      }
      if (!priceBasis) {
        setError('Enter what one unit price applies to.');
        return null;
      }
      const reference = multiplyDecimals(line.quantity, line.unitPrice);
      const differs = reference ? decimalsDiffer(reference, line.lineTotal.trim()) : null;
      if (differs === true && (!line.confirmDiscrepancy || line.discrepancyReason.trim() === '')) {
        setError('Confirm the difference and enter a reason. The difference is not rounded.');
        return null;
      }
      lines.push({
        specifications: line.specifications.trim() || null,
        quantityUnit,
        priceBasis,
        quantity: line.quantity.trim(),
        unitPrice: line.unitPrice.trim(),
        lineTotal: line.lineTotal.trim(),
        confirmDiscrepancy: differs === true,
        discrepancyReason: differs === true ? line.discrepancyReason.trim() : null,
      });
    }
    const confirmed = canConfirm && draft.taxState === 'confirmed';
    if (draft.paidNow && (!draft.paymentAccountId || draft.paymentAmount.trim() === '' || draft.paymentDate === '')) {
      setError('Choose the funding account, a positive whole AMD amount, and the payment date.');
      return null;
    }
    return {
      supplierId: draft.supplierId,
      purchasedOn: draft.purchasedOn,
      taxState: confirmed ? 'confirmed' : 'unconfirmed',
      recoverableAmount: confirmed ? draft.recoverableAmount.trim() : null,
      lines,
      payment: draft.paidNow
        ? { accountId: draft.paymentAccountId, amount: draft.paymentAmount.trim(), businessOn: draft.paymentDate }
        : null,
    };
  }

  const requestClose = useCallback(() => {
    if (holdMessage !== null || dirty) {
      setPendingLeave(true);
      return;
    }
    onClose();
  }, [dirty, holdMessage, onClose]);

  useImperativeHandle(closeRef, () => ({ requestClose }), [requestClose]);

  return (
    <Box sx={{ display: 'flex', flexDirection: 'column', gap: 1 }}>
      <Box sx={{ display: 'flex', justifyContent: 'space-between', gap: 1, alignItems: 'center' }}>
        <Typography component="h2" sx={{ fontSize: 16, fontWeight: 700 }}>New purchase</Typography>
        <Button size="small" variant="outlined" aria-label="Close" onClick={requestClose} disabled={submitting || checking}>Close</Button>
      </Box>
      <Typography sx={{ fontSize: tokens.size.body, color: 'text.secondary' }}>
        {draft.paidNow
          ? 'Saving records the purchase, the supplier payable, and this payment together.'
          : 'Saving records the purchase and the supplier payable. It does not record a payment.'}
      </Typography>
      {contextNote ? <Typography sx={{ fontSize: tokens.size.body }}>{contextNote}</Typography> : null}
      <Box sx={{ display: 'flex', gap: 1, flexWrap: 'wrap' }}>
        <Button variant="contained" disabled={checking || reused || permissionHeld || recordedId !== null || (submitting && !uncertain)} onClick={() => void save()}>
          {submitting ? savingPurchaseLabel : uncertain ? 'Retry the original save' : 'Save'}
        </Button>
        <Button variant="outlined" disabled={submitting || checking} onClick={requestClose}>Cancel</Button>
        {recordedId === null && (uncertain || permissionHeld || reused) ? (
          <Button variant="outlined" disabled={checking} onClick={() => void lookup(reused)}>{checkPurchaseLabel}</Button>
        ) : null}
        {recordedId !== null ? (
          <Button variant="outlined" disabled={checking} onClick={() => void refreshDetails()}>{refreshPurchaseDetailsLabel}</Button>
        ) : null}
      </Box>
      {error ? <Typography role="alert" sx={{ fontSize: tokens.size.body }}>{error}</Typography> : null}
      <Box component="label" sx={{ display: 'flex', flexDirection: 'column', gap: 0.5, fontSize: tokens.size.body }}>
        Supplier
        <Box
          component="select"
          aria-label="Supplier"
          value={draft.supplierId}
          disabled={locked}
          onChange={(event) => setDraft((current) => ({ ...current, supplierId: event.target.value }))}
          sx={fieldSx}
        >
          <option value="">Choose a supplier</option>
          {suppliers.map((supplier) => <option key={supplier.id} value={supplier.id}>{supplier.name}</option>)}
        </Box>
      </Box>
      {supplierCount > 50 ? (
        <Box sx={{ display: 'flex', gap: 1 }}>
          <Button size="small" disabled={supplierPage <= 1 || locked} onClick={() => setSupplierPage((current) => current - 1)}>Previous suppliers</Button>
          <Button size="small" disabled={locked || supplierPage * 50 >= supplierCount} onClick={() => setSupplierPage((current) => current + 1)}>Next suppliers</Button>
        </Box>
      ) : null}
      <Box component="label" sx={{ display: 'flex', flexDirection: 'column', gap: 0.5, fontSize: tokens.size.body }}>
        Purchase date
        <Box
          component="input"
          type="date"
          aria-label="Purchase date"
          value={draft.purchasedOn}
          disabled={locked}
          onChange={(event) => setDraft((current) => ({ ...current, purchasedOn: event.target.value }))}
          sx={fieldSx}
        />
      </Box>
      {draft.lines.map((line, index) => {
        const reference = multiplyDecimals(line.quantity, line.unitPrice);
        const differs = reference && line.lineTotal.trim() ? decimalsDiffer(reference, line.lineTotal.trim()) : null;
        return (
          <Box key={index} sx={{ display: 'flex', flexDirection: 'column', gap: 0.75, p: 1, border: 1, borderColor: 'divider', borderRadius: 1 }}>
            <Box sx={{ display: 'flex', justifyContent: 'space-between', gap: 1 }}>
              <Typography sx={{ fontSize: tokens.size.body, fontWeight: 700 }}>{`Line ${index + 1}`}</Typography>
              {draft.lines.length > 1 ? (
                <Button size="small" disabled={locked} onClick={() => setDraft((current) => ({ ...current, lines: current.lines.filter((_, lineIndex) => lineIndex !== index) }))}>
                  {`Remove line ${index + 1}`}
                </Button>
              ) : null}
            </Box>
            <Field label={`Specifications for line ${index + 1}`} value={line.specifications} disabled={locked} onChange={(value) => updateLine(index, { specifications: value })} />
            <Field label={`What the quantity measures for line ${index + 1}`} value={line.quantityUnit} disabled={locked} onChange={(value) => updateLine(index, { quantityUnit: value })} />
            <Typography sx={{ fontSize: tokens.size.body }} aria-label={`Quantity unit for line ${index + 1}`}>
              {line.quantityUnit.trim() ? `Quantity measures: ${line.quantityUnit.trim()}` : 'Enter what the quantity measures.'}
            </Typography>
            <Field label={`Quantity for line ${index + 1}`} value={line.quantity} disabled={locked} onChange={(value) => updateLine(index, { quantity: value })} />
            <Field label={`What one unit price applies to for line ${index + 1}`} value={line.priceBasis} disabled={locked} onChange={(value) => updateLine(index, { priceBasis: value })} />
            <Typography sx={{ fontSize: tokens.size.body }} aria-label={`Price basis for line ${index + 1}`}>
              {line.priceBasis.trim() ? `One unit price applies to: ${line.priceBasis.trim()}` : 'Enter what one unit price applies to.'}
            </Typography>
            <Field label={`Unit price for line ${index + 1}`} value={line.unitPrice} disabled={locked} onChange={(value) => updateLine(index, { unitPrice: value })} />
            <Typography sx={{ fontSize: tokens.size.body }} aria-label={`Reference amount for line ${index + 1}`}>
              {`Reference amount: ${reference ? money(reference) : 'Enter a quantity and a unit price.'}`}
            </Typography>
            <Field label={`Supplier line total for line ${index + 1}`} value={line.lineTotal} disabled={locked} onChange={(value) => updateLine(index, { lineTotal: value })} />
            {differs ? (
              <>
                <Box component="label" sx={{ display: 'flex', gap: 1, alignItems: 'center', fontSize: tokens.size.body }}>
                  <Box
                    component="input"
                    type="checkbox"
                    aria-label={`Confirm the difference for line ${index + 1}`}
                    checked={line.confirmDiscrepancy}
                    disabled={locked}
                    onChange={(event) => updateLine(index, { confirmDiscrepancy: event.target.checked })}
                  />
                  The supplier line total differs from the reference amount
                </Box>
                <Field label={`Reason for the difference on line ${index + 1}`} value={line.discrepancyReason} disabled={locked} onChange={(value) => updateLine(index, { discrepancyReason: value })} />
              </>
            ) : null}
          </Box>
        );
      })}
      <Button
        size="small"
        disabled={locked || draft.lines.length >= 50}
        onClick={() => setDraft((current) => ({ ...current, lines: [...current.lines, emptyLine()] }))}
      >
        Add line
      </Button>
      <Box component="label" sx={{ display: 'flex', gap: 1, alignItems: 'center', fontSize: tokens.size.body }}>
        <Box
          component="input"
          type="radio"
          name="purchase-tax"
          aria-label="Recoverable tax not confirmed"
          checked={draft.taxState === 'unconfirmed'}
          disabled={locked}
          onChange={() => setDraft((current) => ({ ...current, taxState: 'unconfirmed', recoverableAmount: '' }))}
        />
        Recoverable tax not confirmed
      </Box>
      {canConfirm ? (
        <Box component="label" sx={{ display: 'flex', gap: 1, alignItems: 'center', fontSize: tokens.size.body }}>
          <Box
            component="input"
            type="radio"
            name="purchase-tax"
            aria-label="Recoverable tax confirmed"
            checked={draft.taxState === 'confirmed'}
            disabled={locked}
            onChange={() => setDraft((current) => ({ ...current, taxState: 'confirmed' }))}
          />
          Recoverable tax confirmed
        </Box>
      ) : (
        <Typography sx={{ fontSize: tokens.size.body }}>Confirming recoverable tax requires the Director role.</Typography>
      )}
      {canConfirm && draft.taxState === 'confirmed' ? (
        <Field label="Recoverable amount" value={draft.recoverableAmount} disabled={locked} onChange={(value) => setDraft((current) => ({ ...current, recoverableAmount: value }))} />
      ) : null}
      <Typography sx={{ fontSize: tokens.size.body }}>{`Supplier total: ${supplierTotal ? money(supplierTotal) : 'Enter whole-AMD line totals.'}`}</Typography>
      <Typography sx={{ fontSize: tokens.size.body }}>
        {draft.taxState === 'confirmed' && canConfirm
          ? `Actual cost: ${actualCost ? money(actualCost) : 'Enter a whole-AMD recoverable amount that does not exceed the supplier total.'}`
          : `Actual cost: ${supplierTotal ? money(supplierTotal) : 'Enter whole-AMD line totals.'} Recoverable tax not confirmed.`}
      </Typography>
      {canPay ? (
        <Box sx={{ display: 'flex', flexDirection: 'column', gap: 1 }}>
          <Box component="label" sx={{ display: 'flex', gap: 1, alignItems: 'center', fontSize: tokens.size.body }}>
            <Box
              component="input"
              type="checkbox"
              aria-label="Paid now"
              checked={draft.paidNow}
              disabled={locked}
              onChange={(event) => setDraft((current) => ({ ...current, paidNow: event.target.checked }))}
            />
            Paid now
          </Box>
          {draft.paidNow ? (
            <>
              <Typography sx={{ fontSize: tokens.size.body }}>{supplierPaymentMeaning}</Typography>
              <Typography sx={{ fontSize: tokens.size.body }}>{supplierPaymentCheckpoint}</Typography>
              <Typography sx={{ fontSize: tokens.size.body }}>This payment applies to the supplier total, not the actual cost.</Typography>
              <Box component="label" sx={{ display: 'flex', flexDirection: 'column', gap: 0.5, fontSize: tokens.size.body }}>
                Funding account
                <Box
                  component="select"
                  aria-label="Funding account"
                  value={draft.paymentAccountId}
                  disabled={locked || funding.length === 0}
                  onChange={(event) => setDraft((current) => ({ ...current, paymentAccountId: event.target.value }))}
                  sx={fieldSx}
                >
                  <option value="">Choose an account</option>
                  {funding.map((account) => (
                    <option key={account.id} value={account.id}>{`${account.name} (${account.kind})`}</option>
                  ))}
                </Box>
              </Box>
              <Field label="Payment amount" value={draft.paymentAmount} disabled={locked} onChange={(value) => setDraft((current) => ({ ...current, paymentAmount: value }))} />
              <Box component="label" sx={{ display: 'flex', flexDirection: 'column', gap: 0.5, fontSize: tokens.size.body }}>
                Payment date
                <Box
                  component="input"
                  type="date"
                  aria-label="Payment date"
                  value={draft.paymentDate}
                  disabled={locked}
                  onChange={(event) => setDraft((current) => ({ ...current, paymentDate: event.target.value }))}
                  sx={fieldSx}
                />
              </Box>
            </>
          ) : null}
        </Box>
      ) : null}
      <SupplierPaymentStayDialog
        message={holdMessage ?? ''}
        open={holdMessage !== null && (pendingLeave || guard.pendingTo !== null)}
        onStay={() => { setPendingLeave(false); guard.stay(); }}
      />
      <LeaveDialog
        open={holdMessage === null && (pendingLeave || guard.pendingTo !== null)}
        onStay={() => { setPendingLeave(false); guard.stay(); }}
        onLeave={() => { setPendingLeave(false); if (guard.pendingTo) { guard.leave(); return; } onClose(); }}
      />
    </Box>
  );

  function updateLine(index: number, patch: Partial<LineDraft>) {
    setDraft((current) => {
      const lines = current.lines.map((line, lineIndex) => (lineIndex === index ? { ...line, ...patch } : line));
      const next = lines[index];
      const reference = multiplyDecimals(next.quantity, next.unitPrice);
      const differs = reference && next.lineTotal.trim() ? decimalsDiffer(reference, next.lineTotal.trim()) : null;
      if (differs !== true) {
        lines[index] = { ...next, confirmDiscrepancy: false, discrepancyReason: '' };
      }
      return { ...current, lines };
    });
  }
}

export function PurchaseDetails({
  client,
  priceClient,
  detail,
  canAllocate,
  canCorrect,
  canCorrectPayment = false,
  canPay = false,
  canApplyAdvance = false,
  canReleaseAdvance = false,
  canApplyExpense = false,
  canConfirmPersonal = false,
  advances = supplierAdvanceClient,
  expenseAdvances = expenseAdvanceClient,
  personalContributions = personalContributionClient,
  personalResult = null,
  onPersonalRecorded,
  accounts = [],
  canSavePrice,
  onDirtyChange,
  onLockedChange,
  onClose,
  onAllocated,
  closeRef,
}: {
  client: PurchaseClient;
  priceClient: PurchasePriceClient;
  detail: PurchaseDetail;
  canAllocate: boolean;
  canCorrect: boolean;
  canCorrectPayment?: boolean;
  canPay?: boolean;
  canApplyAdvance?: boolean;
  canReleaseAdvance?: boolean;
  canApplyExpense?: boolean;
  canConfirmPersonal?: boolean;
  advances?: SupplierAdvanceClient;
  expenseAdvances?: ExpenseAdvanceClient;
  personalContributions?: PersonalContributionClient;
  personalResult?: PersonalContribution | null;
  onPersonalRecorded?: (result: PersonalContribution) => void;
  accounts?: Account[];
  canSavePrice: boolean;
  onDirtyChange: (dirty: boolean) => void;
  onLockedChange?: (message: string | null) => void;
  onClose: () => void;
  onAllocated: (detail: PurchaseDetail) => void;
  closeRef?: Ref<PurchaseCloseHandle | null>;
}) {
  const [allocationDirty, setAllocationDirty] = useState(false);
  const [correctionDirty, setCorrectionDirty] = useState(false);
  const [paymentDirty, setPaymentDirty] = useState(false);
  const [paymentHold, setPaymentHold] = useState<string | null>(null);
  const [paymentCorrectionDirty, setPaymentCorrectionDirty] = useState(false);
  const [paymentCorrectionHold, setPaymentCorrectionHold] = useState<string | null>(null);
  const [advanceDirty, setAdvanceDirty] = useState(false);
  const [advanceHold, setAdvanceHold] = useState<string | null>(null);
  const [expenseDirty, setExpenseDirty] = useState(false);
  const [expenseHold, setExpenseHold] = useState<string | null>(null);
  const [personalDirty, setPersonalDirty] = useState(false);
  const [personalHold, setPersonalHold] = useState<string | null>(null);
  const [priceDirty, setPriceDirty] = useState(false);
  const [priceLineId, setPriceLineId] = useState<string | null>(null);
  const [closeAsked, setCloseAsked] = useState(false);
  const draftDirty = allocationDirty || correctionDirty || paymentDirty || paymentCorrectionDirty || advanceDirty || expenseDirty || personalDirty || priceDirty;
  const activeHold = personalHold ?? expenseHold ?? advanceHold ?? paymentCorrectionHold ?? paymentHold;
  const guard = useLeaveGuard(draftDirty || activeHold !== null);
  useEffect(() => {
    onDirtyChange(draftDirty);
  }, [draftDirty, onDirtyChange]);
  useEffect(() => {
    onLockedChange?.(activeHold);
    return () => onLockedChange?.(null);
  }, [activeHold, onLockedChange]);

  const requestClose = useCallback(() => {
    if (activeHold || draftDirty) {
      setCloseAsked(true);
      return;
    }
    onClose();
  }, [activeHold, draftDirty, onClose]);

  useImperativeHandle(closeRef, () => ({ requestClose }), [requestClose]);

  function stayHere() {
    setCloseAsked(false);
    guard.stay();
  }

  return (
    <Box sx={{ display: 'flex', flexDirection: 'column', gap: 1 }}>
      <Box sx={{ display: 'flex', justifyContent: 'space-between', gap: 1, alignItems: 'center' }}>
        <Typography component="h2" sx={{ fontSize: 16, fontWeight: 700 }}>Purchase</Typography>
        <Button size="small" variant="outlined" aria-label="Close" onClick={requestClose}>Close</Button>
      </Box>
      <Typography sx={{ fontSize: tokens.size.body }}>{`Supplier: ${detail.supplierActive ? detail.supplierName : `${detail.supplierName} (inactive)`}`}</Typography>
      <Typography sx={{ fontSize: tokens.size.body }}>{`Purchase date: ${detail.purchasedOn}`}</Typography>
      <Typography sx={{ fontSize: tokens.size.body }}>{`Supplier total: ${money(detail.supplierTotal)}`}</Typography>
      <Typography sx={{ fontSize: tokens.size.body }}>{`Actual cost: ${money(detail.actualCost)}`}</Typography>
      <Typography sx={{ fontSize: tokens.size.body }}>{taxRecoveryLabel(detail.taxState, detail.recoverableAmount)}</Typography>
      <Typography sx={{ fontSize: tokens.size.body }}>{`Supplier payable: ${money(detail.payable.amount)}`}</Typography>
      <Typography sx={{ fontSize: tokens.size.body }}>{`Already paid: ${money(detail.appliedAmount)}`}</Typography>
      <Typography sx={{ fontSize: tokens.size.body }}>{`Remaining: ${money(detail.remainingAmount)}`}</Typography>
      <ExpenseAdvanceApplicationForm
        client={expenseAdvances}
        purchases={client}
        detail={detail}
        canApply={canApplyExpense}
        onDirtyChange={setExpenseDirty}
        onHoldChange={setExpenseHold}
        onChanged={(next) => {
          if (next.id === detail.id) {
            onAllocated(next);
          }
        }}
      />
      <PersonalContributionForm
        client={personalContributions}
        purchases={client}
        detail={detail}
        canConfirm={canConfirmPersonal}
        recorded={personalResult}
        onDirtyChange={setPersonalDirty}
        onHoldChange={setPersonalHold}
        onRecorded={(result) => onPersonalRecorded?.(result)}
        onChanged={(next) => {
          if (next.id === detail.id) {
            onAllocated(next);
          }
        }}
      />
      <Typography sx={{ fontSize: tokens.size.body, fontWeight: 700 }}>Direct payments</Typography>
      <Typography sx={{ fontSize: tokens.size.body }}>A direct payment is cash that left an account.</Typography>
      {detail.payments.length === 0 ? <Typography sx={{ fontSize: tokens.size.body }}>No direct payment is recorded.</Typography> : null}
      {detail.payments.map((payment) => {
        const current = (payment.corrections ?? []).find((correction) => correction.current && correction.action === 'replace');
        const voided = payment.state === 'voided' || (payment.corrections ?? []).some((correction) => correction.current && correction.action === 'void');
        const targetPaymentId = current || voided ? null : payment.id;
        const targetCorrectionId = current && !voided ? current.id : null;
        return (
          <Box key={payment.id}>
            <Typography sx={{ fontSize: tokens.size.body }}>
              {`Direct payment · ${payment.businessOn} · ${money(payment.amount)}${payment.accountName ? ` · ${payment.accountName}` : ''}`}
            </Typography>
            {(payment.corrections ?? []).map((correction) => (
              <Typography key={correction.id} sx={{ fontSize: tokens.size.body }}>
                {correction.action === 'void'
                  ? `Voided. ${correction.reason}`
                  : `Replaced with ${correction.businessOn} · ${money(correction.amount ?? '0')}${correction.accountName ? ` · ${correction.accountName}` : ''}. ${correction.reason}`}
              </Typography>
            ))}
            {canCorrectPayment && !voided ? (
              <SupplierPaymentCorrectionDraft
                client={client}
                purchaseId={detail.id}
                targetPaymentId={targetPaymentId}
                targetCorrectionId={targetCorrectionId}
                accounts={accounts}
                onDirtyChange={setPaymentCorrectionDirty}
                onHoldChange={setPaymentCorrectionHold}
                onCorrected={(next) => {
                  if (next.id === detail.id) {
                    onAllocated(next);
                  }
                }}
              />
            ) : null}
          </Box>
        );
      })}
      <SupplierAdvanceSection
        client={advances}
        purchases={client}
        detail={detail}
        canApply={canApplyAdvance}
        canRelease={canReleaseAdvance}
        onDirtyChange={setAdvanceDirty}
        onHoldChange={setAdvanceHold}
        onChanged={(next) => {
          if (next.id === detail.id) {
            onAllocated(next);
          }
        }}
      />
      <SupplierPaymentSection
        client={client}
        detail={detail}
        canPay={canPay}
        accounts={accounts}
        onDirtyChange={setPaymentDirty}
        onHoldChange={setPaymentHold}
        onPaid={(next) => {
          if (next.id === detail.id) {
            onAllocated(next);
          }
        }}
      />
      <Typography sx={{ fontSize: tokens.size.body, fontWeight: 700 }}>Original purchase lines</Typography>
      <Typography sx={{ fontSize: tokens.size.body }}>These lines are the original purchase facts. A correction does not change them.</Typography>
      {detail.lines.map((line) => (
        <Box key={line.id} sx={{ display: 'flex', flexDirection: 'column', gap: 0.25 }}>
          <Typography sx={{ fontSize: tokens.size.body, fontWeight: 700 }}>{`Line ${line.sortOrder}`}</Typography>
          <Typography sx={{ fontSize: tokens.size.body }}>{line.specifications ?? 'No specifications'}</Typography>
          <Typography sx={{ fontSize: tokens.size.body }}>{line.quantityUnit ? `Quantity measures: ${line.quantityUnit}` : 'Quantity unit not recorded'}</Typography>
          <Typography sx={{ fontSize: tokens.size.body }}>{`Quantity ${line.quantity} · Unit price ${line.unitPrice} AMD`}</Typography>
          <Typography sx={{ fontSize: tokens.size.body }}>{line.priceBasis ? `One unit price applies to: ${line.priceBasis}` : 'Price basis not recorded'}</Typography>
          <Typography sx={{ fontSize: tokens.size.body }}>{`Reference amount ${money(line.referenceAmount)}`}</Typography>
          <Typography sx={{ fontSize: tokens.size.body }}>{`Supplier line total ${money(line.lineTotal)}`}</Typography>
          {line.discrepancyReason ? <Typography sx={{ fontSize: tokens.size.body }}>{`Difference reason: ${line.discrepancyReason}`}</Typography> : null}
          {canSavePrice && priceLineId !== line.id ? (
            <Button size="small" variant="contained" disabled={priceLineId !== null} onClick={() => setPriceLineId(line.id)}>Save as supplier price</Button>
          ) : null}
          {priceLineId === line.id ? (
            <PurchasePriceEditor
              client={priceClient}
              source={{
                supplierName: detail.supplierName,
                purchasedOn: detail.purchasedOn,
                currency: detail.currency,
                purchaseId: detail.id,
                line,
                corrected: detail.correctionSequence > 0,
              }}
              onDirtyChange={setPriceDirty}
              onClose={() => setPriceLineId(null)}
              onSaved={() => setPriceLineId(null)}
            />
          ) : null}
        </Box>
      ))}
      <CorrectionSection client={client} detail={detail} canCorrect={canCorrect} onDirtyChange={setCorrectionDirty} onSaved={onAllocated} />
      <AllocationSection client={client} detail={detail} canEdit={canAllocate} suspendLeaveGuard={activeHold !== null} onDirtyChange={setAllocationDirty} onSaved={onAllocated} />
      <SupplierPaymentStayDialog message={activeHold ?? ''} open={activeHold !== null && (closeAsked || guard.pendingTo !== null)} onStay={stayHere} />
      <LeaveDialog
        open={activeHold === null && (closeAsked || guard.pendingTo !== null)}
        onStay={stayHere}
        onLeave={() => {
          setCloseAsked(false);
          if (guard.pendingTo) {
            guard.leave();
            return;
          }
          onClose();
        }}
      />
    </Box>
  );
}

function Field({ label, value, disabled, onChange }: { label: string; value: string; disabled: boolean; onChange: (value: string) => void }) {
  return (
    <Box component="label" sx={{ display: 'flex', flexDirection: 'column', gap: 0.5, fontSize: tokens.size.body }}>
      {label}
      <Box component="input" aria-label={label} value={value} disabled={disabled} onChange={(event) => onChange(event.target.value)} sx={fieldSx} />
    </Box>
  );
}

type PurchaseCloseHandle = { requestClose: () => void };

function LeaveDialog({ open, onStay, onLeave }: { open: boolean; onStay: () => void; onLeave: () => void }) {
  return (
    <Dialog open={open} onClose={onStay} transitionDuration={0}>
      <DialogTitle>You have unsaved changes</DialogTitle>
      <DialogContent>
        <Typography sx={{ fontSize: tokens.size.body }}>Leave this draft? Unsaved edits will be discarded.</Typography>
      </DialogContent>
      <DialogActions>
        <Button variant="outlined" onClick={onStay}>Stay</Button>
        <Button onClick={onLeave}>Leave</Button>
      </DialogActions>
    </Dialog>
  );
}

function emptyLine(): LineDraft {
  return { specifications: '', quantityUnit: '', priceBasis: '', quantity: '', unitPrice: '', lineTotal: '', confirmDiscrepancy: false, discrepancyReason: '' };
}

function emptyDraft(): Draft {
  return {
    supplierId: '',
    purchasedOn: today(),
    taxState: 'unconfirmed',
    recoverableAmount: '',
    lines: [emptyLine()],
    paidNow: false,
    paymentAccountId: '',
    paymentAmount: '',
    paymentDate: '',
  };
}

function today(): string {
  const now = new Date();
  return `${now.getFullYear()}-${String(now.getMonth() + 1).padStart(2, '0')}-${String(now.getDate()).padStart(2, '0')}`;
}

function money(value: string): string {
  return `${formatStoredDecimal(value)} AMD`;
}

function explain(error: unknown): string {
  if (error instanceof ApiRequestError && error.errors) {
    const first = Object.values(error.errors)[0]?.[0];
    if (first) {
      return first;
    }
  }
  if (error instanceof ApiRequestError && error.status === 403) {
    return error.message;
  }
  return failureMessage(error);
}
