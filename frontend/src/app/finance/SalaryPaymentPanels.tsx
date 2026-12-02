import { useState } from 'react';
import { Alert, Box, Button, MenuItem, Paper, Stack, TextField, Typography } from '@mui/material';
import { formatStoredDecimal } from '../../shared/money/formatStoredDecimal';
import { isWholeAmd } from '../purchasing/decimalText';
import type { Account, AccountHistoryEntry, AccountList } from './accountClient';
import { EmployeeReference } from './SalaryEmployeeReference';
import type { SalaryEmployee } from './salaryClient';
import type { SalaryPaymentDraft, SalaryPaymentReceipt, SalarySettlement } from './salaryPaymentClient';

const money = (value: string) => `${formatStoredDecimal(value)} AMD`;
export const recordSalaryPaymentLabel = 'Record salary payment already made';
const purpose = 'Only record money already paid. This does not send money or create salary expense.';
const eligible = (account: Account) => account.currency === 'AMD' && (account.kind === 'cash' || account.kind === 'bank');
type Allocation = NonNullable<SalaryPaymentDraft['allocations']>[number];
type DraftFields = { accountId: string; amount: string; businessOn: string; explicit: boolean; split: Record<string, string> };
const emptyDraft: DraftFields = { accountId: '', amount: '', businessOn: '', explicit: false, split: {} };

export function SalarySettlementPanel({ employee, settlement }: { employee: SalaryEmployee; settlement: SalarySettlement }) {
  return <Paper component="section" aria-label="Salary settlement" variant="outlined" sx={{ p: 2 }}>
    <Typography component="h2" variant="h6">Salary settlement{employee.employeeName ? ` · ${employee.employeeName}` : ''}</Typography>
    <EmployeeReference id={employee.employeeId} />
    {!settlement.periods.length && <Typography>No approved salary periods.</Typography>}
    <Stack spacing={1} sx={{ mt: 1 }}>
      {settlement.periods.map((period) => <Box key={period.periodId} component="section" aria-label={`Salary due for ${period.month}`}>
        <Typography component="h3" sx={{ fontWeight: 600 }}>{period.month}</Typography>
        <Typography variant="body2">Approved: {money(period.approved)} · Remaining due: {money(period.remaining)}</Typography>
        {period.payments.map((payment, index) => <Typography key={index} variant="body2">
          {payment.businessOn} · Payment: {money(payment.paymentAmount)} · Allocated to this period: {money(payment.allocated)}
        </Typography>)}
      </Box>)}
    </Stack>
  </Paper>;
}

function previewOldestFirst(settlement: SalarySettlement, amount: bigint) {
  let left = amount;
  const preview: Allocation[] = [];
  for (const period of settlement.periods) {
    const due = BigInt(period.remaining);
    const allocated = left < due ? left : due;
    if (allocated > 0n) preview.push({ periodId: period.periodId, amount: String(allocated) });
    left -= allocated;
  }
  return { preview, excess: left > 0n };
}

type Review = { draft: SalaryPaymentDraft; account: Account; preview: Allocation[] };

export function SalaryPaymentForm({ employee, settlement, accounts, busy, onSearch, onCancel, onRecord }: {
  employee: SalaryEmployee;
  settlement: SalarySettlement;
  accounts: AccountList | null;
  busy: boolean;
  onSearch: (search: string) => void;
  onCancel: () => void;
  onRecord: (draft: SalaryPaymentDraft) => void;
}) {
  const [fields, setFields] = useState(emptyDraft);
  const [search, setSearch] = useState('');
  const [review, setReview] = useState<Review | null>(null);
  const options = accounts?.accounts.filter(eligible) ?? [];
  const account = options.find((item) => item.id === fields.accountId);
  const due = settlement.periods.filter((period) => BigInt(period.remaining) > 0n);
  const amount = isWholeAmd(fields.amount, false) ? BigInt(fields.amount.trim()) : 0n;
  const { preview, excess } = previewOldestFirst(settlement, amount);
  const allocations = due.flatMap(({ periodId }) => {
    const text = fields.split[periodId]?.trim() ?? '';
    return text === '' || text === '0' ? [] : [{ periodId, amount: text }];
  });
  const canSplit = allocations.every((line) => isWholeAmd(line.amount, false)
    && BigInt(line.amount) <= BigInt(due.find((period) => period.periodId === line.periodId)!.remaining))
    && allocations.reduce((total, line) => total + BigInt(line.amount), 0n) === amount;
  const dateValid = /^\d{4}-\d{2}-\d{2}$/.test(fields.businessOn)
    && !!account && fields.businessOn >= account.openingOn;

  return <Paper component="section" aria-label="Record salary payment" variant="outlined" sx={{ p: 2 }}>
    <Stack spacing={1.5}>
      <Typography component="h2" variant="h6">{review ? 'Review salary payment' : recordSalaryPaymentLabel}</Typography>
      <Box>
        <Typography>{employee.employeeName}</Typography>
        <EmployeeReference id={employee.employeeId} />
      </Box>
      <Alert severity="info">{purpose} The server checks the signed-in recorder’s eligibility and the account’s dated funds.</Alert>
      {review ? <>
        <Typography>Funding account: {review.account.name} · {money(review.draft.amount)} · Business date: {review.draft.businessOn}</Typography>
        <AllocationPreview settlement={settlement} allocations={review.preview} explicit={Boolean(review.draft.allocations)} />
        <Stack direction="row" spacing={1}>
          <Button variant="contained" disabled={busy} onClick={() => onRecord(review.draft)}>Record reviewed payment</Button>
          <Button disabled={busy} onClick={() => setReview(null)}>Back to payment details</Button>
        </Stack>
      </> : <>
        <Stack component="form" direction={{ xs: 'column', sm: 'row' }} spacing={1}
          onSubmit={(event) => { event.preventDefault(); onSearch(search); }}>
          <TextField size="small" label="Search funding accounts" value={search} disabled={busy}
            onChange={(event) => setSearch(event.target.value)} />
          <Button type="submit" disabled={busy}>Find accounts</Button>
        </Stack>
        {accounts && !options.length && <Typography>No eligible AMD accounts in these results.</Typography>}
        {accounts && accounts.totalCount > accounts.accounts.length && <Typography variant="body2">Search by name to narrow account results.</Typography>}
        <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1}>
          <TextField select label="Funding account" size="small" sx={{ minWidth: 260 }} disabled={busy || !options.length}
            value={account?.id ?? ''} onChange={(event) => setFields({ ...fields, accountId: event.target.value })}>
            <MenuItem value="">Choose an AMD account</MenuItem>
            {options.map((option) => <MenuItem key={option.id} value={option.id}>
              {option.name} · {option.kind} · {money(option.balance)}
            </MenuItem>)}
          </TextField>
          <TextField size="small" label="Payment amount (AMD)" value={fields.amount} disabled={busy}
            error={fields.amount !== '' && amount === 0n} helperText="Positive whole AMD, no separators"
            slotProps={{ htmlInput: { inputMode: 'numeric' } }}
            onChange={(event) => setFields({ ...fields, amount: event.target.value })} />
          <TextField size="small" label="Business date" type="date" value={fields.businessOn} disabled={busy}
            error={!!account && !!fields.businessOn && fields.businessOn < account.openingOn}
            helperText={account ? `Account opened ${account.openingOn}` : 'Date the money was paid'}
            slotProps={{ inputLabel: { shrink: true }, htmlInput: { min: account?.openingOn } }}
            onChange={(event) => setFields({ ...fields, businessOn: event.target.value })} />
        </Stack>
        {excess && <Alert severity="warning">Payment exceeds unpaid approved salary. The whole entry is unrecorded; no partial payment can be submitted.</Alert>}
        {amount > 0n && !excess && !fields.explicit && <AllocationPreview settlement={settlement} allocations={preview} explicit={false} />}
        {fields.explicit && <Box component="fieldset" disabled={busy} sx={{ m: 0, p: 1, borderColor: 'divider' }}>
          <legend>Enter the exact split</legend>
          <Stack direction="row" sx={{ flexWrap: 'wrap', gap: 1 }}>
            {due.map((period) => <TextField key={period.periodId} size="small" label={`Allocate to ${period.month} (AMD)`}
              value={fields.split[period.periodId] ?? ''} helperText={`Due: ${money(period.remaining)}`} disabled={busy}
              slotProps={{ htmlInput: { inputMode: 'numeric' } }}
              onChange={(event) => setFields({ ...fields, split: { ...fields.split, [period.periodId]: event.target.value } })} />)}
          </Stack>
          <Typography variant="body2">The split must add up to the full payment without exceeding any period’s due. Leave unused periods blank.</Typography>
        </Box>}
        <Stack direction="row" spacing={1}>
          <Button variant="contained" disabled={busy || !account || !dateValid || amount === 0n || excess || (fields.explicit && !canSplit)}
            onClick={() => {
              if (!account) return;
              const draft = { employeeId: employee.employeeId, accountId: account.id, amount: fields.amount.trim(), businessOn: fields.businessOn };
              setReview({
                account, draft: fields.explicit ? { ...draft, allocations } : draft,
                preview: fields.explicit ? allocations : preview,
              });
            }}>Review payment</Button>
          <Button disabled={busy || (!fields.explicit && (amount === 0n || excess))} onClick={() => setFields({
            ...fields, explicit: !fields.explicit,
            split: fields.explicit ? {} : Object.fromEntries(preview.map((line) => [line.periodId, line.amount])),
          })}>{fields.explicit ? 'Use oldest first' : 'Edit the split'}</Button>
          <Button disabled={busy} onClick={onCancel}>Cancel payment entry</Button>
        </Stack>
      </>}
    </Stack>
  </Paper>;
}

function AllocationPreview({ settlement, allocations, explicit }: {
  settlement: SalarySettlement; allocations: Allocation[]; explicit: boolean;
}) {
  return <Box component="section" aria-label={explicit ? 'Exact split to record' : 'Oldest-first preview'} sx={{ bgcolor: 'action.hover', p: 1.5 }}>
    <Typography component="h3" sx={{ fontWeight: 600 }}>{explicit ? 'Exact split to record' : 'Oldest-first preview'}</Typography>
    <Typography variant="body2">{explicit
      ? 'The server receives exactly these periods and amounts. It will reject an invalid split, not recalculate it.'
      : 'This is an estimate, not a receipt. The server allocates oldest first using current dues when recording.'}</Typography>
    {allocations.map((line) => <Typography key={line.periodId} variant="body2">
      {settlement.periods.find((period) => period.periodId === line.periodId)?.month}: {money(line.amount)}
    </Typography>)}
  </Box>;
}

export type PaymentFigures = {
  settlement: SalarySettlement;
  account: Account;
  history: { page: number; hasNext: boolean; entry?: AccountHistoryEntry };
};

export function SalaryPaymentConfirmation({ receipt, figures, employeeName, months, busy, failedHistoryPage, onHistoryPage }: {
  receipt: SalaryPaymentReceipt; figures?: PaymentFigures; employeeName?: string; months: Record<string, string>;
  busy: boolean; failedHistoryPage?: number; onHistoryPage: (page: number) => void;
}) {
  return <>
    <Paper component="section" aria-label="Confirmed salary payment" variant="outlined" sx={{ p: 2 }}>
      <Alert severity="success">Salary payment recorded · {money(receipt.amount)} · {receipt.businessOn}</Alert>
      {employeeName && <Typography sx={{ mt: 1 }}>{employeeName}</Typography>}
      <EmployeeReference id={receipt.employeeId} />
      <Typography variant="body2">Payment reference: {receipt.paymentId}</Typography>
      <Typography variant="body2">Funding account: {figures?.account.name ?? receipt.accountId}</Typography>
      <Typography component="h2" variant="h6" sx={{ mt: 1 }}>Confirmed allocation</Typography>
      {receipt.allocations.map((line) => <Typography key={line.periodId}>
        {months[line.periodId] ?? `Period reference ${line.periodId}`} · Allocated {money(line.amount)} · Remaining due at receipt: {money(line.remaining)}
      </Typography>)}
    </Paper>
    {figures && <>
      <SalarySettlementPanel employee={{ employeeId: receipt.employeeId, employeeName: employeeName ?? '' }} settlement={figures.settlement} />
      <Paper component="section" aria-label="Funding account history" variant="outlined" sx={{ p: 2 }}>
        <Typography component="h2" variant="h6">Funding account · {figures.account.name}</Typography>
        <Typography>Current balance: {money(figures.account.balance)}</Typography>
        {figures.history.entry ? <>
          <Typography>{figures.history.entry.businessOn} · {figures.history.entry.label} · {money(figures.history.entry.amount)}</Typography>
          <Typography variant="body2">Movement reference: {figures.history.entry.id} · History page {figures.history.page}</Typography>
        </> : <>
          <Typography variant="body2">
            No movement matching the receipt was found in the pages checked through page {figures.history.page}. The payment is confirmed.
          </Typography>
          {failedHistoryPage !== undefined ? <>
            <Alert severity="warning" sx={{ mt: 1 }}>History page {failedHistoryPage} could not be read.</Alert>
            <Button disabled={busy} onClick={() => onHistoryPage(failedHistoryPage)}>Retry history page {failedHistoryPage}</Button>
          </> : figures.history.hasNext
            ? <Button disabled={busy} onClick={() => onHistoryPage(figures.history.page + 1)}>Check next history page</Button>
            : <Button disabled={busy} onClick={() => onHistoryPage(1)}>Recheck history from page 1</Button>}
        </>}
      </Paper>
    </>}
  </>;
}
