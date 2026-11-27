import { useEffect, useRef, useState } from 'react';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Typography from '@mui/material/Typography';
import { ApiRequestError, fieldError, type CurrentUser } from '../api/client';
import { accountsClient, type Account, type AccountsClient } from '../finance/accountClient';
import {
  canRecordCustomerRefund,
  customerRefundClient,
  type CustomerRefundClient,
  type CustomerRefundFacts,
  type CustomerRefundOwnerKind,
  type CustomerRefundRequest,
  type CustomerRefundResult,
} from '../finance/customerRefundClient';
import {
  checkCustomerRefundLabel,
  classifyCustomerRefundFailure,
  customerRefundDraftMessage,
  customerRefundFiguresChangedMessage,
  customerRefundFiguresUnreadableMessage,
  customerRefundLockedMessage,
  customerRefundMeaning,
  customerRefundNotConfirmedMessage,
  refreshCustomerRefundFiguresLabel,
  recordCustomerRefundLabel,
  reusedCustomerRefundMessage,
  uncertainCustomerRefundMessage,
} from '../finance/customerRefundRecovery';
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

type HeldPayout = CustomerRefundRequest & { ownerId: string };

export function CustomerRefundPanel({
  user,
  ownerKind,
  ownerId,
  projectChild = false,
  client = customerRefundClient,
  accounts = accountsClient,
  onDirtyChange,
  onUnresolved,
  onRecorded,
}: {
  user: CurrentUser;
  ownerKind: CustomerRefundOwnerKind;
  ownerId: string;
  projectChild?: boolean;
  client?: CustomerRefundClient;
  accounts?: AccountsClient;
  onDirtyChange?: (dirty: boolean) => void;
  onUnresolved?: (unresolved: boolean) => void;
  onRecorded?: () => void;
}) {
  const allowed = !projectChild && canRecordCustomerRefund(user);
  const key = useRef(crypto.randomUUID());
  const held = useRef<HeldPayout | null>(null);
  const inflight = useRef(false);
  const [facts, setFacts] = useState<CustomerRefundFacts | null>(null);
  const [ready, setReady] = useState(false);
  const [hidden, setHidden] = useState(false);
  const [funding, setFunding] = useState<Account[]>([]);
  const [accountId, setAccountId] = useState('');
  const [amount, setAmount] = useState('');
  const [businessOn, setBusinessOn] = useState('');
  const [submitting, setSubmitting] = useState(false);
  const [uncertain, setUncertain] = useState(false);
  const [figuresStale, setFiguresStale] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [accountNote, setAccountNote] = useState<string | null>(null);
  const locked = submitting || uncertain || figuresStale;
  const draftDirty = accountId !== '' || amount.trim() !== '' || businessOn !== '';
  const open = facts !== null && positive(facts.authorizedAmount) && positive(facts.remainingAmount) && !figuresStale;

  useEffect(() => {
    if (!allowed) {
      return undefined;
    }
    let live = true;
    void client.read(ownerKind, ownerId).then(
      (loaded) => {
        if (!live) {
          return;
        }
        setFacts(loaded);
        setReady(true);
      },
      (caught: unknown) => {
        if (!live) {
          return;
        }
        if (caught instanceof ApiRequestError && (caught.status === 403 || caught.status === 404)) {
          setHidden(true);
          return;
        }
        setHidden(true);
      },
    );
    return () => {
      live = false;
    };
  }, [allowed, client, ownerId, ownerKind]);

  useEffect(() => {
    if (!allowed || !open) {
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
  }, [accounts, allowed, open]);

  useEffect(() => {
    onDirtyChange?.(!locked && draftDirty);
    return () => onDirtyChange?.(false);
  }, [draftDirty, locked, onDirtyChange]);

  useEffect(() => {
    onUnresolved?.(uncertain || submitting);
    return () => onUnresolved?.(false);
  }, [onUnresolved, submitting, uncertain]);

  function showRecorded(result: CustomerRefundResult) {
    held.current = null;
    key.current = crypto.randomUUID();
    setUncertain(false);
    setError(null);
    setFacts({
      decisionId: result.decisionId,
      authorizedAmount: result.authorizedAmount,
      paidAmount: result.paidAmount,
      remainingAmount: result.remainingAmount,
      currency: result.currency,
    });
    setAccountId('');
    setAmount('');
    setBusinessOn('');
    onRecorded?.();
  }

  async function refreshFigures() {
    if (inflight.current) {
      return;
    }
    inflight.current = true;
    setSubmitting(true);
    setError(null);
    try {
      setFacts(await client.read(ownerKind, ownerId));
      setFiguresStale(false);
      onRecorded?.();
    } catch (caught) {
      if (!(caught instanceof ApiRequestError) || caught.status !== 403) {
        setFiguresStale(true);
        setError(customerRefundFiguresUnreadableMessage);
      }
    } finally {
      inflight.current = false;
      setSubmitting(false);
    }
  }

  async function finishRecorded(result: CustomerRefundResult) {
    showRecorded(result);
    try {
      setFacts(await client.read(ownerKind, ownerId));
      setFiguresStale(false);
    } catch (caught) {
      if (!(caught instanceof ApiRequestError) || caught.status !== 403) {
        setFiguresStale(true);
        setError(customerRefundFiguresUnreadableMessage);
      }
    }
  }

  async function submit() {
    if (inflight.current || uncertain || figuresStale || !facts || !positive(facts.remainingAmount)) {
      return;
    }
    const request = { accountId, amount: amount.trim(), businessOn };
    if (request.accountId === '' || !isWholeAmd(request.amount, false) || !datePattern.test(request.businessOn)) {
      setError(customerRefundDraftMessage);
      return;
    }
    inflight.current = true;
    setSubmitting(true);
    setError(null);
    try {
      let latest: CustomerRefundFacts;
      try {
        latest = await client.read(ownerKind, ownerId);
      } catch {
        setError('The payout figures could not be checked. The refund was not sent.');
        return;
      }
      if (!sameFacts(latest, facts)) {
        setFacts(latest);
        setError(customerRefundFiguresChangedMessage);
        return;
      }
      const body: HeldPayout = { ownerId, decisionId: latest.decisionId, ...request };
      held.current = body;
      const recorded = await client.record({
        idempotencyKey: key.current,
        decisionId: body.decisionId,
        accountId: body.accountId,
        amount: body.amount,
        businessOn: body.businessOn,
      });
      if (!matchesHeld(recorded, body)) {
        setUncertain(true);
        setError(customerRefundNotConfirmedMessage);
        return;
      }
      await finishRecorded(recorded);
    } catch (caught) {
      const kind = classifyCustomerRefundFailure(caught);
      if (kind === 'uncertain' || kind === 'reused') {
        setUncertain(true);
        setError(kind === 'reused' ? reusedCustomerRefundMessage : uncertainCustomerRefundMessage);
        return;
      }
      held.current = null;
      key.current = crypto.randomUUID();
      setUncertain(false);
      setError(fieldError(caught, 'amount')
        ?? fieldError(caught, 'accountId')
        ?? fieldError(caught, 'businessOn')
        ?? fieldError(caught, 'decisionId')
        ?? 'This refund could not be recorded.');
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
        setError(customerRefundNotConfirmedMessage);
        return;
      }
      await finishRecorded(found);
    } catch (caught) {
      if (caught instanceof ApiRequestError && caught.status === 403) {
        setUncertain(true);
        setError(customerRefundNotConfirmedMessage);
        return;
      }
      setUncertain(true);
      setError(caught instanceof ApiRequestError && caught.status === 404
        ? customerRefundNotConfirmedMessage
        : uncertainCustomerRefundMessage);
    } finally {
      inflight.current = false;
      setSubmitting(false);
    }
  }

  if (!allowed || hidden || !ready || !facts || !positive(facts.authorizedAmount)) {
    return null;
  }

  return (
    <Box component="section" aria-label={recordCustomerRefundLabel} sx={sectionSx}>
      <Typography component="h2" sx={{ fontSize: tokens.size.body, fontWeight: 700, m: 0 }}>{recordCustomerRefundLabel}</Typography>
      <Typography sx={{ mt: 0.75, fontSize: tokens.size.body }}>{customerRefundMeaning}</Typography>
      <Figure label="Amount authorized for refund" amount={facts.authorizedAmount} />
      <Figure label={amountPaidBackLabel} amount={facts.paidAmount} />
      <Figure label={amountStillToRefundLabel} amount={facts.remainingAmount} />
      {uncertain ? <Typography role="status" sx={{ mt: 0.75, fontSize: tokens.size.body }}>{customerRefundLockedMessage}</Typography> : null}
      {open ? (
        <>
          <Box component="label" sx={{ display: 'flex', flexDirection: 'column', gap: 0.5, mt: 1, fontSize: tokens.size.body }}>
            Account
            <Box component="select" aria-label="Account" value={accountId} disabled={locked} onChange={(event) => setAccountId(event.target.value)} sx={fieldSx}>
              <option value="">Choose an account</option>
              {funding.map((account) => <option key={account.id} value={account.id}>{`${account.name} (${account.kind})`}</option>)}
            </Box>
          </Box>
          <Box component="label" sx={{ display: 'flex', flexDirection: 'column', gap: 0.5, mt: 1, fontSize: tokens.size.body }}>
            Amount (AMD)
            <Box component="input" aria-label="Amount (AMD)" inputMode="numeric" value={amount} disabled={locked} onChange={(event) => setAmount(event.target.value)} sx={fieldSx} />
          </Box>
          <Box component="label" sx={{ display: 'flex', flexDirection: 'column', gap: 0.5, mt: 1, fontSize: tokens.size.body }}>
            Business date
            <Box component="input" type="date" aria-label="Business date" value={businessOn} disabled={locked} onChange={(event) => setBusinessOn(event.target.value)} sx={fieldSx} />
          </Box>
          {accountNote ? <Typography role="status" sx={{ mt: 0.75, fontSize: tokens.size.body }}>{accountNote}</Typography> : null}
        </>
      ) : null}
      {error ? <Typography role={figuresStale ? 'status' : 'alert'} sx={{ mt: 0.75, fontSize: tokens.size.body }}>{error}</Typography> : null}
      {open ? (
        <Button variant="contained" disabled={submitting || uncertain} sx={{ mt: 1 }} onClick={() => void submit()}>{recordCustomerRefundLabel}</Button>
      ) : null}
      {uncertain ? <Button variant="outlined" disabled={submitting} sx={{ mt: 1, ml: open ? 1 : 0 }} onClick={() => void check()}>{checkCustomerRefundLabel}</Button> : null}
      {figuresStale ? <Button variant="outlined" disabled={submitting} sx={{ mt: 1 }} onClick={() => void refreshFigures()}>{refreshCustomerRefundFiguresLabel}</Button> : null}
    </Box>
  );
}

function Figure({ label, amount }: { label: string; amount: string }) {
  return <Typography sx={{ mt: 0.5, fontSize: tokens.size.body }}>{`${label}: ${formatStoredDecimal(amount)} AMD`}</Typography>;
}

function positive(value: string): boolean {
  return /^(?:[1-9]\d*)$/.test(value);
}

function sameFacts(left: CustomerRefundFacts, right: CustomerRefundFacts): boolean {
  return left.decisionId === right.decisionId
    && left.authorizedAmount === right.authorizedAmount
    && left.paidAmount === right.paidAmount
    && left.remainingAmount === right.remainingAmount
    && left.currency === right.currency;
}

function matchesHeld(found: CustomerRefundResult, pending: HeldPayout): boolean {
  return found.decisionId === pending.decisionId
    && found.accountId === pending.accountId
    && found.amount === pending.amount
    && found.businessOn === pending.businessOn
    && found.currency === 'AMD';
}
