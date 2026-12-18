import { useLayoutEffect, useRef, useState, type FormEvent } from 'react';
import {
  Alert, Button, Checkbox, Dialog, DialogActions, DialogContent, DialogTitle, FormControlLabel,
  MenuItem, Stack, TextField, Typography,
} from '@mui/material';
import { formatStoredDecimal } from '../../shared/money/formatStoredDecimal';
import { LoadingState } from '../../shared/states/AsyncStates';
import { ApiRequestError, failureMessage, fieldError } from '../api/client';
import { isWholeAmd, sumWhole } from '../purchasing/decimalText';
import { useLeaveGuard } from '../work/useLeaveGuard';
import { syntheticOpening } from '../settings/openingAccess';
import type { Account } from './accountClient';
import {
  loanEventClient, type LoanBalance, type LoanEventDetail, type LoanEventDraft, type LoanKind, type RecordLoanEvent,
} from './loanEventClient';

const kindLabels = {
  receipt: 'Record loan principal already received',
  payment: 'Record loan payment already made',
};
const emptyFacts = {
  accountId: '', kind: '' as LoanKind | '', lender: '', businessOn: '', amount: '',
  principalPaid: '', interestPaid: '', loanId: '',
};
const emptyDeclarations = { completed: false, overlap: '' };
const emptyDraft = { ...emptyFacts, ...emptyDeclarations };
type Review = { request: LoanEventDraft; accountName: string };
type Hold =
  | { kind: 'pending'; request: RecordLoanEvent; retry: boolean }
  | { kind: 'receiptOnly'; key: string }
  | { kind: 'retryRejected'; key: string; receiptMissing: boolean }
  | { kind: 'confirmed'; id: string; detail?: LoanEventDetail };

function addressOnly(hold: Hold | null): Hold | null {
  if (hold?.kind === 'pending') return { kind: 'receiptOnly', key: hold.request.idempotencyKey };
  if (hold?.kind === 'retryRejected') return { kind: 'receiptOnly', key: hold.key };
  if (hold?.kind === 'confirmed') return { kind: 'confirmed', id: hold.id };
  return hold;
}

const statusOf = (error: unknown) => error instanceof ApiRequestError ? error.status : undefined;
const amd = (value: string) => `${formatStoredDecimal(value)} AMD`;

export function LoanEventDialog({ open, accounts, canRecord, canRead, onClose, onRecorded }: {
  open: boolean;
  accounts: Account[];
  canRecord: boolean;
  canRead: boolean;
  onClose: () => void;
  onRecorded: () => void;
}) {
  const [draft, setDraft] = useState(emptyDraft);
  const [loans, setLoans] = useState<LoanBalance[]>([]);
  const linked = loans.find(l => l.loanId === draft.loanId);
  const [review, setReview] = useState<Review | null>(null);
  const [hold, setHold] = useState<Hold | null>(null);
  const [restricted, setRestricted] = useState(false);
  const [message, setMessage] = useState('');
  const [busy, setBusy] = useState(false);
  const inFlight = useRef<object | null>(null);
  const needsReceipt = hold?.kind === 'confirmed' ? canRead && !hold.detail : canRecord && !!hold;
  const leave = useLeaveGuard(needsReceipt);
  const access = canRecord ? 'record' : canRead ? 'read' : 'none';
  const [previousAccess, setPreviousAccess] = useState(access);

  // The parent workspace is keyed by signed-in user. On a grant change, retain
  // only read addresses; late results from the old access scope are ignored.
  if (previousAccess !== access) {
    setPreviousAccess(access);
    setLoans([]);
    setHold(addressOnly(hold));
    setDraft(emptyDraft);
    setReview(null);
    setMessage('');
    setBusy(false);
  }
  useLayoutEffect(() => () => { inFlight.current = null; }, [access]);

  const eligibleAccounts = accounts.filter((account) => account.currency === 'AMD');
  const selected = eligibleAccounts.find((account) => account.id === draft.accountId);
  const confirmed = hold?.kind === 'confirmed' ? hold : null;
  const unresolved = hold?.kind === 'confirmed' ? null : hold;
  const visible = open && (canRecord || (canRead && !!confirmed));

  function invalidateReview() {
    setReview(null);
    setMessage('');
  }

  function updateFact<K extends keyof typeof emptyFacts>(field: K, value: (typeof emptyFacts)[K]) {
    setDraft((current) => current[field] === value ? current : { ...current, [field]: value, ...emptyDeclarations });
    invalidateReview();
  }

  function updateDeclaration<K extends keyof typeof emptyDeclarations>(field: K, value: (typeof emptyDeclarations)[K]) {
    setDraft((current) => ({ ...current, [field]: value }));
    invalidateReview();
  }

  function reviewDraft(event: FormEvent) {
    event.preventDefault();
    const { kind, businessOn, completed, overlap } = draft;
    const lender = draft.lender.trim();
    const amount = draft.amount.trim();
    const principalPaid = kind === 'payment' ? draft.principalPaid.trim() : '';
    const interestPaid = kind === 'payment' ? draft.interestPaid.trim() : '';
    const portions = [principalPaid, interestPaid].filter(Boolean);
    if (draft.loanId && (!linked || kind !== 'payment' || linked.lender !== lender)) {
      setMessage('Select the opening loan again.');
    } else if (!selected || !kind || !lender || !businessOn || businessOn < selected.openingOn) {
      setMessage('Select an AMD account and event, enter the lender, and choose a business date on or after the account opening date.');
    } else if (!isWholeAmd(amount, false)) {
      setMessage('Enter a positive whole-AMD total from 1 through 999,999,999,999.');
    } else if (kind === 'payment' && sumWhole(portions) !== amount) {
      setMessage('Enter the complete documented split. Each supplied portion must be positive whole AMD, and the portions must add up to the full payment. Do not estimate a remainder.');
    } else if (!completed || overlap !== 'new') {
      setMessage('Stop unless you can confirm the event already happened and has not been recorded elsewhere.');
    } else {
      setMessage('');
      setReview({
        accountName: selected.name,
        request: {
          accountId: selected.id, kind, lender, businessOn, amount,
          ...(linked ? { loanId: linked.loanId } : {}),
          ...(principalPaid ? { principalPaid } : {}),
          ...(interestPaid ? { interestPaid } : {}),
          completed: true, recordedElsewhere: false,
        },
      });
    }
  }

  async function run(action: (current: () => boolean) => Promise<void>) {
    if (inFlight.current) return;
    const operation = {};
    inFlight.current = operation;
    const current = () => inFlight.current === operation;
    setBusy(true);
    setMessage('');
    try {
      await action(current);
    } catch (error) {
      if (!current()) return;
      if (statusOf(error) === 401 || statusOf(error) === 403) {
        setHold(addressOnly);
        setRestricted(true);
        setLoans([]);
        setDraft(emptyDraft);
        setReview(null);
        setMessage('Access was denied. No new save or retry is available. Any retained receipt can only be checked by a read when authorized.');
      } else {
        setMessage(failureMessage(error));
      }
    } finally {
      if (current()) {
        inFlight.current = null;
        setBusy(false);
      }
    }
  }

  async function readDetail(id: string, current: () => boolean) {
    try {
      const detail = await loanEventClient.detail(id);
      if (current()) {
        setHold({ kind: 'confirmed', id, detail });
        setRestricted(false);
      }
    } catch (error) {
      if (!current()) return;
      if (statusOf(error) === 401 || statusOf(error) === 403) throw error;
      setMessage('The save is confirmed, but the details could not be loaded. Retry the read only.');
    }
  }

  async function confirm(id: string, current: () => boolean) {
    setHold({ kind: 'confirmed', id });
    // The account refresh is independent of the private detail read.
    onRecorded();
    await readDetail(id, current);
  }

  async function post(request: RecordLoanEvent, current: () => boolean, retry = false) {
    if (!canRecord || restricted) return;
    setHold({ kind: 'pending', request, retry: false });
    setReview(null);
    let id: string;
    try {
      ({ id } = await loanEventClient.record(request));
      if (!id) throw new Error('Missing loan receipt');
    } catch (error) {
      if (!current()) return;
      const status = statusOf(error);
      if (status === 401 || status === 403) throw error;
      if (status === 400 && !retry) {
        setHold(null);
        setMessage(`Nothing was saved. ${fieldError(error, 'businessOn') ?? failureMessage(error)} Review again before saving.`);
      } else if (status === 400 && retry) {
        setHold({ kind: 'retryRejected', key: request.idempotencyKey, receiptMissing: false });
        setDraft(emptyDraft);
      } else if (status === 422) {
        setHold({ kind: 'receiptOnly', key: request.idempotencyKey });
        setDraft(emptyDraft);
        setMessage('This request cannot be retried. Check the original receipt by read only.');
      } else {
        setDraft(emptyDraft);
        setMessage('The save result is uncertain. Check the original receipt before trying again.');
      }
      return;
    }
    if (current()) {
      setDraft(emptyDraft);
      await confirm(id, current);
    }
  }

  async function recover(saved: Exclude<Hold, { kind: 'confirmed' }>, current: () => boolean) {
    if (!canRecord) return; // §29 requires all three grants even for this GET.
    const key = saved.kind === 'pending' ? saved.request.idempotencyKey : saved.key;
    if (saved.kind === 'pending') setHold({ ...saved, retry: false });
    if (saved.kind === 'retryRejected') setHold({ ...saved, receiptMissing: false });
    let id: string;
    try {
      ({ id } = await loanEventClient.recover(key));
      if (!id) throw new Error('Missing loan receipt');
    } catch (error) {
      if (!current()) return;
      const status = statusOf(error);
      if (status === 401 || status === 403) throw error;
      if (status === 404 && saved.kind === 'pending') {
        setHold({ ...saved, retry: true });
        setMessage('No receipt found. Check again or explicitly retry the identical request with its original key.');
      } else if (status === 404 && saved.kind === 'retryRejected') {
        setHold({ ...saved, receiptMissing: true });
      } else {
        setMessage(status === 404 ? 'No receipt found. Only another read is possible.' : 'The receipt could not be checked. Try the read again.');
      }
      return;
    }
    if (current()) await confirm(id, current);
  }

  function close() {
    if (inFlight.current) return;
    setLoans([]);
    setDraft(emptyDraft);
    setReview(null);
    setMessage('');
    if (confirmed?.detail) setHold(null);
    onClose();
  }

  return (
    <>
      {visible && (
        <Dialog open fullWidth maxWidth="sm" onClose={close} aria-labelledby="loan-event-title">
          <DialogTitle id="loan-event-title">Loan event · Synthetic testing only</DialogTitle>
          <DialogContent dividers>
            <Stack spacing={2}>
              {message && <Alert severity="warning">{message}</Alert>}
              {confirmed ? (
                <>
                  <Alert severity="success">Loan event recorded</Alert>
                  {confirmed.detail && <>
                    <Typography component="h3" variant="h6">Confirmed loan detail</Typography>
                    <LoanFacts facts={confirmed.detail} />
                  </>}
                  <Button disabled={busy} onClick={() => void run((current) => readDetail(confirmed.id, current))}>
                    {confirmed.detail ? 'Refresh confirmed detail' : 'Read confirmed detail'}
                  </Button>
                </>
              ) : unresolved ? (
                <>
                  <Typography>{unresolved.kind === 'pending'
                    ? 'The original request is held for this signed-in user. Check its receipt first.'
                    : 'Only a read-only receipt check is possible. Checking the original receipt requires all three recording permissions.'}</Typography>
                  {unresolved.kind === 'retryRejected' && (
                    <Alert severity="warning">
                      The identical retry was rejected by validation. {unresolved.receiptMissing
                        ? 'No receipt has been found for the original request. A missing receipt does not prove it was not recorded.'
                        : 'Check the original receipt again before deciding what to do next.'}
                    </Alert>
                  )}
                  <Button disabled={busy} onClick={() => void run((current) => recover(unresolved, current))}>Check original receipt</Button>
                  {unresolved.kind === 'pending' && unresolved.retry && !restricted && (
                    <Button variant="outlined" disabled={busy} onClick={() => void run((current) => post(unresolved.request, current, true))}>
                      Retry identical save
                    </Button>
                  )}
                  {unresolved.kind === 'retryRejected' && unresolved.receiptMissing && !restricted && !busy && (
                    <LeaveRejectedRetry onReturn={() => {
                      setHold(null);
                      setDraft(emptyDraft);
                      invalidateReview();
                    }} />
                  )}
                </>
              ) : restricted ? (
                <Typography>Access to this workflow is unavailable.</Typography>
              ) : review ? (
                <>
                  <Typography component="h3" variant="h6">Review · Not recorded</Typography>
                  <Typography>Account: {review.accountName}</Typography>
                  <LoanFacts facts={review.request} />
                  {linked && <Typography>{linked.reference} · Remaining principal before payment: {amd(linked.remainingPrincipal)}</Typography>}
                  <Typography variant="body2">You confirmed that this event already happened and was not recorded elsewhere. Saving a record does not send money.</Typography>
                  <Stack direction="row" spacing={1} sx={{ justifyContent: 'flex-end' }}>
                    <Button onClick={() => {
                      setReview(null);
                      setDraft((current) => ({ ...current, ...emptyDeclarations }));
                    }}>Edit reviewed facts</Button>
                    <Button variant="contained" onClick={() => void run((current) =>
                      post({ ...review.request, idempotencyKey: crypto.randomUUID() }, current))}>Save reviewed event</Button>
                  </Stack>
                </>
              ) : (
                <Stack component="form" spacing={2} onSubmit={reviewDraft}>
                  <Typography variant="body2">Record cash that already moved. Neither action sends money.</Typography>
                  <TextField select label="Event" value={draft.kind} disabled={busy} onChange={(event) => {
                    setDraft({ ...draft, ...emptyDeclarations, kind: event.target.value as LoanKind,
                      loanId: '', lender: linked ? '' : draft.lender });
                    invalidateReview();
                  }}>
                    <MenuItem value="receipt">{kindLabels.receipt}</MenuItem>
                    <MenuItem value="payment">{kindLabels.payment}</MenuItem>
                  </TextField>
                  <TextField select label="AMD account" value={selected?.id ?? ''} onChange={(event) => updateFact('accountId', event.target.value)}
                    helperText={eligibleAccounts.length ? undefined : 'No AMD accounts in the current account results.'}>
                    {eligibleAccounts.map((account) => <MenuItem key={account.id} value={account.id}>{account.name}</MenuItem>)}
                  </TextField>
                  {import.meta.env.DEV && syntheticOpening() && draft.kind === 'payment' && <>
                    <Button disabled={busy} onClick={() => void run(async current => {
                      const result = await loanEventClient.loans();
                      if (!current()) return;
                      setLoans(result);
                      if (!result.length) setMessage('No opening loans found.');
                      setDraft(d => ({ ...d, ...emptyDeclarations, loanId: '', lender: d.loanId ? '' : d.lender }));
                    })}>{loans.length ? 'Refresh and reselect opening loan' : 'Find an opening loan'}</Button>
                    {!!loans.length && <TextField select label="Payment target" value={draft.loanId || 'standalone'}
                      disabled={busy} onChange={event => {
                        const loan = loans.find(l => l.loanId === event.target.value);
                        setDraft({ ...draft, ...emptyDeclarations, loanId: loan?.loanId ?? '', lender: loan?.lender ?? '' });
                        invalidateReview();
                      }}>
                      <MenuItem value="standalone">Standalone payment</MenuItem>
                      {loans.map(l => <MenuItem key={l.loanId} value={l.loanId}>
                        {l.reference} · {l.lender} · {amd(l.remainingPrincipal)}
                      </MenuItem>)}
                    </TextField>}
                    <Typography>{linked ? `Remaining principal: ${amd(linked.remainingPrincipal)}. Only principal paid reduces it.`
                      : 'Standalone payment — does not reduce any opening loan.'}</Typography>
                  </>}
                  <TextField label="Lender" disabled={!!linked} value={draft.lender} slotProps={{ htmlInput: { maxLength: 200 } }}
                    onChange={(event) => updateFact('lender', event.target.value)} />
                  <TextField type="date" label="Business date" value={draft.businessOn}
                    slotProps={{ inputLabel: { shrink: true }, htmlInput: { min: selected?.openingOn } }}
                    onChange={(event) => updateFact('businessOn', event.target.value)} />
                  <TextField label="Total (AMD)" value={draft.amount} slotProps={{ htmlInput: { inputMode: 'numeric' } }}
                    onChange={(event) => updateFact('amount', event.target.value)} />
                  {draft.kind === 'receipt' && <Typography variant="body2">The full total is principal received. There are no paid portions.</Typography>}
                  {draft.kind === 'payment' && <>
                    <Typography variant="body2">Enter only documented positive portions that together equal the total. Leave a portion blank only if none was paid.</Typography>
                    <Stack direction={{ xs: 'column', sm: 'row' }} spacing={2}>
                      <TextField label="Principal paid (AMD)" value={draft.principalPaid} slotProps={{ htmlInput: { inputMode: 'numeric' } }}
                        onChange={(event) => updateFact('principalPaid', event.target.value)} />
                      <TextField label="Interest paid (AMD)" value={draft.interestPaid} slotProps={{ htmlInput: { inputMode: 'numeric' } }}
                        onChange={(event) => updateFact('interestPaid', event.target.value)} />
                    </Stack>
                  </>}
                  <FormControlLabel control={<Checkbox checked={draft.completed} onChange={(event) => updateDeclaration('completed', event.target.checked)} />}
                    label="I confirm the cash event already happened." />
                  <TextField select label="Already recorded elsewhere?" value={draft.overlap}
                    helperText="Check the underlying evidence, including supplier payment or Paid now. Stop if you cannot establish that this is a new record."
                    onChange={(event) => updateDeclaration('overlap', event.target.value)}>
                    <MenuItem value="new">No — I confirmed it was not recorded elsewhere</MenuItem>
                    <MenuItem value="overlap">Yes — it was already recorded</MenuItem>
                    <MenuItem value="unknown">I cannot establish that it is new</MenuItem>
                  </TextField>
                  <Button type="submit" variant="outlined" disabled={busy || !eligibleAccounts.length} sx={{ alignSelf: 'start' }}>Review loan event</Button>
                </Stack>
              )}
              {busy && <LoadingState label="Checking loan event result" />}
            </Stack>
          </DialogContent>
          <DialogActions><Button disabled={busy} onClick={close}>Close</Button></DialogActions>
        </Dialog>
      )}
      <Dialog open={needsReceipt && !!leave.pendingTo} onClose={leave.stay}>
        <DialogTitle>Leave before checking the loan event?</DialogTitle>
        <DialogContent>The original receipt is held only in this signed-in user’s Cash & Bank workspace. Leaving discards it.</DialogContent>
        <DialogActions>
          <Button onClick={leave.leave}>Leave anyway</Button>
          <Button onClick={leave.stay}>Stay and check</Button>
        </DialogActions>
      </Dialog>
    </>
  );
}

function LeaveRejectedRetry({ onReturn }: { onReturn: () => void }) {
  const [verified, setVerified] = useState(false);
  return (
    <Stack spacing={1}>
      <Typography variant="body2">Verify the event against the underlying records before leaving. Returning to a blank entry discards this receipt key and does not save anything.</Typography>
      <FormControlLabel control={<Checkbox checked={verified} onChange={(event) => setVerified(event.target.checked)} />}
        label="I verified the event’s status against the underlying records." />
      <Button variant="outlined" disabled={!verified} onClick={onReturn}>Return to blank entry</Button>
    </Stack>
  );
}

function LoanFacts({ facts }: { facts: {
  loanId?: string;
  kind: LoanKind; lender: string; businessOn: string; amount: string;
  principalPaid?: string | null; interestPaid?: string | null;
} }) {
  return (
    <Stack spacing={0.75}>
      <Typography>{facts.kind === 'receipt' ? 'Loan principal received' : 'Loan payment made'}</Typography>
      <Typography>Lender: {facts.lender}</Typography>
      {facts.kind === 'payment' && syntheticOpening() && <Typography>{facts.loanId ? 'Linked opening loan' : 'Standalone payment'}</Typography>}
      <Typography>Business date: {facts.businessOn}</Typography>
      <Typography>{facts.kind === 'receipt' ? 'Total principal received' : 'Total paid'}: {amd(facts.amount)}</Typography>
      {facts.principalPaid && <Typography>Principal paid: {amd(facts.principalPaid)}</Typography>}
      {facts.interestPaid && <Typography>Interest paid: {amd(facts.interestPaid)}</Typography>}
    </Stack>
  );
}
