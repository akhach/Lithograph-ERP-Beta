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
import {
  purchasePriceClient,
  type PurchaseLine,
  type PurchasePriceClient,
  type PurchasePriceDetail,
  type PurchasePriceSave,
} from './purchaseClient';
import {
  checkPriceLabel,
  classifyPurchaseFailure,
  priceNotSavedMessage,
  priceReusedMissingMessage,
  priceReusedUncheckedMessage,
  priceUncheckedMessage,
  savingPriceLabel,
  uncertainPriceMessage,
} from './purchaseRecovery';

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

type Source = {
  supplierName: string;
  purchasedOn: string;
  currency: string;
  purchaseId: string;
  line: PurchaseLine;
  corrected: boolean;
};

type Draft = {
  amount: string;
  currency: string;
  priceBasis: string;
  quantityUnit: string;
  quotedBatchQuantity: string;
  quantityFrom: string;
  quantityTo: string;
  taxTreatment: string;
};

export function PurchasePriceEditor({
  source,
  existing,
  client = purchasePriceClient,
  onDirtyChange,
  onClose,
  onSaved,
}: {
  source: Source;
  existing?: PurchasePriceDetail | null;
  client?: PurchasePriceClient;
  onDirtyChange: (dirty: boolean) => void;
  onClose: () => void;
  onSaved: (detail: PurchasePriceDetail) => void;
}) {
  const [loaded, setLoaded] = useState<PurchasePriceDetail | null | undefined>(existing);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [draft, setDraft] = useState<Draft | null>(existing === undefined ? null : draftFrom(source, existing));
  const [baseline, setBaseline] = useState<Draft | null>(draft);
  const [error, setError] = useState<string | null>(null);
  const [submitting, setSubmitting] = useState(false);
  const [uncertain, setUncertain] = useState(false);
  const [reused, setReused] = useState(false);
  const [checking, setChecking] = useState(false);
  const [pendingLeave, setPendingLeave] = useState(false);
  const keyRef = useRef(crypto.randomUUID());
  const pending = useRef<PurchasePriceSave | null>(null);
  const inflight = useRef(false);
  const locked = submitting || uncertain || reused || checking;
  const dirty = draft !== null && baseline !== null && signature(draft) !== signature(baseline);

  useEffect(() => {
    onDirtyChange(dirty || locked);
  }, [dirty, locked, onDirtyChange]);

  useEffect(() => () => onDirtyChange(false), [onDirtyChange]);

  const sourceRef = useRef(source);
  sourceRef.current = source;

  useEffect(() => {
    if (existing !== undefined) {
      return undefined;
    }
    let cancelled = false;
    void client.getByLine(sourceRef.current.line.id).then(
      (detail) => {
        if (cancelled) {
          return;
        }
        const next = draftFrom(sourceRef.current, detail);
        setLoaded(detail);
        setDraft(next);
        setBaseline(next);
      },
      (caught: unknown) => {
        if (cancelled) {
          return;
        }
        if (caught instanceof ApiRequestError && caught.status === 404) {
          const next = draftFrom(sourceRef.current, null);
          setLoaded(null);
          setDraft(next);
          setBaseline(next);
          return;
        }
        setLoadError(explain(caught));
      },
    );
    return () => {
      cancelled = true;
    };
  }, [client, existing, source.line.id]);

  async function save() {
    if (inflight.current || checking || reused || draft === null || loaded === undefined) {
      return;
    }
    const built = pending.current ?? build(draft, source, loaded ?? null);
    if (!built) {
      setError('Enter the amount, currency, price basis, quantity unit, and tax treatment.');
      return;
    }
    const body = built;
    inflight.current = true;
    pending.current = body;
    setSubmitting(true);
    setError(null);
    try {
      const saved = await client.save(body, keyRef.current);
      pending.current = null;
      setUncertain(false);
      setReused(false);
      keyRef.current = crypto.randomUUID();
      onDirtyChange(false);
      onSaved(saved);
    } catch (caught) {
      if (caught instanceof ApiRequestError && (caught.code === 'CONCURRENCY_CONFLICT' || caught.code === 'CONFLICT_RETRY')) {
        pending.current = null;
        setUncertain(false);
        setReused(false);
        keyRef.current = crypto.randomUUID();
        setError(explain(caught));
        return;
      }
      const kind = classifyPurchaseFailure(caught);
      if (kind === 'uncertain') {
        setUncertain(true);
        setError(uncertainPriceMessage);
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
      const saved = await client.resolve(keyRef.current);
      pending.current = null;
      setUncertain(false);
      setReused(false);
      keyRef.current = crypto.randomUUID();
      onDirtyChange(false);
      onSaved(saved);
    } catch (caught) {
      if (caught instanceof ApiRequestError && caught.status === 404) {
        setError(fromReused ? priceReusedMissingMessage : priceNotSavedMessage);
        return;
      }
      setError(fromReused ? priceReusedUncheckedMessage : priceUncheckedMessage);
    } finally {
      setChecking(false);
    }
  }

  function requestCancel() {
    if (locked) {
      return;
    }
    if (dirty) {
      setPendingLeave(true);
      return;
    }
    onClose();
  }

  const recorded = loaded ?? null;

  return (
    <Box sx={{ display: 'flex', flexDirection: 'column', gap: 1, border: 1, borderColor: 'divider', borderRadius: 1, p: 1 }}>
      <Typography sx={{ fontSize: tokens.size.body, fontWeight: 700 }}>Save as supplier price</Typography>
      <Typography sx={{ fontSize: tokens.size.body }}>{`Source: Purchase. ${source.supplierName}. Purchased ${source.purchasedOn}. Line ${source.line.sortOrder}.`}</Typography>
      <Typography sx={{ fontSize: tokens.size.body }}>{source.line.specifications ?? 'No specifications'}</Typography>
      <Typography sx={{ fontSize: tokens.size.body }}>{`Original quantity: ${source.line.quantity}${source.line.quantityUnit ? ` ${source.line.quantityUnit}` : ''}`}</Typography>
      <Typography sx={{ fontSize: tokens.size.body }}>{`Original unit price: ${formatStoredDecimal(source.line.unitPrice)} ${source.currency}`}</Typography>
      <Typography sx={{ fontSize: tokens.size.body }}>{`Original price basis: ${source.line.priceBasis ?? 'not recorded'}`}</Typography>
      <Typography sx={{ fontSize: tokens.size.body }}>{`Original supplier line total: ${formatStoredDecimal(source.line.lineTotal)} ${source.currency}`}</Typography>
      {source.corrected ? (
        <Typography sx={{ fontSize: tokens.size.body }}>
          This line is an original purchase fact. A correction does not change it. Review the amount you submit. It is not taken from a corrected purchase total.
        </Typography>
      ) : (
        <Typography sx={{ fontSize: tokens.size.body }}>The amount below is what will be stored. It is not calculated from the line total.</Typography>
      )}
      {recorded ? (
        <Typography sx={{ fontSize: tokens.size.body }}>
          {`Previously submitted amount: ${formatStoredDecimal(recorded.current.amount)} ${recorded.current.currency}. Basis: ${recorded.current.priceBasis}. Saving adds a version and keeps that one.`}
        </Typography>
      ) : null}
      {loadError ? <Typography role="alert" sx={{ fontSize: tokens.size.body }}>{loadError}</Typography> : null}
      {draft === null ? <Typography sx={{ fontSize: tokens.size.body }}>Loading the supplier price…</Typography> : null}
      {draft ? (
        <>
          <Box sx={{ display: 'flex', gap: 1, flexWrap: 'wrap' }}>
            <Field label="Amount" value={draft.amount} disabled={locked} onChange={(amount) => setDraft({ ...draft, amount })} />
            <Field label="Price basis" value={draft.priceBasis} disabled={locked} onChange={(priceBasis) => setDraft({ ...draft, priceBasis })} />
            <Field label="Currency" value={draft.currency} disabled={locked} onChange={(currency) => setDraft({ ...draft, currency })} />
          </Box>
          <Typography sx={{ fontSize: tokens.size.body }}>The amount is stored as entered. A batch quantity does not divide it into a unit rate.</Typography>
          <Field label="Quantity unit" value={draft.quantityUnit} disabled={locked} onChange={(quantityUnit) => setDraft({ ...draft, quantityUnit })} />
          <Field label="Batch quantity" value={draft.quotedBatchQuantity} disabled={locked} onChange={(quotedBatchQuantity) => setDraft({ ...draft, quotedBatchQuantity })} />
          <Typography sx={{ fontSize: tokens.size.body }}>A quantity range is separate from the price basis. Nothing converts one into the other.</Typography>
          <Box sx={{ display: 'flex', gap: 1, flexWrap: 'wrap' }}>
            <Field label="Quantity from" value={draft.quantityFrom} disabled={locked} onChange={(quantityFrom) => setDraft({ ...draft, quantityFrom })} />
            <Field label="Quantity to" value={draft.quantityTo} disabled={locked} onChange={(quantityTo) => setDraft({ ...draft, quantityTo })} />
          </Box>
          <Box component="label" sx={{ display: 'flex', flexDirection: 'column', gap: 0.5, fontSize: tokens.size.body, maxWidth: 280 }}>
            Tax treatment
            <Box
              component="select"
              aria-label="Tax treatment"
              value={draft.taxTreatment}
              disabled={locked}
              onChange={(event) => setDraft({ ...draft, taxTreatment: event.target.value })}
              sx={fieldSx}
            >
              <option value="">Choose included, excluded, or unknown</option>
              <option value="included">Included</option>
              <option value="excluded">Excluded</option>
              <option value="unknown">Unknown</option>
            </Box>
          </Box>
          <Typography sx={{ fontSize: tokens.size.body }}>Recoverable tax on the purchase does not set this tax label.</Typography>
          {error ? <Typography role="alert" sx={{ fontSize: tokens.size.body }}>{error}</Typography> : null}
          {dirty ? <Typography sx={{ fontSize: tokens.size.body }}>This supplier price is not saved.</Typography> : null}
          <Box sx={{ display: 'flex', gap: 1, flexWrap: 'wrap' }}>
            <Button variant="contained" disabled={submitting || checking || reused} onClick={() => void save()}>
              {submitting ? savingPriceLabel : uncertain ? 'Retry the original supplier price' : 'Save supplier price'}
            </Button>
            <Button variant="outlined" aria-label="Cancel supplier price" disabled={locked} onClick={requestCancel}>Cancel</Button>
            {uncertain || reused ? (
              <Button variant="outlined" disabled={checking} onClick={() => void lookup(reused)}>{checkPriceLabel}</Button>
            ) : null}
          </Box>
        </>
      ) : null}
      <Dialog open={pendingLeave} onClose={() => setPendingLeave(false)}>
        <DialogTitle>You have unsaved changes</DialogTitle>
        <DialogContent>
          <Typography sx={{ fontSize: tokens.size.body }}>Leave this draft? Unsaved edits will be discarded.</Typography>
        </DialogContent>
        <DialogActions>
          <Button variant="outlined" onClick={() => setPendingLeave(false)}>Stay</Button>
          <Button onClick={() => { setPendingLeave(false); onClose(); }}>Leave</Button>
        </DialogActions>
      </Dialog>
    </Box>
  );
}

function Field({ label, value, disabled, onChange }: { label: string; value: string; disabled: boolean; onChange: (value: string) => void }) {
  return (
    <Box component="label" sx={{ display: 'flex', flexDirection: 'column', gap: 0.5, fontSize: tokens.size.body, flex: '1 1 140px' }}>
      {label}
      <Box component="input" aria-label={label} value={value} disabled={disabled} onChange={(event) => onChange(event.target.value)} sx={fieldSx} />
    </Box>
  );
}

function draftFrom(source: Source, existing: PurchasePriceDetail | null): Draft {
  const current = existing?.current;
  return {
    amount: source.corrected ? '' : (current?.amount ?? source.line.unitPrice),
    currency: current?.currency ?? source.currency,
    priceBasis: current?.priceBasis ?? source.line.priceBasis ?? '',
    quantityUnit: current?.quantityUnit ?? source.line.quantityUnit ?? '',
    quotedBatchQuantity: current?.quotedBatchQuantity ?? '',
    quantityFrom: current?.quantityFrom ?? '',
    quantityTo: current?.quantityTo ?? '',
    taxTreatment: current?.taxTreatment ?? '',
  };
}

function build(draft: Draft, source: Source, existing: PurchasePriceDetail | null): PurchasePriceSave | null {
  if (draft.amount.trim().length === 0 || draft.priceBasis.trim().length === 0 || draft.quantityUnit.trim().length === 0 || draft.currency.trim().length === 0) {
    return null;
  }
  if (draft.taxTreatment !== 'included' && draft.taxTreatment !== 'excluded' && draft.taxTreatment !== 'unknown') {
    return null;
  }
  return {
    purchaseId: source.purchaseId,
    purchaseLineId: source.line.id,
    expectedVersion: existing?.version ?? 0,
    amount: draft.amount.trim(),
    currency: draft.currency.trim(),
    priceBasis: draft.priceBasis.trim(),
    quantityUnit: draft.quantityUnit.trim(),
    quotedBatchQuantity: blank(draft.quotedBatchQuantity),
    quantityFrom: blank(draft.quantityFrom),
    quantityTo: blank(draft.quantityTo),
    taxTreatment: draft.taxTreatment,
  };
}

function blank(value: string): string | null {
  const trimmed = value.trim();
  return trimmed.length === 0 ? null : trimmed;
}

function signature(draft: Draft): string {
  return JSON.stringify(draft);
}

function explain(error: unknown): string {
  if (error instanceof ApiRequestError && error.errors) {
    const first = Object.values(error.errors)[0]?.[0];
    if (first) {
      return first;
    }
  }
  return failureMessage(error);
}
