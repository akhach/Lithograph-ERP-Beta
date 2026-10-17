import { useState, type FormEvent } from 'react';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import FormControl from '@mui/material/FormControl';
import InputLabel from '@mui/material/InputLabel';
import MenuItem from '@mui/material/MenuItem';
import Select from '@mui/material/Select';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import { failureMessage, fieldError } from '../api/client';
import { indicatorColors, tokens } from '../../theme/tokens';
import { formatAgreedAmount, taxLabel, taxTreatments } from './agreedPrice';
import { CreditReleasePreviewPanel } from './CreditReleasePreview';
import type { AgreedPrice, AgreedPriceInput, CreditPreview } from './workClient';

const amountPattern = /^(?:[1-9]\d{0,11})$/;

export function AgreedPriceCard({
  subject,
  busy,
  changesPending,
  onApprove,
  onPreview,
  changesSentence = 'Save or discard order changes before approving a price.',
}: {
  subject: {
    version: number;
    canApprovePrice?: boolean;
    agreedPrice?: AgreedPrice | null;
  };
  busy: boolean;
  changesPending: boolean;
  onApprove: (input: AgreedPriceInput) => Promise<void>;
  onPreview?: (input: AgreedPriceInput) => Promise<CreditPreview>;
  changesSentence?: string;
}) {
  const price = subject.agreedPrice ?? null;
  const [amount, setAmount] = useState('');
  const [taxTreatment, setTaxTreatment] = useState('');
  const [reason, setReason] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [preview, setPreview] = useState<CreditPreview | null>(null);
  const [previewKey, setPreviewKey] = useState('');
  const sequence = price?.sequence ?? 0;
  const signature = `${amount}|${taxTreatment}|${reason.trim()}|${sequence}|${subject.version}`;
  const activePreview = preview && previewKey === signature && preview.excessAmount > 0 ? preview : null;

  async function submit(event: FormEvent) {
    event.preventDefault();
    if (busy || changesPending) {
      return;
    }
    const trimmedReason = reason.trim();
    if (!amountPattern.test(amount)) {
      setError('Enter a whole AMD amount from 1 to 999,999,999,999.');
      return;
    }
    if (!taxTreatments.some(([value]) => value === taxTreatment)) {
      setError('Choose a tax treatment.');
      return;
    }
    if (sequence > 0 && trimmedReason.length === 0) {
      setError('Enter a reason for this price change.');
      return;
    }
    setError(null);
    const input: AgreedPriceInput = {
      expectedSequence: sequence,
      expectedOrderVersion: subject.version,
      amount: Number(amount),
      currency: 'AMD',
      taxTreatment,
      reason: trimmedReason.length === 0 ? null : trimmedReason,
    };
    try {
      let confirmation: string | null = null;
      if (onPreview && sequence > 0 && !activePreview) {
        const plan = await onPreview(input);
        if (plan.excessAmount > 0) {
          setPreview(plan);
          setPreviewKey(signature);
          return;
        }
      } else if (activePreview) {
        confirmation = activePreview.confirmation;
      }
      await onApprove({ ...input, creditConfirmation: confirmation });
      setAmount('');
      setTaxTreatment('');
      setReason('');
      setPreview(null);
      setPreviewKey('');
    } catch (caught) {
      const credit = fieldError(caught, 'creditConfirmed');
      if (credit && onPreview && sequence > 0) {
        setError(credit);
        try {
          const plan = await onPreview(input);
          setPreview(plan.excessAmount > 0 ? plan : null);
          setPreviewKey(signature);
        } catch (refresh) {
          setPreview(null);
          setError(failureMessage(refresh));
        }
        return;
      }
      setError(fieldError(caught, 'amount') ?? fieldError(caught, 'taxTreatment') ?? fieldError(caught, 'reason') ?? failureMessage(caught));
    }
  }

  function clearPreview() {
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
            slotProps={{ htmlInput: { inputMode: 'numeric' } }}
          />
          <Typography sx={{ fontSize: tokens.size.body }}>AMD</Typography>
          <FormControl required fullWidth>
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
            helperText={sequence > 0 ? 'Required for a price change.' : 'Optional for the first price.'}
          />
          {activePreview ? <CreditReleasePreviewPanel preview={activePreview} onCancel={clearPreview} /> : null}
          {error ? <Typography role="alert" sx={{ fontSize: tokens.size.body }}>{error}</Typography> : null}
          <Box sx={{ display: 'flex', flexWrap: 'wrap', alignItems: 'center', gap: 1 }}>
            <Button
              type="submit"
              variant="contained"
              disabled={busy || changesPending}
              aria-describedby={changesPending ? 'agreed-price-draft-note' : undefined}
            >
              {activePreview ? 'Confirm price reduction' : 'Approve price'}
            </Button>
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
