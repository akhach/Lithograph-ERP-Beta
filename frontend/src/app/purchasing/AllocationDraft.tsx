import { useEffect, useRef, useState } from 'react';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Dialog from '@mui/material/Dialog';
import DialogActions from '@mui/material/DialogActions';
import DialogContent from '@mui/material/DialogContent';
import DialogTitle from '@mui/material/DialogTitle';
import Typography from '@mui/material/Typography';
import { ApiRequestError, failureMessage } from '../api/client';
import { useLeaveGuard } from '../work/useLeaveGuard';
import { formatStoredDecimal } from '../../shared/money/formatStoredDecimal';
import { tokens } from '../../theme/tokens';
import { isWholeAmd } from './decimalText';
import {
  type AllocationLineInput,
  type AllocationSave,
  type AllocationTarget,
  type PurchaseAllocation,
  type PurchaseClient,
  type PurchaseDetail,
} from './purchaseClient';
import {
  allocationNotSavedMessage,
  allocationReusedMissingMessage,
  allocationReusedUncheckedMessage,
  allocationUncheckedMessage,
  checkAllocationLabel,
  classifyPurchaseFailure,
  savingAllocationLabel,
  uncertainAllocationMessage,
} from './purchaseRecovery';

const fieldSx = {
  font: 'inherit',
  fontSize: tokens.size.body,
  px: 1,
  py: 0.75,
  border: 1,
  borderColor: 'divider',
  borderRadius: 1,
  bgcolor: 'background.paper',
  color: 'text.primary',
} as const;

type TargetKind = 'order' | 'project' | 'overhead';

type DraftRow = {
  key: string;
  allocationId: string | null;
  targetKind: TargetKind;
  orderId: string;
  projectId: string;
  orderLabel: string;
  projectLabel: string;
  purchaseLineId: string;
  amount: string;
};

export function AllocationSection({
  client,
  detail,
  canEdit,
  onDirtyChange,
  onSaved,
  suspendLeaveGuard = false,
}: {
  client: PurchaseClient;
  detail: PurchaseDetail;
  canEdit: boolean;
  onDirtyChange: (dirty: boolean) => void;
  onSaved: (detail: PurchaseDetail) => void;
  suspendLeaveGuard?: boolean;
}) {
  const [rows, setRows] = useState<DraftRow[]>(() => fromDetail(detail));
  const [baseline, setBaseline] = useState(() => signature(fromDetail(detail)));
  const [error, setError] = useState<string | null>(null);
  const [submitting, setSubmitting] = useState(false);
  const [uncertain, setUncertain] = useState(false);
  const [reused, setReused] = useState(false);
  const [checking, setChecking] = useState(false);
  const [pendingLeave, setPendingLeave] = useState(false);
  const keyRef = useRef(crypto.randomUUID());
  const pending = useRef<AllocationSave | null>(null);
  const inflight = useRef(false);
  const dirty = canEdit && signature(rows) !== baseline;
  const locked = submitting || uncertain || reused || checking;
  const guard = useLeaveGuard((dirty || locked) && !suspendLeaveGuard);
  const draftTotal = sumAllocations(rows.map((row) => row.amount));
  const draftRemainder = draftTotal === null ? null : remainder(detail.actualCost, draftTotal);

  useEffect(() => {
    onDirtyChange(dirty || locked);
  }, [dirty, locked, onDirtyChange]);

  useEffect(() => () => onDirtyChange(false), [onDirtyChange]);

  async function save() {
    if (!canEdit || inflight.current || checking || reused) {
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
      const saved = await client.allocate(detail.id, body, keyRef.current);
      pending.current = null;
      setUncertain(false);
      setReused(false);
      keyRef.current = crypto.randomUUID();
      onSaved(saved);
    } catch (caught) {
      if (caught instanceof ApiRequestError && (caught.code === 'CONCURRENCY_CONFLICT' || caught.code === 'CONFLICT_RETRY')) {
        pending.current = null;
        setUncertain(false);
        setReused(false);
        keyRef.current = crypto.randomUUID();
        setError(explain(caught));
        try {
          const fresh = await client.get(detail.id);
          const next = fromDetail(fresh);
          setRows(next);
          setBaseline(signature(next));
          onSaved(fresh);
        } catch (reloadError) {
          setError(explain(reloadError));
        }
        return;
      }
      const kind = classifyPurchaseFailure(caught);
      if (kind === 'uncertain') {
        setUncertain(true);
        setError(uncertainAllocationMessage);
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
      setReused(false);
      keyRef.current = crypto.randomUUID();
      setError(explain(caught));
    } finally {
      inflight.current = false;
      setSubmitting(false);
    }
  }

  async function lookup(fromReused: boolean) {
    setChecking(true);
    setError(null);
    try {
      const saved = await client.resolveAllocation(keyRef.current);
      pending.current = null;
      setUncertain(false);
      setReused(false);
      keyRef.current = crypto.randomUUID();
      onSaved(saved);
    } catch (caught) {
      if (caught instanceof ApiRequestError && caught.status === 404) {
        setError(fromReused ? allocationReusedMissingMessage : allocationNotSavedMessage);
        return;
      }
      setError(fromReused ? allocationReusedUncheckedMessage : allocationUncheckedMessage);
    } finally {
      setChecking(false);
    }
  }

  function build(): AllocationSave | null {
    if (draftTotal === null) {
      setError('Enter a whole AMD amount from 1 through 999,999,999,999. Fractions are not rounded.');
      return null;
    }
    if (draftRemainder === null) {
      setError('Allocations cannot exceed the actual cost.');
      return null;
    }
    const lines: AllocationLineInput[] = [];
    for (const [index, row] of rows.entries()) {
      if (row.targetKind === 'order' && !row.orderId) {
        setError(`Choose an order for allocation ${index + 1}.`);
        return null;
      }
      if (row.targetKind === 'project' && !row.projectId) {
        setError(`Choose a project for allocation ${index + 1}.`);
        return null;
      }
      lines.push({
        allocationId: row.allocationId,
        targetKind: row.targetKind,
        orderId: row.targetKind === 'order' ? row.orderId : null,
        projectId: row.targetKind === 'project' ? row.projectId : null,
        purchaseLineId: row.purchaseLineId || null,
        amount: row.amount.trim(),
      });
    }
    return { expectedSequence: detail.allocationSequence, lines };
  }

  function requestCancel() {
    if (!dirty || locked) {
      const next = fromDetail(detail);
      setRows(next);
      setError(null);
      return;
    }
    setPendingLeave(true);
  }

  function discard() {
    const next = fromDetail(detail);
    setRows(next);
    setError(null);
    setPendingLeave(false);
  }

  return (
    <Box sx={{ display: 'flex', flexDirection: 'column', gap: 1 }}>
      <Typography sx={{ fontSize: tokens.size.body, fontWeight: 700 }}>Allocations</Typography>
      <Typography sx={{ fontSize: tokens.size.body }}>{`Actual cost: ${money(detail.actualCost)}`}</Typography>
      <Typography sx={{ fontSize: tokens.size.body }}>{`Allocated: ${money(detail.allocatedAmount)}`}</Typography>
      <Typography sx={{ fontSize: tokens.size.body }}>{`Unallocated remainder: ${money(detail.unallocatedAmount)}`}</Typography>
      {detail.allocatedAmount === '0' ? <Typography sx={{ fontSize: tokens.size.body }}>No cost is allocated yet.</Typography> : null}
      <Typography sx={{ fontSize: tokens.size.body, color: 'text.secondary' }}>
        Allocations count against actual cost. A source line is context and does not limit the amount. Saving does not change the purchase, the supplier payable, or a payment.
      </Typography>
      {canEdit ? (
        <>
          {rows.map((row, index) => (
            <AllocationRowEditor
              key={row.key}
              client={client}
              detail={detail}
              row={row}
              index={index}
              disabled={locked}
              onChange={(patch) => setRows((current) => current.map((item) => (item.key === row.key ? { ...item, ...patch } : item)))}
              onRemove={() => setRows((current) => current.filter((item) => item.key !== row.key))}
            />
          ))}
          <Box sx={{ display: 'flex', gap: 1, flexWrap: 'wrap' }}>
            <Button
              variant="outlined"
              disabled={locked}
              onClick={() => setRows((current) => [...current, emptyRow()])}
            >
              Add allocation
            </Button>
          </Box>
          {dirty && draftTotal ? (
            <Typography sx={{ fontSize: tokens.size.body }}>
              {draftRemainder
                ? `Draft total: ${money(draftTotal)}. Unallocated remainder after save: ${money(draftRemainder)}.`
                : 'This draft is more than the actual cost.'}
            </Typography>
          ) : null}
          {dirty ? <Typography sx={{ fontSize: tokens.size.body }}>This draft is not saved.</Typography> : null}
          <Box sx={{ display: 'flex', gap: 1, flexWrap: 'wrap' }}>
            <Button variant="contained" disabled={!dirty || checking || reused || (submitting && !uncertain)} onClick={() => void save()}>
              {submitting ? savingAllocationLabel : uncertain ? 'Retry the original allocation save' : 'Save allocations'}
            </Button>
            <Button variant="outlined" disabled={locked} onClick={requestCancel}>Cancel</Button>
            {uncertain || reused ? (
              <Button variant="outlined" disabled={checking} onClick={() => void lookup(reused)}>{checkAllocationLabel}</Button>
            ) : null}
          </Box>
        </>
      ) : (
        detail.allocations.map((allocation) => <AllocationReadOnly key={allocation.id} allocation={allocation} />)
      )}
      {error ? <Typography role="alert" sx={{ fontSize: tokens.size.body }}>{error}</Typography> : null}
      <Dialog open={pendingLeave || guard.pendingTo !== null} onClose={() => { setPendingLeave(false); guard.stay(); }}>
        <DialogTitle>You have unsaved changes</DialogTitle>
        <DialogContent>
          <Typography sx={{ fontSize: tokens.size.body }}>Leave this draft? Unsaved edits will be discarded.</Typography>
        </DialogContent>
        <DialogActions>
          <Button variant="outlined" onClick={() => { setPendingLeave(false); guard.stay(); }}>Stay</Button>
          <Button onClick={() => { discard(); if (guard.pendingTo) { guard.leave(); } }}>Leave</Button>
        </DialogActions>
      </Dialog>
    </Box>
  );
}

function AllocationReadOnly({ allocation }: { allocation: PurchaseAllocation }) {
  const label = allocation.targetKind === 'overhead'
    ? 'Company overhead'
    : allocation.targetKind === 'project'
      ? allocation.projectReference && allocation.projectTitle
        ? `Project ${allocation.projectReference} ${allocation.projectTitle}`
        : 'Project'
      : allocation.orderReference && allocation.orderTitle
        ? `Order ${allocation.orderReference} ${allocation.orderTitle}`
        : 'Order';
  return (
    <Box>
      <Typography sx={{ fontSize: tokens.size.body }}>{`${label} · ${money(allocation.amount)}`}</Typography>
      {allocation.purchaseLineSortOrder ? (
        <Typography sx={{ fontSize: tokens.size.body, color: 'text.secondary' }}>
          {`Source line ${allocation.purchaseLineSortOrder}. This does not limit the amount.`}
        </Typography>
      ) : null}
    </Box>
  );
}

function AllocationRowEditor({
  client,
  detail,
  row,
  index,
  disabled,
  onChange,
  onRemove,
}: {
  client: PurchaseClient;
  detail: PurchaseDetail;
  row: DraftRow;
  index: number;
  disabled: boolean;
  onChange: (patch: Partial<DraftRow>) => void;
  onRemove: () => void;
}) {
  const number = index + 1;
  const kind = row.targetKind === 'order' || row.targetKind === 'project' ? row.targetKind : null;
  const [search, setSearch] = useState('');
  const [page, setPage] = useState(1);
  const [targets, setTargets] = useState<AllocationTarget[]>([]);
  const [total, setTotal] = useState(0);

  useEffect(() => {
    if (!kind) {
      return undefined;
    }
    let cancelled = false;
    void client.searchTargets(kind, search, page).then(
      (result) => {
        if (!cancelled) {
          setTargets(result.items);
          setTotal(result.total);
        }
      },
      () => undefined,
    );
    return () => {
      cancelled = true;
    };
  }, [client, kind, page, search]);

  function chooseKind(next: TargetKind) {
    onChange({
      targetKind: next,
      orderId: '',
      projectId: '',
      orderLabel: '',
      projectLabel: '',
    });
    setSearch('');
    setPage(1);
  }

  function chooseTarget(id: string) {
    const target = targets.find((item) => item.id === id);
    if (row.targetKind === 'order') {
      onChange({
        orderId: id,
        orderLabel: target ? `${target.referenceNumber} ${target.title}` : row.orderLabel,
      });
      return;
    }
    onChange({
      projectId: id,
      projectLabel: target ? `${target.referenceNumber} ${target.title}` : row.projectLabel,
    });
  }

  const selectedId = row.targetKind === 'order' ? row.orderId : row.projectId;
  const selectedLabel = row.targetKind === 'order' ? row.orderLabel : row.projectLabel;
  const known = targets.some((target) => target.id === selectedId);

  return (
    <Box sx={{ display: 'flex', flexDirection: 'column', gap: 0.75, border: 1, borderColor: 'divider', borderRadius: 1, p: 1 }}>
      <Typography sx={{ fontSize: tokens.size.body, fontWeight: 700 }}>{`Allocation ${number}`}</Typography>
      <Box component="label" sx={{ display: 'flex', flexDirection: 'column', gap: 0.5, fontSize: tokens.size.body }}>
        {`Target type for allocation ${number}`}
        <Box
          component="select"
          aria-label={`Target type for allocation ${number}`}
          value={row.targetKind}
          disabled={disabled || row.allocationId !== null}
          onChange={(event) => chooseKind(event.target.value as TargetKind)}
          sx={fieldSx}
        >
          <option value="order">Order</option>
          <option value="project">Project</option>
          <option value="overhead">Company overhead</option>
        </Box>
      </Box>
      {kind ? (
        <>
          <Box component="label" sx={{ display: 'flex', flexDirection: 'column', gap: 0.5, fontSize: tokens.size.body }}>
            {kind === 'order' ? `Search orders for allocation ${number}` : `Search projects for allocation ${number}`}
            <Box
              component="input"
              aria-label={kind === 'order' ? `Search orders for allocation ${number}` : `Search projects for allocation ${number}`}
              value={search}
              disabled={disabled}
              onChange={(event) => {
                setSearch(event.target.value);
                setPage(1);
              }}
              sx={fieldSx}
            />
          </Box>
          <Box component="label" sx={{ display: 'flex', flexDirection: 'column', gap: 0.5, fontSize: tokens.size.body }}>
            {kind === 'order' ? `Order for allocation ${number}` : `Project for allocation ${number}`}
            <Box
              component="select"
              aria-label={kind === 'order' ? `Order for allocation ${number}` : `Project for allocation ${number}`}
              value={selectedId}
              disabled={disabled}
              onChange={(event) => chooseTarget(event.target.value)}
              sx={fieldSx}
            >
              <option value="">{kind === 'order' ? 'Choose an order' : 'Choose a project'}</option>
              {selectedId && !known ? <option value={selectedId}>{selectedLabel || 'Selected target'}</option> : null}
              {targets.map((target) => (
                <option key={target.id} value={target.id}>{`${target.referenceNumber} ${target.title} (${target.status})`}</option>
              ))}
            </Box>
          </Box>
          {total > 50 ? (
            <Box sx={{ display: 'flex', gap: 1, flexWrap: 'wrap' }}>
              <Button size="small" disabled={disabled || page <= 1} onClick={() => setPage((current) => current - 1)}>Previous targets</Button>
              <Button size="small" disabled={disabled || page * 50 >= total} onClick={() => setPage((current) => current + 1)}>Next targets</Button>
            </Box>
          ) : null}
        </>
      ) : null}
      <Box component="label" sx={{ display: 'flex', flexDirection: 'column', gap: 0.5, fontSize: tokens.size.body }}>
        {`Amount for allocation ${number}`}
        <Box
          component="input"
          aria-label={`Amount for allocation ${number}`}
          value={row.amount}
          disabled={disabled}
          onChange={(event) => onChange({ amount: event.target.value })}
          sx={fieldSx}
        />
      </Box>
      <Box component="label" sx={{ display: 'flex', flexDirection: 'column', gap: 0.5, fontSize: tokens.size.body }}>
        {`Source line for allocation ${number}`}
        <Box
          component="select"
          aria-label={`Source line for allocation ${number}`}
          value={row.purchaseLineId}
          disabled={disabled}
          onChange={(event) => onChange({ purchaseLineId: event.target.value })}
          sx={fieldSx}
        >
          <option value="">No source line</option>
          {detail.lines.map((line) => (
            <option key={line.id} value={line.id}>{`Line ${line.sortOrder} · ${line.specifications ?? 'No specifications'} · ${money(line.lineTotal)}`}</option>
          ))}
        </Box>
      </Box>
      <Typography sx={{ fontSize: tokens.size.body, color: 'text.secondary' }}>
        Source line is context for this allocation. It does not limit the amount to that line.
      </Typography>
      <Button variant="outlined" disabled={disabled} onClick={onRemove}>{`Remove allocation ${number}`}</Button>
    </Box>
  );
}

function fromDetail(detail: PurchaseDetail): DraftRow[] {
  return detail.allocations.map((allocation) => ({
    key: allocation.id,
    allocationId: allocation.id,
    targetKind: allocation.targetKind === 'project' || allocation.targetKind === 'overhead' ? allocation.targetKind : 'order',
    orderId: allocation.orderId ?? '',
    projectId: allocation.projectId ?? '',
    orderLabel: allocation.orderReference && allocation.orderTitle ? `${allocation.orderReference} ${allocation.orderTitle}` : '',
    projectLabel: allocation.projectReference && allocation.projectTitle ? `${allocation.projectReference} ${allocation.projectTitle}` : '',
    purchaseLineId: allocation.purchaseLineId ?? '',
    amount: allocation.amount,
  }));
}

function emptyRow(): DraftRow {
  return {
    key: crypto.randomUUID(),
    allocationId: null,
    targetKind: 'overhead',
    orderId: '',
    projectId: '',
    orderLabel: '',
    projectLabel: '',
    purchaseLineId: '',
    amount: '',
  };
}

function signature(rows: readonly DraftRow[]): string {
  return JSON.stringify(rows.map((row) => ({
    allocationId: row.allocationId,
    targetKind: row.targetKind,
    orderId: row.orderId,
    projectId: row.projectId,
    purchaseLineId: row.purchaseLineId,
    amount: row.amount.trim(),
  })));
}

function sumAllocations(values: readonly string[]): string | null {
  if (values.length === 0) {
    return '0';
  }
  let total = 0n;
  for (const value of values) {
    if (!isWholeAmd(value, false)) {
      return null;
    }
    total += BigInt(value.trim());
  }
  if (total > 999_999_999_999n) {
    return null;
  }
  return total.toString();
}

function remainder(actual: string, allocated: string): string | null {
  if (!isWholeAmd(actual, true) || !isWholeAmd(allocated, true)) {
    return null;
  }
  const left = BigInt(actual.trim());
  const right = BigInt(allocated.trim());
  if (right > left) {
    return null;
  }
  return (left - right).toString();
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
