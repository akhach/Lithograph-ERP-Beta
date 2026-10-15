import { useEffect, useRef, useState } from 'react';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Dialog from '@mui/material/Dialog';
import DialogActions from '@mui/material/DialogActions';
import DialogContent from '@mui/material/DialogContent';
import DialogTitle from '@mui/material/DialogTitle';
import Typography from '@mui/material/Typography';
import { ApiRequestError, failureMessage } from '../api/client';
import { formatStoredDecimal } from '../../shared/money/formatStoredDecimal';
import { tokens } from '../../theme/tokens';
import { isWholeAmd, subtractWhole } from './decimalText';
import {
  taxRecoveryLabel,
  type PurchaseClient,
  type PurchaseCorrectionInput,
  type PurchaseDetail,
} from './purchaseClient';
import {
  checkCorrectionLabel,
  classifyPurchaseFailure,
  correctionNotSavedMessage,
  correctionReusedMissingMessage,
  correctionReusedUncheckedMessage,
  correctionUncheckedMessage,
  savingCorrectionLabel,
  uncertainCorrectionMessage,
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

type Draft = {
  supplierTotal: string;
  taxState: 'unconfirmed' | 'confirmed';
  recoverableAmount: string;
  reason: string;
};

export function CorrectionSection({
  client,
  detail,
  canCorrect,
  onDirtyChange,
  onSaved,
}: {
  client: PurchaseClient;
  detail: PurchaseDetail;
  canCorrect: boolean;
  onDirtyChange: (dirty: boolean) => void;
  onSaved: (detail: PurchaseDetail) => void;
}) {
  const [open, setOpen] = useState(false);
  const [draft, setDraft] = useState<Draft>(() => fromDetail(detail));
  const [confirming, setConfirming] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [submitting, setSubmitting] = useState(false);
  const [uncertain, setUncertain] = useState(false);
  const [reused, setReused] = useState(false);
  const [checking, setChecking] = useState(false);
  const keyRef = useRef(crypto.randomUUID());
  const pending = useRef<PurchaseCorrectionInput | null>(null);
  const inflight = useRef(false);
  const dirty = open && (signature(draft) !== signature(fromDetail(detail)) || draft.reason.trim().length > 0);
  const locked = submitting || uncertain || reused || checking;
  const proposed = proposal(draft, detail.allocatedAmount);

  useEffect(() => {
    onDirtyChange(dirty || locked);
  }, [dirty, locked, onDirtyChange]);

  useEffect(() => () => onDirtyChange(false), [onDirtyChange]);

  async function save() {
    if (!canCorrect || inflight.current || checking || reused) {
      return;
    }
    const body = pending.current ?? build();
    if (!body) {
      return;
    }
    inflight.current = true;
    pending.current = body;
    setConfirming(false);
    setSubmitting(true);
    setError(null);
    try {
      const saved = await client.correct(detail.id, body, keyRef.current);
      pending.current = null;
      setUncertain(false);
      setReused(false);
      keyRef.current = crypto.randomUUID();
      setOpen(false);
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
          setDraft(fromDetail(fresh));
          setOpen(false);
          onSaved(fresh);
        } catch (reloadError) {
          setError(explain(reloadError));
        }
        return;
      }
      const kind = classifyPurchaseFailure(caught);
      if (kind === 'uncertain') {
        setUncertain(true);
        setError(uncertainCorrectionMessage);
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
      const saved = await client.resolveCorrection(keyRef.current);
      pending.current = null;
      setUncertain(false);
      setReused(false);
      keyRef.current = crypto.randomUUID();
      setOpen(false);
      onSaved(saved);
    } catch (caught) {
      if (caught instanceof ApiRequestError && caught.status === 404) {
        setError(fromReused ? correctionReusedMissingMessage : correctionNotSavedMessage);
        return;
      }
      setError(fromReused ? correctionReusedUncheckedMessage : correctionUncheckedMessage);
    } finally {
      setChecking(false);
    }
  }

  function build(): PurchaseCorrectionInput | null {
    if (!proposed.supplierTotal || proposed.belowAllocated) {
      setError(proposed.belowAllocated
        ? 'Corrected actual cost is below the allocated cost. Reduce the allocations explicitly first.'
        : 'Enter a whole AMD supplier total from 1 through 999,999,999,999. Fractions are not rounded.');
      return null;
    }
    if (draft.taxState === 'confirmed' && !isWholeAmd(draft.recoverableAmount, true)) {
      setError('Enter a whole AMD recoverable amount from 0 through the supplier total. Fractions are not rounded.');
      return null;
    }
    if (!proposed.actualCost) {
      setError('Confirmed recoverable tax cannot exceed the supplier total.');
      return null;
    }
    if (unchanged(draft, detail)) {
      setError('The supplier total and recoverable tax are unchanged.');
      return null;
    }
    if (draft.reason.trim().length === 0) {
      setError('Enter the reason for this correction.');
      return null;
    }
    return {
      supplierTotal: draft.supplierTotal.trim(),
      taxState: draft.taxState,
      recoverableAmount: draft.taxState === 'confirmed' ? draft.recoverableAmount.trim() : null,
      reason: draft.reason.trim(),
      expectedSequence: detail.correctionSequence,
    };
  }

  function requestClose() {
    if (locked) {
      return;
    }
    setDraft(fromDetail(detail));
    setError(null);
    setConfirming(false);
    setOpen(false);
  }

  return (
    <Box sx={{ display: 'flex', flexDirection: 'column', gap: 1 }}>
      {detail.correctionSequence > 0 ? (
        <Typography sx={{ fontSize: tokens.size.body }}>{`Original supplier total: ${money(detail.originalSupplierTotal)}. Original actual cost: ${money(detail.originalActualCost)}.`}</Typography>
      ) : null}
      {detail.corrections.length > 0 ? (
        <Box sx={{ display: 'flex', flexDirection: 'column', gap: 0.5 }}>
          <Typography sx={{ fontSize: tokens.size.body, fontWeight: 700 }}>Correction history</Typography>
          {detail.corrections.map((correction) => (
            <Typography key={correction.id} sx={{ fontSize: tokens.size.body }}>
              {historyLine(correction)}
            </Typography>
          ))}
        </Box>
      ) : null}
      {canCorrect && !open ? (
        <Button size="small" variant="contained" onClick={() => { setDraft(fromDetail(detail)); setOpen(true); }}>Correct purchase</Button>
      ) : null}
      {canCorrect && open ? (
        <Box sx={{ display: 'flex', flexDirection: 'column', gap: 1 }}>
          <Typography sx={{ fontSize: tokens.size.body }}>A correction appends history. It does not edit the original purchase lines, and it does not change existing allocations.</Typography>
          <Typography sx={{ fontSize: tokens.size.body }}>{`Current supplier total: ${money(detail.supplierTotal)}`}</Typography>
          <Typography sx={{ fontSize: tokens.size.body }}>{`Current recoverable tax: ${taxRecoveryLabel(detail.taxState, detail.recoverableAmount)}`}</Typography>
          <Typography sx={{ fontSize: tokens.size.body }}>{`Current actual cost: ${money(detail.actualCost)}`}</Typography>
          <Typography sx={{ fontSize: tokens.size.body }}>{`Current allocated total: ${money(detail.allocatedAmount)}`}</Typography>
          <Typography sx={{ fontSize: tokens.size.body }}>{`Current unallocated remainder: ${money(detail.unallocatedAmount)}`}</Typography>
          <Typography sx={{ fontSize: tokens.size.body }}>{`Current supplier payable: ${money(detail.payable.amount)}`}</Typography>
          <Field label="Proposed supplier total" value={draft.supplierTotal} disabled={locked} onChange={(supplierTotal) => setDraft((current) => ({ ...current, supplierTotal }))} />
          <Box component="label" sx={{ display: 'flex', flexDirection: 'column', gap: 0.5, fontSize: tokens.size.body }}>
            Proposed recoverable tax
            <Box
              component="select"
              aria-label="Proposed recoverable tax"
              value={draft.taxState}
              disabled={locked}
              onChange={(event) => setDraft((current) => ({
                ...current,
                taxState: event.target.value === 'confirmed' ? 'confirmed' : 'unconfirmed',
                recoverableAmount: event.target.value === 'confirmed' ? current.recoverableAmount : '',
              }))}
              sx={fieldSx}
            >
              <option value="unconfirmed">Recoverable tax not confirmed</option>
              <option value="confirmed">Recoverable tax confirmed</option>
            </Box>
          </Box>
          {draft.taxState === 'confirmed' ? (
            <Field label="Proposed recoverable amount" value={draft.recoverableAmount} disabled={locked} onChange={(recoverableAmount) => setDraft((current) => ({ ...current, recoverableAmount }))} />
          ) : null}
          <Field label="Correction reason" value={draft.reason} disabled={locked} onChange={(reason) => setDraft((current) => ({ ...current, reason }))} />
          <Typography sx={{ fontSize: tokens.size.body }}>{`Proposed actual cost: ${proposed.actualCost ? money(proposed.actualCost) : '—'}`}</Typography>
          <Typography sx={{ fontSize: tokens.size.body }}>{`Proposed unallocated remainder: ${proposed.remainder ? money(proposed.remainder) : '—'}`}</Typography>
          <Typography sx={{ fontSize: tokens.size.body }}>{payableChange(detail.supplierTotal, draft.supplierTotal)}</Typography>
          {proposed.belowAllocated ? (
            <Typography role="alert" sx={{ fontSize: tokens.size.body }}>Corrected actual cost is below the allocated cost. Reduce the allocations explicitly first.</Typography>
          ) : null}
          {error ? <Typography role="alert" sx={{ fontSize: tokens.size.body }}>{error}</Typography> : null}
          {dirty ? <Typography sx={{ fontSize: tokens.size.body }}>This correction is not saved.</Typography> : null}
          <Box sx={{ display: 'flex', gap: 1, flexWrap: 'wrap' }}>
            <Button
              variant="contained"
              disabled={!dirty || checking || reused || (submitting && !uncertain) || proposed.belowAllocated || confirming}
              onClick={() => {
                if (uncertain) {
                  void save();
                  return;
                }
                if (build()) {
                  setConfirming(true);
                }
              }}
            >
              {submitting ? savingCorrectionLabel : uncertain ? 'Retry the original correction' : 'Confirm correction'}
            </Button>
            <Button variant="outlined" aria-label="Cancel correction" disabled={locked} onClick={requestClose}>Cancel</Button>
            {uncertain || reused ? (
              <Button variant="outlined" disabled={checking} onClick={() => void lookup(reused)}>{checkCorrectionLabel}</Button>
            ) : null}
          </Box>
        </Box>
      ) : null}
      <Dialog open={confirming} onClose={() => { if (!locked) setConfirming(false); }}>
        <DialogTitle>Confirm this correction</DialogTitle>
        <DialogContent>
          <Typography sx={{ fontSize: tokens.size.body }}>{`Supplier total ${money(detail.supplierTotal)} to ${proposed.supplierTotal ? money(proposed.supplierTotal) : '—'}.`}</Typography>
          <Typography sx={{ fontSize: tokens.size.body }}>{`Actual cost ${money(detail.actualCost)} to ${proposed.actualCost ? money(proposed.actualCost) : '—'}.`}</Typography>
          <Typography sx={{ fontSize: tokens.size.body }}>{payableChange(detail.supplierTotal, draft.supplierTotal)}</Typography>
          <Typography sx={{ fontSize: tokens.size.body }}>{`Reason: ${draft.reason.trim()}`}</Typography>
        </DialogContent>
        <DialogActions>
          <Button variant="outlined" onClick={() => setConfirming(false)}>Cancel</Button>
          <Button onClick={() => void save()}>Post this correction</Button>
        </DialogActions>
      </Dialog>
    </Box>
  );
}

function unchanged(draft: Draft, detail: PurchaseDetail): boolean {
  const taxState = detail.taxState === 'confirmed' ? 'confirmed' : 'unconfirmed';
  const recoverable = draft.taxState === 'confirmed' ? draft.recoverableAmount.trim() : '';
  const currentRecoverable = taxState === 'confirmed' ? (detail.recoverableAmount ?? '') : '';
  return draft.supplierTotal.trim() === detail.supplierTotal
    && draft.taxState === taxState
    && recoverable === currentRecoverable;
}

function fromDetail(detail: PurchaseDetail): Draft {
  return {
    supplierTotal: detail.supplierTotal,
    taxState: detail.taxState === 'confirmed' ? 'confirmed' : 'unconfirmed',
    recoverableAmount: detail.recoverableAmount ?? '',
    reason: '',
  };
}

function signature(draft: Draft): string {
  return JSON.stringify(draft);
}

function proposal(draft: Draft, allocated: string): { supplierTotal: string | null; actualCost: string | null; remainder: string | null; belowAllocated: boolean } {
  const supplierTotal = isWholeAmd(draft.supplierTotal, false) ? draft.supplierTotal.trim() : null;
  if (!supplierTotal) {
    return { supplierTotal: null, actualCost: null, remainder: null, belowAllocated: false };
  }
  const actualCost = draft.taxState === 'confirmed' ? subtractWhole(supplierTotal, draft.recoverableAmount.trim()) : supplierTotal;
  if (!actualCost || !isWholeAmd(allocated, true)) {
    return { supplierTotal, actualCost, remainder: null, belowAllocated: false };
  }
  const belowAllocated = BigInt(actualCost) < BigInt(allocated.trim());
  if (belowAllocated) {
    return { supplierTotal, actualCost, remainder: null, belowAllocated: true };
  }
  const remainder = actualCost === '0' ? '0' : subtractWhole(actualCost, allocated.trim());
  return { supplierTotal, actualCost, remainder, belowAllocated: false };
}

function payableChange(current: string, proposed: string): string {
  if (!isWholeAmd(current, false) || !isWholeAmd(proposed, false)) {
    return 'Payable change: —';
  }
  const delta = BigInt(proposed.trim()) - BigInt(current.trim());
  if (delta === 0n) {
    return 'Payable change: none';
  }
  const amount = delta < 0n ? formatStoredDecimal((-delta).toString()) : formatStoredDecimal(delta.toString());
  return delta < 0n ? `Payable change: decreases by ${amount} AMD` : `Payable change: increases by ${amount} AMD`;
}

function historyLine(correction: PurchaseDetail['corrections'][number]): string {
  const payable = correction.payableDelta === null
    ? 'no payable change'
    : correction.payableDelta.startsWith('-')
      ? `payable decreases by ${formatStoredDecimal(correction.payableDelta.slice(1))} AMD`
      : `payable increases by ${formatStoredDecimal(correction.payableDelta)} AMD`;
  return `Correction ${correction.sequence}: supplier total ${formatStoredDecimal(correction.previousSupplierTotal)} to ${formatStoredDecimal(correction.supplierTotal)} AMD. Actual cost ${formatStoredDecimal(correction.previousActualCost)} to ${formatStoredDecimal(correction.actualCost)} AMD. ${payable}. ${taxRecoveryLabel(correction.taxState, correction.recoverableAmount)}. Reason: ${correction.reason}`;
}

function money(value: string): string {
  return `${formatStoredDecimal(value)} AMD`;
}

function explain(error: unknown): string {
  return failureMessage(error);
}

function Field({ label, value, disabled, onChange }: { label: string; value: string; disabled: boolean; onChange: (value: string) => void }) {
  return (
    <Box component="label" sx={{ display: 'flex', flexDirection: 'column', gap: 0.5, fontSize: tokens.size.body }}>
      {label}
      <Box component="input" aria-label={label} value={value} disabled={disabled} onChange={(event) => onChange(event.target.value)} sx={fieldSx} />
    </Box>
  );
}
