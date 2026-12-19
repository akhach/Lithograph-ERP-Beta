import { useCallback, useContext, useEffect, useRef, useState } from 'react';
import { Alert, Box, Button, Checkbox, Dialog, DialogActions, DialogTitle, FormControlLabel, Paper, Stack, Typography } from '@mui/material';
import { ApiRequestError, failureMessage, fieldError } from '../api/client';
import { useLeaveGuard } from '../work/useLeaveGuard';
import { SyntheticNotice } from '../finance/financeProfile';
import { OpeningAccess } from './openingAccess';
import { blank, openingClient, prepare, type Intent, type Review, type Submission } from './openingClient';
import { OpeningSteps } from './OpeningSteps';
import { OpeningHistory, OpeningReview, Snapshot } from './OpeningReview';

const steps = ['Cash & bank', 'Customers', 'Suppliers', 'Employees', 'Loans', 'Review'];
const last = steps.length - 1;

async function readOpening() {
  try {
    return await openingClient.read();
  } catch (e) {
    // An unavailable profile and no draft are distinct 404s.
    if (e instanceof ApiRequestError && e.status === 404 && e.message === 'No opening draft.') return null;
    throw e;
  }
}

function Recovery({ request, original, retry, abandon }: {
  request: Submission; original: Review | null; retry: () => void; abandon: (latest: Review | null) => void;
}) {
  const { check } = useContext(OpeningAccess);
  const [latest, inspect] = useState<Review | null>();
  const [reading, wait] = useState(false);
  const [error, warn] = useState('');
  const [verified, verify] = useState(false);
  const base = request.expectedRevision;

  async function read() {
    wait(true); inspect(undefined); verify(false); warn('');
    try {
      const result = await readOpening();
      if ((result?.revision ?? 0) < base) {
        warn('The server returned an older state than the request. Check again before continuing.');
      } else inspect(result);
    } catch (e) {
      check(e); warn(failureMessage(e));
    } finally { wait(false); }
  }

  return <Stack spacing={2}>
    <Typography>Unresolved {request.path} · Based on revision {base}</Typography>
    <Stack direction="row" spacing={1}>
      <Button disabled={reading} onClick={() => void read()}>Inspect server review and history</Button>
      <Button variant="outlined" disabled={reading} onClick={() => {
        inspect(undefined); verify(false); retry();
      }}>Retry identical request</Button>
    </Stack>
    <details>
      <summary>Original submission</summary>
      {request.path === 'corrections'
        ? <Typography>{original?.positions.find(p => p.factId === request.factId)?.reference} · Replacement {request.amount} AMD · {request.reason}</Typography>
        : request.path === 'draft' ? <Snapshot draft={request.draft} /> : original && <Snapshot draft={original.draft} />}
    </details>
    {error && <Alert severity="error">{error}</Alert>}
    {latest !== undefined && <>
      {latest ? <>
        <Typography variant="h6">Read only · Server revision {latest.revision} · {latest.stage}</Typography>
        <OpeningReview readOnly review={latest} />
        <OpeningHistory review={latest} />
      </> : <Typography>No opening draft is currently visible.</Typography>}
      <Alert severity="warning">
        {(latest?.revision ?? 0) > base
          ? `History has changed. Check revision ${base + 1} and later changes.`
          : 'No newer revision is visible. The original request could still commit.'}
        {' '}History does not identify the request key. Neither a matching entry nor a rejected retry proves the outcome.
        Stopping recovery discards the local submission and its retry key, not any server changes. Do not re-enter unverified amounts.
      </Alert>
      <FormControlLabel control={<Checkbox checked={verified} onChange={e => verify(e.target.checked)} />}
        label="I checked the server state against the source records and choose to abandon this retry without assuming success or failure." />
      <Button color="warning" disabled={!verified} onClick={() => abandon(latest)}>Stop recovery and use inspected state</Button>
    </>}
  </Stack>;
}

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
    void readOpening().then(value => {
      if (active) show(value);
    }, e => {
      if (!active) return;
      check(e);
      warn(failureMessage(e));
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
        const rejection = retry && e instanceof ApiRequestError && [400, 409].includes(e.status)
          ? `Retry rejected: ${fieldError(e, 'opening') || failureMessage(e)} ` : '';
        warn(`${rejection}Save outcome unknown. Inspect the server records or retry only the identical request.`);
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
      <Typography variant="body2"><SyntheticNotice placement="beforeStage" />{editable ? 'Draft' : 'Confirmed'} · Revision {revision}
        {dirty && ' · Unsaved edits'}</Typography>
      <Box sx={{ flex: 1 }} />
      {!pending && <Button onClick={read} disabled={busy || (review === undefined && !error)}>Reload server review</Button>}
      {editable && review !== undefined && !pending && <Button variant="contained" disabled={!dirty} onClick={save}>Save draft</Button>}
    </Stack>
    {error && <Alert severity="error">{error}</Alert>}
    {busy && <Alert severity="info">Saving revision {revision}…</Alert>}
    {pending && !busy ? <Recovery request={pending} original={review ?? null} retry={() => void send(pending, true)}
      abandon={latest => {
        hold(undefined); show(latest); go(latest && latest.stage !== 'draft' ? last : 0);
        warn('Recovery stopped. The original outcome remains unverified. Check for duplicate entries before saving.');
      }} /> : review === undefined ? !error && <Typography>Reading opening…</Typography> :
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
