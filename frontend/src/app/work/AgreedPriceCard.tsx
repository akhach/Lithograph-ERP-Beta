import { useRef, useState, type FormEvent } from 'react';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import FormControl from '@mui/material/FormControl';
import InputLabel from '@mui/material/InputLabel';
import MenuItem from '@mui/material/MenuItem';
import Select from '@mui/material/Select';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import { ApiRequestError, failureMessage, fieldError } from '../api/client';
import { indicatorColors, tokens } from '../../theme/tokens';
import { formatAgreedAmount, taxLabel, taxTreatments } from './agreedPrice';
import { CreditReleasePreviewPanel } from './CreditReleasePreview';
import {
  approvingPriceLabel,
  checkPriceLabel,
  classifyPriceFailure,
  priceLockedMessage,
  priceNotApprovedMessage,
  retryPriceLabel,
  reusedPriceMissingMessage,
  reusedPriceUncheckedMessage,
  uncertainPriceMessage,
  uncertainPriceUncheckedMessage,
} from './priceApprovalRecovery';
import type { AgreedPrice, AgreedPriceInput, CreditPreview } from './workClient';

const amountPattern = /^(?:[1-9]\d{0,11})$/;

export function AgreedPriceCard({
  subject,
  busy,
  changesPending,
  onApprove,
  onResolve,
  onPreview,
  onUnresolved,
  changesSentence = 'Save or discard order changes before approving a price.',
}: {
  subject: {
    version: number;
    canApprovePrice?: boolean;
    agreedPrice?: AgreedPrice | null;
  };
  busy: boolean;
  changesPending: boolean;
  onApprove: (input: AgreedPriceInput, idempotencyKey: string) => Promise<void>;
  onResolve: (idempotencyKey: string) => Promise<boolean>;
  onPreview?: (input: AgreedPriceInput) => Promise<CreditPreview>;
  onUnresolved?: (unresolved: boolean) => void;
  changesSentence?: string;
}) {
  const price = subject.agreedPrice ?? null;
  const [amount, setAmount] = useState('');
  const [taxTreatment, setTaxTreatment] = useState('');
  const [reason, setReason] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [preview, setPreview] = useState<CreditPreview | null>(null);
  const [previewKey, setPreviewKey] = useState('');
  const [submitting, setSubmitting] = useState(false);
  const [uncertain, setUncertain] = useState(false);
  const [reused, setReused] = useState(false);
  const [checking, setChecking] = useState(false);
  const inflight = useRef(false);
  const key = useRef(crypto.randomUUID());
  const pending = useRef<AgreedPriceInput | null>(null);
  const sequence = price?.sequence ?? 0;
  const signature = `${amount}|${taxTreatment}|${reason.trim()}|${sequence}|${subject.version}`;
  const activePreview = preview && previewKey === signature && preview.excessAmount > 0 ? preview : null;
  const frozen = submitting || uncertain || reused || checking;

  function complete() {
    pending.current = null;
    key.current = crypto.randomUUID();
    setUncertain(false);
    setReused(false);
    setAmount('');
    setTaxTreatment('');
    setReason('');
    setPreview(null);
    setPreviewKey('');
    setError(null);
    onUnresolved?.(false);
  }

  async function lookup(fromReused: boolean) {
    if (checking) {
      return;
    }
    setChecking(true);
    setError(null);
    try {
      const found = await onResolve(key.current);
      if (found) {
        complete();
        return;
      }
      if (fromReused) {
        setReused(true);
        setUncertain(false);
        onUnresolved?.(true);
        setError(reusedPriceMissingMessage);
        return;
      }
      setUncertain(true);
      onUnresolved?.(true);
      setError(priceNotApprovedMessage);
    } catch {
      onUnresolved?.(true);
      if (fromReused) {
        setReused(true);
        setUncertain(false);
        setError(reusedPriceUncheckedMessage);
        return;
      }
      setUncertain(true);
      setError(uncertainPriceUncheckedMessage);
    } finally {
      setChecking(false);
    }
  }

  function build(): AgreedPriceInput | null {
    const trimmedReason = reason.trim();
    if (!amountPattern.test(amount)) {
      setError('Enter a whole AMD amount from 1 to 999,999,999,999.');
      return null;
    }
    if (!taxTreatments.some(([value]) => value === taxTreatment)) {
      setError('Choose a tax treatment.');
      return null;
    }
    if (sequence > 0 && trimmedReason.length === 0) {
      setError('Enter a reason for this price change.');
      return null;
    }
    return {
      expectedSequence: sequence,
      expectedOrderVersion: subject.version,
      amount: Number(amount),
      currency: 'AMD',
      taxTreatment,
      reason: trimmedReason.length === 0 ? null : trimmedReason,
    };
  }

  async function submit(event: FormEvent) {
    event.preventDefault();
    if (inflight.current || checking || reused) {
      return;
    }
    const held = pending.current;
    if (!held && (busy || changesPending)) {
      return;
    }
    let body = held;
    if (!body) {
      const drafted = build();
      if (!drafted) {
        return;
      }
      if (onPreview && sequence > 0 && !activePreview) {
        try {
          const plan = await onPreview(drafted);
          if (plan.excessAmount > 0) {
            setPreview(plan);
            setPreviewKey(signature);
            return;
          }
        } catch (caught) {
          setError(fieldError(caught, 'amount') ?? fieldError(caught, 'taxTreatment') ?? fieldError(caught, 'reason') ?? failureMessage(caught));
          return;
        }
      }
      body = { ...drafted, creditConfirmation: activePreview ? activePreview.confirmation : null };
    }
    inflight.current = true;
    pending.current = body;
    onUnresolved?.(true);
    setSubmitting(true);
    setError(null);
    try {
      await onApprove(body, key.current);
      complete();
    } catch (caught) {
      const kind = classifyPriceFailure(caught);
      if (kind === 'uncertain') {
        setUncertain(true);
        onUnresolved?.(true);
        setError(uncertainPriceMessage);
        return;
      }
      if (kind === 'reused') {
        setReused(true);
        setUncertain(false);
        onUnresolved?.(true);
        await lookup(true);
        return;
      }
      pending.current = null;
      setUncertain(false);
      setReused(false);
      onUnresolved?.(false);
      if (caught instanceof ApiRequestError && caught.status === 422) {
        key.current = crypto.randomUUID();
      }
      const credit = fieldError(caught, 'creditConfirmed');
      if (credit && onPreview && sequence > 0) {
        setError(credit);
        try {
          const plan = await onPreview({ ...body, creditConfirmation: null });
          setPreview(plan.excessAmount > 0 ? plan : null);
          setPreviewKey(signature);
        } catch (refresh) {
          setPreview(null);
          setError(failureMessage(refresh));
        }
        return;
      }
      setError(credit ?? fieldError(caught, 'amount') ?? fieldError(caught, 'taxTreatment') ?? fieldError(caught, 'reason') ?? failureMessage(caught));
    } finally {
      inflight.current = false;
      setSubmitting(false);
    }
  }

  function clearPreview() {
    if (frozen) {
      return;
    }
    setPreview(null);
    setPreviewKey('');
  }

  return (
    <Box component="section" aria-label="Agreed price" sx={{ mb: 1, p: 1, border: 1, borderColor: 'divider', borderRadius: 1 }}>
      <Typography component="h2" sx={{ fontSize: tokens.size.body, fontWeight: 700, m: 0 }}>Agreed price</Typography>
      {price ? (
        <>
          <Typography sx={{ mt: 1, fontSize: tokens.size.body }}>{formatAgreedAmount(price.amount, price.currency)}</Typography>
          <Typography sx={{ fontSize: tokens.size.body }}>{taxLabel(price.taxTreatment)}</Typography>
          {price.cancellationTreatmentPending ? (
            <Typography
              role="status"
              aria-label="Cancellation treatment is pending."
              sx={{
                mt: 0.75,
                px: 1,
                py: 0.5,
                border: 1,
                borderRadius: 1,
                bgcolor: indicatorColors.conflictBackground,
                borderColor: indicatorColors.conflictBorder,
                color: indicatorColors.conflictForeground,
                fontSize: tokens.size.body,
              }}
            >
              Cancellation treatment is pending.
            </Typography>
          ) : null}
          <Typography component="h3" sx={{ mt: 1, fontSize: tokens.size.body, fontWeight: 700 }}>Version history</Typography>
          <Box component="ol" sx={{ listStyle: 'none', p: 0, m: 0 }}>
            {price.history.map((version) => (
              <Box component="li" key={version.id} sx={{ mt: 0.5 }}>
                <Typography sx={{ fontSize: tokens.size.body }}>
                  {`Version ${version.sequence}: ${formatAgreedAmount(version.amount, version.currency)} · ${taxLabel(version.taxTreatment)}`}
                </Typography>
                {version.sourceKind === 'calculation' ? <Typography sx={{ fontSize: tokens.size.body }}>Saved calculation</Typography> : null}
                {version.reason ? <Typography sx={{ fontSize: tokens.size.body, overflowWrap: 'anywhere' }}>{version.reason}</Typography> : null}
              </Box>
            ))}
          </Box>
        </>
      ) : (
        <Typography sx={{ mt: 1, fontSize: tokens.size.body }}>No agreed price yet.</Typography>
      )}
      {subject.canApprovePrice ? (
        <Box component="form" onSubmit={(event) => void submit(event)} sx={{ mt: 1, display: 'grid', gap: 1 }}>
          <TextField
            label="Agreed amount"
            value={amount}
            onChange={(event) => {
              setAmount(event.target.value);
              clearPreview();
            }}
            required
            disabled={frozen}
            slotProps={{ htmlInput: { inputMode: 'numeric' } }}
          />
          <Typography sx={{ fontSize: tokens.size.body }}>AMD</Typography>
          <FormControl required fullWidth disabled={frozen}>
            <InputLabel id="agreed-price-tax-label" shrink>Tax treatment</InputLabel>
            <Select
              labelId="agreed-price-tax-label"
              id="agreed-price-tax"
              label="Tax treatment"
              value={taxTreatment}
              displayEmpty
              onChange={(event) => {
                setTaxTreatment(event.target.value);
                clearPreview();
              }}
            >
              <MenuItem value="">Choose tax treatment</MenuItem>
              {taxTreatments.map(([value, label]) => <MenuItem key={value} value={value}>{label}</MenuItem>)}
            </Select>
          </FormControl>
          <TextField
            label="Reason"
            value={reason}
            onChange={(event) => {
              setReason(event.target.value);
              clearPreview();
            }}
            required={sequence > 0}
            disabled={frozen}
            helperText={sequence > 0 ? 'Required for a price change.' : 'Optional for the first price.'}
          />
          {activePreview ? <CreditReleasePreviewPanel preview={activePreview} onCancel={clearPreview} locked={frozen} /> : null}
          {error ? <Typography role="alert" sx={{ fontSize: tokens.size.body }}>{error}</Typography> : null}
          {uncertain || reused ? <Typography role="status" sx={{ fontSize: tokens.size.body }}>{priceLockedMessage}</Typography> : null}
          <Box sx={{ display: 'flex', flexWrap: 'wrap', alignItems: 'center', gap: 1 }}>
            <Button
              type="submit"
              variant="contained"
              disabled={submitting || checking || reused || (!uncertain && (busy || changesPending))}
              aria-describedby={changesPending ? 'agreed-price-draft-note' : undefined}
            >
              {submitting ? approvingPriceLabel : uncertain ? retryPriceLabel : activePreview ? 'Confirm price reduction' : 'Approve price'}
            </Button>
            {uncertain || reused ? (
              <Button type="button" variant="outlined" disabled={checking || submitting} onClick={() => void lookup(reused)}>
                {checkPriceLabel}
              </Button>
            ) : null}
            {changesPending ? (
              <Typography id="agreed-price-draft-note" sx={{ fontSize: tokens.size.body }}>
                {changesSentence}
              </Typography>
            ) : null}
          </Box>
        </Box>
      ) : null}
    </Box>
  );
}
