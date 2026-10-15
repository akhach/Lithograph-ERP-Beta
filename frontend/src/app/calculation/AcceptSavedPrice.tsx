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
import type { AcceptCalculationPriceInput } from '../work/workClient';
import { classifySaveFailure, uncertainCalculationMessage } from './calculatorSession';
import type { SavedCalculation } from './orderCalculatorClient';

export type { AcceptCalculationPriceInput };

export type PriceAcceptance = {
  enabled: boolean;
  blocked: boolean;
  priceSequence: number;
  orderVersion: number;
  accept: (body: AcceptCalculationPriceInput, idempotencyKey: string) => Promise<void>;
  resolve: (idempotencyKey: string) => Promise<boolean>;
};

const blockedMessage = 'Save or discard order changes before approving a price.';
const uncertainMessage = `${uncertainCalculationMessage} Retry the original acceptance.`;

export function AcceptSavedPrice({ saved, acceptance }: { saved: SavedCalculation; acceptance: PriceAcceptance }) {
  const candidates = saved.isCurrent && !saved.previousType
    ? saved.fields.filter((field) => field.agreedPriceEligible)
    : [];
  const [fieldId, setFieldId] = useState(candidates.length === 1 ? candidates[0].fieldId : '');
  const [taxTreatment, setTaxTreatment] = useState('');
  const [reason, setReason] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [uncertain, setUncertain] = useState(false);
  const [checking, setChecking] = useState(false);
  const key = useRef(crypto.randomUUID());
  const pending = useRef<AcceptCalculationPriceInput | null>(null);

  if (!acceptance.enabled || candidates.length === 0) {
    return null;
  }

  const selected = candidates.find((field) => field.fieldId === fieldId) ?? null;
  const chosenId = selected?.fieldId ?? '';

  async function submit(event: FormEvent) {
    event.preventDefault();
    if (acceptance.blocked || checking) {
      return;
    }
    const body = pending.current ?? build(selected?.fieldId ?? '');
    if (!body) {
      return;
    }
    pending.current = body;
    setError(null);
    try {
      await acceptance.accept(body, key.current);
      key.current = crypto.randomUUID();
      pending.current = null;
      setUncertain(false);
      setTaxTreatment('');
      setReason('');
    } catch (caught) {
      const kind = classifySaveFailure(caught);
      if (kind === 'uncertain') {
        setUncertain(true);
        setError(uncertainMessage);
        return;
      }
      pending.current = null;
      setUncertain(false);
      if (caught instanceof ApiRequestError && caught.status === 422) {
        key.current = crypto.randomUUID();
      }
      setError(fieldError(caught, 'amount') ?? fieldError(caught, 'currency') ?? fieldError(caught, 'taxTreatment') ?? fieldError(caught, 'reason') ?? fieldError(caught, 'outputFieldId') ?? fieldError(caught, 'calculationResultId') ?? failureMessage(caught));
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
    setChecking(true);
    setError(null);
    try {
      const found = await acceptance.resolve(key.current);
      if (!found) {
        setError('This acceptance was not saved. Retry the original acceptance.');
        return;
      }
      key.current = crypto.randomUUID();
      pending.current = null;
      setUncertain(false);
      setTaxTreatment('');
      setReason('');
    } catch (caught) {
      setError(failureMessage(caught));
    } finally {
      setChecking(false);
    }
  }

  return (
    <Box component="form" aria-label="Accept saved calculation" onSubmit={(event) => void submit(event)} sx={{ mt: 1, display: 'grid', gap: 1 }}>
      <Typography sx={{ fontSize: tokens.size.body, fontWeight: 700 }}>Accept as agreed price</Typography>
      {candidates.length > 1 ? (
        <FormControl required fullWidth>
          <InputLabel id="accept-output-label" shrink>Selling price</InputLabel>
          <Select
            labelId="accept-output-label"
            label="Selling price"
            value={chosenId}
            displayEmpty
            disabled={uncertain}
            onChange={(event) => setFieldId(event.target.value)}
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
          disabled={uncertain}
          onChange={(event) => setTaxTreatment(event.target.value)}
        >
          <MenuItem value="">Choose tax treatment</MenuItem>
          {taxTreatments.map(([value, label]) => <MenuItem key={value} value={value}>{label}</MenuItem>)}
        </Select>
      </FormControl>
      <TextField
        label="Reason"
        value={reason}
        onChange={(event) => setReason(event.target.value)}
        required={acceptance.priceSequence > 0}
        disabled={uncertain}
        helperText={acceptance.priceSequence > 0 ? 'Required for a price change.' : 'Optional for the first price.'}
      />
      {error ? <Typography role="alert" sx={{ fontSize: tokens.size.body }}>{error}</Typography> : null}
      <Box sx={{ display: 'flex', flexWrap: 'wrap', alignItems: 'center', gap: 1 }}>
        <Button type="submit" variant="contained" disabled={acceptance.blocked || checking || !selected}>
          {uncertain ? 'Retry the original acceptance' : 'Accept as agreed price'}
        </Button>
        {uncertain ? (
          <Button type="button" disabled={checking} onClick={() => void check()}>
            Check whether it was saved
          </Button>
        ) : null}
        {acceptance.blocked ? (
          <Typography role="status" sx={{ fontSize: tokens.size.body }}>{blockedMessage}</Typography>
        ) : null}
      </Box>
    </Box>
  );
}
