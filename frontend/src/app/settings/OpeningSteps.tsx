import { useContext, type ReactNode } from 'react';
import { Alert, Button, Checkbox, FormControlLabel, MenuItem, Paper, Stack, TextField, Typography } from '@mui/material';
import type { AllocationLineInput, PurchaseLineInput } from '../purchasing/purchaseClient';
import { taxTreatments } from '../work/agreedPrice';
import { LocalFinanceProfile } from '../finance/financeProfile';
import { OpeningAccess } from './openingAccess';
import type { Draft } from './openingClient';
import { OpeningLookup } from './OpeningLookup';

const evidence = { reference: '', businessOn: '' };
const payment = { ...evidence, amount: '' };
const line: PurchaseLineInput = {
  specifications: '', quantityUnit: '', priceBasis: '', quantity: '', unitPrice: '', lineTotal: '',
  confirmDiscrepancy: false, discrepancyReason: null,
};
const allocation: AllocationLineInput = {
  targetKind: 'order', amount: '', orderId: null, projectId: null, allocationId: null, purchaseLineId: null,
};
type Choice = readonly [string, string];
const employeeKinds = [
  ['expenseAdvance', 'Expense advance held', 'finance.view_employee_money', 'finance.record_expense_advances'],
  ['reimbursement', 'Reimbursement owed', 'finance.view_employee_money', 'finance.confirm_personal_contributions'],
  ['salaryAdvance', 'Unapplied salary advance', 'finance.view_salary', 'finance.record_salary_advance'],
  ['salaryArrears', 'Salary arrears', 'finance.view_salary', 'finance.prepare_salary', 'finance.approve_salary'],
];

function Rows<T>({ title, rows, add, change, children }: {
  title: string; rows: T[]; add: T; change: (next: T[]) => void;
  children: (item: T, patch: (values: Partial<T>) => void) => ReactNode;
}) {
  return <Stack spacing={1} sx={{ width: '100%' }}>
    {rows.map((item, i) => <Paper variant="outlined" key={i} sx={{ p: 1.5 }}>
      <Stack direction="row" sx={{ alignItems: 'center', justifyContent: 'space-between', mb: 1 }}>
        <Typography sx={{ fontWeight: 700 }}>{title} {i + 1}</Typography>
        <Button color="error" onClick={() => {
          if (window.confirm(`Remove ${title} ${i + 1} and its details from this draft?`)) change(rows.filter((_, n) => n !== i));
        }}>Remove</Button>
      </Stack>
      <Stack direction="row" sx={{ flexWrap: 'wrap', gap: 1.5, alignItems: 'center' }}>
        {children(item, patch => change(rows.map((row, n) => n === i ? { ...item, ...patch } : row)))}
      </Stack>
    </Paper>)}
    <Button variant="outlined" sx={{ alignSelf: 'start' }} onClick={() => change([...rows, add])}>+ Add {title}</Button>
  </Stack>;
}

function field(label: string, value: string | number | null | undefined, change: (text: string) => void, type = 'text') {
  return <TextField size="small" label={label} type={type} value={value ?? ''} onChange={e => change(e.target.value)}
    slotProps={{ inputLabel: { shrink: true } }} sx={{ width: 210 }} />;
}
function pick(label: string, value: string, options: readonly Choice[], change: (text: string) => void) {
  return <TextField size="small" select label={label} value={value} onChange={e => change(e.target.value)} sx={{ minWidth: 205 }}>
    {options.map(([id, text]) => <MenuItem key={id} value={id}>{text}</MenuItem>)}
  </TextField>;
}
function source(item: typeof evidence, set: (values: Partial<typeof evidence>) => void) {
  return <>
    {field('Reference', item.reference, reference => set({ reference }))}
    {field('Historical date', item.businessOn, businessOn => set({ businessOn }), 'date')}
  </>;
}
function payments(title: string, rows: Draft['sales'][number]['payments'], change: (rows: Draft['sales'][number]['payments']) => void) {
  return <Rows title={title} rows={rows} change={change} add={payment}>
    {(p, set) => <>{source(p, set)}{field('Previously paid (AMD)', p.amount, amount => set({ amount }))}</>}
  </Rows>;
}

export function OpeningSteps({ step, draft: d, edit }: { step: number; draft: Draft; edit: (patch: Partial<Draft>) => void }) {
  const { permissions } = useContext(OpeningAccess);
  const local = useContext(LocalFinanceProfile);
  const kinds = employeeKinds.filter(([, , ...required]) => required.every(p => permissions.includes(p)))
    .map(([kind, label]): Choice => [kind, label]);
  if (step === 0) return <>
    <Typography>Count cash and use bank statements at the start of this day, before any activity. Zero is allowed.</Typography>
    {field('Starting date', d.startingOn, startingOn => edit({ startingOn }), 'date')}
    <Rows title="account" rows={d.accounts} change={accounts => edit({ accounts })}
      add={{ reference: '', name: '', kind: 'cash', amount: '' }}>
      {(a, set) => <>
        {pick('Account type', a.kind, [['cash', 'Cash'], ['bank', 'Bank']], kind => set({ kind }))}
        {field('Account name', a.name, name => set({ name }))}
        {field('Statement / count reference', a.reference, reference => set({ reference }))}
        {field('Opening balance (AMD)', a.amount, amount => set({ amount }))}
      </>}
    </Rows>
    <Alert severity="warning">{local
      ? 'Ordinary financial postings are blocked until the opening is confirmed.'
      : 'Saving the first draft blocks ordinary financial postings until confirmation.'} Prepare partners and work first. Save only complete rows.</Alert>
  </>;
  if (step === 3) return kinds.length ? <>
    <Typography>Carry only amounts still open. Use one row per original salary month. Do not approve your own reimbursement or salary.</Typography>
    <Rows title="employee position" rows={d.employees} change={employees => edit({ employees })}
      add={{ ...payment, employeeId: '', kind: kinds[0][0] }}>
      {(e, set) => <>
        {pick('Position', e.kind, kinds, kind => set({ kind, employeeId: '', month: null }))}
        <OpeningLookup kind={e.kind} label="employee" id={e.employeeId} onSelect={item => set({ employeeId: item.id })} />
        {source(e, set)}
        {e.kind === 'salaryArrears' && field('Original month', e.month, month => set({ month }), 'month')}
        {field('Outstanding at start (AMD)', e.amount, amount => set({ amount }))}
      </>}
    </Rows>
  </> : <Alert severity="info">No employee opening permissions. Do not confirm if employee positions are required.</Alert>;
  if (step === 4) return permissions.includes('finance.view_loan_details') && permissions.includes('finance.record_loan_event') ? <>
    <Typography>Enter each AMD loan separately, even for the same lender. Exclude interest and principal already repaid.</Typography>
    <Rows title="loan" rows={d.loans} change={loans => edit({ loans })} add={{ ...evidence, lender: '', principal: '' }}>
      {(l, set) => <>
        {field('Lender', l.lender, lender => set({ lender }))}
        {source(l, set)}
        {field('Opening principal (AMD)', l.principal, principal => set({ principal }))}
      </>}
    </Rows>
  </> : <Alert severity="info">Loan opening permission required. Do not confirm if loans are outstanding.</Alert>;

  const supplier = step === 2;
  const side = supplier ? 'supplier' : 'customer';
  return <>
    <Typography>Record documented totals and prior payments separately. These are not new cash movements.</Typography>
    {supplier ? <Rows title="purchase" rows={d.purchases} change={purchases => edit({ purchases })}
      add={{ reference: '', purchase: { supplierId: '', purchasedOn: '', lines: [line], taxState: 'unconfirmed', recoverableAmount: null },
        allocations: [], payments: [] }}>
      {({ reference, purchase: p, allocations, payments: prior }, set) => {
        const update = (patch: Partial<typeof p>) => set({ purchase: { ...p, ...patch } });
        return <>
          <OpeningLookup kind="supplier" label="supplier" id={p.supplierId} onSelect={s => update({ supplierId: s.id })} />
          {field('Invoice reference', reference, reference => set({ reference }))}
          {field('Purchase date', p.purchasedOn, purchasedOn => update({ purchasedOn }), 'date')}
          {pick('Recoverable tax', p.taxState, [['unconfirmed', 'Unconfirmed'], ['confirmed', 'Confirmed']],
            value => update({ taxState: value as typeof p.taxState, recoverableAmount: null }))}
          {p.taxState === 'confirmed' && field('Recoverable (AMD)', p.recoverableAmount, recoverableAmount => update({ recoverableAmount }))}
          <Rows title="invoice line" rows={p.lines} add={line} change={lines => update({ lines })}>
            {(l, patch) => <>
              {field('Specifications', l.specifications, specifications => patch({ specifications }))}
              {field('Quantity', l.quantity, quantity => patch({ quantity }))}
              {field('Quantity unit', l.quantityUnit, quantityUnit => patch({ quantityUnit }))}
              {field('Price basis', l.priceBasis, priceBasis => patch({ priceBasis }))}
              {field('Unit price (AMD)', l.unitPrice, unitPrice => patch({ unitPrice }))}
              {field('Line total (AMD)', l.lineTotal, lineTotal => patch({ lineTotal }))}
              <FormControlLabel label="Confirm discrepancy" control={<Checkbox checked={l.confirmDiscrepancy}
                onChange={e => patch({ confirmDiscrepancy: e.target.checked, discrepancyReason: null })} />} />
              {l.confirmDiscrepancy && field('Discrepancy reason', l.discrepancyReason, discrepancyReason => patch({ discrepancyReason }))}
            </>}
          </Rows>
          <Typography>Allocate actual cost after confirmed recoverable tax, not the amount paid.</Typography>
          <Rows title="cost allocation" rows={allocations} add={allocation} change={allocations => set({ allocations })}>
            {(a, patch) => <>
              {pick('Allocate to', a.targetKind, [['order', 'Order'], ['project', 'Project'], ['overhead', 'Overhead']],
                value => patch({ targetKind: value as typeof a.targetKind, orderId: null, projectId: null }))}
              {a.targetKind !== 'overhead' && <OpeningLookup kind={a.targetKind} label={a.targetKind}
                id={a.orderId ?? a.projectId ?? ''} onSelect={t => patch(a.targetKind === 'order' ? { orderId: t.id } : { projectId: t.id })} />}
              {field('Allocated cost (AMD)', a.amount, amount => patch({ amount }))}
            </>}
          </Rows>
          {payments('prior supplier payment', prior, payments => set({ payments }))}
        </>;
      }}
    </Rows> : <Rows title="sale" rows={d.sales} change={sales => edit({ sales })}
      add={{ ...evidence, project: false, ownerId: '', customerId: '', customerKind: '', expectedVersion: 0,
        price: '', taxTreatment: '', payments: [] }}>
      {(s, set) => <>
        {pick('Work type', s.project ? 'project' : 'order', [['order', 'Standalone order'], ['project', 'Project']],
          value => set({ project: value === 'project', ownerId: '', customerId: '', customerKind: '', expectedVersion: 0 }))}
        <OpeningLookup kind={s.project ? 'project' : 'order'} label={s.project ? 'project' : 'order'} id={s.ownerId}
          sale={set} />
        {source(s, set)}
        {field('Agreed price (AMD)', s.price, price => set({ price }))}
        {pick('Tax treatment', s.taxTreatment, taxTreatments, taxTreatment => set({ taxTreatment }))}
        {payments('prior customer payment', s.payments, payments => set({ payments }))}
      </>}
    </Rows>}
    <Typography sx={{ fontWeight: 700 }}>Independent {side} balances</Typography>
    <Typography>Exclude amounts on the documents above. Keep debts and available advances separate.</Typography>
    <Rows title={`${side} balance`} rows={d.balances.filter(b => b.kind.startsWith(side))}
      change={rows => edit({ balances: [...d.balances.filter(b => !b.kind.startsWith(side)), ...rows] })}
      add={{ ...payment, kind: `${side}Debt`, partyKind: 'company', partyId: '' }}>
      {(b, set) => <>
        {pick('Balance type', b.kind, [[`${side}Debt`, supplier ? 'We owe supplier' : 'Customer owes us'],
          [`${side}Advance`, supplier ? 'Advance paid' : 'Advance received']], kind => set({ kind }))}
        <OpeningLookup kind={supplier ? 'supplier' : b.partyKind} label={side} id={b.partyId}
          onSelect={party => set({ partyId: party.id, partyKind: party.kind ?? 'company' })} />
        {source(b, set)}
        {field('Opening amount (AMD)', b.amount, amount => set({ amount }))}
      </>}
    </Rows>
  </>;
}
