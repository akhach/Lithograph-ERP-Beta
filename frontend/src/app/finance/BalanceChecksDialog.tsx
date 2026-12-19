import { useLayoutEffect, useRef, useState, type FormEvent } from 'react';
import {
  Alert, Button, Dialog, DialogActions, DialogContent, DialogTitle, Divider, Stack, TextField, Typography,
} from '@mui/material';
import { formatStoredDecimal } from '../../shared/money/formatStoredDecimal';
import { LoadingState } from '../../shared/states/AsyncStates';
import { SyntheticNotice } from './financeProfile';
import { ApiRequestError, failureMessage, fieldError } from '../api/client';
import type { Account } from './accountClient';
import {
  balanceCheckClient as client, balanceCheckPageSize, type BalanceCheckDetail, type BalanceCheckHold,
  type BalanceReview, type SaveBalanceCheck, type SavedBalanceCheck,
} from './balanceCheckClient';

const denied = (error: unknown) => error instanceof ApiRequestError && (error.status === 401 || error.status === 403);
const amd = (value: string) => value.startsWith('-')
  ? `−${formatStoredDecimal(value.slice(1))} AMD`
  : `${formatStoredDecimal(value)} AMD`;
const signedAmd = (value: string) => value === '0' || value.startsWith('-') ? amd(value) : `+${amd(value)}`;

export function BalanceChecksDialog({ account, canSave, hold, onHold, onDenied, onClose }: {
  account: Account;
  canSave: boolean;
  hold: BalanceCheckHold | undefined;
  onHold: (hold?: BalanceCheckHold) => void;
  onDenied: () => void;
  onClose: () => void;
}) {
  const [cutoff, setCutoff] = useState('');
  const [observed, setObserved] = useState('');
  const [review, setReview] = useState<BalanceReview | null>(null);
  const [tab, setTab] = useState<'preview' | 'list'>('preview');
  const [page, setPage] = useState(1);
  const [rows, setRows] = useState<SavedBalanceCheck[] | null>(null);
  const [selectedId, setSelectedId] = useState<string | null>(null);
  const [detail, setDetail] = useState<BalanceCheckDetail | null>(null);
  const [restricted, setRestricted] = useState(false);
  const [message, setMessage] = useState('');
  const [busy, setBusy] = useState<'read' | 'command' | null>(null);
  const inFlight = useRef(false);
  const active = useRef(false);
  const draftRevision = useRef(0);
  useLayoutEffect(() => {
    active.current = true;
    return () => { active.current = false; };
  }, []);

  const accountId = account.id;
  const observationLabel = account.kind === 'cash' ? 'Physical cash count' : 'Comparable bank statement balance';
  const confirmed = hold?.kind === 'confirmed' ? hold : undefined;
  const receiptId = confirmed?.id ?? selectedId;
  const original = restricted ? undefined : detail?.original ?? confirmed?.original;

  function invalidate() {
    draftRevision.current += 1;
    setReview(null);
    setMessage('');
  }

  function restrict() {
    onDenied();
    invalidate();
    setRestricted(true);
    setCutoff('');
    setObserved('');
    setRows(null);
    setDetail(null);
    setSelectedId(null);
    setTab('preview');
    setMessage('Balance-check access is unavailable. Any retained receipt address can only be checked by a read once authorized.');
  }

  async function run(kind: 'read' | 'command', action: () => Promise<void>) {
    if (!active.current || inFlight.current) return;
    inFlight.current = true;
    setBusy(kind);
    setMessage('');
    try {
      await action();
    } catch (error) {
      if (!active.current) return;
      if (denied(error)) restrict();
      else setMessage(failureMessage(error));
    } finally {
      inFlight.current = false;
      if (active.current) setBusy(null);
    }
  }

  async function preview(event: FormEvent) {
    event.preventDefault();
    if (hold || restricted || inFlight.current) return;
    invalidate();
    const input = observed.trim();
    const whole = account.kind === 'bank' ? /^(?:0|-?[1-9]\d*)$/ : /^(?:0|[1-9]\d*)$/;
    if (!cutoff || !whole.test(input)) {
      setMessage('Select a cutoff and enter a whole AMD amount without separators or decimals.');
      return;
    }
    const revision = draftRevision.current;
    await run('read', async () => {
      try {
        const result = await client.preview(accountId, { cutoff, observed: input });
        if (active.current && draftRevision.current === revision) setReview(result);
      } catch (error) {
        if (denied(error)) throw error;
        if (active.current && draftRevision.current === revision) {
          setMessage(fieldError(error, 'cutoff') ?? fieldError(error, 'observed') ?? failureMessage(error));
        }
      }
    });
  }

  function confirm(saved: SavedBalanceCheck) {
    onHold({ kind: 'confirmed', id: saved.id, original: saved });
    setRestricted(false);
    setRows(null);
    setDetail(null);
  }

  async function post(request: SaveBalanceCheck) {
    if (!canSave || restricted) return;
    onHold({ kind: 'pending', request, retry: false });
    setReview(null);
    try {
      const saved = await client.save(accountId, request);
      if (active.current) confirm(saved);
    } catch (error) {
      if (!active.current) return;
      if (denied(error)) throw error;
      if (error instanceof ApiRequestError && error.status === 409 && error.code === 'CONCURRENCY_CONFLICT') {
        onHold();
        setCutoff(request.cutoff);
        setObserved(request.observed);
        setMessage('Nothing was saved. The cutoff ledger balance changed. Preview again and explicitly save only after reviewing the new figures.');
      } else if (error instanceof ApiRequestError && error.status === 400) {
        onHold();
        setMessage(`Nothing was saved. ${fieldError(error, 'cutoff') ?? fieldError(error, 'observed') ?? failureMessage(error)} Preview again before saving.`);
      } else if (error instanceof ApiRequestError && error.status === 422) {
        onHold({ kind: 'receiptOnly', key: request.idempotencyKey });
        setMessage('This request key cannot be used to save. Check the original receipt by read only.');
      } else {
        setMessage('The save result is uncertain. Check the original receipt first.');
      }
    }
  }

  async function recover() {
    if (!canSave || !hold || hold.kind === 'confirmed') return;
    const key = hold.kind === 'pending' ? hold.request.idempotencyKey : hold.key;
    if (hold.kind === 'pending') onHold({ ...hold, retry: false });
    try {
      const saved = await client.recover(accountId, key);
      if (active.current) confirm(saved);
    } catch (error) {
      if (!active.current) return;
      if (denied(error)) throw error;
      if (error instanceof ApiRequestError && error.status === 404) {
        if (hold.kind === 'pending') {
          onHold({ ...hold, retry: true });
          setMessage('No receipt found. Check again or explicitly retry the identical save with its original key.');
        } else {
          setMessage('No receipt found. Only another read is possible for this request.');
        }
      } else setMessage('The receipt could not be checked. Try the read again.');
    }
  }

  async function list(next: number) {
    setTab('list');
    setPage(next);
    setRows(null);
    const result = await client.list(accountId, next);
    if (active.current) {
      setRows(result);
      setRestricted(false);
    }
  }

  async function readDetail(id: string) {
    setSelectedId(id);
    setDetail(null);
    try {
      const result = await client.detail(accountId, id);
      if (!active.current) return;
      setDetail(result);
      setRestricted(false);
      if (confirmed) onHold({ ...confirmed, original: result.original });
    } catch (error) {
      if (!active.current) return;
      if (denied(error)) throw error;
      setMessage(confirmed
        ? 'The save is confirmed, but details could not be refreshed. Refresh by read only.'
        : 'The check could not be loaded. Try reading it again.');
    }
  }

  function backToChecks() {
    setDetail(null);
    setSelectedId(null);
    if (!confirmed) {
      setMessage('');
      return;
    }
    onHold();
    setCutoff('');
    setObserved('');
    invalidate();
    void run('read', () => list(1));
  }

  return (
    <Dialog open onClose={busy === 'command' ? undefined : onClose} fullWidth maxWidth="sm" aria-labelledby="balance-checks-title">
      <DialogTitle id="balance-checks-title">Balance checks · {account.name}</DialogTitle>
      <DialogContent dividers>
        <Stack spacing={2}>
          <Typography variant="body2"><SyntheticNotice />Saving a check records an observation; it does not post a movement or adjust the ledger.</Typography>
          {message && <Alert severity="warning">{message}</Alert>}
          {receiptId ? (
            <>
              {confirmed && original && <Alert severity="success">Balance check saved</Alert>}
              {original && <SavedFacts check={original} observationLabel={observationLabel} />}
              {detail && !restricted && <LaterFacts comparison={detail.laterComparison} />}
              <Stack direction="row" spacing={1}>
                <Button disabled={!!busy} onClick={() => void run('read', () => readDetail(receiptId))}>Refresh check details</Button>
                {!restricted && <Button disabled={!!busy} onClick={backToChecks}>Back to checks</Button>}
              </Stack>
            </>
          ) : hold ? (
            <>
              <Typography>{hold.kind === 'pending'
                ? 'The original save is held for this account. Check its receipt before trying again.'
                : 'Only a read-only receipt check is possible for this request. The receipt endpoint requires save access as well as both view grants.'}</Typography>
              <Stack direction="row" spacing={1} useFlexGap sx={{ flexWrap: 'wrap' }}>
                <Button disabled={!!busy || !canSave} onClick={() => void run('command', recover)}>Check original receipt</Button>
                {hold.kind === 'pending' && hold.retry && canSave && !restricted &&
                  <Button variant="outlined" disabled={!!busy} onClick={() => void run('command', () => post(hold.request))}>Retry identical save</Button>}
              </Stack>
            </>
          ) : restricted ? (
            <Button disabled={!!busy} onClick={() => void run('read', () => list(1))}>Recheck balance-check access</Button>
          ) : (
            <>
              <Stack direction="row" spacing={1}>
                <Button variant={tab === 'preview' ? 'contained' : 'outlined'} disabled={!!busy} onClick={() => { setTab('preview'); setMessage(''); }}>Preview a check</Button>
                <Button variant={tab === 'list' ? 'contained' : 'outlined'} disabled={!!busy} onClick={() => void run('read', () => list(1))}>Saved checks</Button>
              </Stack>
              {tab === 'preview' ? (
                <>
                  <Stack component="form" spacing={2} onSubmit={preview}>
                    <TextField type="date" label="Business-date cutoff (inclusive)" required value={cutoff}
                      slotProps={{ inputLabel: { shrink: true }, htmlInput: { min: account.openingOn } }}
                      onChange={(event) => { invalidate(); setCutoff(event.target.value); }} />
                    <TextField label={`${observationLabel} (AMD)`} required value={observed}
                      helperText={account.kind === 'bank' ? 'Use a statement balance as of the selected cutoff.' : 'Enter the count as of the selected cutoff.'}
                      onChange={(event) => { invalidate(); setObserved(event.target.value); }} />
                    <Button type="submit" variant="outlined" disabled={!!busy} sx={{ alignSelf: 'start' }}>Preview balance check</Button>
                  </Stack>
                  {review && <>
                    <Divider />
                    <Typography component="h3" variant="h6">Preview · Not saved</Typography>
                    <Typography>Cutoff (inclusive): {review.cutoff}</Typography>
                    <Typography>{observationLabel}: {amd(review.observed)}</Typography>
                    <Typography>Ledger balance at cutoff: {amd(review.reviewedLedger)}</Typography>
                    <Typography>Difference (observed minus recorded): {signedAmd(review.difference)}</Typography>
                    {canSave
                      ? <Button variant="contained" disabled={!!busy} sx={{ alignSelf: 'start' }}
                          onClick={() => void run('command', () => post({
                            cutoff: review.cutoff, observed: review.observed, reviewedLedger: review.reviewedLedger,
                            reviewToken: review.reviewToken, idempotencyKey: crypto.randomUUID(),
                          }))}>Save reviewed check</Button>
                      : <Typography variant="body2">You can preview and read checks, but cannot save them.</Typography>}
                  </>}
                </>
              ) : (
                <>
                  <Typography component="h3" variant="h6">Saved checks · Page {page}</Typography>
                  <Typography variant="body2">Newest saved first. Pages can shift if a new check is saved.</Typography>
                  {rows?.length === 0 && <Typography>No saved checks on this page.</Typography>}
                  {rows?.map((row) => <Stack key={row.id} direction="row" spacing={1} sx={{ alignItems: 'center', justifyContent: 'space-between' }}>
                    <Typography variant="body2">{row.cutoff} · {signedAmd(row.difference)} · Saved {row.recordedAt}</Typography>
                    <Button disabled={!!busy} onClick={() => void run('read', () => readDetail(row.id))}
                      aria-label={`Open check for ${row.cutoff}, saved ${row.recordedAt}`}>Open check</Button>
                  </Stack>)}
                  <Stack direction="row" spacing={1}>
                    {page > 1 && <Button disabled={!!busy} onClick={() => void run('read', () => list(page - 1))}>Previous</Button>}
                    {rows?.length === balanceCheckPageSize && <Button disabled={!!busy} onClick={() => void run('read', () => list(page + 1))}>Next</Button>}
                    {!busy && !rows && <Button onClick={() => void run('read', () => list(page))}>Retry list</Button>}
                  </Stack>
                </>
              )}
            </>
          )}
          {busy && <LoadingState label={busy === 'command' ? 'Checking save result' : 'Loading balance-check information'} />}
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose} disabled={busy === 'command'}>Close balance checks</Button>
      </DialogActions>
    </Dialog>
  );
}

function SavedFacts({ check, observationLabel }: { check: SavedBalanceCheck; observationLabel: string }) {
  return <Stack spacing={0.5}>
    <Typography component="h3" variant="h6">Original saved check</Typography>
    <Typography>Original cutoff (inclusive): {check.cutoff}</Typography>
    <Typography>Original observation ({observationLabel}): {amd(check.observed)}</Typography>
    <Typography>Originally reviewed ledger balance: {amd(check.reviewedLedger)}</Typography>
    <Typography>Original difference (observed minus recorded): {signedAmd(check.difference)}</Typography>
    <Typography>Saved by (user reference): {check.actorUserId}</Typography>
    <Typography>Saved at: {check.recordedAt}</Typography>
  </Stack>;
}

function LaterFacts({ comparison }: { comparison: BalanceCheckDetail['laterComparison'] }) {
  return <Stack spacing={0.5}>
    <Divider />
    <Typography component="h3" variant="h6">Later ledger comparison</Typography>
    <Typography>Later ledger balance at the original cutoff: {amd(comparison.ledger)}</Typography>
    <Typography>Difference from original observation: {signedAmd(comparison.differenceFromOriginalObservation)}</Typography>
    <Typography>Comparison calculated at: {comparison.comparedAt}</Typography>
    <Typography variant="body2">This reuses the original observation. It is not a new count, an adjustment, or proof that a discrepancy was resolved.</Typography>
  </Stack>;
}
