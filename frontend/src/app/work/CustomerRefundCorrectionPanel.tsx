import { useEffect, useRef, useState } from 'react';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Dialog from '@mui/material/Dialog';
import DialogActions from '@mui/material/DialogActions';
import DialogContent from '@mui/material/DialogContent';
import DialogTitle from '@mui/material/DialogTitle';
import Typography from '@mui/material/Typography';
import { ApiRequestError, fieldError, type CurrentUser } from '../api/client';
import { accountsClient, type Account, type AccountsClient } from '../finance/accountClient';
import type { CustomerRefundOwnerKind } from '../finance/customerRefundClient';
import {
  canCorrectCustomerRefund,
  customerRefundCorrectionClient,
  type CustomerRefundCorrectionClient,
  type CustomerRefundCorrectionEntry,
  type CustomerRefundCorrectionList,
  type CustomerRefundCorrectionResult,
} from '../finance/customerRefundCorrectionClient';
import {
  checkCustomerRefundCorrectionLabel,
  classifyCustomerRefundCorrectionFailure,
  correctCustomerRefundLabel,
  customerRefundCorrectionChangedMessage,
  customerRefundCorrectionConfirmMessage,
  customerRefundCorrectionDeclaration,
  customerRefundCorrectionDraftMessage,
  customerRefundCorrectionLockedMessage,
  customerRefundCorrectionNotConfirmedMessage,
  customerRefundCorrectionReasonMessage,
  customerRefundCorrectionUncheckedMessage,
  customerRefundCorrectionUnreadableMessage,
  refreshCustomerRefundCorrectionLabel,
  reusedCustomerRefundCorrectionMessage,
  uncertainCustomerRefundCorrectionMessage,
} from '../finance/customerRefundCorrectionRecovery';
import { isWholeAmd } from '../purchasing/decimalText';
import { formatStoredDecimal } from '../../shared/money/formatStoredDecimal';
import { tokens } from '../../theme/tokens';
import { amountPaidBackLabel, amountStillToRefundLabel } from './cancellationDecisionRecovery';

const datePattern = /^\d{4}-\d{2}-\d{2}$/;

const sectionSx = { mb: 1, p: 1, border: 1, borderColor: 'divider', borderRadius: 1 } as const;

const fieldSx = {
  boxSizing: 'border-box',
  width: '100%',
  minHeight: tokens.size.control,
  font: 'inherit',
  fontSize: tokens.size.body,
  px: 0.75,
  border: 1,
  borderColor: 'divider',
  borderRadius: 1,
  bgcolor: 'background.paper',
  color: 'text.primary',
} as const;

type Action = 'void' | 'replace';

type HeldCorrection = {
  refundId: string;
  targetRefundId: string | null;
  targetCorrectionId: string | null;
  action: Action;
  accountId: string | null;
  amount: string | null;
  businessOn: string | null;
  reason: string;
};

export function CustomerRefundCorrectionPanel({
  user,
  ownerKind,
  ownerId,
  projectChild = false,
  client = customerRefundCorrectionClient,
  accounts = accountsClient,
  onDirtyChange,
  onUnresolved,
  onCorrected,
}: {
  user: CurrentUser;
  ownerKind: CustomerRefundOwnerKind;
  ownerId: string;
  projectChild?: boolean;
  client?: CustomerRefundCorrectionClient;
  accounts?: AccountsClient;
  onDirtyChange?: (dirty: boolean) => void;
  onUnresolved?: (unresolved: boolean) => void;
  onCorrected?: () => void;
}) {
  const allowed = !projectChild && canCorrectCustomerRefund(user);
  const key = useRef(crypto.randomUUID());
  const held = useRef<HeldCorrection | null>(null);
  const inflight = useRef(false);
  const [list, setList] = useState<CustomerRefundCorrectionList | null>(null);
  const [ready, setReady] = useState(false);
  const [hidden, setHidden] = useState(false);
  const [selectedId, setSelectedId] = useState<string | null>(null);
  const [pendingId, setPendingId] = useState<string | null>(null);
  const [funding, setFunding] = useState<Account[]>([]);
  const [action, setAction] = useState<Action | ''>('');
  const [accountId, setAccountId] = useState('');
  const [amount, setAmount] = useState('');
  const [businessOn, setBusinessOn] = useState('');
  const [reason, setReason] = useState('');
  const [confirmed, setConfirmed] = useState(false);
  const [submitting, setSubmitting] = useState(false);
  const [uncertain, setUncertain] = useState(false);
  const [figuresStale, setFiguresStale] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [accountNote, setAccountNote] = useState<string | null>(null);
  const locked = submitting || uncertain;
  const draftDirty = action !== '' || accountId !== '' || amount.trim() !== '' || businessOn !== '' || reason.trim() !== '' || confirmed;
  const selected = list?.entries.find((entry) => entry.refundId === selectedId) ?? null;

  useEffect(() => {
    if (!allowed || held.current) {
      return undefined;
    }
    let live = true;
    void client.read(ownerKind, ownerId).then(
      (loaded) => {
        if (!live) {
          return;
        }
        setList(loaded);
        setHidden(false);
        setReady(true);
      },
      () => {
        if (!live) {
          return;
        }
        setHidden(true);
        setReady(true);
      },
    );
    return () => {
      live = false;
    };
  }, [allowed, client, ownerId, ownerKind]);

  useEffect(() => {
    if (!allowed || action !== 'replace') {
      return undefined;
    }
    let live = true;
    void accounts.list('', 100).then(
      (page) => {
        if (!live) {
          return;
        }
        setFunding(page.accounts.filter((account) => account.currency === 'AMD' && (account.kind === 'cash' || account.kind === 'bank')));
      },
      (caught: unknown) => {
        if (!live) {
          return;
        }
        if (!(caught instanceof ApiRequestError) || caught.status !== 403) {
          setAccountNote('Accounts could not be loaded.');
        }
      },
    );
    return () => {
      live = false;
    };
  }, [accounts, action, allowed]);

  useEffect(() => {
    onDirtyChange?.(!locked && !figuresStale && draftDirty);
    return () => onDirtyChange?.(false);
  }, [draftDirty, figuresStale, locked, onDirtyChange]);

  useEffect(() => {
    onUnresolved?.(uncertain || submitting);
    return () => onUnresolved?.(false);
  }, [onUnresolved, submitting, uncertain]);

  function clearDraft() {
    setAction('');
    setAccountId('');
    setAmount('');
    setBusinessOn('');
    setReason('');
    setConfirmed(false);
  }

  function showChanged(loaded: CustomerRefundCorrectionList) {
    const still = loaded.entries.find((entry) => entry.refundId === selectedId && !entry.voided);
    held.current = null;
    key.current = crypto.randomUUID();
    setList(loaded);
    setSelectedId(still?.refundId ?? null);
    clearDraft();
    setUncertain(false);
    setFiguresStale(false);
    setError(customerRefundCorrectionChangedMessage);
  }

  async function finishRecorded() {
    held.current = null;
    key.current = crypto.randomUUID();
    setUncertain(false);
    clearDraft();
    setSelectedId(null);
    try {
      setList(await client.read(ownerKind, ownerId));
      setFiguresStale(false);
      setError(null);
      onCorrected?.();
    } catch {
      setList(null);
      setFiguresStale(true);
      setError(customerRefundCorrectionUnreadableMessage);
    }
  }

  async function refreshFigures() {
    if (inflight.current) {
      return;
    }
    inflight.current = true;
    setSubmitting(true);
    setError(null);
    try {
      setList(await client.read(ownerKind, ownerId));
      setFiguresStale(false);
      onCorrected?.();
    } catch {
      setList(null);
      setFiguresStale(true);
      setError(customerRefundCorrectionUnreadableMessage);
    } finally {
      inflight.current = false;
      setSubmitting(false);
    }
  }

  function choose(entry: CustomerRefundCorrectionEntry) {
    if (locked || entry.voided || entry.refundId === selectedId) {
      return;
    }
    if (draftDirty) {
      setPendingId(entry.refundId);
      return;
    }
    setSelectedId(entry.refundId);
    clearDraft();
    setError(null);
  }

  function edit(apply: () => void) {
    if (locked) {
      return;
    }
    apply();
    setConfirmed(false);
  }

  async function submit() {
    if (inflight.current || uncertain || figuresStale || !selected || selected.voided) {
      return;
    }
    const trimmedReason = reason.trim();
    if (action !== 'void' && action !== 'replace') {
      setError(customerRefundCorrectionDraftMessage);
      return;
    }
    if (action === 'replace' && (accountId === '' || !isWholeAmd(amount, false) || !datePattern.test(businessOn))) {
      setError(customerRefundCorrectionDraftMessage);
      return;
    }
    if (trimmedReason.length < 1 || trimmedReason.length > 500) {
      setError(customerRefundCorrectionReasonMessage);
      return;
    }
    if (!confirmed) {
      setError(customerRefundCorrectionConfirmMessage);
      return;
    }
    const oneTarget = (selected.targetRefundId === null) !== (selected.targetCorrectionId === null);
    if (!oneTarget) {
      setError(customerRefundCorrectionChangedMessage);
      return;
    }
    inflight.current = true;
    setSubmitting(true);
    setError(null);
    try {
      let latest: CustomerRefundCorrectionList;
      try {
        latest = await client.read(ownerKind, ownerId);
      } catch {
        setError(customerRefundCorrectionUncheckedMessage);
        return;
      }
      const current = latest.entries.find((entry) => entry.refundId === selected.refundId);
      if (!current || current.voided || current.targetRefundId !== selected.targetRefundId || current.targetCorrectionId !== selected.targetCorrectionId) {
        showChanged(latest);
        return;
      }
      const request: HeldCorrection = {
        refundId: current.refundId,
        targetRefundId: current.targetRefundId,
        targetCorrectionId: current.targetCorrectionId,
        action,
        accountId: action === 'replace' ? accountId : null,
        amount: action === 'replace' ? amount.trim() : null,
        businessOn: action === 'replace' ? businessOn : null,
        reason: trimmedReason,
      };
      held.current = request;
      const recorded = await client.correct({
        idempotencyKey: key.current,
        action: request.action,
        reason: request.reason,
        correctionDeclared: true,
        ...(request.targetRefundId ? { targetRefundId: request.targetRefundId } : { targetCorrectionId: request.targetCorrectionId ?? undefined }),
        ...(request.action === 'replace' ? { accountId: request.accountId ?? undefined, amount: request.amount ?? undefined, businessOn: request.businessOn ?? undefined } : {}),
      });
      if (!matchesHeld(recorded, request)) {
        setUncertain(true);
        setError(customerRefundCorrectionNotConfirmedMessage);
        return;
      }
      await finishRecorded();
    } catch (caught) {
      if (staleTarget(caught)) {
        try {
          showChanged(await client.read(ownerKind, ownerId));
        } catch {
          setError(customerRefundCorrectionChangedMessage);
        }
        return;
      }
      const kind = classifyCustomerRefundCorrectionFailure(caught);
      if (kind === 'uncertain' || kind === 'reused') {
        setUncertain(true);
        setError(kind === 'reused' ? reusedCustomerRefundCorrectionMessage : uncertainCustomerRefundCorrectionMessage);
        return;
      }
      held.current = null;
      key.current = crypto.randomUUID();
      setUncertain(false);
      setError(fieldError(caught, 'amount')
        ?? fieldError(caught, 'accountId')
        ?? fieldError(caught, 'businessOn')
        ?? fieldError(caught, 'reason')
        ?? fieldError(caught, 'correctionDeclared')
        ?? fieldError(caught, 'action')
        ?? 'This correction could not be recorded.');
    } finally {
      inflight.current = false;
      setSubmitting(false);
    }
  }

  async function check() {
    const pending = held.current;
    if (inflight.current || !pending || figuresStale) {
      return;
    }
    inflight.current = true;
    setSubmitting(true);
    setError(null);
    try {
      const found = await client.resolve(key.current);
      if (!matchesHeld(found, pending)) {
        setUncertain(true);
        setError(customerRefundCorrectionNotConfirmedMessage);
        return;
      }
      await finishRecorded();
    } catch (caught) {
      if (caught instanceof ApiRequestError && caught.status === 403) {
        setUncertain(true);
        setError(customerRefundCorrectionNotConfirmedMessage);
        return;
      }
      setUncertain(true);
      setError(caught instanceof ApiRequestError && caught.status === 404
        ? customerRefundCorrectionNotConfirmedMessage
        : uncertainCustomerRefundCorrectionMessage);
    } finally {
      inflight.current = false;
      setSubmitting(false);
    }
  }

  if (!allowed || hidden || !ready || figuresStale) {
    if (!allowed || hidden || !ready) {
      return null;
    }
    return (
      <Box component="section" aria-label={correctCustomerRefundLabel} sx={sectionSx}>
        <Typography component="h2" sx={{ fontSize: tokens.size.body, fontWeight: 700, m: 0 }}>{correctCustomerRefundLabel}</Typography>
        {error ? <Typography role="status" sx={{ mt: 0.75, fontSize: tokens.size.body }}>{error}</Typography> : null}
        <Button variant="outlined" disabled={submitting} sx={{ mt: 1 }} onClick={() => void refreshFigures()}>{refreshCustomerRefundCorrectionLabel}</Button>
      </Box>
    );
  }

  if (!list || list.entries.length === 0) {
    return null;
  }

  return (
    <Box component="section" aria-label={correctCustomerRefundLabel} sx={sectionSx}>
      <Typography component="h2" sx={{ fontSize: tokens.size.body, fontWeight: 700, m: 0 }}>{correctCustomerRefundLabel}</Typography>
      <Figure label="Amount authorized for refund" amount={list.authorizedAmount} />
      <Figure label={amountPaidBackLabel} amount={list.paidAmount} />
      <Figure label={amountStillToRefundLabel} amount={list.remainingAmount} />
      <Box sx={{ display: 'flex', flexDirection: 'column', gap: 0.5, mt: 1 }}>
        {list.entries.map((entry) => entry.voided ? (
          <Typography key={entry.refundId} sx={{ fontSize: tokens.size.body }}>Voided payout</Typography>
        ) : (
          <Box component="label" key={entry.refundId} sx={{ fontSize: tokens.size.body }}>
            <input
              type="radio"
              name={`customer-refund-correction-${ownerId}`}
              checked={selectedId === entry.refundId}
              disabled={locked}
              onChange={() => choose(entry)}
            />
            {` ${entryLabel(entry)}`}
          </Box>
        ))}
      </Box>
      {uncertain ? <Typography role="status" sx={{ mt: 0.75, fontSize: tokens.size.body }}>{customerRefundCorrectionLockedMessage}</Typography> : null}
      {selected && !selected.voided ? (
        <>
          <Box component="label" sx={{ fontSize: tokens.size.body, mt: 1 }}>
            <input type="radio" name={`customer-refund-correction-action-${ownerId}`} checked={action === 'void'} disabled={locked} onChange={() => edit(() => { setAction('void'); setAccountId(''); setAmount(''); setBusinessOn(''); })} />
            {' '}Void this incorrect record
          </Box>
          <Box component="label" sx={{ fontSize: tokens.size.body }}>
            <input type="radio" name={`customer-refund-correction-action-${ownerId}`} checked={action === 'replace'} disabled={locked} onChange={() => edit(() => setAction('replace'))} />
            {' '}Replace the account, amount, and date
          </Box>
          {action === 'replace' ? (
            <>
              <Box component="label" sx={{ display: 'flex', flexDirection: 'column', gap: 0.5, mt: 1, fontSize: tokens.size.body }}>
                Account
                <Box component="select" aria-label="Replacement account" value={accountId} disabled={locked} onChange={(event) => edit(() => setAccountId(event.target.value))} sx={fieldSx}>
                  <option value="">Choose an account</option>
                  {funding.map((account) => <option key={account.id} value={account.id}>{`${account.name} (${account.kind})`}</option>)}
                </Box>
              </Box>
              <Box component="label" sx={{ display: 'flex', flexDirection: 'column', gap: 0.5, mt: 1, fontSize: tokens.size.body }}>
                Amount (AMD)
                <Box component="input" aria-label="Replacement amount" inputMode="numeric" value={amount} disabled={locked} onChange={(event) => edit(() => setAmount(event.target.value))} sx={fieldSx} />
              </Box>
              <Box component="label" sx={{ display: 'flex', flexDirection: 'column', gap: 0.5, mt: 1, fontSize: tokens.size.body }}>
                Business date
                <Box component="input" type="date" aria-label="Replacement date" value={businessOn} disabled={locked} onChange={(event) => edit(() => setBusinessOn(event.target.value))} sx={fieldSx} />
              </Box>
              {accountNote ? <Typography role="status" sx={{ mt: 0.75, fontSize: tokens.size.body }}>{accountNote}</Typography> : null}
            </>
          ) : null}
          <Box component="label" sx={{ display: 'flex', flexDirection: 'column', gap: 0.5, mt: 1, fontSize: tokens.size.body }}>
            Reason
            <Box component="input" aria-label="Correction reason" maxLength={500} value={reason} disabled={locked} onChange={(event) => edit(() => setReason(event.target.value))} sx={fieldSx} />
          </Box>
          <Box component="label" sx={{ mt: 1, fontSize: tokens.size.body }}>
            <input type="checkbox" checked={confirmed} disabled={locked} onChange={(event) => setConfirmed(event.target.checked)} />
            {` ${customerRefundCorrectionDeclaration}`}
          </Box>
        </>
      ) : null}
      {error ? <Typography role={uncertain ? 'status' : 'alert'} sx={{ mt: 0.75, fontSize: tokens.size.body }}>{error}</Typography> : null}
      {selected && !selected.voided ? (
        <Button variant="contained" disabled={submitting || uncertain} sx={{ mt: 1 }} onClick={() => void submit()}>{correctCustomerRefundLabel}</Button>
      ) : null}
      {uncertain ? <Button variant="outlined" disabled={submitting} sx={{ mt: 1, ml: selected ? 1 : 0 }} onClick={() => void check()}>{checkCustomerRefundCorrectionLabel}</Button> : null}
      <Dialog open={pendingId !== null} onClose={() => setPendingId(null)}>
        <DialogTitle>You have unsaved changes</DialogTitle>
        <DialogContent>
          <Typography sx={{ fontSize: tokens.size.body }}>Stay with this payout, or leave it and discard the correction draft.</Typography>
        </DialogContent>
        <DialogActions>
          <Button onClick={() => setPendingId(null)}>Stay</Button>
          <Button onClick={() => {
            setSelectedId(pendingId);
            setPendingId(null);
            clearDraft();
            setError(null);
          }}
          >Leave</Button>
        </DialogActions>
      </Dialog>
    </Box>
  );
}

function Figure({ label, amount }: { label: string; amount: string }) {
  return <Typography sx={{ mt: 0.5, fontSize: tokens.size.body }}>{`${label}: ${formatStoredDecimal(amount)} AMD`}</Typography>;
}

function entryLabel(entry: CustomerRefundCorrectionEntry): string {
  return `${entry.accountName ?? 'Account'}, ${formatStoredDecimal(entry.amount ?? '')} AMD, ${entry.businessOn ?? ''}`;
}

function matchesHeld(found: CustomerRefundCorrectionResult, pending: HeldCorrection): boolean {
  return found.refundId === pending.refundId
    && found.action === pending.action
    && found.targetRefundId === pending.targetRefundId
    && found.targetCorrectionId === pending.targetCorrectionId
    && found.reason === pending.reason
    && found.declaration === customerRefundCorrectionDeclaration
    && (pending.action === 'void'
      || (found.accountId === pending.accountId && found.amount === pending.amount && found.businessOn === pending.businessOn));
}

function staleTarget(error: unknown): boolean {
  return fieldError(error, 'targetRefundId') !== null || fieldError(error, 'targetCorrectionId') !== null;
}
