import { useEffect, useState } from 'react';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Dialog from '@mui/material/Dialog';
import DialogActions from '@mui/material/DialogActions';
import DialogContent from '@mui/material/DialogContent';
import DialogTitle from '@mui/material/DialogTitle';
import Typography from '@mui/material/Typography';
import { ApiRequestError, failureMessage } from '../api/client';
import type { Account } from '../finance/accountClient';
import { formatStoredDecimal } from '../../shared/money/formatStoredDecimal';
import { tokens } from '../../theme/tokens';
import type { PurchaseClient, SupplierPaymentResult } from './purchaseClient';
import {
  checkSupplierPaymentLabel,
  classifySupplierPaymentFailure,
  paymentRecordedRefreshMessage,
  recordSupplierPaymentLabel,
  refreshPurchaseDetailsLabel,
  reusedSupplierPaymentMessage,
  supplierPaymentCheckpoint,
  supplierPaymentDeniedMessage,
  supplierPaymentLockedMessage,
  supplierPaymentMeaning,
  supplierPaymentNotRecordedMessage,
  supplierPaymentRefreshLockedMessage,
  supplierPaymentUnconfirmedMessage,
  uncertainSupplierPaymentMessage,
} from './supplierPaymentRecovery';

type HeldPayment = {
  key: string;
  purchaseId: string;
  accountId: string;
  amount: string;
  businessOn: string;
  recorded: boolean;
};

type Payable = {
  id: string;
  supplierName: string;
  payable: { amount: string };
  appliedAmount: string;
  remainingAmount: string;
};

export function SupplierPaymentSection<T extends Payable>({
  client,
  detail,
  independent = false,
  canPay,
  accounts,
  onDirtyChange,
  onHoldChange,
  onPaid,
}: {
  client: Pick<PurchaseClient, 'recordSupplierPayment' | 'resolveSupplierPayment'> & { get: (id: string) => Promise<T> };
  detail: T;
  independent?: boolean;
  canPay: boolean;
  accounts: Account[];
  onDirtyChange: (dirty: boolean) => void;
  onHoldChange?: (message: string | null) => void;
  onPaid: (detail: T) => void;
}) {
  const [accountId, setAccountId] = useState('');
  const [amount, setAmount] = useState('');
  const [businessOn, setBusinessOn] = useState('');
  const [submitting, setSubmitting] = useState(false);
  const [held, setHeld] = useState<HeldPayment | null>(null);
  const [error, setError] = useState<string | null>(null);
  const locked = submitting || held !== null;
  const funding = accounts.filter((account) => account.currency === 'AMD');
  const chosenAccount = held?.accountId ?? accountId;
  const chosenAmount = held?.amount ?? amount;
  const chosenDate = held?.businessOn ?? businessOn;
  const ready = chosenAccount !== '' && chosenAmount.trim() !== '' && chosenDate !== '';
  const holdMessage = held?.recorded
    ? supplierPaymentRefreshLockedMessage
    : submitting || held
      ? supplierPaymentLockedMessage
      : null;

  useEffect(() => {
    onDirtyChange(holdMessage === null && (accountId !== '' || amount.trim() !== '' || businessOn !== ''));
  }, [accountId, amount, businessOn, holdMessage, onDirtyChange]);

  useEffect(() => {
    onHoldChange?.(holdMessage);
  }, [holdMessage, onHoldChange]);

  if (!canPay) {
    return null;
  }

  function clearDraft() {
    setHeld(null);
    setAccountId('');
    setAmount('');
    setBusinessOn('');
    setError(null);
  }

  async function readDetails(body: HeldPayment): Promise<T | null> {
    try {
      const next = await client.get(body.purchaseId);
      if (next.id !== body.purchaseId) throw new Error('Unexpected payable');
      return next;
    } catch {
      setHeld({ ...body, recorded: true });
      setError(independent ? 'Payment recorded; refresh the debt and accounts before continuing.' : paymentRecordedRefreshMessage);
      return null;
    }
  }

  async function accept(body: HeldPayment, result: SupplierPaymentResult) {
    if (result.purchaseId !== body.purchaseId) {
      setHeld({ ...body, recorded: false });
      setError(supplierPaymentUnconfirmedMessage);
      return;
    }
    const next = await readDetails(body);
    if (!next) {
      return;
    }
    clearDraft();
    onPaid(next);
  }

  async function submit() {
    if (locked) {
      return;
    }
    const body: HeldPayment = held ?? {
      key: crypto.randomUUID(),
      purchaseId: detail.id,
      accountId,
      amount: amount.trim(),
      businessOn,
      recorded: false,
    };
    if (body.purchaseId !== detail.id || !body.accountId || !body.amount || !body.businessOn) {
      setError('Choose the funding account, a positive whole AMD amount, and the business date.');
      return;
    }
    setSubmitting(true);
    setError(null);
    try {
      const result = await client.recordSupplierPayment(detail.id, {
        accountId: body.accountId,
        amount: body.amount,
        businessOn: body.businessOn,
      }, body.key);
      await accept(body, result);
    } catch (caught) {
      const kind = classifySupplierPaymentFailure(caught);
      if (kind === 'rejected') {
        setHeld(null);
        setError(paymentFailure(caught));
        return;
      }
      const notice = kind === 'reused'
        ? reusedSupplierPaymentMessage
        : kind === 'recoverable' && caught instanceof ApiRequestError && caught.status === 403
          ? supplierPaymentDeniedMessage
          : kind === 'recoverable'
            ? supplierPaymentNotRecordedMessage
            : uncertainSupplierPaymentMessage;
      setHeld({ ...body, recorded: false });
      setError(notice);
    } finally {
      setSubmitting(false);
    }
  }

  async function check() {
    if (!held || held.recorded || submitting) {
      return;
    }
    setSubmitting(true);
    setError(null);
    try {
      const result = await client.resolveSupplierPayment(held.key);
      await accept(held, result);
    } catch (caught) {
      setHeld({ ...held, recorded: false });
      setError(checkNotice(caught));
    } finally {
      setSubmitting(false);
    }
  }

  async function refreshDetails() {
    if (!held?.recorded || submitting) {
      return;
    }
    setSubmitting(true);
    const next = await readDetails(held);
    if (next) {
      clearDraft();
      onPaid(next);
    }
    setSubmitting(false);
  }

  return (
    <Box sx={{ display: 'flex', flexDirection: 'column', gap: 1 }}>
      <Typography sx={{ fontSize: tokens.size.body, fontWeight: 700 }}>Record supplier payment</Typography>
      <Typography sx={{ fontSize: tokens.size.body }}>{supplierPaymentMeaning}</Typography>
      <Typography sx={{ fontSize: tokens.size.body }}>{supplierPaymentCheckpoint}</Typography>
      {!independent && <Typography sx={{ fontSize: tokens.size.body }}>{`Supplier: ${detail.supplierName}`}</Typography>}
      <Typography sx={{ fontSize: tokens.size.body }}>{`Payable total: ${formatStoredDecimal(detail.payable.amount)} AMD`}</Typography>
      <Typography sx={{ fontSize: tokens.size.body }}>{`${independent ? 'Applied' : 'Already paid'}: ${formatStoredDecimal(detail.appliedAmount)} AMD`}</Typography>
      {!independent && <Typography sx={{ fontSize: tokens.size.body }}>{`Remaining: ${formatStoredDecimal(detail.remainingAmount)} AMD`}</Typography>}
      <label>
        <Typography sx={{ fontSize: tokens.size.body }}>Funding account</Typography>
        <Box
          component="select"
          aria-label="Funding account"
          value={held?.accountId ?? accountId}
          disabled={locked || funding.length === 0}
          onChange={(event) => setAccountId(event.target.value)}
          sx={fieldSx}
        >
          <option value="">Choose an account</option>
          {funding.map((account) => (
              <option key={account.id} value={account.id}>{`${account.name} (${account.kind})${independent ? ` · ${formatStoredDecimal(account.balance)} AMD` : ''}`}</option>
          ))}
        </Box>
      </label>
      <label>
        <Typography sx={{ fontSize: tokens.size.body }}>Amount</Typography>
        <Box
          component="input"
          aria-label="Amount"
          inputMode="numeric"
          value={held?.amount ?? amount}
          disabled={locked}
          onChange={(event) => setAmount(event.target.value)}
          sx={fieldSx}
        />
      </label>
      <label>
        <Typography sx={{ fontSize: tokens.size.body }}>Business date</Typography>
        <Box
          component="input"
          aria-label="Business date"
          type="date"
          value={held?.businessOn ?? businessOn}
          disabled={locked}
          onChange={(event) => setBusinessOn(event.target.value)}
          sx={fieldSx}
        />
      </label>
      {funding.length === 0 ? <Typography sx={{ fontSize: tokens.size.body }}>No AMD account is available.</Typography> : null}
      {error ? <Typography role="alert" sx={{ fontSize: tokens.size.body }}>{error}</Typography> : null}
      <Button variant="contained" disabled={locked || !ready || funding.length === 0} onClick={() => void submit()}>
        {submitting && held === null ? 'Recording the payment…' : recordSupplierPaymentLabel}
      </Button>
      {held && !held.recorded ? (
        <Button variant="outlined" disabled={submitting} onClick={() => void check()}>{checkSupplierPaymentLabel}</Button>
      ) : null}
      {held?.recorded ? (
        <Button variant="outlined" disabled={submitting} onClick={() => void refreshDetails()}>{independent ? 'Refresh debt and accounts' : refreshPurchaseDetailsLabel}</Button>
      ) : null}
    </Box>
  );
}

function checkNotice(error: unknown): string {
  const kind = classifySupplierPaymentFailure(error);
  if (kind === 'recoverable' && error instanceof ApiRequestError && error.status === 403) {
    return supplierPaymentDeniedMessage;
  }
  if (kind === 'recoverable' && error instanceof ApiRequestError && error.status === 404) {
    return supplierPaymentNotRecordedMessage;
  }
  if (kind === 'reused') {
    return reusedSupplierPaymentMessage;
  }
  return supplierPaymentUnconfirmedMessage;
}

export function SupplierPaymentStayDialog({
  message,
  open,
  onStay,
}: {
  message: string;
  open: boolean;
  onStay: () => void;
}) {
  return (
    <Dialog open={open} onClose={onStay} transitionDuration={0}>
      <DialogTitle>Stay on this purchase</DialogTitle>
      <DialogContent>
        <Typography sx={{ fontSize: tokens.size.body }}>{message}</Typography>
      </DialogContent>
      <DialogActions>
        <Button variant="outlined" onClick={onStay}>Stay</Button>
      </DialogActions>
    </Dialog>
  );
}

function paymentFailure(error: unknown): string {
  if (error instanceof ApiRequestError && error.errors) {
    const first = Object.values(error.errors).flat().find((message) => message);
    if (first) {
      return first;
    }
  }
  return failureMessage(error);
}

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
