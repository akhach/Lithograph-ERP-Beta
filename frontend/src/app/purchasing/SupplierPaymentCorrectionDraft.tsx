import { useEffect, useRef, useState } from 'react';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Typography from '@mui/material/Typography';
import { ApiRequestError, failureMessage } from '../api/client';
import type { Account } from '../finance/accountClient';
import { tokens } from '../../theme/tokens';
import type { PurchaseClient } from './purchaseClient';
import {
  checkSupplierPaymentCorrectionLabel,
  classifySupplierPaymentCorrectionFailure,
  postSupplierPaymentCorrectionLabel,
  reusedSupplierPaymentCorrectionMessage,
  supplierPaymentCorrectionDeclaration,
  supplierPaymentCorrectionLockedMessage,
  supplierPaymentCorrectionMeaning,
  supplierPaymentCorrectionNotSavedMessage,
  supplierPaymentCorrectionRefreshMessage,
  uncertainSupplierPaymentCorrectionMessage,
} from './supplierPaymentCorrectionRecovery';

type Action = 'void' | 'replace';

export function SupplierPaymentCorrectionDraft<T extends { id: string }>({
  client,
  independent = false,
  purchaseId,
  targetPaymentId,
  targetCorrectionId,
  accounts,
  onDirtyChange,
  onHoldChange,
  onCorrected,
}: {
  client: Pick<PurchaseClient, 'correctSupplierPayment' | 'resolveSupplierPaymentCorrection'> & { get: (id: string) => Promise<T> };
  independent?: boolean;
  purchaseId: string;
  targetPaymentId: string | null;
  targetCorrectionId: string | null;
  accounts: Account[];
  onDirtyChange: (dirty: boolean) => void;
  onHoldChange: (message: string | null) => void;
  onCorrected: (detail: T) => void;
}) {
  const keyRef = useRef(crypto.randomUUID());
  const [action, setAction] = useState<Action | ''>('');
  const [accountId, setAccountId] = useState('');
  const [amount, setAmount] = useState('');
  const [businessOn, setBusinessOn] = useState('');
  const [reason, setReason] = useState('');
  const [confirmed, setConfirmed] = useState(false);
  const [submitting, setSubmitting] = useState(false);
  const [uncertain, setUncertain] = useState(false);
  const [refreshOnly, setRefreshOnly] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const locked = submitting || uncertain || refreshOnly;
  const funding = accounts.filter((account) => account.currency === 'AMD');
  const dirty = action !== '' || accountId !== '' || amount.trim() !== '' || businessOn !== '' || reason.trim() !== '' || confirmed;
  const holdMessage = refreshOnly
    ? supplierPaymentCorrectionRefreshMessage
    : locked
      ? supplierPaymentCorrectionLockedMessage
      : null;

  useEffect(() => {
    onDirtyChange(!locked && dirty);
  }, [dirty, locked, onDirtyChange]);

  useEffect(() => {
    onHoldChange(holdMessage);
    return () => onHoldChange(null);
  }, [holdMessage, onHoldChange]);

  function clearDraft() {
    if (locked) {
      return;
    }
    setAction('');
    setAccountId('');
    setAmount('');
    setBusinessOn('');
    setReason('');
    setConfirmed(false);
    setError(null);
  }

  async function refresh(recordedPurchaseId: string) {
    try {
      const next = await client.get(recordedPurchaseId);
      if (next.id !== purchaseId) throw new Error('Unexpected payable');
      setUncertain(false);
      setRefreshOnly(false);
      setError(null);
      onCorrected(next);
    } catch {
      setRefreshOnly(true);
      setUncertain(false);
      setError(independent ? 'Correction recorded; refresh the debt and accounts before continuing.' : supplierPaymentCorrectionRefreshMessage);
    }
  }

  async function save() {
    if (refreshOnly) {
      await refresh(purchaseId);
      return;
    }
    if (uncertain) {
      await check();
      return;
    }
    if (action === '') {
      setError('Choose void or replace.');
      return;
    }
    if (reason.trim() === '') {
      setError('Enter the reason for this correction.');
      return;
    }
    if (!confirmed) {
      setError('Confirm that this corrects a recording mistake and does not mean the money moved again.');
      return;
    }
    if (action === 'replace' && (accountId === '' || amount.trim() === '' || businessOn === '')) {
      setError('Enter the replacement account, amount, and date.');
      return;
    }
    setSubmitting(true);
    setError(null);
    try {
      const saved = await client.correctSupplierPayment({
        targetPaymentId,
        targetCorrectionId,
        action,
        accountId: action === 'replace' ? accountId : null,
        amount: action === 'replace' ? amount.trim() : null,
        businessOn: action === 'replace' ? businessOn : null,
        reason: reason.trim(),
        correctionDeclared: true,
      }, keyRef.current);
      if (saved.purchaseId !== purchaseId) {
        setUncertain(true);
        setError(uncertainSupplierPaymentCorrectionMessage);
        return;
      }
      await refresh(saved.purchaseId);
    } catch (caught) {
      const kind = classifySupplierPaymentCorrectionFailure(caught);
      if (kind === 'reused') {
        setUncertain(true);
        setError(reusedSupplierPaymentCorrectionMessage);
        return;
      }
      if (kind === 'uncertain') {
        setUncertain(true);
        setError(uncertainSupplierPaymentCorrectionMessage);
        return;
      }
      setError(caught instanceof ApiRequestError ? failureMessage(caught) : failureMessage(caught));
    } finally {
      setSubmitting(false);
    }
  }

  async function check() {
    setSubmitting(true);
    setError(null);
    try {
      const saved = await client.resolveSupplierPaymentCorrection(keyRef.current);
      if (saved.purchaseId !== purchaseId) {
        setError(uncertainSupplierPaymentCorrectionMessage);
        return;
      }
      await refresh(saved.purchaseId);
    } catch (caught) {
      if (caught instanceof ApiRequestError && caught.status === 404) {
        setUncertain(false);
        setError(supplierPaymentCorrectionNotSavedMessage);
        return;
      }
      setError(uncertainSupplierPaymentCorrectionMessage);
    } finally {
      setSubmitting(false);
    }
  }

  return (
    <Box sx={{ display: 'flex', flexDirection: 'column', gap: 1, mt: 0.5 }}>
      <Typography sx={{ fontSize: tokens.size.body }}>{supplierPaymentCorrectionMeaning}</Typography>
      <Box component="label" sx={{ fontSize: tokens.size.body }}>
        <input type="radio" name={`supplier-payment-correction-${targetPaymentId ?? targetCorrectionId}`} checked={action === 'void'} disabled={locked} onChange={() => setAction('void')} />
        {' '}Void this incorrect record
      </Box>
      <Box component="label" sx={{ fontSize: tokens.size.body }}>
        <input type="radio" name={`supplier-payment-correction-${targetPaymentId ?? targetCorrectionId}`} checked={action === 'replace'} disabled={locked} onChange={() => setAction('replace')} />
        {' '}Replace the account, amount, and date
      </Box>
      {action === 'replace' ? (
        <>
          <Box component="label" sx={{ display: 'flex', flexDirection: 'column', gap: 0.5, fontSize: tokens.size.body }}>
            Replacement account
            <Box component="select" aria-label="Replacement account" value={accountId} disabled={locked} onChange={(event) => setAccountId(event.target.value)} sx={fieldSx}>
              <option value="">Choose an account</option>
              {funding.map((account) => <option key={account.id} value={account.id}>{account.name}</option>)}
            </Box>
          </Box>
          <Box component="label" sx={{ display: 'flex', flexDirection: 'column', gap: 0.5, fontSize: tokens.size.body }}>
            Replacement amount
            <Box component="input" aria-label="Replacement amount" value={amount} disabled={locked} onChange={(event) => setAmount(event.target.value)} sx={fieldSx} />
          </Box>
          <Box component="label" sx={{ display: 'flex', flexDirection: 'column', gap: 0.5, fontSize: tokens.size.body }}>
            Replacement date
            <Box component="input" type="date" aria-label="Replacement date" value={businessOn} disabled={locked} onChange={(event) => setBusinessOn(event.target.value)} sx={fieldSx} />
          </Box>
        </>
      ) : null}
      <Box component="label" sx={{ display: 'flex', flexDirection: 'column', gap: 0.5, fontSize: tokens.size.body }}>
        Reason
        <Box component="input" aria-label="Supplier payment correction reason" value={reason} disabled={locked} onChange={(event) => setReason(event.target.value)} sx={fieldSx} />
      </Box>
      <Box component="label" sx={{ fontSize: tokens.size.body }}>
        <input type="checkbox" checked={confirmed} disabled={locked} onChange={(event) => setConfirmed(event.target.checked)} />
        {' '}{supplierPaymentCorrectionDeclaration}
      </Box>
      {error ? <Typography role="alert" sx={{ fontSize: tokens.size.body }}>{error}</Typography> : null}
      <Box sx={{ display: 'flex', gap: 1 }}>
        <Button variant="contained" disabled={submitting} onClick={() => void save()}>
          {refreshOnly ? (independent ? 'Refresh debt and accounts' : 'Refresh purchase details') : uncertain ? checkSupplierPaymentCorrectionLabel : postSupplierPaymentCorrectionLabel}
        </Button>
        <Button variant="outlined" aria-label="Cancel correction" disabled={locked} onClick={clearDraft}>Cancel</Button>
      </Box>
    </Box>
  );
}

const fieldSx = { font: 'inherit', padding: '8px' };
