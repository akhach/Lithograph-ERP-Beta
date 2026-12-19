import { useLayoutEffect, useRef, useState } from 'react';
import { Alert, Button, Dialog, DialogActions, DialogContent, DialogTitle, Paper, Stack, Typography } from '@mui/material';
import { ApiRequestError, failureMessage, fieldError } from '../api/client';
import { useLeaveGuard } from '../work/useLeaveGuard';
import { SyntheticNotice } from './financeProfile';
import { AdvanceSummary, BrowseAdvances, RecordAdvanceForm } from './SalaryAdvanceForms';
import { amd, applyPurpose, recordPurpose, type AdvanceIntent, type FreshSelection, type Selection } from './salaryAdvanceReview';
import { salaryAdvanceClient, type ApplicationReceipt, type RecordingReceipt } from './salaryAdvanceClient';

export type AdvanceMode = 'record' | 'browse';
type Receipt = { kind: 'record'; value: RecordingReceipt } | { kind: 'apply'; value: ApplicationReceipt };
type State =
  | { kind: 'form'; fresh?: FreshSelection }
  | { kind: 'stale'; previous: Selection; amount: string }
  | { kind: 'pending'; intent: AdvanceIntent; retry: boolean }
  | { kind: 'restricted' }
  | { kind: 'confirmed'; receipt: Receipt; period?: { month: string; net: string } };
const client = salaryAdvanceClient;
const denied = (e: unknown) => e instanceof ApiRequestError && (e.status === 401 || e.status === 403);

export function SalaryAdvancePanel({ mode, writable, originalKey, rememberKey, close }: {
  mode: AdvanceMode; writable: boolean; originalKey: string | null; rememberKey: (k: string | null) => void; close: () => void;
}) {
  const [state, setState] = useState<State>(() => originalKey ? { kind: 'restricted' } : { kind: 'form' });
  const [message, setMessage] = useState('');
  const [busy, setBusy] = useState(false);
  const lock = useRef(false);
  const active = useRef(false);
  useLayoutEffect(() => { active.current = true; return () => { active.current = false; }; }, []);
  const guard = useLeaveGuard(!!originalKey && state.kind !== 'confirmed');
  function restrict() {
    setState({ kind: 'restricted' }); setMessage('');
  }
  async function run(action: () => Promise<void>) {
    if (lock.current) return;
    lock.current = true; setBusy(true); setMessage('');
    try { await action(); } catch (error) {
      if (active.current) {
        if (denied(error)) restrict();
        else setMessage(failureMessage(error));
      }
    } finally { lock.current = false; if (active.current) setBusy(false); }
  }
  // Read just the two previously selected pages. If a row moved or became ineligible,
  // no other row on that page is selected in its place.
  async function reread(previous: Selection, amount: string) {
    setState({ kind: 'stale', previous, amount });
    const [advances, periods] = await Promise.allSettled([client.advances(previous.advancePage), client.eligible(previous.advance.employeeId, previous.periodPage)]);
    if (!active.current) return;
    if ([advances, periods].some((r) => r.status === 'rejected' && denied(r.reason))) { restrict(); return; }
    if (advances.status === 'rejected' || periods.status === 'rejected') {
      setMessage('The application was not posted. Reread both balances before reviewing again.');
      return;
    }
    setState({ kind: 'form', fresh: { advances: advances.value, periods: periods.value, previous, amount } });
    setMessage('The reviewed balances changed. Review both current balances again. If a selection is no longer listed, find it again before applying.');
  }
  async function accept(receipt: Receipt) {
    setState({ kind: 'confirmed', receipt });
    if (receipt.kind === 'apply') {
      try {
        const { net, month } = await client.period(receipt.value.application.periodId);
        if (active.current) setState({ kind: 'confirmed', receipt, period: { net, month } });
      } catch (error) {
        if (!active.current) return;
        if (denied(error)) restrict();
        else setMessage('Application confirmed. The salary period could not be refreshed. Refresh by read only.');
      }
    }
  }
  async function post(intent: AdvanceIntent) {
    if (!writable || !active.current) return;
    rememberKey(intent.body.idempotencyKey);
    setState({ kind: 'pending', intent, retry: false });
    let receipt: Receipt;
    try {
      receipt = intent.kind === 'record' ? { kind: 'record', value: await client.record(intent.body) }
        : { kind: 'apply', value: await client.apply(intent.selection.advance.advanceId, intent.body) };
    } catch (error) {
      if (!active.current) return;
      if (denied(error) || (error instanceof ApiRequestError && error.status === 422)) restrict();
      else if (intent.kind === 'apply' && error instanceof ApiRequestError && error.status === 409 && error.code === 'CONCURRENCY_CONFLICT') {
        rememberKey(null);
        await reread(intent.selection, intent.body.amount);
      } else if (error instanceof ApiRequestError && error.status === 400) {
        rememberKey(null); setState({ kind: 'form' });
        const reason = ['amount', 'periodId', 'businessOn', 'accountId'].map((f) => fieldError(error, f)).find(Boolean);
        setMessage(`Nothing was recorded. ${reason ?? 'The server rejected this entry.'} Select and review the inputs again.`);
      } else setMessage('The result is uncertain. Check the original receipt before retrying.');
      return;
    }
    if (active.current) await accept(receipt);
  }
  async function recover() {
    if (!originalKey || !writable) return;
    if (state.kind === 'pending') setState({ ...state, retry: false });
    let receipt: Receipt;
    try {
      receipt = mode === 'record' ? { kind: 'record', value: await client.recoverRecording(originalKey) }
        : { kind: 'apply', value: await client.recoverApplication(originalKey) };
    } catch (error) {
      if (!active.current) return;
      if (denied(error)) restrict();
      else if (state.kind === 'confirmed') setMessage('The receipt is confirmed, but the latest balances could not be refreshed. Retry the read only.');
      else if (error instanceof ApiRequestError && error.status === 404) {
        if (state.kind === 'pending') setState({ ...state, retry: true });
        setMessage(state.kind === 'pending' ? 'No receipt found. Check again or retry the identical request.' : 'No receipt found. Only another read is possible.');
      } else setMessage('The receipt could not be checked. Try the read again.');
      return;
    }
    if (active.current) await accept(receipt);
  }
  const formProps = { client, busy, run, submit: (intent: AdvanceIntent) => void run(() => post(intent)) };
  const restricted = state.kind === 'restricted' || (mode === 'record' && !writable);
  return <Stack spacing={2} sx={{ p: 3, maxWidth: 960, mx: 'auto' }}>
    <Typography variant="body2">Salary periods<SyntheticNotice placement="afterTitle" /></Typography>
    <Typography component="h1" variant="h5">{mode === 'record' ? 'Record an advance already paid' : 'Salary advances and applications'}</Typography>
    {message && <Alert severity="warning">{message}</Alert>}
    <Paper component="section" variant="outlined" sx={{ p: 2 }}>
      {restricted ? <Alert severity="warning">Access to this request is unavailable. {originalKey && 'Only a read-only receipt check is possible once authorized.'}</Alert>
        : state.kind === 'form' ? mode === 'record' ? <RecordAdvanceForm {...formProps} />
          : <BrowseAdvances {...formProps} writable={writable} fresh={state.fresh} />
        : state.kind === 'stale' ? <Button disabled={busy} onClick={() => void run(() => reread(state.previous, state.amount))}>Reread both balances</Button>
        : state.kind === 'pending' ? <Typography>Do not start another entry until the original receipt is checked.</Typography>
        : state.kind === 'confirmed' && <Stack spacing={1}>
          {state.receipt.kind === 'record' ? <>
            <Alert severity="success">Advance recording confirmed</Alert>
            <AdvanceSummary advance={state.receipt.value.advance} />
            <Typography>Funding account reference: {state.receipt.value.accountId}</Typography>
            <Typography>Outgoing movement reference: {state.receipt.value.movementId}</Typography>
            <Typography>{recordPurpose}</Typography>
          </> : <>
            <Alert severity="success">Advance application confirmed · {amd(state.receipt.value.application.amount)}</Alert>
            <Typography>Advance reference: {state.receipt.value.application.advanceId}</Typography>
            <Typography>Application reference: {state.receipt.value.application.applicationId}</Typography>
            <Typography>Period reference: {state.receipt.value.application.periodId}</Typography>
            {state.period && <Typography>Salary month: {state.period.month} · Originally approved: {amd(state.period.net)}</Typography>}
            <Typography>Unapplied: {amd(state.receipt.value.unapplied)} · Remaining salary due: {amd(state.receipt.value.remainingDue)}</Typography>
            <Typography>{applyPurpose}</Typography>
          </>}
        </Stack>}
    </Paper>
    <Stack direction="row" spacing={1}>
      {originalKey && <Button disabled={busy || !writable} onClick={() => void run(recover)}>
        {state.kind === 'confirmed' ? 'Refresh confirmed receipt' : 'Check original receipt'}
      </Button>}
      {state.kind === 'pending' && state.retry && writable && <Button disabled={busy} onClick={() => void run(() => post(state.intent))}>Retry identical request</Button>}
      {(!originalKey || state.kind === 'confirmed') && <Button disabled={busy} onClick={close}>Back to salary periods</Button>}
    </Stack>
    <Dialog open={!!guard.pendingTo} onClose={guard.stay}>
      <DialogTitle>Leave before checking the result?</DialogTitle>
      <DialogContent>The original request is held in this page only.</DialogContent>
      <DialogActions><Button onClick={guard.leave}>Leave anyway</Button><Button onClick={guard.stay}>Stay and check</Button></DialogActions>
    </Dialog>
  </Stack>;
}
