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
import { tokens } from '../../theme/tokens';
import { taxTreatments } from '../work/agreedPrice';
import { CreditReleasePreviewPanel } from '../work/CreditReleasePreview';
import type { AcceptCalculationPriceInput, CreditPreview } from '../work/workClient';
import { classifySaveFailure } from './calculatorSession';
import type { SavedCalculation } from './orderCalculatorClient';
import {
  approvingPriceLabel,
  checkApprovalLabel,
  priceNotApprovedMessage,
  reusedMissingMessage,
  reusedUncheckedMessage,
  uncertainAcceptanceMessage,
  uncertainUncheckedMessage,
} from './acceptanceRecovery';

export type { AcceptCalculationPriceInput };

export type PriceAcceptance = {
  enabled: boolean;
  blocked: boolean;
  priceSequence: number;
  orderVersion: number;
  accept: (body: AcceptCalculationPriceInput, idempotencyKey: string) => Promise<void>;
  resolve: (idempotencyKey: string) => Promise<boolean>;
  preview?: (body: AcceptCalculationPriceInput) => Promise<CreditPreview>;
};

const blockedMessage = 'Save or discard order changes before approving a price.';

export function AcceptSavedPrice({
  saved,
  acceptance,
  onUnresolved,
}: {
  saved: SavedCalculation;
  acceptance: PriceAcceptance;
  onUnresolved: (unresolved: boolean) => void;
}) {
  const candidates = saved.isCurrent && !saved.previousType
    ? saved.fields.filter((field) => field.agreedPriceEligible)
    : [];
  const [fieldId, setFieldId] = useState(candidates.length === 1 ? candidates[0].fieldId : '');
  const [taxTreatment, setTaxTreatment] = useState('');
  const [reason, setReason] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [credit, setCredit] = useState<CreditPreview | null>(null);
  const [creditKey, setCreditKey] = useState('');
  const [submitting, setSubmitting] = useState(false);
  const [uncertain, setUncertain] = useState(false);
  const [reused, setReused] = useState(false);
  const [checking, setChecking] = useState(false);
  const inflight = useRef(false);
  const key = useRef(crypto.randomUUID());
  const pending = useRef<AcceptCalculationPriceInput | null>(null);

  if (!acceptance.enabled || candidates.length === 0) {
    return null;
  }

  const selected = candidates.find((field) => field.fieldId === fieldId) ?? null;
  const chosenId = selected?.fieldId ?? '';
  const frozen = submitting || uncertain || reused || checking;

  function complete() {
    pending.current = null;
    key.current = crypto.randomUUID();
    setUncertain(false);
    setReused(false);
    setTaxTreatment('');
    setReason('');
    setCredit(null);
    setCreditKey('');
    setError(null);
    onUnresolved(false);
  }

  async function lookup(fromReused: boolean) {
    setError(null);
    try {
      const found = await acceptance.resolve(key.current);
      if (found) {
        complete();
        return;
      }
      if (fromReused) {
        setReused(true);
        setUncertain(false);
        onUnresolved(true);
        setError(reusedMissingMessage);
        return;
      }
      setUncertain(true);
      onUnresolved(true);
      setError(priceNotApprovedMessage);
    } catch {
      onUnresolved(true);
      if (fromReused) {
        setReused(true);
        setUncertain(false);
        setError(reusedUncheckedMessage);
        return;
      }
      setUncertain(true);
      setError(uncertainUncheckedMessage);
    }
  }

  async function submit(event: FormEvent) {
    event.preventDefault();
    if (inflight.current || checking || reused) {
      return;
    }
    const held = pending.current;
    if (!held && acceptance.blocked) {
      return;
    }
    const drafted = held ?? build(selected?.fieldId ?? '');
    if (!drafted) {
      return;
    }
    const requestKey = `${drafted.outputFieldId}|${drafted.taxTreatment}|${drafted.reason ?? ''}|${acceptance.priceSequence}|${acceptance.orderVersion}|${saved.resultId}`;
    const activeCredit = !held && credit && creditKey === requestKey && credit.excessAmount > 0 ? credit : null;
    let body = drafted;
    if (!held && acceptance.preview && acceptance.priceSequence > 0) {
      if (!activeCredit) {
        try {
          const plan = await acceptance.preview(drafted);
          if (plan.excessAmount > 0) {
            setCredit(plan);
            setCreditKey(requestKey);
            return;
          }
        } catch (caught) {
          setError(fieldError(caught, 'amount') ?? fieldError(caught, 'taxTreatment') ?? fieldError(caught, 'reason') ?? fieldError(caught, 'outputFieldId') ?? fieldError(caught, 'calculationResultId') ?? failureMessage(caught));
          return;
        }
      } else {
        body = { ...drafted, creditConfirmation: activeCredit.confirmation };
      }
    }
    inflight.current = true;
    pending.current = body;
    onUnresolved(true);
    setSubmitting(true);
    setError(null);
    try {
      await acceptance.accept(body, key.current);
      complete();
    } catch (caught) {
      const kind = classifySaveFailure(caught);
      if (kind === 'uncertain') {
        setUncertain(true);
        onUnresolved(true);
        setError(uncertainAcceptanceMessage);
        return;
      }
      if (kind === 'reused') {
        setReused(true);
        setUncertain(false);
        onUnresolved(true);
        await lookup(true);
        return;
      }
      pending.current = null;
      setUncertain(false);
      setReused(false);
      onUnresolved(false);
      if (caught instanceof ApiRequestError && caught.status === 422) {
        key.current = crypto.randomUUID();
      }
      const creditError = fieldError(caught, 'creditConfirmed');
      if (creditError && acceptance.preview && acceptance.priceSequence > 0) {
        setError(creditError);
        try {
          const previewBody = { ...body, creditConfirmation: null };
          const plan = await acceptance.preview(previewBody);
          setCredit(plan.excessAmount > 0 ? plan : null);
          setCreditKey(`${previewBody.outputFieldId}|${previewBody.taxTreatment}|${previewBody.reason ?? ''}|${acceptance.priceSequence}|${acceptance.orderVersion}|${saved.resultId}`);
        } catch (refresh) {
          setCredit(null);
          setError(failureMessage(refresh));
        }
        return;
      }
      setError(creditError ?? fieldError(caught, 'amount') ?? fieldError(caught, 'currency') ?? fieldError(caught, 'taxTreatment') ?? fieldError(caught, 'reason') ?? fieldError(caught, 'outputFieldId') ?? fieldError(caught, 'calculationResultId') ?? failureMessage(caught));
    } finally {
      inflight.current = false;
      setSubmitting(false);
    }
  }

  function build(outputFieldId: string): AcceptCalculationPriceInput | null {
    const trimmedReason = reason.trim();
    if (!saved.resultId || outputFieldId.length === 0) {
      setError('Choose the selling price to accept.');
      return null;
    }
    if (!taxTreatments.some(([value]) => value === taxTreatment)) {
      setError('Choose a tax treatment.');
      return null;
    }
    if (acceptance.priceSequence > 0 && trimmedReason.length === 0) {
      setError('Enter a reason for this price change.');
      return null;
    }
    return {
      expectedSequence: acceptance.priceSequence,
      expectedOrderVersion: acceptance.orderVersion,
      calculationResultId: saved.resultId,
      outputFieldId,
      taxTreatment,
      reason: trimmedReason.length === 0 ? null : trimmedReason,
    };
  }

  async function check() {
    if (inflight.current) {
      return;
    }
    inflight.current = true;
    setChecking(true);
    try {
      await lookup(reused);
    } finally {
      inflight.current = false;
      setChecking(false);
    }
  }

  return (
    <Box component="form" aria-label="Accept saved calculation" aria-busy={submitting} onSubmit={(event) => void submit(event)} sx={{ mt: 1, display: 'grid', gap: 1 }}>
      <Typography sx={{ fontSize: tokens.size.body, fontWeight: 700 }}>Accept as agreed price</Typography>
      {candidates.length > 1 ? (
        <FormControl required fullWidth>
          <InputLabel id="accept-output-label" shrink>Selling price</InputLabel>
          <Select
            labelId="accept-output-label"
            label="Selling price"
            value={chosenId}
            displayEmpty
            disabled={frozen}
            onChange={(event) => {
              setFieldId(event.target.value);
              setCredit(null);
              setCreditKey('');
            }}
          >
            <MenuItem value="">Choose an output</MenuItem>
            {candidates.map((field) => (
              <MenuItem key={field.fieldId} value={field.fieldId}>{`${field.label}: ${field.value} ${field.unit ?? ''}`}</MenuItem>
            ))}
          </Select>
        </FormControl>
      ) : null}
      {selected ? (
        <Typography sx={{ fontSize: tokens.size.body }}>
          {`Calculation ${saved.sequence}, ${selected.label}, ${selected.value} ${selected.unit ?? ''}`}
        </Typography>
      ) : null}
      <FormControl required fullWidth>
        <InputLabel id="accept-tax-label" shrink>Tax treatment</InputLabel>
        <Select
          labelId="accept-tax-label"
          label="Tax treatment"
          value={taxTreatment}
          displayEmpty
          disabled={frozen}
          onChange={(event) => {
            setTaxTreatment(event.target.value);
            setCredit(null);
            setCreditKey('');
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
          setCredit(null);
          setCreditKey('');
        }}
        required={acceptance.priceSequence > 0}
        disabled={frozen}
        helperText={acceptance.priceSequence > 0 ? 'Required for a price change.' : 'Optional for the first price.'}
      />
      {credit && credit.excessAmount > 0 && !uncertain && !reused ? (
        <CreditReleasePreviewPanel preview={credit} onCancel={() => { setCredit(null); setCreditKey(''); }} />
      ) : null}
      {submitting ? <Typography role="status" sx={{ fontSize: tokens.size.body }}>{approvingPriceLabel}</Typography> : null}
      {error ? <Typography role="alert" sx={{ fontSize: tokens.size.body }}>{error}</Typography> : null}
      <Box sx={{ display: 'flex', flexWrap: 'wrap', alignItems: 'center', gap: 1 }}>
        {reused ? null : (
          <Button type="submit" variant="contained" disabled={submitting || checking || (!uncertain && (acceptance.blocked || !selected))}>
            {submitting ? approvingPriceLabel : uncertain ? 'Retry the original acceptance' : credit && credit.excessAmount > 0 ? 'Confirm price reduction' : 'Accept as agreed price'}
          </Button>
        )}
        {uncertain || reused ? (
          <Button type="button" disabled={submitting || checking} onClick={() => void check()}>
            {checkApprovalLabel}
          </Button>
        ) : null}
        {acceptance.blocked && !uncertain && !reused ? (
          <Typography role="status" sx={{ fontSize: tokens.size.body }}>{blockedMessage}</Typography>
        ) : null}
      </Box>
    </Box>
  );
}
