import { useLayoutEffect, useRef, useState, type FormEvent } from 'react';
import { Alert, Box, Button, Checkbox, Dialog, DialogActions, DialogContent, DialogTitle, FormControlLabel, Paper, Stack, TextField, Typography } from '@mui/material';
import { ApiRequestError, failureMessage, fieldError, type CurrentUser } from '../api/client';
import { formatStoredDecimal } from '../../shared/money/formatStoredDecimal';
import { useLeaveGuard } from '../work/useLeaveGuard';
import { viewAccountsPermission, type AccountHistory, type AccountList } from './accountClient';
import { EmployeeReference } from './SalaryEmployeeReference';
import { SyntheticNotice } from './financeProfile';
import { SearchResults } from './SalarySearchResults';
import { SalaryAdvancePanel, type AdvanceMode } from './SalaryAdvancePanel';
import { applyAdvancePermission, recordAdvancePermission } from './salaryAdvanceClient';
import { recordSalaryPaymentLabel, SalaryPaymentConfirmation, SalaryPaymentForm, SalarySettlementPanel, type PaymentFigures } from './SalaryPaymentPanels';
import {
  salaryPaymentClient, salaryRecordPaymentPermission, type SalaryPaymentClient, type SalaryPaymentDraft,
  type SalaryPaymentReceipt, type SalaryPaymentRequest, type SalarySettlement,
} from './salaryPaymentClient';
import {
  salaryApprovePermission, salaryClient, salaryComponents, salaryPreparePermission, salaryViewPermission,
  type SalaryClient, type SalaryComponents, type SalaryDetail, type SalaryEmployee, type SalaryIntent, type SalaryPage, type SalaryPeriod,
  type SalaryReceiptKey,
} from './salaryClient';

const emptyComponents: SalaryComponents = { basePay: '', overtimeHours: '0', overtimeRate: '0', jobPay: '0', bonus: '0', deductions: '0' };
const unavailable = 'Salary access is unavailable. If you were approving, the server may have denied approval because it could not verify eligibility.';

export function SalaryWorkspace({ user, client = salaryClient, paymentClient = salaryPaymentClient }: {
  user: CurrentUser; client?: SalaryClient; paymentClient?: SalaryPaymentClient;
}) {
  return <SalarySession key={user.id} user={user} client={client} paymentClient={paymentClient} />;
}

// Keep only the opaque receipt address across a same-user permission refresh. The
// workspace (including all loaded salary facts) unmounts if salary view is lost.
function SalarySession({ user, client, paymentClient }: { user: CurrentUser; client: SalaryClient; paymentClient: SalaryPaymentClient }) {
  const [receiptOnly, setReceiptOnly] = useState<SalaryReceiptKey | null>(null);
  const [paymentKey, setPaymentKey] = useState<string | null>(null);
  const [advanceMode, setAdvanceMode] = useState<AdvanceMode | null>(null);
  // Only an opaque recovery address may survive loss of authority in this user session.
  const [advanceKey, setAdvanceKey] = useState<string | null>(null);
  if (!user.permissions.includes(salaryViewPermission)) {
    return <Alert severity="warning" sx={{ m: 3 }}>Salary access is unavailable.</Alert>;
  }
  const canRecord = user.permissions.includes(salaryRecordPaymentPermission) && user.permissions.includes(viewAccountsPermission);
  const canIssue = user.permissions.includes(recordAdvancePermission) && user.permissions.includes(viewAccountsPermission);
  const canApply = user.permissions.includes(applyAdvancePermission);
  if (advanceMode) {
    const writable = advanceMode === 'record' ? canIssue : canApply;
    return <SalaryAdvancePanel key={`${advanceMode}:${writable}`} mode={advanceMode} writable={writable}
      originalKey={advanceKey} rememberKey={setAdvanceKey} close={() => { setAdvanceKey(null); setAdvanceMode(null); }} />;
  }
  return <Workspace client={client} paymentClient={paymentClient} canRecord={canRecord}
    canIssue={canIssue} openAdvances={setAdvanceMode}
    paymentKey={paymentKey} setPaymentKey={setPaymentKey} canPrepare={user.permissions.includes(salaryPreparePermission)}
    canApprove={user.permissions.includes(salaryApprovePermission)} receiptOnly={receiptOnly} setReceiptOnly={setReceiptOnly} />;
}

type Held = { intent: SalaryIntent; retry: boolean };
type Detail = { kind: 'loaded'; value: SalaryDetail } | { kind: 'readRequired'; id: string };
type Settlement = { employee: SalaryEmployee; value: SalarySettlement };
type ConfirmedPayment = { kind: 'confirmed'; key: string; receipt: SalaryPaymentReceipt; figures?: PaymentFigures; failedHistoryPage?: number };
type Payment =
  | { kind: 'draft'; accounts: AccountList | null }
  | { kind: 'pending'; request: SalaryPaymentRequest; retry: boolean }
  | { kind: 'receiptOnly'; key: string }
  | ConfirmedPayment;

function matchHistory(history: AccountHistory, paymentId: string): PaymentFigures['history'] {
  return {
    page: history.page,
    hasNext: history.page * history.pageSize < history.totalCount,
    entry: history.entries.find((entry) => entry.id === paymentId && entry.direction === 'out'),
  };
}

function Workspace({ client, canPrepare, canApprove, receiptOnly, setReceiptOnly, paymentClient, canRecord, paymentKey, setPaymentKey, canIssue, openAdvances }: {
  client: SalaryClient;
  canPrepare: boolean;
  canApprove: boolean;
  receiptOnly: SalaryReceiptKey | null;
  setReceiptOnly: (receipt: SalaryReceiptKey | null) => void;
  paymentClient: SalaryPaymentClient;
  canRecord: boolean;
  paymentKey: string | null;
  setPaymentKey: (key: string | null) => void;
  canIssue: boolean;
  openAdvances: (mode: AdvanceMode) => void;
}) {
  const [search, setSearch] = useState('');
  const [filterMonth, setFilterMonth] = useState('');
  const [results, setResults] = useState<{ page: SalaryPage<SalaryPeriod>; search: string; month: string } | null>(null);
  const [employeeSearch, setEmployeeSearch] = useState('');
  const [employees, setEmployees] = useState<{ page: SalaryPage<SalaryEmployee>; search: string } | null>(null);
  const [employee, setEmployee] = useState<SalaryEmployee | null>(null);
  const [month, setMonth] = useState('');
  const [mode, setMode] = useState<'read' | 'create' | 'edit'>('read');
  const [components, setComponents] = useState(emptyComponents);
  const [detail, setDetail] = useState<Detail | null>(null);
  const [reviewed, setReviewed] = useState(false);
  const [held, setHeld] = useState<Held | null>(null);
  const [denied, setDenied] = useState(false);
  const [busy, setBusy] = useState(false);
  const [message, setMessage] = useState('');
  const [error, setError] = useState('');
  const [settlement, setSettlement] = useState<Settlement | null>(null);
  const [payment, setPayment] = useState<Payment | null>(() => paymentKey ? { kind: 'receiptOnly', key: paymentKey } : null);
  const [hadPaymentAccess, setHadPaymentAccess] = useState(canRecord);
  if (hadPaymentAccess !== canRecord) {
    setHadPaymentAccess(canRecord);
    // Discard payment-only data without remounting the salary draft/approval workflow.
    if (!canRecord && payment) {
      setPayment(paymentKey ? { kind: 'receiptOnly', key: paymentKey } : null);
      setError('');
    }
  }
  const inFlight = useRef(false);
  const mounted = useRef(false);
  const paymentAccess = useRef<AbortSignal | null>(null);
  useLayoutEffect(() => {
    mounted.current = true;
    return () => { mounted.current = false; };
  }, []);
  useLayoutEffect(() => {
    if (!canRecord) return;
    const access = new AbortController();
    paymentAccess.current = access.signal;
    // Disregard responses from the prior authority even if it is restored in the meantime.
    return () => {
      access.abort();
      paymentAccess.current = null;
    };
  }, [canRecord]);
  const guard = useLeaveGuard(held !== null || receiptOnly !== null || payment?.kind === 'pending' || payment?.kind === 'receiptOnly');

  function clearSalaryFacts() {
    setHeld(null);
    setDetail(null);
    setResults(null);
    setEmployees(null);
    setEmployee(null);
    setMode('read');
    setSearch('');
    setFilterMonth('');
    setEmployeeSearch('');
    setMonth('');
    setComponents(emptyComponents);
    setReviewed(false);
    setSettlement(null);
    setMessage('');
    setError('');
  }

  function handleDenial(caught: unknown, receipt?: SalaryReceiptKey) {
    if (!accessDenied(caught)) return false;
    clearSalaryFacts();
    setPayment(null);
    if (receipt) setReceiptOnly(receipt);
    else setDenied(true);
    return true;
  }

  async function run(action: () => Promise<void>) {
    if (inFlight.current || denied) return;
    inFlight.current = true;
    setBusy(true);
    setMessage('');
    setError('');
    try {
      await action();
    } catch (caught) {
      if (mounted.current && !handleDenial(caught)) setError(failureMessage(caught));
    } finally {
      inFlight.current = false;
      setBusy(false);
    }
  }

  function findPeriods(name: string, period: string, page: number) {
    return run(async () => {
      setResults(null);
      setResults({ page: await client.periods(name, period, page), search: name, month: period });
    });
  }

  function findEmployees(name: string, page: number) {
    if (!canPrepare) return;
    void run(async () => {
      setEmployees(null);
      setEmployees({ page: await client.employees(name, page), search: name });
    });
  }

  function show(next: SalaryDetail) {
    setDetail({ kind: 'loaded', value: next });
    setSettlement(null);
    setReviewed(false);
    setMode('read');
  }

  async function read(id: string) {
    setMode('read');
    setDetail({ kind: 'readRequired', id });
    setSettlement(null);
    setReviewed(false);
    show(await client.detail(id));
  }

  function accept(next: SalaryDetail, kind: SalaryIntent['kind']) {
    setHeld(null);
    setReceiptOnly(null);
    setResults(null);
    show(next);
    setMessage(kind === 'approve' ? 'Salary approved. One obligation was recorded; no payment was made.' :
      'Draft creation confirmed. Saving a draft does not create an obligation.');
  }

  async function post(intent: SalaryIntent) {
    setHeld({ intent, retry: false });
    try {
      accept(await client.submit(intent), intent.kind);
    } catch (caught) {
      if (handleDenial(caught, receiptKey(intent))) return;
      if (caught instanceof ApiRequestError && (caught.status === 400 || caught.code === 'CONCURRENCY_CONFLICT')) {
        setHeld(null);
        if (intent.kind === 'approve') {
          setDetail({ kind: 'readRequired', id: intent.id });
          setReviewed(false);
          setError('This draft could not be approved as reviewed. Read the current version and review it again.');
        } else {
          setError(salaryError(caught));
        }
        return;
      }
      setError('The result is uncertain. Check for the original receipt before trying again.');
    }
  }

  function recover(receipt: SalaryReceiptKey, pending?: SalaryIntent) {
    void run(async () => {
      if (pending) setHeld({ intent: pending, retry: false });
      try {
        accept(await client.recover(receipt), receipt.kind);
      } catch (caught) {
        if (handleDenial(caught, receipt)) return;
        if (caught instanceof ApiRequestError && caught.status === 404) {
          if (pending) {
            setHeld({ intent: pending, retry: true });
            setError('No receipt was found yet. Check again, or explicitly retry the identical request.');
          } else {
            setError('No receipt was found yet. Check again; this request cannot be resubmitted here.');
          }
        } else {
          setError('The receipt could not be checked. Check again before retrying.');
        }
      }
    });
  }

  async function edit(current: SalaryDetail) {
    try {
      show(await client.edit(current.id, current.version, components));
      setMessage('Draft updated.');
    } catch (caught) {
      if (handleDenial(caught)) return;
      if (caught instanceof ApiRequestError && caught.status === 400) {
        setError(salaryError(caught));
        return;
      }
      try {
        await read(current.id);
        setMessage('The edit was not confirmed. The current server version is shown. Review it before editing again.');
      } catch (readError) {
        if (!handleDenial(readError)) setError('The edit was not confirmed. Read the current version before editing again.');
      }
    }
  }

  function save(event: FormEvent) {
    event.preventDefault();
    if (!canPrepare || held || receiptOnly) return;
    if (mode === 'create' && employee) {
      void run(() => post({ kind: 'create', body: { employeeId: employee.employeeId, month, components, idempotencyKey: crypto.randomUUID() } }));
    } else if (mode === 'edit' && detail?.kind === 'loaded' && detail.value.status === 'draft') {
      const current = detail.value;
      void run(() => edit(current));
    }
  }

  function startCreate() {
    setMode('create');
    setDetail(null);
    setSettlement(null);
    setEmployee(null);
    setEmployees(null);
    setMonth('');
    setComponents(emptyComponents);
    setError('');
    setMessage('');
  }

  async function readSettlement({ employeeId, employeeName }: SalaryEmployee) {
    setSettlement(null);
    const value = await paymentClient.settlement(employeeId);
    setSettlement({ employee: { employeeId, employeeName }, value });
  }

  function findFundingAccounts(search: string) {
    const access = paymentAccess.current;
    if (!access) return;
    void run(async () => {
      setPayment({ kind: 'draft', accounts: null });
      try {
        const accounts = await paymentClient.accounts(search);
        if (!access.aborted) setPayment({ kind: 'draft', accounts });
      } catch (caught) {
        if (!access.aborted) throw caught;
      }
    });
  }

  function paymentReceiptOnly(key: string) {
    clearSalaryFacts();
    setPayment({ kind: 'receiptOnly', key });
  }

  async function refreshPayment(confirmed: ConfirmedPayment, access: AbortSignal | null = paymentAccess.current) {
    if (!access || access.aborted) return;
    const { receipt, key } = confirmed;
    setPayment({ kind: 'confirmed', key, receipt });
    const [dues, account, history] = await Promise.allSettled([
      paymentClient.settlement(receipt.employeeId), paymentClient.account(receipt.accountId), paymentClient.history(receipt.accountId),
    ]);
    if (access.aborted) return;
    if ([dues, account, history].some((result) => result.status === 'rejected' && accessDenied(result.reason))) {
      paymentReceiptOnly(key);
    } else if (dues.status === 'fulfilled' && account.status === 'fulfilled' && history.status === 'fulfilled') {
      setPayment({ kind: 'confirmed', key, receipt, figures: {
        settlement: dues.value, account: account.value, history: matchHistory(history.value, receipt.paymentId),
      } });
    } else {
      setError('The receipt is confirmed, but the latest salary dues or account figures could not be refreshed. Retry the reads only.');
    }
  }

  async function readHistoryPage(confirmed: ConfirmedPayment, page: number) {
    const access = paymentAccess.current;
    const { figures, receipt, key } = confirmed;
    if (!access || !figures) return;
    try {
      const history = await paymentClient.history(receipt.accountId, page);
      if (access.aborted) return;
      setPayment({ ...confirmed, failedHistoryPage: undefined, figures: { ...figures, history: matchHistory(history, receipt.paymentId) } });
    } catch (caught) {
      if (access.aborted) return;
      if (accessDenied(caught)) paymentReceiptOnly(key);
      else setPayment({ ...confirmed, failedHistoryPage: page });
    }
  }

  async function postPayment(request: SalaryPaymentRequest) {
    const access = paymentAccess.current;
    if (!access) return;
    const key = request.idempotencyKey;
    setPaymentKey(key);
    setPayment({ kind: 'pending', request, retry: false });
    let receipt: SalaryPaymentReceipt;
    try {
      receipt = await paymentClient.record(request);
    } catch (caught) {
      if (access.aborted) return;
      if (accessDenied(caught) || (caught instanceof ApiRequestError && caught.status === 422)) {
        paymentReceiptOnly(key);
      } else if (caught instanceof ApiRequestError && caught.status === 400) {
        setPayment(null);
        setPaymentKey(null);
        setSettlement(null);
        const reason = ['allocations', 'amount', 'accountId', 'businessOn'].map((field) => fieldError(caught, field)).find(Boolean);
        setError(`Payment was not recorded. ${reason ?? 'The server rejected the reviewed entry.'} Read the current settlement before reviewing another entry.`);
      } else {
        setError('The result is uncertain. Check the original receipt before trying again.');
      }
      return;
    }
    await refreshPayment({ kind: 'confirmed', key, receipt }, access);
  }

  async function recoverPayment(key: string, request?: SalaryPaymentRequest) {
    const access = paymentAccess.current;
    if (!access) return;
    if (request) setPayment({ kind: 'pending', request, retry: false });
    let receipt: SalaryPaymentReceipt;
    try {
      receipt = await paymentClient.recover(key);
    } catch (caught) {
      if (access.aborted) return;
      if (accessDenied(caught)) {
        paymentReceiptOnly(key);
      } else if (caught instanceof ApiRequestError && caught.status === 404) {
        if (request) setPayment({ kind: 'pending', request, retry: true });
        setError(request
          ? 'No receipt was found yet. Check again or explicitly retry the identical request.'
          : 'No receipt was found yet. Check again; this request cannot be resubmitted here.');
      } else {
        setError('The receipt could not be checked. Check again before retrying.');
      }
      return;
    }
    await refreshPayment({ kind: 'confirmed', key, receipt }, access);
  }

  if (denied) return <Alert severity="warning" sx={{ m: 3 }}>{unavailable}</Alert>;
  const form = canPrepare && mode !== 'read';
  const record = detail?.kind === 'loaded' ? detail.value : null;
  const breakdown = record?.openingArrears ? null : record?.components;
  const canResolve = held?.intent.kind === 'approve' ? canApprove : canPrepare;

  return (
    <Stack spacing={2} sx={{ p: 3, maxWidth: 1160, mx: 'auto' }}>
      <Box>
        <Typography variant="h5" component="h1">Salary periods</Typography>
        <Typography variant="body2"><SyntheticNotice />Saving a draft creates no obligation. Approval records an obligation, not a payment.</Typography>
      </Box>
      {error && <Alert severity="warning">{error}</Alert>}
      {message && <Alert severity="success" role="status">{message}</Alert>}
      {payment ? (
        <>
          {payment.kind === 'draft' && canRecord && settlement && <SalaryPaymentForm
            employee={settlement.employee} settlement={settlement.value} accounts={payment.accounts} busy={busy}
            onSearch={findFundingAccounts} onCancel={() => { setPayment(null); setError(''); }}
            onRecord={(draft: SalaryPaymentDraft) => void run(() => postPayment({ ...draft, idempotencyKey: crypto.randomUUID() }))} />}
          {(payment.kind === 'pending' || payment.kind === 'receiptOnly') && <Paper variant="outlined" sx={{ p: 2 }}>
            {payment.kind === 'receiptOnly'
              ? <Alert severity="warning">Access to this request is unavailable. Only a read-only check of the original receipt is possible once authorized. The server checks recorder eligibility.</Alert>
              : <Typography>Do not start another payment while this result is uncertain.</Typography>}
            <Stack direction="row" spacing={1} sx={{ mt: 1 }}>
              <Button variant="outlined" disabled={busy || !canRecord} onClick={() => {
                void run(() => payment.kind === 'pending'
                  ? recoverPayment(payment.request.idempotencyKey, payment.request)
                  : recoverPayment(payment.key));
              }}>Check original receipt</Button>
              {payment.kind === 'pending' && payment.retry && canRecord && <Button disabled={busy}
                onClick={() => void run(() => postPayment(payment.request))}>Retry identical request</Button>}
            </Stack>
          </Paper>}
          {payment.kind === 'confirmed' && canRecord && <>
            <SalaryPaymentConfirmation receipt={payment.receipt} figures={payment.figures} employeeName={settlement?.employee.employeeName}
              months={Object.fromEntries((payment.figures?.settlement ?? settlement?.value)?.periods.map((period) => [period.periodId, period.month]) ?? [])}
              busy={busy} failedHistoryPage={payment.failedHistoryPage} onHistoryPage={(page) => void run(() => readHistoryPage(payment, page))} />
            <Stack direction="row" spacing={1}>
              {payment.figures ? <Button disabled={busy} onClick={() => {
                if (settlement && payment.figures) setSettlement({ ...settlement, value: payment.figures.settlement });
                setPayment(null);
                setPaymentKey(null);
              }}>Back to salary periods</Button> : <Button variant="outlined" disabled={busy}
                onClick={() => void run(() => refreshPayment(payment))}>Refresh salary dues and account history</Button>}
            </Stack>
          </>}
        </>
      ) : receiptOnly ? (
        <Paper variant="outlined" sx={{ p: 2 }}>
          <Alert severity="warning">{unavailable}</Alert>
          <Typography variant="body2" sx={{ mt: 1 }}>You can check the original receipt again after access is restored. This check does not resend the request.</Typography>
          <Button variant="outlined" disabled={busy} sx={{ mt: 1 }} onClick={() => recover(receiptOnly)}>Check original receipt</Button>
        </Paper>
      ) : held ? (
        <Paper variant="outlined" sx={{ p: 2 }}>
          <Typography component="h2" variant="h6">Confirm the original request</Typography>
          <Typography variant="body2">Do not start another submission while this result is uncertain.</Typography>
          <Stack direction="row" spacing={1} sx={{ mt: 1 }}>
            <Button variant="outlined" disabled={busy || !canResolve} onClick={() => recover(receiptKey(held.intent), held.intent)}>Check original receipt</Button>
            {held.retry && canResolve && <Button disabled={busy} onClick={() => void run(() => post(held.intent))}>Retry identical request</Button>}
          </Stack>
        </Paper>
      ) : (
        <>
          {!form && <Paper variant="outlined" sx={{ p: 2 }}>
            <Typography component="h2" variant="h6">Salary advances</Typography>
            <Button disabled={busy} onClick={() => openAdvances('browse')}>View advances and applications</Button>
            {canIssue && <Button disabled={busy} onClick={() => openAdvances('record')}>Record an advance already paid</Button>}
          </Paper>}
          <Paper component="section" variant="outlined" sx={{ p: 2 }} aria-label="Find salary periods">
            <Stack component="form" direction={{ xs: 'column', sm: 'row' }} spacing={1} onSubmit={(event) => {
              event.preventDefault(); void findPeriods(search, filterMonth, 1);
            }}>
              <TextField size="small" label="Employee name" value={search} onChange={(e) => setSearch(e.target.value)} disabled={busy} />
              <MonthField label="Filter by month" value={filterMonth} onChange={setFilterMonth} disabled={busy} />
              <Button type="submit" variant="outlined" disabled={busy}>Find periods</Button>
              {canPrepare && <Button type="button" variant="contained" disabled={busy} onClick={startCreate}>New salary draft</Button>}
            </Stack>
            {results && <SearchResults page={results.page} empty="No salary periods found."
              disabled={busy} onPage={(page) => void findPeriods(results.search, results.month, page)}>
              {results.page.items.map((item) => <Button key={item.id} disabled={busy}
                onClick={() => void run(() => read(item.id))}>
                <Stack sx={{ textAlign: 'left' }}>
                  <span>{item.employeeName} · {item.month} · {statusLabel(item.status)}</span>
                  <EmployeeReference id={item.employeeId} />
                </Stack>
              </Button>)}
            </SearchResults>}
          </Paper>

          {form && (
            <Paper component="section" variant="outlined" sx={{ p: 2 }}>
              <Typography component="h2" variant="h6">{mode === 'create' ? 'New salary draft' : `Edit draft · version ${record?.version}`}</Typography>
              {mode === 'create' && <>
                <Stack component="form" direction="row" spacing={1} sx={{ my: 1 }} onSubmit={(event) => {
                  event.preventDefault(); findEmployees(employeeSearch, 1);
                }}>
                  <TextField size="small" label="Find an active employee" value={employeeSearch}
                    onChange={(e) => setEmployeeSearch(e.target.value)} disabled={busy} />
                  <Button type="submit" variant="outlined" disabled={busy}>Search employees</Button>
                </Stack>
                {employees && <SearchResults page={employees.page} empty="No active employees found."
                  disabled={busy} onPage={(page) => findEmployees(employees.search, page)}>
                  {employees.page.items.map((item) => <Button key={item.employeeId} disabled={busy}
                    onClick={() => { setEmployee(item); setEmployees(null); }}>
                    <Stack sx={{ textAlign: 'left' }}><span>{item.employeeName}</span><EmployeeReference id={item.employeeId} /></Stack>
                  </Button>)}
                </SearchResults>}
                {employee && <Box sx={{ mb: 1 }}>
                  <Typography component="div">Selected employee: {employee.employeeName}</Typography>
                  <EmployeeReference id={employee.employeeId} />
                </Box>}
              </>}
              {mode === 'edit' && record && <Box sx={{ mb: 1 }}>
                <Typography component="div">{record.employeeName} · {record.month}</Typography>
                <EmployeeReference id={record.employeeId} />
              </Box>}
              <Stack component="form" spacing={1.5} onSubmit={save}>
                {mode === 'create' && <MonthField label="Salary month" value={month} onChange={setMonth} disabled={busy} required />}
                <Box sx={{ display: 'grid', gap: 1.5, gridTemplateColumns: { xs: '1fr', sm: 'repeat(3, 1fr)' } }}>
                  {salaryComponents.map(([key, label]) => <TextField key={key} label={label} value={components[key]}
                    required disabled={busy} size="small" slotProps={{ htmlInput: { inputMode: 'decimal', maxLength: 64 } }}
                    onChange={(e) => setComponents({ ...components, [key]: e.target.value })} />)}
                </Box>
                <Typography variant="body2">Net is calculated by the server when you save. Enter decimal values without separators.</Typography>
                <Stack direction="row" spacing={1}>
                  <Button type="submit" variant="contained" disabled={busy || (mode === 'create' && !employee)}>Save draft</Button>
                  <Button type="button" disabled={busy} onClick={() => setMode('read')}>Cancel</Button>
                </Stack>
              </Stack>
            </Paper>
          )}

          {!form && record && (
            <Paper component="section" aria-label="Salary period detail" variant="outlined" sx={{ p: 2 }}>
              <Typography component="h2" variant="h6">{record.employeeName} · {record.month}</Typography>
              <EmployeeReference id={record.employeeId} />
              <Typography variant="body2">{statusLabel(record.status)} · Version {record.version}</Typography>
              {record.openingArrears && <Alert severity="info">
                Opening arrears · Unpaid salary carried from {record.month}, not a new payroll run.
                {record.approval?.amount && ` Original approval: ${formatStoredDecimal(record.approval.amount)} AMD.`}
                {' '}View employee settlement for the current amount due.
              </Alert>}
              {breakdown && <Box component="dl" sx={{ display: 'grid', gap: 1.5, gridTemplateColumns: { xs: '1fr 1fr', sm: 'repeat(3, 1fr)' } }}>
                {salaryComponents.map(([key, label]) => <Box key={key}>
                  <Typography component="dt" variant="body2">{label}</Typography>
                  <Typography component="dd" sx={{ m: 0 }}>{formatStoredDecimal(breakdown[key])}
                    {key !== 'overtimeHours' && key !== 'overtimeRate' ? ' AMD' : ''}</Typography>
                </Box>)}
              </Box>}
              <Typography sx={{ fontWeight: 700 }}>Net: {formatStoredDecimal(record.net)} {record.currency}</Typography>
              {record.approval && <Typography variant="body2">
                Approved from version {record.approval.reviewedVersion} · {new Date(record.approval.approvedAt).toLocaleString()}
              </Typography>}
              <Stack direction="row" spacing={1} sx={{ mt: 1 }}>
                <Button variant="outlined" disabled={busy} onClick={() => void run(() => read(record.id))}>Refresh period</Button>
                <Button variant="outlined" disabled={busy} onClick={() => void run(() => readSettlement(record))}>
                  {settlement ? 'Refresh employee settlement' : 'View employee settlement'}
                </Button>
                {breakdown && record.status === 'draft' && canPrepare && <Button disabled={busy} onClick={() => {
                  setComponents(breakdown); setReviewed(false); setMode('edit'); setMessage(''); setError('');
                }}>Edit draft</Button>}
              </Stack>
              {breakdown && record.status === 'draft' && canApprove && (
                <Stack sx={{ mt: 1, alignItems: 'flex-start' }}>
                  <FormControlLabel control={<Checkbox checked={reviewed} disabled={busy} onChange={(e) => setReviewed(e.target.checked)} />}
                    label={`I reviewed version ${record.version} and its salary amounts.`} />
                  <Button variant="contained" disabled={busy || !reviewed} onClick={() => void run(() => post({
                    kind: 'approve', id: record.id, body: { expectedVersion: record.version, idempotencyKey: crypto.randomUUID() },
                  }))}>Approve reviewed draft</Button>
                </Stack>
              )}
            </Paper>
          )}
          {detail?.kind === 'readRequired' && <Button variant="outlined" disabled={busy}
            onClick={() => void run(() => read(detail.id))}>Read current version</Button>}
          {!form && settlement && <>
            <SalarySettlementPanel employee={settlement.employee} settlement={settlement.value} />
            {canRecord && settlement.value.periods.some((period) => BigInt(period.remaining) > 0n) &&
              <Box><Button variant="contained" disabled={busy} onClick={() => findFundingAccounts('')}>{recordSalaryPaymentLabel}</Button></Box>}
          </>}
        </>
      )}
      <Dialog open={Boolean(guard.pendingTo)} onClose={guard.stay}>
        <DialogTitle>Leave before checking the result?</DialogTitle>
        <DialogContent>The original request is held in this page only. Check its receipt before leaving.</DialogContent>
        <DialogActions><Button onClick={guard.leave}>Leave anyway</Button><Button onClick={guard.stay}>Stay and check</Button></DialogActions>
      </Dialog>
    </Stack>
  );
}

function receiptKey(intent: SalaryIntent): SalaryReceiptKey {
  return { kind: intent.kind, idempotencyKey: intent.body.idempotencyKey };
}

function accessDenied(error: unknown) {
  return error instanceof ApiRequestError && (error.status === 401 || error.status === 403);
}

function MonthField({ label, value, onChange, disabled, required }: {
  label: string; value: string; onChange: (value: string) => void; disabled: boolean; required?: boolean;
}) {
  return <TextField label={label} size="small" type="month" value={value} onChange={(e) => onChange(e.target.value)}
    disabled={disabled} required={required} slotProps={{ inputLabel: { shrink: true } }} />;
}

function statusLabel(status: SalaryPeriod['status']) {
  return status === 'approved' ? 'Approved' : 'Draft';
}

function salaryError(error: unknown) {
  return ['employeeId', 'month', 'net', ...salaryComponents.map(([key]) => `${key[0].toUpperCase()}${key.slice(1)}`)]
    .map((field) => fieldError(error, field)).find(Boolean) ?? failureMessage(error);
}
