import { useEffect, useRef, useState } from 'react';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import { ApiRequestError, failureMessage, fieldError } from '../api/client';
import { formatStoredDecimal } from '../../shared/money/formatStoredDecimal';
import { tokens } from '../../theme/tokens';
import {
  cancellationDecisionClient,
  type CancellationDecisionClient,
  type CancellationDecisionPreview,
  type CancellationDecisionRecord,
  type CancellationDecisionRequest,
  type CancellationDecisionResult,
  type CancellationOwnerKind,
} from './cancellationDecisionClient';
import {
  amountPaidBackLabel,
  amountStillToRefundLabel,
  checkDecisionLabel,
  classifyDecisionFailure,
  confirmDecisionLabel,
  currentDebtUnreadMessage,
  decisionDebt,
  decisionDoesNotPayMessage,
  decisionLockedMessage,
  payoutFiguresUnreadableMessage,
  refreshPayoutFiguresLabel,
  decisionNotConfirmedMessage,
  figuresChangedMessage,
  previewDecisionLabel,
  retainChargeLabel,
  reusedDecisionMessage,
  savedDecisionUnreadMessage,
  uncertainDecisionMessage,
  workRemainsCancelledMessage,
} from './cancellationDecisionRecovery';

const chargePattern = /^(?:0|[1-9]\d{0,11})$/;

const sectionSx = { mb: 1, p: 1, border: 1, borderColor: 'divider', borderRadius: 1 } as const;

export function CancellationDecisionPanel({
  ownerKind,
  ownerId,
  client = cancellationDecisionClient,
  onUnresolved,
  onDecided,
  summaryVersion = 0,
}: {
  ownerKind: CancellationOwnerKind;
  ownerId: string;
  client?: CancellationDecisionClient;
  onUnresolved?: (unresolved: boolean) => void;
  onDecided?: () => void;
  summaryVersion?: number;
}) {
  const [record, setRecord] = useState<CancellationDecisionRecord | null>(null);
  const [ready, setReady] = useState(false);
  const [hidden, setHidden] = useState(false);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [charge, setCharge] = useState('');
  const [preview, setPreview] = useState<CancellationDecisionPreview | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [debtNote, setDebtNote] = useState<string | null>(null);
  const [closed, setClosed] = useState(false);
  const [submitting, setSubmitting] = useState(false);
  const [uncertain, setUncertain] = useState(false);
  const [checking, setChecking] = useState(false);
  const [figuresStale, setFiguresStale] = useState(false);
  const inflight = useRef(false);
  const key = useRef(crypto.randomUUID());
  const pending = useRef<CancellationDecisionRequest | null>(null);
  const recordRef = useRef<CancellationDecisionRecord | null>(null);
  const previewMatches = preview !== null && preview.retainedAmount === charge && preview.ownerId === ownerId;
  const frozen = submitting || uncertain || checking;

  useEffect(() => {
    let live = true;
    void client.read(ownerKind, ownerId).then(
      (saved) => {
        if (!live) {
          return;
        }
        setRecord(saved);
        setReady(true);
      },
      (caught: unknown) => {
        if (!live) {
          return;
        }
        if (caught instanceof ApiRequestError && caught.status === 404) {
          setReady(true);
          return;
        }
        if (caught instanceof ApiRequestError && caught.status === 403) {
          setHidden(true);
          return;
        }
        setLoadError(savedDecisionUnreadMessage);
        setReady(true);
      },
    );
    return () => {
      live = false;
    };
  }, [client, ownerId, ownerKind]);

  useEffect(() => {
    recordRef.current = record;
  }, [record]);

  useEffect(() => {
    if (summaryVersion === 0 || !recordRef.current || pending.current) {
      return undefined;
    }
    let live = true;
    void client.read(ownerKind, ownerId).then(
      (saved) => {
        if (!live || pending.current) {
          return;
        }
        setRecord(saved);
        setFiguresStale(false);
        setDebtNote(null);
        setError(null);
      },
      () => undefined,
    );
    return () => {
      live = false;
    };
  }, [client, ownerId, ownerKind, summaryVersion]);

  function showSaved(saved: CancellationDecisionRecord, note: string | null = null) {
    pending.current = null;
    key.current = crypto.randomUUID();
    setRecord(saved);
    setPreview(null);
    setUncertain(false);
    setError(null);
    setDebtNote(note);
    setFiguresStale(false);
    onUnresolved?.(false);
    onDecided?.();
  }

  function showRecordedWithoutPayoutFigures(found: CancellationDecisionResult) {
    pending.current = null;
    setRecord({
      decisionId: found.decisionId,
      ownerKind: found.ownerKind,
      ownerId: found.ownerId,
      retainedAmount: found.retainedAmount,
      receivableBefore: found.receivableBefore,
      allocatedBefore: found.allocatedAmount,
      refundDue: found.refundDue,
      paidAmount: '',
      remainingAmount: '',
      currentRemaining: '',
      notPaid: '',
    });
    setPreview(null);
    setUncertain(false);
    setError(null);
    setDebtNote(currentDebtUnreadMessage);
    setFiguresStale(true);
    onUnresolved?.(false);
    onDecided?.();
  }

  async function refreshPayoutFigures() {
    if (checking) {
      return;
    }
    setChecking(true);
    setError(null);
    try {
      showSaved(await client.read(ownerKind, ownerId));
    } catch (caught) {
      if (!(caught instanceof ApiRequestError) || caught.status !== 403) {
        setError(payoutFiguresUnreadableMessage);
      }
    } finally {
      setChecking(false);
    }
  }

  async function refreshSaved() {
    const saved = await client.read(ownerKind, ownerId);
    showSaved(saved);
  }

  async function previewCharge() {
    if (frozen || !chargePattern.test(charge)) {
      setError('Enter a whole AMD amount from zero through the current receivable.');
      return;
    }
    setError(null);
    try {
      const plan = await client.preview({ ownerKind, ownerId, retainedAmount: charge });
      if (plan.ownerId !== ownerId || plan.retainedAmount !== charge) {
        setPreview(null);
        setError(figuresChangedMessage);
        return;
      }
      setPreview(plan);
    } catch (caught) {
      setPreview(null);
      setError(fieldError(caught, 'retainedAmount') ?? fieldError(caught, 'ownerId') ?? failureMessage(caught));
    }
  }

  async function confirm() {
    if (inflight.current || checking || uncertain || !previewMatches || !preview) {
      return;
    }
    const body: CancellationDecisionRequest = {
      ownerKind,
      ownerId,
      retainedAmount: charge,
      confirmation: preview.confirmation,
    };
    inflight.current = true;
    pending.current = body;
    onUnresolved?.(true);
    setSubmitting(true);
    setError(null);
    try {
      await client.decide({ ...body, idempotencyKey: key.current });
      try {
        await refreshSaved();
      } catch {
        setUncertain(true);
        onUnresolved?.(true);
        setError(savedDecisionUnreadMessage);
      }
    } catch (caught) {
      const kind = classifyDecisionFailure(caught);
      if (kind === 'uncertain' || kind === 'reused') {
        setUncertain(true);
        onUnresolved?.(true);
        setError(kind === 'reused' ? reusedDecisionMessage : uncertainDecisionMessage);
        return;
      }
      const ownerMessage = fieldError(caught, 'ownerId');
      if (ownerMessage === 'This cancellation treatment is already decided.') {
        try {
          await refreshSaved();
        } catch {
          pending.current = null;
          setUncertain(false);
          setClosed(true);
          onUnresolved?.(false);
          setError(ownerMessage);
        }
        return;
      }
      pending.current = null;
      key.current = crypto.randomUUID();
      setPreview(null);
      setUncertain(false);
      onUnresolved?.(false);
      if (caught instanceof ApiRequestError && caught.status === 409) {
        setError(figuresChangedMessage);
        return;
      }
      setError(fieldError(caught, 'confirmation') ?? ownerMessage ?? fieldError(caught, 'retainedAmount') ?? failureMessage(caught));
    } finally {
      inflight.current = false;
      setSubmitting(false);
    }
  }

  async function check() {
    if (checking || !pending.current) {
      return;
    }
    setChecking(true);
    setError(null);
    try {
      const found = await client.resolve(key.current);
      if (found.ownerId !== ownerId) {
        setUncertain(true);
        onUnresolved?.(true);
        setError(decisionNotConfirmedMessage);
        return;
      }
      try {
        const saved = await client.read(ownerKind, ownerId);
        showSaved(saved);
      } catch {
        showRecordedWithoutPayoutFigures(found);
      }
    } catch (caught) {
      if (caught instanceof ApiRequestError && caught.status === 404) {
        try {
          const saved = await client.read(ownerKind, ownerId);
          showSaved(saved);
          return;
        } catch (readError) {
          if (!(readError instanceof ApiRequestError) || readError.status !== 404) {
            setError(decisionNotConfirmedMessage);
            return;
          }
        }
      }
      setUncertain(true);
      onUnresolved?.(true);
      setError(decisionNotConfirmedMessage);
    } finally {
      setChecking(false);
    }
  }

  if (hidden) {
    return null;
  }
  if (closed && !record) {
    return (
      <Box component="section" aria-label="Cancellation decision" sx={sectionSx}>
        <Typography component="h2" sx={{ fontSize: tokens.size.body, fontWeight: 700, m: 0 }}>Cancellation decision</Typography>
        <Typography role="alert" sx={{ mt: 1, fontSize: tokens.size.body }}>{error}</Typography>
      </Box>
    );
  }
  if (!ready && !record) {
    return <Typography sx={{ mb: 1, fontSize: tokens.size.body }}>Loading the cancellation decision</Typography>;
  }
  if (loadError && !record) {
    return (
      <Box component="section" aria-label="Cancellation decision" sx={sectionSx}>
        <Typography component="h2" sx={{ fontSize: tokens.size.body, fontWeight: 700, m: 0 }}>Cancellation decision</Typography>
        <Typography role="alert" sx={{ mt: 1, fontSize: tokens.size.body }}>{loadError}</Typography>
      </Box>
    );
  }
  if (record) {
    return (
      <Box component="section" aria-label="Cancellation decision" sx={sectionSx}>
        <Typography component="h2" sx={{ fontSize: tokens.size.body, fontWeight: 700, m: 0 }}>Cancellation decision</Typography>
        <Figure label="Cancellation charge retained" amount={record.retainedAmount} />
        <Figure label="Original receivable" amount={record.receivableBefore} />
        <Figure label="Amount allocated at the decision" amount={record.allocatedBefore} />
        <Figure label="Remaining customer debt at the decision" amount={decisionDebt(record.retainedAmount, record.allocatedBefore)} />
        {record.refundDue !== '0' ? <Figure label="Amount authorized for refund" amount={record.refundDue} /> : null}
        {record.refundDue !== '0' && record.paidAmount !== '' ? <Figure label={amountPaidBackLabel} amount={record.paidAmount} /> : null}
        {record.refundDue !== '0' && record.remainingAmount !== '' ? <Figure label={amountStillToRefundLabel} amount={record.remainingAmount} /> : null}
        {record.currentRemaining === '' ? (
          <Typography sx={{ mt: 0.5, fontSize: tokens.size.body }}>{debtNote ?? currentDebtUnreadMessage}</Typography>
        ) : (
          <Figure label="Current customer debt" amount={record.currentRemaining} />
        )}
        {record.notPaid ? <Typography sx={{ mt: 0.75, fontSize: tokens.size.body }}>{record.notPaid}</Typography> : null}
        <Typography sx={{ fontSize: tokens.size.body }}>{workRemainsCancelledMessage}</Typography>
        {figuresStale ? <Typography role="status" sx={{ mt: 0.75, fontSize: tokens.size.body }}>{payoutFiguresUnreadableMessage}</Typography> : null}
        {figuresStale ? <Button variant="outlined" disabled={checking} sx={{ mt: 0.75 }} onClick={() => void refreshPayoutFigures()}>{refreshPayoutFiguresLabel}</Button> : null}
        {error ? <Typography role="alert" sx={{ mt: 0.75, fontSize: tokens.size.body }}>{error}</Typography> : null}
      </Box>
    );
  }

  return (
    <Box component="section" aria-label="Cancellation decision" sx={sectionSx}>
      <Typography component="h2" sx={{ fontSize: tokens.size.body, fontWeight: 700, m: 0 }}>Cancellation decision</Typography>
      <TextField
        fullWidth
        margin="dense"
        label={retainChargeLabel}
        value={charge}
        disabled={frozen}
        onChange={(event) => {
          setCharge(event.target.value);
          setError(null);
        }}
        slotProps={{ htmlInput: { inputMode: 'numeric' } }}
      />
      <Box sx={{ display: 'flex', flexWrap: 'wrap', gap: 1, mt: 1 }}>
        <Button variant="outlined" disabled={frozen || !chargePattern.test(charge)} onClick={() => void previewCharge()}>{previewDecisionLabel}</Button>
        <Button variant="contained" disabled={frozen || !previewMatches} onClick={() => void confirm()}>{confirmDecisionLabel}</Button>
        {uncertain ? <Button variant="outlined" disabled={checking} onClick={() => void check()}>{checkDecisionLabel}</Button> : null}
      </Box>
      {previewMatches && preview ? <PreviewFigures preview={preview} /> : null}
      {uncertain ? <Typography role="status" sx={{ mt: 0.75, fontSize: tokens.size.body }}>{decisionLockedMessage}</Typography> : null}
      {error ? <Typography role="alert" sx={{ mt: 0.75, fontSize: tokens.size.body }}>{error}</Typography> : null}
    </Box>
  );
}

function PreviewFigures({ preview }: { preview: CancellationDecisionPreview }) {
  return (
    <Box aria-label="Cancellation decision preview" sx={{ mt: 1 }}>
      <Figure label="Original receivable" amount={preview.receivableBefore} />
      <Figure label="Amount allocated" amount={preview.allocatedAmount} />
      <Figure label="Charge retained" amount={preview.retainedAmount} />
      <Figure label="Remaining customer debt" amount={decisionDebt(preview.retainedAmount, preview.allocatedAmount)} />
      <Figure label="Amount committed to refund" amount={preview.refundDue} />
      <Typography sx={{ mt: 0.75, fontSize: tokens.size.body }}>{decisionDoesNotPayMessage}</Typography>
      <Typography sx={{ fontSize: tokens.size.body }}>{preview.noMovement}</Typography>
      {preview.refundDue !== '0' ? <Typography sx={{ fontSize: tokens.size.body }}>{preview.notCredit}</Typography> : null}
    </Box>
  );
}

function Figure({ label, amount }: { label: string; amount: string }) {
  return (
    <Typography sx={{ mt: 0.5, fontSize: tokens.size.body }}>
      {`${label}: ${formatStoredDecimal(amount)} AMD`}
    </Typography>
  );
}
