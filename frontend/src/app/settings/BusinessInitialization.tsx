import { useCallback, useContext, useEffect, useRef, useState } from 'react';
import { Alert, Box, Button, Dialog, DialogActions, DialogTitle, Paper, Stack, Typography } from '@mui/material';
import { ApiRequestError, failureMessage, fieldError } from '../api/client';
import { useLeaveGuard } from '../work/useLeaveGuard';
import { OpeningAccess } from './openingAccess';
import { blank, openingClient, prepare, type Intent, type Review, type Submission } from './openingClient';
import { OpeningSteps } from './OpeningSteps';
import { OpeningHistory, OpeningReview } from './OpeningReview';

const steps = ['Cash & bank', 'Customers', 'Suppliers', 'Employees', 'Loans', 'Review'];
const last = steps.length - 1;

export function BusinessInitialization({ permissions }: { permissions: string[] }) {
  const [denied, deny] = useState(false);
  const check = useCallback((e: unknown) => {
    if (e instanceof ApiRequestError && (e.status === 401 || e.status === 403)) deny(true);
  }, []);
  if (denied) return <Alert severity="error">Access lost. Protected information cleared. Verify any pending save before continuing.</Alert>;
  return <OpeningAccess.Provider value={{ check, permissions }}><Workspace /></OpeningAccess.Provider>;
}

function Workspace() {
  const { check } = useContext(OpeningAccess);
  const [review, setReview] = useState<Review | null>();
  const [draft, setDraft] = useState(blank);
  const [step, go] = useState(0);
  const [dirty, mark] = useState(false);
  const [correcting, correct] = useState(false);
  const [pending, hold] = useState<Submission>();
  const [busy, wait] = useState(false);
  const [error, warn] = useState('');
  const [reload, refresh] = useState(0);
  const lock = useRef(false);
  const leave = useLeaveGuard(dirty || correcting || busy || !!pending);
  const editable = !review || review.stage === 'draft';
  const revision = review?.revision ?? 0;

  function show(value: Review | null) {
    setReview(value);
    setDraft(value ? { ...value.draft, employees: value.draft.employees ?? [], loans: value.draft.loans ?? [] } : blank);
    mark(value?.stage === 'draft' && (!value.draft.employees || !value.draft.loans));
    correct(false);
    if (value && value.stage !== 'draft') go(last);
  }

  useEffect(() => {
    let active = true;
    void openingClient.read().then(value => {
      if (active) show(value);
    }, e => {
      if (!active) return;
      check(e);
      // Testing unavailable and no draft are distinct 404s.
      if (e instanceof ApiRequestError && e.status === 404 && e.message === 'No opening draft.') show(null);
      else warn(failureMessage(e));
    });
    return () => { active = false; };
  }, [reload, check]);

  function read() {
    if ((dirty || correcting) && !window.confirm('Discard unsaved changes and read the latest revision?')) return;
    setReview(undefined); warn(''); refresh(n => n + 1);
  }

  async function send(request: Submission, retry = false) {
    if (lock.current || (pending && !retry)) return;
    lock.current = true;
    wait(true); warn(''); hold(request);
    try {
      const result = await openingClient.post(request);
      if (!(result?.revision > request.expectedRevision) || !result.draft || !result.history) throw new Error();
      show(result);
      hold(undefined);
    } catch (e) {
      check(e);
      // There is no opening receipt GET. Even a rejection on retry does not disprove the original save.
      if (!retry && e instanceof ApiRequestError && [400, 409].includes(e.status)) {
        hold(undefined);
        warn(fieldError(e, 'opening') || Object.values(e.errors ?? {}).flat().join(' ') || failureMessage(e));
      } else {
        warn('Save outcome unknown. Do not start another submission. Retry only the identical request; the server returns the latest review.');
      }
    } finally {
      wait(false); lock.current = false;
    }
  }
  function submit(intent: Intent) {
    if (!pending && !lock.current) void send({ ...intent, expectedRevision: revision, idempotencyKey: crypto.randomUUID() });
  }
  function save() {
    try { submit({ path: 'draft', draft: prepare(draft) }); }
    catch (e) { if (e instanceof Error) warn(e.message); }
  }

  return <Stack spacing={2} sx={{ mt: 2, maxWidth: 1220, mx: 'auto', pb: 4 }}>
    <Stack direction="row" sx={{ gap: 1, alignItems: 'center', flexWrap: 'wrap' }}>
      <Typography component="h2" variant="h6">Business initialization</Typography>
      <Typography variant="body2">Synthetic testing only · {editable ? 'Draft' : 'Confirmed'} · Revision {revision}
        {dirty && ' · Unsaved edits'}</Typography>
      <Box sx={{ flex: 1 }} />
      {!pending && <Button onClick={read} disabled={busy || (review === undefined && !error)}>Reload server review</Button>}
      {editable && review !== undefined && !pending && <Button variant="contained" disabled={!dirty} onClick={save}>Save draft</Button>}
    </Stack>
    {error && <Alert severity="error">{error}</Alert>}
    {pending && !busy && <Button variant="contained" onClick={() => void send(pending, true)}>Retry identical request</Button>}
    {busy && <Alert severity="info">Saving revision {revision}…</Alert>}
    {review === undefined ? !error && <Typography>Reading opening…</Typography> :
      <Stack spacing={2} inert={!!pending || busy}>
        {editable && <>
          <Stack direction="row" sx={{ flexWrap: 'wrap', gap: 1 }}>
            {steps.map((name, i) => <Button key={name} variant={i === step ? 'contained' : 'outlined'}
              aria-current={i === step ? 'step' : undefined} onClick={() => go(i)}>{i + 1}. {name}</Button>)}
          </Stack>
          {step !== last && <Paper variant="outlined" sx={{ p: 2 }}>
            <Stack spacing={2}>
              <Typography variant="body2">Use unique references throughout. Historical dates must precede {draft.startingOn || 'the starting date'}. Amounts are in whole AMD.</Typography>
              <OpeningSteps step={step} draft={draft} edit={patch => {
                setDraft({ ...draft, ...patch }); mark(true); warn('');
              }} />
            </Stack>
          </Paper>}
        </>}
        {step === last && (dirty || !review ?
          <Alert severity="info">Save your draft to calculate and review opening totals.</Alert> :
          <OpeningReview key={revision} review={review} submit={submit} changed={correct} />)}
        {editable && <Stack direction="row" sx={{ justifyContent: 'space-between' }}>
          <Button disabled={!step} onClick={() => go(step - 1)}>Back</Button>
          {step < last && <Button variant="contained" onClick={() => go(step + 1)}>Next: {steps[step + 1]}</Button>}
        </Stack>}
        {review && <OpeningHistory review={review} />}
      </Stack>}
    <Dialog open={!!leave.pendingTo} onClose={leave.stay}>
      <DialogTitle>{pending ? 'Resolve the save before leaving' : 'Discard unfinished edits?'}</DialogTitle>
      <DialogActions>
        {!pending && <Button onClick={leave.leave}>Discard and leave</Button>}
        <Button onClick={leave.stay}>Stay</Button>
      </DialogActions>
    </Dialog>
  </Stack>;
}
