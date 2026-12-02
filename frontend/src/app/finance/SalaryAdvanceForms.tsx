import { useState } from 'react';
import { Box, Button, Stack, TextField, Typography } from '@mui/material';
import { isWholeAmd } from '../purchasing/decimalText';
import type { Account, AccountList } from './accountClient';
import { EmployeeReference } from './SalaryEmployeeReference';
import { SearchResults } from './SalarySearchResults';
import type { SalaryEmployee, SalaryPage } from './salaryClient';
import type { Advance, AdvanceClient, Application, EligiblePeriod } from './salaryAdvanceClient';
import { amd, applyPurpose, recordPurpose, type AdvanceIntent, type FreshSelection, type Selection } from './salaryAdvanceReview';
type FormProps = {
  client: AdvanceClient; busy: boolean; run: (read: () => Promise<void>) => void; submit: (intent: AdvanceIntent) => void;
};

export function RecordAdvanceForm({ client, busy, run, submit }: FormProps) {
  const [name, setName] = useState('');
  const [found, setFound] = useState<{ page: SalaryPage<SalaryEmployee>; name: string } | null>(null);
  const [employee, setEmployee] = useState<SalaryEmployee | null>(null);
  const [search, setSearch] = useState('');
  const [accounts, setAccounts] = useState<AccountList | null>(null);
  const [account, setAccount] = useState<Account | null>(null);
  const [amount, setAmount] = useState('');
  const [date, setDate] = useState('');
  const [review, setReview] = useState(false);
  const find = (query: string, page: number) => run(async () => {
    setFound(null); setEmployee(null);
    setFound({ page: await client.recipients(query, page), name: query });
  });
  const eligible = accounts?.accounts.filter((a) => a.currency === 'AMD' && (a.kind === 'bank' || a.kind === 'cash'));
  const valid = employee && account && isWholeAmd(amount, false) && /^\d{4}-\d{2}-\d{2}$/.test(date) && date >= account.openingOn;
  return <Stack spacing={1.5}>
    <Typography>{recordPurpose}</Typography>
    {review && employee && account ? <>
      <Typography component="h2" variant="h6">Review advance recording</Typography>
      <Box>{employee.employeeName}<EmployeeReference id={employee.employeeId} /></Box>
      <Typography>{account.name} · {account.kind} · {amd(amount.trim())} · Business date: {date}</Typography>
      <Button variant="contained" disabled={busy} onClick={() => submit({ kind: 'record', body: {
        employeeId: employee.employeeId, accountId: account.id, amount: amount.trim(), businessOn: date, idempotencyKey: crypto.randomUUID(),
      } })}>Record reviewed advance</Button>
      <Button disabled={busy} onClick={() => setReview(false)}>Edit recording</Button>
    </> : <>
      <Stack component="form" direction="row" spacing={1} onSubmit={(e) => { e.preventDefault(); find(name, 1); }}>
        <TextField label="Recipient name" size="small" disabled={busy} value={name} onChange={(e) => setName(e.target.value)} />
        <Button type="submit" disabled={busy}>Find eligible employees</Button>
      </Stack>
      {found && <SearchResults page={found.page} empty="No eligible employees found." disabled={busy} onPage={(p) => find(found.name, p)}>
        {found.page.items.map((item) => <Button key={item.employeeId} disabled={busy} onClick={() => { setEmployee(item); setFound(null); }}>
          <Box>{item.employeeName}<EmployeeReference id={item.employeeId} /></Box>
        </Button>)}
      </SearchResults>}
      {employee && <Box>Recipient: {employee.employeeName}<EmployeeReference id={employee.employeeId} /></Box>}
      <Stack component="form" direction="row" spacing={1} onSubmit={(e) => { e.preventDefault(); run(async () => {
        setAccount(null); setAccounts(null); setAccounts(await client.accounts(search));
      }); }}>
        <TextField label="Funding account name" size="small" disabled={busy} value={search} onChange={(e) => setSearch(e.target.value)} />
        <Button type="submit" disabled={busy}>Find funding accounts</Button>
      </Stack>
      {accounts && <Box>
        {eligible?.map((a) => <Button key={a.id} disabled={busy} onClick={() => { setAccount(a); setAccounts(null); }}>
          {a.name} · {a.kind} · {amd(a.balance)}
        </Button>)}
        {!eligible?.length && <Typography>No eligible AMD accounts in these results.</Typography>}
        {accounts.totalCount > accounts.accounts.length && <Typography>Narrow the search by account name.</Typography>}
      </Box>}
      {account && <Typography>Funding account: {account.name} · {account.kind}</Typography>}
      <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1}>
        <AmountField label="Advance amount (AMD)" value={amount} disabled={busy} change={setAmount} />
        <TextField size="small" label="Business date" type="date" value={date} disabled={busy} onChange={(e) => setDate(e.target.value)}
          slotProps={{ inputLabel: { shrink: true }, htmlInput: { min: account?.openingOn } }} />
      </Stack>
      <Button disabled={busy || !valid} variant="outlined" onClick={() => setReview(true)}>Review recording</Button>
    </>}
  </Stack>;
}

function AmountField({ label, value, disabled, change }: { label: string; value: string; disabled: boolean; change: (n: string) => void }) {
  return <TextField size="small" label={label} value={value} disabled={disabled} helperText="Positive whole AMD" error={!!value && !isWholeAmd(value, false)}
    slotProps={{ htmlInput: { inputMode: 'numeric' } }} onChange={(e) => change(e.target.value)} />;
}

export function BrowseAdvances({ client, busy, run, submit, writable, fresh }: FormProps & { writable: boolean; fresh?: FreshSelection }) {
  const [advances, setAdvances] = useState(fresh?.advances);
  const [advance, setAdvance] = useState(fresh?.advances.items.find((a) => a.advanceId === fresh.previous.advance.advanceId));
  const [periods, setPeriods] = useState(fresh?.periods);
  const [period, setPeriod] = useState(fresh?.periods.items.find((p) => p.periodId === fresh.previous.period.periodId));
  const [applications, setApplications] = useState<SalaryPage<Application>>();
  const [amount, setAmount] = useState(fresh?.amount ?? '');
  const [review, setReview] = useState<Selection | null>(null);
  const find = (page: number) => run(async () => {
    setAdvance(undefined); setAdvances(undefined); setPeriods(undefined); setPeriod(undefined); setApplications(undefined); setAmount('');
    setAdvances(await client.advances(page));
  });
  const readPeriods = (a: Advance, page: number) => run(async () => {
    setPeriod(undefined); setPeriods(undefined); setPeriods(await client.eligible(a.employeeId, page));
  });
  const readApplications = (a: Advance, page: number) => run(async () => {
    setApplications(undefined); setApplications(await client.applications(a.advanceId, page));
  });
  const valid = isWholeAmd(amount, false);
  const exceedsAdvance = advance && valid && BigInt(amount.trim()) > BigInt(advance.unapplied);
  const exceedsDue = period && valid && BigInt(amount.trim()) > BigInt(period.remaining);
  if (review) return <Stack spacing={1.5}>
    <Typography component="h2" variant="h6">Review advance application</Typography>
    <Typography>{applyPurpose}</Typography>
    <AdvanceSummary advance={review.advance} />
    <PeriodSummary period={review.period} />
    <Typography>Amount to apply: {amd(amount.trim())}</Typography>
    <Button variant="contained" disabled={busy} onClick={() => submit({ kind: 'apply', selection: review, body: {
      periodId: review.period.periodId, amount: amount.trim(), expectedUnapplied: review.advance.unapplied,
      expectedRemainingDue: review.period.remaining, idempotencyKey: crypto.randomUUID(),
    } })}>Apply reviewed amount</Button>
    <Button disabled={busy} onClick={() => setReview(null)}>Edit application</Button>
  </Stack>;
  return <Stack spacing={1.5}>
    <Button disabled={busy} variant="outlined" onClick={() => find(1)}>Find recorded advances</Button>
    {advances && <SearchResults page={advances} empty="No recorded advances." disabled={busy} onPage={find}>
      {advances.items.map((a) => <Button key={a.advanceId} disabled={busy} onClick={() => {
        setAdvance(a); setPeriod(undefined); setPeriods(undefined); setApplications(undefined); setAmount('');
      }}><Box sx={{ textAlign: 'left' }}>{a.businessOn} · {amd(a.amount)} · Advance {a.advanceId}<EmployeeReference id={a.employeeId} /></Box></Button>)}
    </SearchResults>}
    {advance && <>
      <AdvanceSummary advance={advance} />
      <Stack direction="row" spacing={1}>
        <Button disabled={busy} onClick={() => readApplications(advance, 1)}>View applications</Button>
        <Button disabled={busy} onClick={() => readPeriods(advance, 1)}>View eligible periods</Button>
      </Stack>
      {applications && <SearchResults page={applications} empty="No applications to this advance." disabled={busy} onPage={(p) => readApplications(advance, p)}>
        {applications.items.map((a) => <Typography key={a.applicationId}>Application {a.applicationId} · Period {a.periodId} · {amd(a.amount)}</Typography>)}
      </SearchResults>}
      {periods && <SearchResults page={periods} empty="No approved periods with salary due." disabled={busy} onPage={(p) => readPeriods(advance, p)}>
        {periods.items.map((p) => <Button key={p.periodId} disabled={busy} onClick={() => setPeriod(p)}>{p.month} · Due {amd(p.remaining)}</Button>)}
      </SearchResults>}
      {period && <PeriodSummary period={period} />}
      {writable && period && BigInt(advance.unapplied) > 0n && <>
        <Typography>{applyPurpose}</Typography>
        <AmountField label="Amount to apply (AMD)" value={amount} disabled={busy} change={setAmount} />
        {exceedsAdvance && <Typography color="error">Amount exceeds the unapplied advance.</Typography>}
        {exceedsDue && <Typography color="error">Amount exceeds remaining salary due.</Typography>}
        <Button variant="outlined" disabled={busy || !valid || !!exceedsAdvance || !!exceedsDue} onClick={() => {
          if (advances && periods) setReview({ advance, advancePage: advances.page, period, periodPage: periods.page });
        }}>Review application</Button>
      </>}
    </>}
  </Stack>;
}

export function AdvanceSummary({ advance }: { advance: Advance }) {
  return <Box><Typography>Advance reference: {advance.advanceId}</Typography><EmployeeReference id={advance.employeeId} />
    <Typography>{advance.businessOn} · Recorded: {amd(advance.amount)} · Unapplied: {amd(advance.unapplied)}</Typography></Box>;
}
function PeriodSummary({ period }: { period: EligiblePeriod }) {
  return <Box><Typography>Salary month: {period.month} · Period reference: {period.periodId}</Typography>
    <Typography>Originally approved: {amd(period.approved)} · Remaining salary due: {amd(period.remaining)}</Typography></Box>;
}
