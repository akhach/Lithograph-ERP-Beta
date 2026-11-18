import { useEffect, useState } from 'react';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Typography from '@mui/material/Typography';
import { ApiRequestError, failureMessage } from '../api/client';
import type { Account } from '../finance/accountClient';
import { formatStoredDecimal } from '../../shared/money/formatStoredDecimal';
import { tokens } from '../../theme/tokens';
import type { PurchaseClient, PurchaseDetail, SupplierPaymentResult } from './purchaseClient';
import {
  checkSupplierPaymentLabel,
  classifySupplierPaymentFailure,
  recordSupplierPaymentLabel,
  reusedSupplierPaymentMessage,
  supplierPaymentCheckpoint,
  supplierPaymentDeniedMessage,
  supplierPaymentMeaning,
  supplierPaymentNotRecordedMessage,
  uncertainSupplierPaymentMessage,
} from './supplierPaymentRecovery';

type HeldPayment = {
  key: string;
  accountId: string;
  amount: string;
  businessOn: string;
  notice: string;
};

export function SupplierPaymentSection({
  client,
  detail,
  canPay,
  accounts,
  onDirtyChange,
  onPaid,
}: {
  client: PurchaseClient;
  detail: PurchaseDetail;
  canPay: boolean;
  accounts: Account[];
  onDirtyChange: (dirty: boolean) => void;
  onPaid: (detail: PurchaseDetail) => void;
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

  useEffect(() => {
    onDirtyChange(held !== null || accountId !== '' || amount.trim() !== '' || businessOn !== '');
  }, [accountId, amount, businessOn, held, onDirtyChange]);

  if (!canPay) {
    return null;
  }

  async function finish(result: SupplierPaymentResult) {
    if (result.purchaseId !== detail.id) {
      setHeld((current) => current && { ...current, notice: supplierPaymentNotRecordedMessage });
      return;
    }
    const next = await client.get(detail.id);
    setHeld(null);
    setAccountId('');
    setAmount('');
    setBusinessOn('');
    setError(null);
    onPaid(next);
  }

  async function submit() {
    if (locked) {
      return;
    }
    const body = held ?? {
      key: crypto.randomUUID(),
      accountId,
      amount: amount.trim(),
      businessOn,
      notice: '',
    };
    if (!body.accountId || !body.amount || !body.businessOn) {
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
      await finish(result);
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
      setHeld({ ...body, notice });
      setError(notice);
    } finally {
      setSubmitting(false);
    }
  }

  async function check() {
    if (!held || submitting) {
      return;
    }
    setSubmitting(true);
    setError(null);
    try {
      const result = await client.resolveSupplierPayment(held.key);
      await finish(result);
    } catch (caught) {
      const kind = classifySupplierPaymentFailure(caught);
      const notice = kind === 'recoverable' && caught instanceof ApiRequestError && caught.status === 403
        ? supplierPaymentDeniedMessage
        : kind === 'rejected'
          ? paymentFailure(caught)
          : supplierPaymentNotRecordedMessage;
      setHeld({ ...held, notice });
      setError(notice);
    } finally {
      setSubmitting(false);
    }
  }

  return (
    <Box sx={{ display: 'flex', flexDirection: 'column', gap: 1 }}>
      <Typography sx={{ fontSize: tokens.size.body, fontWeight: 700 }}>Record supplier payment</Typography>
      <Typography sx={{ fontSize: tokens.size.body }}>{supplierPaymentMeaning}</Typography>
      <Typography sx={{ fontSize: tokens.size.body }}>{supplierPaymentCheckpoint}</Typography>
      <Typography sx={{ fontSize: tokens.size.body }}>{`Supplier: ${detail.supplierName}`}</Typography>
      <Typography sx={{ fontSize: tokens.size.body }}>{`Payable total: ${formatStoredDecimal(detail.payable.amount)} AMD`}</Typography>
      <Typography sx={{ fontSize: tokens.size.body }}>{`Already paid: ${formatStoredDecimal(detail.appliedAmount)} AMD`}</Typography>
      <Typography sx={{ fontSize: tokens.size.body }}>{`Remaining: ${formatStoredDecimal(detail.remainingAmount)} AMD`}</Typography>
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
            <option key={account.id} value={account.id}>{`${account.name} (${account.kind})`}</option>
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
      {held ? (
        <Button variant="outlined" disabled={submitting} onClick={() => void check()}>{checkSupplierPaymentLabel}</Button>
      ) : null}
    </Box>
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
