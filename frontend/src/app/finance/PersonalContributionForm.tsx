import { useEffect, useRef, useState } from 'react';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Typography from '@mui/material/Typography';
import { ApiRequestError, failureMessage } from '../api/client';
import { formatStoredDecimal } from '../../shared/money/formatStoredDecimal';
import { tokens } from '../../theme/tokens';
import { isWholeAmd } from '../purchasing/decimalText';
import type { PurchaseClient, PurchaseDetail } from '../purchasing/purchaseClient';
import { refreshPurchaseDetailsLabel } from '../purchasing/supplierPaymentRecovery';
import {
  personalContributionClient,
  type PersonalContribution,
  type PersonalContributionClient,
  type PersonalContributionEmployee,
} from './personalContributionClient';
import {
  checkPersonalContributionLabel,
  classifyPersonalContributionFailure,
  confirmPersonalPaymentLabel,
  confirmPersonalPaymentMeaning,
  personalContributionLockedMessage,
  personalContributionNotRecordedMessage,
  personalContributionNotice,
  personalContributionRefreshMessage,
  reusedPersonalContributionMessage,
  uncertainPersonalContributionMessage,
} from './personalContributionRecovery';

type HeldConfirmation = {
  key: string;
  purchaseId: string;
  employeeId: string;
  employeeName: string;
  amount: string;
  recorded: boolean;
  result: PersonalContribution | null;
};

export function PersonalContributionForm({
  client = personalContributionClient,
  purchases,
  detail,
  canConfirm,
  recorded = null,
  onDirtyChange,
  onHoldChange,
  onRecorded,
  onChanged,
}: {
  client?: PersonalContributionClient;
  purchases: PurchaseClient;
  detail: PurchaseDetail;
  canConfirm: boolean;
  recorded?: PersonalContribution | null;
  onDirtyChange: (dirty: boolean) => void;
  onHoldChange: (message: string | null) => void;
  onRecorded: (result: PersonalContribution) => void;
  onChanged: (detail: PurchaseDetail) => void;
}) {
  const [employees, setEmployees] = useState<PersonalContributionEmployee[]>([]);
  const [page, setPage] = useState(1);
  const [total, setTotal] = useState(0);
  const [search, setSearch] = useState('');
  const [loading, setLoading] = useState(true);
  const [selectionError, setSelectionError] = useState<string | null>(null);
  const [employeeId, setEmployeeId] = useState('');
  const [employeeName, setEmployeeName] = useState('');
  const [amount, setAmount] = useState('');
  const [held, setHeld] = useState<HeldConfirmation | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [submitting, setSubmitting] = useState(false);
  const inflight = useRef(false);
  const recordedMatch = recorded?.purchaseId === detail.id ? recorded : null;
  const shown = held?.result ?? recordedMatch;
  const openRemainder = isWholeAmd(detail.remainingAmount, false);
  const dirty = employeeId !== '' || amount.trim() !== '';
  const holdMessage = held?.recorded
    ? personalContributionRefreshMessage
    : held
      ? personalContributionLockedMessage
      : null;
  const locked = submitting || held !== null;
  const needsChoices = canConfirm && openRemainder && recordedMatch === null && held?.result == null;

  useEffect(() => {
    onDirtyChange(holdMessage === null && dirty);
  }, [dirty, holdMessage, onDirtyChange]);

  useEffect(() => {
    onHoldChange(holdMessage);
  }, [holdMessage, onHoldChange]);

  useEffect(() => {
    if (!needsChoices) {
      return undefined;
    }
    let cancelled = false;
    void client.listEmployees(search, page).then(
      (result) => {
        if (cancelled) {
          return;
        }
        setEmployees(result.items);
        setTotal(result.total);
        setSelectionError(null);
        setLoading(false);
      },
      (caught: unknown) => {
        if (!cancelled) {
          setSelectionError(failureMessage(caught));
          setLoading(false);
        }
      },
    );
    return () => {
      cancelled = true;
    };
  }, [client, needsChoices, page, search]);

  if (!canConfirm || (!openRemainder && !shown && !held)) {
    return null;
  }

  const selectedId = held?.employeeId ?? employeeId;
  const selectedName = held?.employeeName ?? employeeName;
  const options = employees.some((employee) => employee.id === selectedId) || selectedId === ''
    ? employees
    : [{ id: selectedId, fullName: selectedName }, ...employees];

  async function refreshPurchase() {
    try {
      const next = await purchases.get(detail.id);
      if (next.id !== detail.id) {
        setHeld((current) => (current ? { ...current, recorded: true } : current));
        setError(personalContributionRefreshMessage);
        return;
      }
      setError(null);
      onChanged(next);
    } catch {
      setHeld((current) => (current ? { ...current, recorded: true } : current));
      setError(personalContributionRefreshMessage);
    }
  }

  async function submit() {
    if (inflight.current || (locked && !held?.recorded)) {
      return;
    }
    if (held?.recorded) {
      setSubmitting(true);
      await refreshPurchase();
      setSubmitting(false);
      return;
    }
    const body: HeldConfirmation = held ?? {
      key: crypto.randomUUID(),
      purchaseId: detail.id,
      employeeId,
      employeeName,
      amount: amount.trim(),
      recorded: false,
      result: null,
    };
    if (!body.employeeId || !isWholeAmd(body.amount, false)) {
      setError('Choose an employee and enter a whole AMD amount.');
      return;
    }
    inflight.current = true;
    setSubmitting(true);
    setError(null);
    setHeld(body);
    try {
      const result = await client.confirm(
        { employeeId: body.employeeId, purchaseId: body.purchaseId, amount: body.amount },
        body.key,
      );
      if (result.purchaseId !== detail.id || result.employeeId !== body.employeeId || result.amount !== body.amount) {
        setHeld({ ...body, recorded: false, result: null });
        setError(uncertainPersonalContributionMessage);
        return;
      }
      const saved = { ...body, recorded: true, result };
      setHeld(saved);
      onRecorded(result);
      await refreshPurchase();
    } catch (caught) {
      const kind = classifyPersonalContributionFailure(caught);
      if (kind === 'rejected') {
        setHeld(null);
        setError(validationMessage(caught));
        return;
      }
      setHeld({ ...body, recorded: false, result: null });
      setError(kind === 'reused' ? reusedPersonalContributionMessage : uncertainPersonalContributionMessage);
    } finally {
      inflight.current = false;
      setSubmitting(false);
    }
  }

  async function check() {
    if (inflight.current || !held || held.recorded || submitting) {
      return;
    }
    setSubmitting(true);
    setError(null);
    try {
      const result = await client.resolve(held.key);
      if (result.purchaseId !== detail.id || result.employeeId !== held.employeeId || result.amount !== held.amount) {
        setHeld({ ...held, recorded: false, result: null });
        setError(reusedPersonalContributionMessage);
        return;
      }
      setHeld({ ...held, recorded: true, result });
      onRecorded(result);
      await refreshPurchase();
    } catch (caught) {
      setHeld({ ...held, recorded: false, result: null });
      setError(recoveryMessage(caught));
    } finally {
      setSubmitting(false);
    }
  }

  return (
    <Box sx={{ display: 'flex', flexDirection: 'column', gap: 1 }}>
      <Typography sx={{ fontSize: tokens.size.body, fontWeight: 700 }}>{confirmPersonalPaymentLabel}</Typography>
      <Typography sx={{ fontSize: tokens.size.body }}>{confirmPersonalPaymentMeaning}</Typography>
      <Typography sx={{ fontSize: tokens.size.body }}>{personalContributionNotice}</Typography>
      {shown ? (
        <Box sx={{ display: 'flex', flexDirection: 'column', gap: 0.5 }}>
          <Typography sx={{ fontSize: tokens.size.body }}>{`Personal payment on this purchase: ${money(shown.amount)}`}</Typography>
          <Typography sx={{ fontSize: tokens.size.body }}>{`Remaining on purchase: ${money(shown.payableRemaining)}`}</Typography>
          <Typography sx={{ fontSize: tokens.size.body }}>{`Total approved reimbursement due to this employee: ${money(shown.reimbursementDue)}`}</Typography>
        </Box>
      ) : (
        <Typography sx={{ fontSize: tokens.size.body }}>{`Remaining on purchase: ${money(detail.remainingAmount)}`}</Typography>
      )}
      {needsChoices || held ? (
        <>
          {!shown && loading ? <Typography sx={{ fontSize: tokens.size.body }}>Loading employees</Typography> : null}
          {!shown && selectionError ? <Typography role="alert" sx={{ fontSize: tokens.size.body }}>{selectionError}</Typography> : null}
          {!shown ? (
            <>
              <Field label="Find employee" value={search} disabled={locked} onChange={(value) => { setLoading(true); setSearch(value); setPage(1); }} />
              <Select
                label="Employee"
                value={selectedId}
                disabled={locked}
                onChange={(id) => {
                  setEmployeeId(id);
                  setEmployeeName(options.find((employee) => employee.id === id)?.fullName ?? '');
                }}
                placeholder="Choose an employee"
                options={options.map((employee) => ({ value: employee.id, label: employee.fullName }))}
              />
              {total > 50 ? (
                <Box sx={{ display: 'flex', gap: 1 }}>
                  <Button size="small" variant="outlined" disabled={page <= 1 || locked} onClick={() => { setLoading(true); setPage((current) => current - 1); }}>Previous employees</Button>
                  <Button size="small" variant="outlined" disabled={page * 50 >= total || locked} onClick={() => { setLoading(true); setPage((current) => current + 1); }}>Next employees</Button>
                </Box>
              ) : null}
              <Field label="Amount" value={held?.amount ?? amount} disabled={locked} onChange={setAmount} />
            </>
          ) : null}
        </>
      ) : null}
      {error ? <Typography role="alert" sx={{ fontSize: tokens.size.body }}>{error}</Typography> : null}
      <Box sx={{ display: 'flex', gap: 1, flexWrap: 'wrap' }}>
        {held?.recorded ? (
          <Button variant="outlined" disabled={submitting} onClick={() => void refreshPurchase()}>{refreshPurchaseDetailsLabel}</Button>
        ) : null}
        {!shown ? (
          <Button variant="contained" disabled={submitting || locked} onClick={() => void submit()}>{confirmPersonalPaymentLabel}</Button>
        ) : null}
        {held && !held.recorded ? (
          <Button variant="outlined" disabled={submitting} onClick={() => void check()}>{checkPersonalContributionLabel}</Button>
        ) : null}
      </Box>
    </Box>
  );
}

function Select({
  label,
  value,
  disabled,
  onChange,
  placeholder,
  options,
}: {
  label: string;
  value: string;
  disabled: boolean;
  onChange: (value: string) => void;
  placeholder: string;
  options: { value: string; label: string }[];
}) {
  return (
    <Box component="label" sx={{ display: 'flex', flexDirection: 'column', gap: 0.5, fontSize: tokens.size.body }}>
      {label}
      <Box component="select" aria-label={label} value={value} disabled={disabled} onChange={(event) => onChange(event.target.value)} sx={fieldSx}>
        <option value="">{placeholder}</option>
        {options.map((option) => <option key={option.value} value={option.value}>{option.label}</option>)}
      </Box>
    </Box>
  );
}

function Field({ label, value, disabled, onChange }: { label: string; value: string; disabled: boolean; onChange: (value: string) => void }) {
  return (
    <Box component="label" sx={{ display: 'flex', flexDirection: 'column', gap: 0.5, fontSize: tokens.size.body }}>
      {label}
      <Box component="input" aria-label={label} value={value} disabled={disabled} onChange={(event) => onChange(event.target.value)} sx={fieldSx} />
    </Box>
  );
}

function money(value: string): string {
  return `${formatStoredDecimal(value)} AMD`;
}

function validationMessage(error: unknown): string {
  if (error instanceof ApiRequestError && error.errors) {
    const message = Object.values(error.errors).flat().find((item) => item);
    if (message) {
      return message;
    }
  }
  return failureMessage(error);
}

function recoveryMessage(caught: unknown): string {
  if (caught instanceof ApiRequestError && caught.status === 404) {
    return personalContributionNotRecordedMessage;
  }
  return uncertainPersonalContributionMessage;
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
