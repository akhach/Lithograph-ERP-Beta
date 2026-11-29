import { useCallback, useEffect, useImperativeHandle, useRef, useState, type Ref } from 'react';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Dialog from '@mui/material/Dialog';
import DialogActions from '@mui/material/DialogActions';
import DialogContent from '@mui/material/DialogContent';
import DialogTitle from '@mui/material/DialogTitle';
import Typography from '@mui/material/Typography';
import { ApiRequestError, failureMessage } from '../api/client';
import { formatStoredDecimal } from '../../shared/money/formatStoredDecimal';
import { tokens } from '../../theme/tokens';
import { useLeaveGuard } from '../work/useLeaveGuard';
import { isWholeAmd } from '../purchasing/decimalText';
import { accountsClient, type Account, type AccountsClient } from './accountClient';
import type { PurchaseClient, PurchaseDetail } from '../purchasing/purchaseClient';
import { refreshPurchaseDetailsLabel } from '../purchasing/supplierPaymentRecovery';
import {
  reimbursementPayoutClient,
  type ReimbursementPayoutClient,
  type ReimbursementReceipt,
} from './reimbursementPayoutClient';
import { ReimbursementPayoutForm, type PayoutFiguresRefresh } from './ReimbursementPayoutStaff';
import { ReimbursementPayoutCorrection } from './ReimbursementPayoutCorrection';
import type { ReimbursementCorrectionClient } from './reimbursementPayoutCorrectionClient';
import {
  expenseAdvanceClient,
  type ExpenseAdvanceClient,
  type ExpenseAdvanceEmployee,
  type ExpenseAdvanceListItem,
  type ExpenseAdvancePage,
} from './expenseAdvanceClient';
import {
  applyExpenseAdvanceLabel,
  applyExpenseAdvanceMeaning,
  checkExpenseAdvanceApplicationLabel,
  checkExpenseAdvanceLabel,
  checkExpenseAdvanceReturnLabel,
  classifyExpenseAdvanceFailure,
  expenseAdvanceApplicationLockedMessage,
  expenseAdvanceApplicationNotRecordedMessage,
  expenseAdvanceApplicationRefreshMessage,
  expenseAdvanceLockedMessage,
  expenseAdvanceNotice,
  expenseAdvanceNotRecordedMessage,
  expenseAdvanceRefreshMessage,
  expenseAdvanceReturnLockedMessage,
  expenseAdvanceReturnNotRecordedMessage,
  expenseAdvanceReturnRefreshMessage,
  issueExpenseAdvanceLabel,
  issueExpenseAdvanceMeaning,
  returnExpenseAdvanceLabel,
  returnExpenseAdvanceMeaning,
  reusedExpenseAdvanceApplicationMessage,
  reusedExpenseAdvanceMessage,
  reusedExpenseAdvanceReturnMessage,
  uncertainExpenseAdvanceApplicationMessage,
  uncertainExpenseAdvanceMessage,
  uncertainExpenseAdvanceReturnMessage,
} from './expenseAdvanceRecovery';

type HeldCash = {
  key: string;
  employeeId?: string;
  advanceId?: string;
  accountId: string;
  amount: string;
  businessOn: string;
  recorded: boolean;
};

type HeldApplication = {
  key: string;
  purchaseId: string;
  advanceId: string;
  amount: string;
  recorded: boolean;
};

export type ExpenseAdvanceClose = { requestClose: () => void };

const emptyPage = <T,>(): ExpenseAdvancePage<T> => ({ items: [], page: 1, pageSize: 50, total: 0 });

export function ExpenseAdvanceEmployees({
  client = expenseAdvanceClient,
  payoutClient = reimbursementPayoutClient,
  correctionClient,
  accountClient = accountsClient,
  accounts,
  canRecord,
  canRecordPayout = false,
  canCorrectPayout = false,
  closeRef,
  onLeave,
  onRecorded,
  onPayoutCorrected,
}: {
  client?: ExpenseAdvanceClient;
  payoutClient?: ReimbursementPayoutClient;
  correctionClient?: ReimbursementCorrectionClient;
  accountClient?: AccountsClient;
  accounts: Account[];
  canRecord: boolean;
  canRecordPayout?: boolean;
  canCorrectPayout?: boolean;
  closeRef?: Ref<ExpenseAdvanceClose | null>;
  onLeave: () => void;
  onRecorded?: (receipt?: ReimbursementReceipt) => void | Promise<void>;
  onPayoutCorrected?: (accountIds: string[]) => Promise<void>;
}) {
  const [advances, setAdvances] = useState<ExpenseAdvancePage<ExpenseAdvanceListItem>>(emptyPage);
  const [employees, setEmployees] = useState<ExpenseAdvancePage<ExpenseAdvanceEmployee>>(emptyPage);
  const [advancePage, setAdvancePage] = useState(1);
  const [employeePage, setEmployeePage] = useState(1);
  const [returnPage, setReturnPage] = useState(1);
  const [outstanding, setOutstanding] = useState<ExpenseAdvancePage<ExpenseAdvanceListItem>>(emptyPage);
  const [chosenReturn, setChosenReturn] = useState<ExpenseAdvanceListItem | null>(null);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [employeeId, setEmployeeId] = useState('');
  const [issueAccountId, setIssueAccountId] = useState('');
  const [issueAmount, setIssueAmount] = useState('');
  const [issueDate, setIssueDate] = useState('');
  const [advanceId, setAdvanceId] = useState('');
  const [returnAccountId, setReturnAccountId] = useState('');
  const [returnAmount, setReturnAmount] = useState('');
  const [returnDate, setReturnDate] = useState('');
  const [issueHeld, setIssueHeld] = useState<HeldCash | null>(null);
  const [returnHeld, setReturnHeld] = useState<HeldCash | null>(null);
  const [issueError, setIssueError] = useState<string | null>(null);
  const [returnError, setReturnError] = useState<string | null>(null);
  const [submitting, setSubmitting] = useState(false);
  const [closeAsked, setCloseAsked] = useState(false);
  const [payoutDirty, setPayoutDirty] = useState(false);
  const [payoutHoldMessage, setPayoutHoldMessage] = useState<string | null>(null);
  const [correctionDirty, setCorrectionDirty] = useState(false);
  const [correctionHold, setCorrectionHold] = useState<string | null>(null);
  const payoutRefresh = useRef<PayoutFiguresRefresh | null>(null);
  const inflight = useRef(false);
  const issueDirty = employeeId !== '' || issueAccountId !== '' || issueAmount.trim() !== '' || issueDate !== '';
  const returnDirty = advanceId !== '' || returnAccountId !== '' || returnAmount.trim() !== '' || returnDate !== '';
  const holdMessage = issueHeld?.recorded
    ? expenseAdvanceRefreshMessage
    : issueHeld
      ? expenseAdvanceLockedMessage
      : returnHeld?.recorded
        ? expenseAdvanceReturnRefreshMessage
        : returnHeld
          ? expenseAdvanceReturnLockedMessage
          : payoutHoldMessage ?? correctionHold;
  const dirty = issueDirty || returnDirty || payoutDirty || correctionDirty;
  const guard = useLeaveGuard(holdMessage !== null || dirty);
  const locked = submitting || issueHeld !== null || returnHeld !== null;

  const loadHistory = useCallback(() => Promise.all([
    client.list({ page: advancePage }),
    canRecord ? client.listEmployees('', employeePage) : Promise.resolve(emptyPage<ExpenseAdvanceEmployee>()),
  ]), [advancePage, canRecord, client, employeePage]);

  const loadOutstanding = useCallback(() => (
    canRecord
      ? client.list({ outstandingOnly: true, page: returnPage })
      : Promise.resolve(emptyPage<ExpenseAdvanceListItem>())
  ), [canRecord, client, returnPage]);

  const reload = useCallback(async () => {
    const [listed, people, open] = await Promise.all([
      client.list({ page: advancePage }),
      canRecord ? client.listEmployees('', employeePage) : Promise.resolve(emptyPage<ExpenseAdvanceEmployee>()),
      loadOutstanding(),
    ]);
    setAdvances(listed);
    setEmployees(people);
    setOutstanding(open);
    setLoadError(null);
  }, [advancePage, canRecord, client, employeePage, loadOutstanding]);

  useEffect(() => {
    let cancelled = false;
    void loadHistory().then(
      ([listed, people]) => {
        if (!cancelled) {
          setAdvances(listed);
          setEmployees(people);
          setLoadError(null);
        }
      },
      (caught: unknown) => {
        if (!cancelled) {
          setLoadError(failureMessage(caught));
        }
      },
    );
    return () => {
      cancelled = true;
    };
  }, [loadHistory]);

  useEffect(() => {
    let cancelled = false;
    void loadOutstanding().then(
      (open) => {
        if (!cancelled) {
          setOutstanding(open);
          setLoadError(null);
        }
      },
      (caught: unknown) => {
        if (!cancelled) {
          setLoadError(failureMessage(caught));
        }
      },
    );
    return () => {
      cancelled = true;
    };
  }, [loadOutstanding]);

  const requestClose = useCallback(() => {
    if (holdMessage || dirty) {
      setCloseAsked(true);
      return;
    }
    onLeave();
  }, [dirty, holdMessage, onLeave]);

  useImperativeHandle(closeRef, () => ({ requestClose }), [requestClose]);

  function stay() {
    setCloseAsked(false);
    guard.stay();
  }

  function leave() {
    setCloseAsked(false);
    if (guard.pendingTo) {
      guard.leave();
      return;
    }
    onLeave();
  }

  async function refreshAfter(recorded: boolean, issue: boolean) {
    try {
      await reload();
      if (issue) {
        setIssueHeld(null);
        setEmployeeId('');
        setIssueAccountId('');
        setIssueAmount('');
        setIssueDate('');
        setIssueError(null);
      } else {
        setReturnHeld(null);
        setChosenReturn(null);
        setAdvanceId('');
        setReturnAccountId('');
        setReturnAmount('');
        setReturnDate('');
        setReturnError(null);
      }
    } catch {
      if (issue) {
        setIssueHeld((current) => (current ? { ...current, recorded: true } : current));
        setIssueError(expenseAdvanceRefreshMessage);
      } else if (recorded) {
        setReturnHeld((current) => (current ? { ...current, recorded: true } : current));
        setReturnError(expenseAdvanceReturnRefreshMessage);
      }
    }
  }

  async function submitIssue() {
    if (inflight.current || (locked && !issueHeld?.recorded)) {
      return;
    }
    if (issueHeld?.recorded) {
      setSubmitting(true);
      await refreshAfter(true, true);
      setSubmitting(false);
      return;
    }
    const body: HeldCash = issueHeld ?? {
      key: crypto.randomUUID(),
      employeeId,
      accountId: issueAccountId,
      amount: issueAmount.trim(),
      businessOn: issueDate,
      recorded: false,
    };
    if (!body.employeeId || !body.accountId || !isWholeAmd(body.amount, false) || !body.businessOn) {
      setIssueError('Choose an employee and an account, then enter a whole AMD amount and a business date.');
      return;
    }
    inflight.current = true;
    setSubmitting(true);
    setIssueError(null);
    setIssueHeld(body);
    try {
      await client.issue({
        employeeId: body.employeeId,
        accountId: body.accountId,
        amount: body.amount,
        businessOn: body.businessOn,
      }, body.key);
      await refreshAfter(true, true);
    } catch (caught) {
      const kind = classifyExpenseAdvanceFailure(caught);
      if (kind === 'rejected') {
        setIssueHeld(null);
        setIssueError(firstError(caught));
        return;
      }
      setIssueHeld({ ...body, recorded: false });
      setIssueError(kind === 'reused' ? reusedExpenseAdvanceMessage : uncertainExpenseAdvanceMessage);
    } finally {
      inflight.current = false;
      setSubmitting(false);
    }
  }

  async function checkIssue() {
    if (inflight.current || !issueHeld || issueHeld.recorded || submitting) {
      return;
    }
    setSubmitting(true);
    setIssueError(null);
    try {
      await client.resolveIssue(issueHeld.key);
      await refreshAfter(true, true);
    } catch (caught) {
      setIssueHeld({ ...issueHeld, recorded: false });
      setIssueError(recoveryError(caught, expenseAdvanceNotRecordedMessage, uncertainExpenseAdvanceMessage));
    } finally {
      setSubmitting(false);
    }
  }

  async function submitReturn() {
    if (inflight.current || (locked && !returnHeld?.recorded)) {
      return;
    }
    if (returnHeld?.recorded) {
      setSubmitting(true);
      await refreshAfter(true, false);
      setSubmitting(false);
      return;
    }
    const body: HeldCash = returnHeld ?? {
      key: crypto.randomUUID(),
      advanceId,
      accountId: returnAccountId,
      amount: returnAmount.trim(),
      businessOn: returnDate,
      recorded: false,
    };
    if (!body.advanceId || !body.accountId || !isWholeAmd(body.amount, false) || !body.businessOn) {
      setReturnError('Choose an advance and an account, then enter a whole AMD amount and a business date.');
      return;
    }
    inflight.current = true;
    setSubmitting(true);
    setReturnError(null);
    setReturnHeld(body);
    try {
      await client.returnCash({
        advanceId: body.advanceId,
        accountId: body.accountId,
        amount: body.amount,
        businessOn: body.businessOn,
      }, body.key);
      await refreshAfter(true, false);
    } catch (caught) {
      const kind = classifyExpenseAdvanceFailure(caught);
      if (kind === 'rejected') {
        setReturnHeld(null);
        setReturnError(firstError(caught));
        return;
      }
      setReturnHeld({ ...body, recorded: false });
      setReturnError(kind === 'reused' ? reusedExpenseAdvanceReturnMessage : uncertainExpenseAdvanceReturnMessage);
    } finally {
      inflight.current = false;
      setSubmitting(false);
    }
  }

  async function checkReturn() {
    if (inflight.current || !returnHeld || returnHeld.recorded || submitting) {
      return;
    }
    setSubmitting(true);
    setReturnError(null);
    try {
      await client.resolveReturn(returnHeld.key);
      await refreshAfter(true, false);
    } catch (caught) {
      setReturnHeld({ ...returnHeld, recorded: false });
      setReturnError(recoveryError(caught, expenseAdvanceReturnNotRecordedMessage, uncertainExpenseAdvanceReturnMessage));
    } finally {
      setSubmitting(false);
    }
  }

  const returnChoices = chosenReturn && !outstanding.items.some((item) => item.advanceId === chosenReturn.advanceId)
    ? [chosenReturn, ...outstanding.items]
    : outstanding.items;
  const selectedAdvance = returnChoices.find((item) => item.advanceId === (returnHeld?.advanceId ?? advanceId));

  return (
    <Box sx={{ display: 'flex', flexDirection: 'column', gap: 2, minHeight: 0, overflow: 'auto' }}>
      <Typography sx={{ fontSize: tokens.size.body }}>{expenseAdvanceNotice}</Typography>
      {loadError ? <Typography role="alert" sx={{ fontSize: tokens.size.body }}>{loadError}</Typography> : null}
      {canCorrectPayout && onPayoutCorrected ? (
        <ReimbursementPayoutCorrection
          payouts={payoutClient}
          client={correctionClient}
          accounts={accountClient}
          onDirtyChange={setCorrectionDirty}
          onHoldChange={setCorrectionHold}
          onCorrected={async (accountIds, figures) => {
            await Promise.all([onPayoutCorrected(accountIds), payoutRefresh.current?.refresh(figures)]);
          }}
        />
      ) : null}
      {canRecord ? (
        <Box sx={{ display: 'flex', flexDirection: 'column', gap: 1 }}>
          <Typography sx={{ fontSize: tokens.size.body, fontWeight: 700 }}>Issue an expense advance</Typography>
          <Typography sx={{ fontSize: tokens.size.body }}>{issueExpenseAdvanceMeaning}</Typography>
          <Select
            label="Employee"
            value={issueHeld?.employeeId ?? employeeId}
            disabled={locked}
            onChange={setEmployeeId}
            placeholder="Choose an employee"
            options={employees.items.map((employee) => ({ value: employee.id, label: employee.fullName }))}
          />
          {employees.total > employees.pageSize ? (
            <Pager page={employeePage} pageSize={employees.pageSize} total={employees.total} disabled={locked} onPage={setEmployeePage} previous="Previous employees" next="Next employees" />
          ) : null}
          <Select
            label="Account"
            value={issueHeld?.accountId ?? issueAccountId}
            disabled={locked}
            onChange={setIssueAccountId}
            placeholder="Choose an account"
            options={accounts.map((account) => ({ value: account.id, label: account.name }))}
          />
          <Field label="Amount" value={issueHeld?.amount ?? issueAmount} disabled={locked} onChange={setIssueAmount} />
          <Field label="Business date" value={issueHeld?.businessOn ?? issueDate} disabled={locked} onChange={setIssueDate} type="date" />
          {issueError ? <Typography role="alert" sx={{ fontSize: tokens.size.body }}>{issueError}</Typography> : null}
          <Box sx={{ display: 'flex', gap: 1, flexWrap: 'wrap' }}>
            <Button variant="contained" disabled={submitting || (locked && !issueHeld?.recorded)} onClick={() => void submitIssue()}>
              {issueHeld?.recorded ? 'Refresh the advance figures' : issueExpenseAdvanceLabel}
            </Button>
            {issueHeld && !issueHeld.recorded ? (
              <Button variant="outlined" disabled={submitting} onClick={() => void checkIssue()}>{checkExpenseAdvanceLabel}</Button>
            ) : null}
          </Box>
        </Box>
      ) : null}
      {canRecord ? (
        <Box sx={{ display: 'flex', flexDirection: 'column', gap: 1 }}>
          <Typography sx={{ fontSize: tokens.size.body, fontWeight: 700 }}>Record unused cash returned</Typography>
          <Typography sx={{ fontSize: tokens.size.body }}>{returnExpenseAdvanceMeaning}</Typography>
          {returnChoices.length === 0 ? <Typography sx={{ fontSize: tokens.size.body }}>No expense advance still holds cash.</Typography> : null}
          {returnChoices.length > 0 ? (
            <Select
              label="Expense advance"
              value={returnHeld?.advanceId ?? advanceId}
              disabled={locked}
              onChange={(id) => {
                setAdvanceId(id);
                setChosenReturn(returnChoices.find((item) => item.advanceId === id) ?? null);
              }}
              placeholder="Choose an advance"
              options={returnChoices.map((item) => ({ value: item.advanceId, label: `${item.employeeName} · held ${money(item.held)} · issued ${item.businessOn}` }))}
            />
          ) : null}
          {outstanding.total > outstanding.pageSize ? (
            <Pager page={returnPage} pageSize={outstanding.pageSize} total={outstanding.total} disabled={locked} onPage={setReturnPage} previous="Previous outstanding advances" next="Next outstanding advances" />
          ) : null}
          {selectedAdvance ? <Typography sx={{ fontSize: tokens.size.body }}>{`Still held: ${money(selectedAdvance.held)}`}</Typography> : null}
          <Select
            label="Receiving account"
            value={returnHeld?.accountId ?? returnAccountId}
            disabled={locked}
            onChange={setReturnAccountId}
            placeholder="Choose an account"
            options={accounts.map((account) => ({ value: account.id, label: account.name }))}
          />
          <Field label="Amount returned" value={returnHeld?.amount ?? returnAmount} disabled={locked} onChange={setReturnAmount} />
          <Field label="Return date" value={returnHeld?.businessOn ?? returnDate} disabled={locked} onChange={setReturnDate} type="date" />
          {returnError ? <Typography role="alert" sx={{ fontSize: tokens.size.body }}>{returnError}</Typography> : null}
          <Box sx={{ display: 'flex', gap: 1, flexWrap: 'wrap' }}>
            <Button variant="contained" disabled={submitting || returnChoices.length === 0 || (locked && !returnHeld?.recorded)} onClick={() => void submitReturn()}>
              {returnHeld?.recorded ? 'Refresh the advance figures' : returnExpenseAdvanceLabel}
            </Button>
            {returnHeld && !returnHeld.recorded ? (
              <Button variant="outlined" disabled={submitting} onClick={() => void checkReturn()}>{checkExpenseAdvanceReturnLabel}</Button>
            ) : null}
          </Box>
        </Box>
      ) : null}
      {canRecordPayout ? (
        <ReimbursementPayoutForm
          accounts={accounts}
          client={payoutClient}
          canRecord={canRecordPayout}
          onDirtyChange={setPayoutDirty}
          onHoldChange={setPayoutHoldMessage}
          onRecorded={onRecorded}
          refreshRef={payoutRefresh}
        />
      ) : null}
      <Typography sx={{ fontSize: tokens.size.body, fontWeight: 700 }}>Expense advances</Typography>
      {advances.items.length === 0 ? <Typography sx={{ fontSize: tokens.size.body }}>No expense advance is recorded.</Typography> : null}
      {advances.items.map((item) => (
        <Typography key={item.advanceId} sx={{ fontSize: tokens.size.body }}>
          {`${item.employeeName} · issued ${money(item.issued)} · applied ${money(item.applied)} · returned ${money(item.returned)} · still held ${money(item.held)}`}
        </Typography>
      ))}
      {advances.total > advances.pageSize ? (
        <Pager page={advancePage} pageSize={advances.pageSize} total={advances.total} disabled={locked} onPage={setAdvancePage} previous="Previous advances" next="Next advances" />
      ) : null}
      <StayDialog
        open={holdMessage !== null && (closeAsked || guard.pendingTo !== null)}
        message={holdMessage ?? ''}
        onStay={stay}
      />
      <LeaveDialog open={holdMessage === null && (closeAsked || guard.pendingTo !== null)} onStay={stay} onLeave={leave} />
    </Box>
  );
}

export function ExpenseAdvanceApplicationForm({
  client = expenseAdvanceClient,
  purchases,
  detail,
  canApply,
  onDirtyChange,
  onHoldChange,
  onChanged,
}: {
  client?: ExpenseAdvanceClient;
  purchases: PurchaseClient;
  detail: PurchaseDetail;
  canApply: boolean;
  onDirtyChange: (dirty: boolean) => void;
  onHoldChange: (message: string | null) => void;
  onChanged: (detail: PurchaseDetail) => void;
}) {
  const [selection, setSelection] = useState<ExpenseAdvanceListItem[]>([]);
  const [page, setPage] = useState(1);
  const [total, setTotal] = useState(0);
  const [loading, setLoading] = useState(canApply);
  const [selectionError, setSelectionError] = useState<string | null>(null);
  const [advanceId, setAdvanceId] = useState('');
  const [amount, setAmount] = useState('');
  const [held, setHeld] = useState<HeldApplication | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [submitting, setSubmitting] = useState(false);
  const inflight = useRef(false);
  const dirty = advanceId !== '' || amount.trim() !== '';
  const holdMessage = held?.recorded
    ? expenseAdvanceApplicationRefreshMessage
    : held
      ? expenseAdvanceApplicationLockedMessage
      : null;
  const locked = submitting || held !== null;

  useEffect(() => {
    onDirtyChange(holdMessage === null && dirty);
  }, [dirty, holdMessage, onDirtyChange]);

  useEffect(() => {
    onHoldChange(holdMessage);
  }, [holdMessage, onHoldChange]);

  useEffect(() => {
    if (!canApply) {
      return undefined;
    }
    let cancelled = false;
    void client.list({ outstandingOnly: true, page }).then(
      (result) => {
        if (cancelled) {
          return;
        }
        setSelection(result.items);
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
  }, [canApply, client, detail.appliedAmount, detail.remainingAmount, page]);

  if (!canApply) {
    return null;
  }

  const selected = selection.find((item) => item.advanceId === (held?.advanceId ?? advanceId)) ?? null;

  async function refreshPurchase() {
    try {
      const next = await purchases.get(detail.id);
      if (next.id !== detail.id) {
        setHeld((current) => (current ? { ...current, recorded: true } : current));
        setError(expenseAdvanceApplicationRefreshMessage);
        return;
      }
      setHeld(null);
      setAdvanceId('');
      setAmount('');
      setError(null);
      onChanged(next);
    } catch {
      setHeld((current) => (current ? { ...current, recorded: true } : current));
      setError(expenseAdvanceApplicationRefreshMessage);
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
    const body: HeldApplication = held ?? {
      key: crypto.randomUUID(),
      purchaseId: detail.id,
      advanceId,
      amount: amount.trim(),
      recorded: false,
    };
    if (!body.advanceId || !isWholeAmd(body.amount, false)) {
      setError('Choose an advance and enter a whole AMD amount.');
      return;
    }
    inflight.current = true;
    setSubmitting(true);
    setError(null);
    setHeld(body);
    try {
      const result = await client.apply({ advanceId: body.advanceId, purchaseId: body.purchaseId, amount: body.amount }, body.key);
      if (result.purchaseId !== detail.id) {
        setHeld({ ...body, recorded: false });
        setError(uncertainExpenseAdvanceApplicationMessage);
        return;
      }
      await refreshPurchase();
    } catch (caught) {
      const kind = classifyExpenseAdvanceFailure(caught);
      if (kind === 'rejected') {
        setHeld(null);
        setError(firstError(caught));
        return;
      }
      setHeld({ ...body, recorded: false });
      setError(kind === 'reused' ? reusedExpenseAdvanceApplicationMessage : uncertainExpenseAdvanceApplicationMessage);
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
      const result = await client.resolveApplication(held.key);
      if (result.purchaseId !== detail.id) {
        setError(uncertainExpenseAdvanceApplicationMessage);
        return;
      }
      await refreshPurchase();
    } catch (caught) {
      setHeld({ ...held, recorded: false });
      setError(recoveryError(caught, expenseAdvanceApplicationNotRecordedMessage, uncertainExpenseAdvanceApplicationMessage));
    } finally {
      setSubmitting(false);
    }
  }

  return (
    <Box sx={{ display: 'flex', flexDirection: 'column', gap: 1 }}>
      <Typography sx={{ fontSize: tokens.size.body, fontWeight: 700 }}>Apply an employee advance</Typography>
      <Typography sx={{ fontSize: tokens.size.body }}>{applyExpenseAdvanceMeaning}</Typography>
      <Typography sx={{ fontSize: tokens.size.body }}>{expenseAdvanceNotice}</Typography>
      {loading ? <Typography sx={{ fontSize: tokens.size.body }}>Loading expense advances</Typography> : null}
      {selectionError ? <Typography role="alert" sx={{ fontSize: tokens.size.body }}>{selectionError}</Typography> : null}
      {!loading && selection.length === 0 ? <Typography sx={{ fontSize: tokens.size.body }}>No expense advance still holds cash.</Typography> : null}
      {selection.length > 0 ? (
        <Select
          label="Employee advance"
          value={held?.advanceId ?? advanceId}
          disabled={locked}
          onChange={setAdvanceId}
          placeholder="Choose an advance"
          options={selection.map((item) => ({ value: item.advanceId, label: `${item.employeeName} · held ${money(item.held)}` }))}
        />
      ) : null}
      {selected ? <Typography sx={{ fontSize: tokens.size.body }}>{`Held by employee: ${money(selected.held)}`}</Typography> : null}
      <Typography sx={{ fontSize: tokens.size.body }}>{`Remaining on purchase: ${money(detail.remainingAmount)}`}</Typography>
      {total > 50 ? (
        <Pager page={page} pageSize={50} total={total} disabled={locked} onPage={(next) => { setLoading(true); setPage(next); }} previous="Previous advances" next="Next advances" />
      ) : null}
      {selection.length > 0 ? <Field label="Amount to apply" value={held?.amount ?? amount} disabled={locked} onChange={setAmount} /> : null}
      {error ? <Typography role="alert" sx={{ fontSize: tokens.size.body }}>{error}</Typography> : null}
      {selection.length > 0 ? (
        <Box sx={{ display: 'flex', gap: 1, flexWrap: 'wrap' }}>
          <Button variant="contained" disabled={submitting || (locked && !held?.recorded)} onClick={() => void submit()}>
            {held?.recorded ? refreshPurchaseDetailsLabel : applyExpenseAdvanceLabel}
          </Button>
          {held && !held.recorded ? (
            <Button variant="outlined" disabled={submitting} onClick={() => void check()}>{checkExpenseAdvanceApplicationLabel}</Button>
          ) : null}
        </Box>
      ) : null}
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

function Field({ label, value, disabled, onChange, type = 'text' }: { label: string; value: string; disabled: boolean; onChange: (value: string) => void; type?: string }) {
  return (
    <Box component="label" sx={{ display: 'flex', flexDirection: 'column', gap: 0.5, fontSize: tokens.size.body }}>
      {label}
      <Box component="input" aria-label={label} type={type} value={value} disabled={disabled} onChange={(event) => onChange(event.target.value)} sx={fieldSx} />
    </Box>
  );
}

function Pager({ page, pageSize, total, disabled, onPage, previous, next }: { page: number; pageSize: number; total: number; disabled: boolean; onPage: (page: number) => void; previous: string; next: string }) {
  return (
    <Box sx={{ display: 'flex', gap: 1 }}>
      <Button size="small" variant="outlined" disabled={page <= 1 || disabled} onClick={() => onPage(page - 1)}>{previous}</Button>
      <Button size="small" variant="outlined" disabled={page * pageSize >= total || disabled} onClick={() => onPage(page + 1)}>{next}</Button>
    </Box>
  );
}

function StayDialog({ open, message, onStay }: { open: boolean; message: string; onStay: () => void }) {
  return (
    <Dialog open={open} onClose={onStay} transitionDuration={0}>
      <DialogTitle>This request is still unresolved</DialogTitle>
      <DialogContent><Typography sx={{ fontSize: tokens.size.body }}>{message}</Typography></DialogContent>
      <DialogActions><Button variant="outlined" onClick={onStay}>Stay</Button></DialogActions>
    </Dialog>
  );
}

function LeaveDialog({ open, onStay, onLeave }: { open: boolean; onStay: () => void; onLeave: () => void }) {
  return (
    <Dialog open={open} onClose={onStay} transitionDuration={0}>
      <DialogTitle>You have unsaved changes</DialogTitle>
      <DialogContent><Typography sx={{ fontSize: tokens.size.body }}>Leave this draft? Unsaved edits will be discarded.</Typography></DialogContent>
      <DialogActions>
        <Button variant="outlined" onClick={onStay}>Stay</Button>
        <Button onClick={onLeave}>Leave</Button>
      </DialogActions>
    </Dialog>
  );
}

function recoveryError(caught: unknown, unconfirmed: string, pending: string): string {
  if (caught instanceof ApiRequestError && caught.status === 404) {
    return unconfirmed;
  }
  return pending;
}

function money(value: string): string {
  return `${formatStoredDecimal(value)} AMD`;
}

function firstError(error: unknown): string {
  if (error instanceof ApiRequestError && error.errors) {
    const message = Object.values(error.errors).flat().find((item) => item);
    if (message) {
      return message;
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
