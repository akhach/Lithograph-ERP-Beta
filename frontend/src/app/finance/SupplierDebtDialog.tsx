import { useEffect, useState } from 'react';
import { Alert, Button, Dialog, DialogActions, DialogContent, DialogTitle, Stack } from '@mui/material';
import { apiRequest, failureMessage } from '../api/client';
import { formatStoredDecimal } from '../../shared/money/formatStoredDecimal';
import { purchaseClient } from '../purchasing/purchaseClient';
import { SupplierPaymentSection } from '../purchasing/SupplierPaymentDraft';
import { SupplierPaymentCorrectionDraft } from '../purchasing/SupplierPaymentCorrectionDraft';
import { useLeaveGuard } from '../work/useLeaveGuard';
import type { Account } from './accountClient';

const path = '/api/finance/supplier-payments/debts';
type Option = { id: string; reference: string; businessOn: string; supplierName: string };
type Payment = {
  paymentId: string | null; correctionId: string | null; amount: string; businessOn: string; accountName: string;
};
type Debt = {
  id: string; supplierName: string; payable: { amount: string }; appliedAmount: string; remainingAmount: string; payments: Payment[];
};
const label = (d: Option) => `${d.supplierName} · ${d.reference} · ${d.businessOn}`;
const paid = (p: Payment) => `${p.businessOn} · ${p.accountName} · ${formatStoredDecimal(p.amount)} AMD`;

export function SupplierDebtDialog({ canPay, canCorrect, accounts, refreshAccounts, onClose }: {
  canPay: boolean;
  canCorrect: boolean;
  accounts: Account[];
  refreshAccounts: () => Promise<void>;
  onClose: () => void;
}) {
  const [options, setOptions] = useState<Option[]>();
  const [selected, select] = useState<Option>();
  const [debt, setDebt] = useState<Debt>();
  const [target, correct] = useState<Payment>();
  const [error, setError] = useState('');
  const [notice, setNotice] = useState('');
  const [hold, setHold] = useState<string | null>(null);
  const [dirty, setDirty] = useState(false);
  const guard = useLeaveGuard(!!hold || dirty);

  useEffect(() => {
    apiRequest<Option[]>(path, 'GET').then(setOptions).catch(e => setError(failureMessage(e)));
  }, []);

  // Finance §30: the payable owner is the opening source, not a Purchasing record.
  async function get(id: string) {
    const [next] = await Promise.all([
      apiRequest<Omit<Debt, 'payable'> & { payableAmount: string }>(`${path}/${id}`, 'GET'), refreshAccounts(),
    ]);
    if (next.id !== id) throw new Error('Unexpected payable');
    return { ...next, payable: { amount: next.payableAmount } };
  }
  async function open(option: Option) {
    select(option);
    setError('');
    setNotice('');
    try { setDebt(await get(option.id)); }
    catch (e) { setError(failureMessage(e)); }
  }
  function confirmed(next: Debt) {
    setNotice(target ? 'Payment correction recorded.' : 'Supplier payment recorded.');
    setDebt(next);
    correct(undefined);
    setHold(null);
    setDirty(false);
    guard.stay();
  }
  const shared = {
    client: { ...purchaseClient, get }, accounts, independent: true, onDirtyChange: setDirty, onHoldChange: setHold,
  };

  return <Dialog open fullWidth maxWidth="sm" onClose={() => { if (!hold && !dirty) onClose(); }}>
    <DialogTitle>Independent supplier debts</DialogTitle>
    <DialogContent dividers>
      <Stack spacing={1.5} sx={{ overflowWrap: 'anywhere' }}>
        {error && <Alert severity="error">{error}</Alert>}
        {!error && (!options || (selected && !debt)) && 'Loading…'}
        {!selected && options?.length === 0 && 'No independent supplier debts.'}
        {!selected && options?.map(o => <Button variant="outlined" key={o.id} onClick={() => void open(o)}>{label(o)}</Button>)}
        {selected && <strong>{label(selected)}</strong>}
        {notice && !dirty && !hold && <Alert severity="success">{notice}</Alert>}
        {debt && <>
          <strong>Outstanding: {formatStoredDecimal(debt.remainingAmount)} AMD</strong>
          {target ? <>
            <strong>Correct payment · {paid(target)}</strong>
            <SupplierPaymentCorrectionDraft {...shared} purchaseId={debt.id} targetPaymentId={target.paymentId}
              targetCorrectionId={target.correctionId} onCorrected={confirmed} />
          </> : <>
            {debt.payments.map(p => <div key={p.correctionId ?? p.paymentId}>
              Payment · {paid(p)} {canCorrect && <Button disabled={!!hold || dirty}
                onClick={() => { setNotice(''); correct(p); }}>Correct payment</Button>}
            </div>)}
            {canPay && debt.remainingAmount !== '0' && <SupplierPaymentSection {...shared} detail={debt} canPay onPaid={confirmed} />}
          </>}
        </>}
      </Stack>
    </DialogContent>
    <DialogActions>
      {target && <Button disabled={!!hold} onClick={() => { correct(undefined); setDirty(false); }}>Back to debt</Button>}
      <Button disabled={!!hold} onClick={onClose}>{dirty ? 'Discard draft and close' : 'Close'}</Button>
    </DialogActions>
  </Dialog>;
}
