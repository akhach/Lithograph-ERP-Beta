import { useEffect, useRef, useState } from 'react';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Checkbox from '@mui/material/Checkbox';
import Dialog from '@mui/material/Dialog';
import DialogActions from '@mui/material/DialogActions';
import DialogContent from '@mui/material/DialogContent';
import FormControlLabel from '@mui/material/FormControlLabel';
import MenuItem from '@mui/material/MenuItem';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import { ApiRequestError, failureMessage, type CurrentUser } from '../api/client';
import { accountsClient, type Account } from '../finance/accountClient';
import {
  receiptDeclaration,
  receiptsClient,
  type ReceiptDraft,
} from '../finance/receiptClient';
import {
  checkReceiptLabel,
  classifyReceiptFailure,
  receiptNotRecordedMessage,
  reusedReceiptMissingMessage,
  reusedReceiptUncheckedMessage,
  savingReceiptLabel,
  uncertainReceiptMessage,
  uncertainReceiptUncheckedMessage,
} from '../finance/receiptRecovery';
import { isWholeAmd } from '../purchasing/decimalText';
import { formatStoredDecimal } from '../../shared/money/formatStoredDecimal';
import { tokens } from '../../theme/tokens';
import { canRecordWorkReceipt } from './workReceiptAccess';
import type { WorkReceivable } from './workClient';

const maximumMovement = 999_999_999_999n;
const amountMessage = 'Enter a whole AMD amount from 1 through 999,999,999,999. Fractions are not rounded.';

export function WorkReceiptPanel({
  user,
  customer,
  receivable,
  suspended = false,
  onActivity,
  onRecorded,
}: {
  user: CurrentUser;
  customer: { kind: string; id: string; name: string };
  receivable?: WorkReceivable | null;
  suspended?: boolean;
  onActivity?: (activity: { dirty: boolean; locked: boolean }) => void;
  onRecorded?: () => void;
}) {
  const customerKind = customer.kind === 'company' || customer.kind === 'contact' ? customer.kind : null;
  if (!canRecordWorkReceipt(user, customer, receivable) || !customerKind || !receivable?.obligationId) {
    return null;
  }
  return (
    <WorkReceiptForm
      customerKind={customerKind}
      customerId={customer.id}
      customerName={customer.name}
      obligationId={receivable.obligationId}
      suspended={suspended}
      onActivity={onActivity}
      onRecorded={onRecorded}
    />
  );
}

function WorkReceiptForm({
  customerKind,
  customerId,
  customerName,
  obligationId,
  suspended,
  onActivity,
  onRecorded,
}: {
  customerKind: 'company' | 'contact';
  customerId: string;
  customerName: string;
  obligationId: string;
  suspended: boolean;
  onActivity?: (activity: { dirty: boolean; locked: boolean }) => void;
  onRecorded?: () => void;
}) {
  const keyRef = useRef(crypto.randomUUID());
  const pending = useRef<ReceiptDraft | null>(null);
  const inflight = useRef(false);
  const [accounts, setAccounts] = useState<Account[]>([]);
  const [accountId, setAccountId] = useState('');
  const [amount, setAmount] = useState('');
  const [allocationAmount, setAllocationAmount] = useState('');
  const [businessOn, setBusinessOn] = useState('');
  const [note, setNote] = useState('');
  const [confirmed, setConfirmed] = useState(false);
  const [fields, setFields] = useState<Record<string, string>>({});
  const [error, setError] = useState<string | null>(null);
  const [recorded, setRecorded] = useState<string | null>(null);
  const [submitting, setSubmitting] = useState(false);
  const [uncertain, setUncertain] = useState(false);
  const [reused, setReused] = useState(false);
  const [checking, setChecking] = useState(false);
  const [cancelAsked, setCancelAsked] = useState(false);
  const dirty = accountId !== '' || amount.trim() !== '' || allocationAmount.trim() !== '' || businessOn !== '' || note.trim() !== '' || confirmed;
  const locked = submitting || uncertain || reused || checking || suspended;

  useEffect(() => {
    onActivity?.({ dirty, locked: submitting || uncertain || reused || checking });
  }, [checking, dirty, onActivity, reused, submitting, uncertain]);

  useEffect(() => () => onActivity?.({ dirty: false, locked: false }), [onActivity]);

  useEffect(() => {
    let cancelled = false;
    void accountsClient.list('', 50).then(
      (result) => {
        if (!cancelled) {
          setAccounts(result.accounts);
        }
      },
      () => undefined,
    );
    return () => {
      cancelled = true;
    };
  }, []);

  function discard() {
    setAccountId('');
    setAmount('');
    setAllocationAmount('');
    setBusinessOn('');
    setNote('');
    setConfirmed(false);
    setFields({});
    setError(null);
    setCancelAsked(false);
  }

  function build(): ReceiptDraft | null {
    const next: Record<string, string> = {};
    if (!accountId) {
      next.accountId = 'Choose an existing account.';
    }
    if (!whole(amount)) {
      next.amount = amountMessage;
    }
    if (!whole(allocationAmount)) {
      next.allocations = amountMessage;
    } else if (whole(amount) && BigInt(allocationAmount.trim()) > BigInt(amount.trim())) {
      next.allocations = 'The allocation cannot be more than the receipt.';
    }
    if (!/^\d{4}-\d{2}-\d{2}$/.test(businessOn)) {
      next.businessOn = 'Enter the business date.';
    }
    if (note.trim().length > 500) {
      next.note = 'Enter a note up to 500 characters.';
    }
    if (!confirmed) {
      next.receiptDeclared = 'Confirm that the money was received into this account on this date.';
    }
    setFields(next);
    if (Object.keys(next).length > 0) {
      return null;
    }
    return {
      accountId,
      customerKind,
      customerId,
      amount: amount.trim(),
      currency: 'AMD',
      businessOn,
      note: note.trim() === '' ? null : note.trim(),
      receiptDeclared: true,
      allocations: [{ obligationId, amount: allocationAmount.trim() }],
    };
  }

  async function save() {
    if (inflight.current || checking || reused) {
      return;
    }
    const draft = pending.current ?? build();
    if (!draft) {
      return;
    }
    inflight.current = true;
    pending.current = draft;
    setSubmitting(true);
    setError(null);
    try {
      const receipt = await receiptsClient.create(draft, keyRef.current);
      pending.current = null;
      setRecorded(`Recorded ${formatStoredDecimal(receipt.amount ?? draft.amount)} AMD. Allocated ${formatStoredDecimal(receipt.allocatedAmount ?? draft.allocations?.[0]?.amount ?? '0')} AMD. Unapplied ${formatStoredDecimal(receipt.unappliedAmount ?? '0')} AMD.`);
      discard();
      keyRef.current = crypto.randomUUID();
      setUncertain(false);
      onRecorded?.();
    } catch (caught) {
      const failure = classifyReceiptFailure(caught);
      if (failure === 'uncertain') {
        setUncertain(true);
        setError(uncertainReceiptMessage);
        return;
      }
      if (failure === 'reused') {
        setReused(true);
        await lookup(true);
        return;
      }
      pending.current = null;
      keyRef.current = crypto.randomUUID();
      setError(failureMessage(caught));
    } finally {
      inflight.current = false;
      setSubmitting(false);
    }
  }

  async function lookup(fromReused: boolean) {
    setChecking(true);
    setError(null);
    try {
      const receipt = await receiptsClient.resolve(keyRef.current);
      pending.current = null;
      setRecorded(`Recorded ${formatStoredDecimal(receipt.amount ?? '0')} AMD. Allocated ${formatStoredDecimal(receipt.allocatedAmount ?? '0')} AMD. Unapplied ${formatStoredDecimal(receipt.unappliedAmount ?? '0')} AMD.`);
      discard();
      keyRef.current = crypto.randomUUID();
      setUncertain(false);
      setReused(false);
      onRecorded?.();
    } catch (caught) {
      const failure = classifyReceiptFailure(caught);
      if (failure === 'reused' || (caught instanceof ApiRequestError && caught.status === 404)) {
        setError(fromReused ? reusedReceiptMissingMessage : receiptNotRecordedMessage);
        return;
      }
      setError(fromReused ? reusedReceiptUncheckedMessage : uncertainReceiptUncheckedMessage);
    } finally {
      setChecking(false);
    }
  }

  return (
    <Box component="section" aria-label="Record receipt for this work" sx={{ display: 'grid', gap: 1, mt: 2 }}>
      <Typography component="h2" sx={{ fontSize: tokens.size.body, fontWeight: 700, m: 0 }}>Record receipt for this work</Typography>
      <Typography sx={{ fontSize: tokens.size.body, color: 'text.secondary' }}>
        This records money already received from {customerName} and allocates it to this obligation. It does not mark the work paid or completed.
      </Typography>
      <TextField select label="Account" value={accountId} disabled={locked} error={Boolean(fields.accountId)} helperText={fields.accountId} onChange={(event) => setAccountId(event.target.value)}>
        <MenuItem value="">Choose</MenuItem>
        {accounts.map((account) => <MenuItem key={account.id} value={account.id}>{account.name}</MenuItem>)}
      </TextField>
      <TextField label="Receipt amount" value={amount} disabled={locked} error={Boolean(fields.amount)} helperText={fields.amount || amountMessage} onChange={(event) => setAmount(event.target.value)} slotProps={{ htmlInput: { inputMode: 'numeric' } }} />
      <TextField label="Allocation amount" value={allocationAmount} disabled={locked} error={Boolean(fields.allocations)} helperText={fields.allocations || 'Whole AMD amount of this receipt to apply to this obligation.'} onChange={(event) => setAllocationAmount(event.target.value)} slotProps={{ htmlInput: { inputMode: 'numeric' } }} />
      <TextField label="Business date" type="date" value={businessOn} disabled={locked} error={Boolean(fields.businessOn)} helperText={fields.businessOn || 'Enter the date the money was received. It is not filled in for you.'} onChange={(event) => setBusinessOn(event.target.value)} slotProps={{ inputLabel: { shrink: true } }} />
      <TextField label="Note" value={note} disabled={locked} error={Boolean(fields.note)} helperText={fields.note || 'Optional. Up to 500 characters.'} onChange={(event) => setNote(event.target.value)} />
      <FormControlLabel control={<Checkbox checked={confirmed} disabled={locked} onChange={(event) => setConfirmed(event.target.checked)} />} label={receiptDeclaration} />
      {fields.receiptDeclared ? <Typography role="alert" sx={{ fontSize: tokens.size.body }}>{fields.receiptDeclared}</Typography> : null}
      {error ? <Typography role="alert" sx={{ fontSize: tokens.size.body }}>{error}</Typography> : null}
      {recorded ? <Typography role="status" sx={{ fontSize: tokens.size.body }}>{recorded}</Typography> : null}
      <Box sx={{ display: 'flex', gap: 1, flexWrap: 'wrap' }}>
        <Button variant="contained" disabled={checking || reused || (submitting && !uncertain)} onClick={() => void save()}>
          {submitting ? savingReceiptLabel : uncertain ? 'Retry the original receipt' : 'Record receipt'}
        </Button>
        {uncertain || reused ? <Button variant="outlined" disabled={checking} onClick={() => void lookup(reused)}>{checkReceiptLabel}</Button> : null}
        <Button variant="outlined" disabled={submitting || uncertain || reused || checking} onClick={() => { if (dirty) { setCancelAsked(true); } else { discard(); } }}>Cancel</Button>
      </Box>
      <Dialog open={cancelAsked} onClose={() => setCancelAsked(false)}>
        <DialogContent><Typography>Leave this draft? Unsaved edits will be discarded.</Typography></DialogContent>
        <DialogActions>
          <Button variant="outlined" onClick={() => setCancelAsked(false)}>Stay</Button>
          <Button variant="contained" onClick={discard}>Leave</Button>
        </DialogActions>
      </Dialog>
    </Box>
  );
}

function whole(value: string): boolean {
  const text = value.trim();
  return isWholeAmd(text, false) && BigInt(text) <= maximumMovement;
}
