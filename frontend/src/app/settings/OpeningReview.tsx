import { useContext, useState } from 'react';
import { LocalFinanceProfile } from '../finance/financeProfile';
import { Alert, Box, Button, Checkbox, FormControlLabel, Paper, Stack, TextField, Typography } from '@mui/material';
import { taxLabel } from '../work/agreedPrice';
import { whole, type Draft, type Intent, type Review } from './openingClient';
import { OpeningName } from './OpeningLookup';

const label = (key: string) => key.replace(/[A-Z]/g, c => ` ${c.toLowerCase()}`).replace(/^./, c => c.toUpperCase());
const amd = (value: number) => Number.isSafeInteger(value) ? `${value.toLocaleString('en-US')} AMD` : 'Outside display precision';

function positionContext(d: Draft<number>, reference: string) {
  const matches = (item: { reference: string }) => item.reference.trim() === reference;
  const account = d.accounts.find(matches);
  if (account) return account.name;
  const loan = d.loans?.find(matches);
  if (loan) return loan.lender;
  const employee = d.employees?.find(matches);
  if (employee) return <><OpeningName kind={employee.kind} id={employee.employeeId} /> {employee.month}</>;
  const balance = d.balances.find(matches);
  if (balance) return <OpeningName kind={balance.partyKind} id={balance.partyId} />;
  return [...d.sales, ...d.purchases].find(doc => doc.payments.some(matches))?.reference;
}

export function Snapshot({ draft: d }: { draft: Draft<number> }) {
  return <Stack spacing={1} sx={{ my: 1, overflowWrap: 'anywhere' }}>
    <strong>Starting {d.startingOn} · As entered</strong>
    {d.accounts.map(a => <div key={a.reference}>{a.reference} · {a.kind} · {a.name} · {amd(a.amount)}</div>)}
    {d.sales.map(s => <div key={s.reference}>{s.reference} · {s.businessOn} · {s.project ? 'Project' : 'Order'}{' '}
      <OpeningName kind={s.project ? 'project' : 'order'} id={s.ownerId} /> · v{s.expectedVersion} · customer{' '}
      <OpeningName kind={s.customerKind} id={s.customerId} /> · {amd(s.price)} · {taxLabel(s.taxTreatment)}
      {s.payments.map(p => <div key={p.reference}>↳ Prior receipt · {p.reference} · {p.businessOn} · {amd(p.amount)}</div>)}
    </div>)}
    {d.purchases.map(({ reference, purchase: p, allocations, payments }) => <div key={reference}>
      {reference} · {p.purchasedOn} · Supplier <OpeningName kind="supplier" id={p.supplierId} /> · Recoverable tax {p.taxState} {p.recoverableAmount}
      {p.lines.map((l, i) => <div key={i}>↳ {l.specifications} · {l.quantity} {l.quantityUnit} × {l.unitPrice} {l.priceBasis} · Total {l.lineTotal} AMD {l.discrepancyReason}</div>)}
      {allocations.map((a, i) => <div key={i}>↳ {a.targetKind} {(a.orderId || a.projectId) &&
        <OpeningName kind={a.targetKind} id={(a.orderId ?? a.projectId)!} />} · Allocated {a.amount} AMD</div>)}
      {payments.map(p => <div key={p.reference}>↳ Prior payment · {p.reference} · {p.businessOn} · {amd(p.amount)}</div>)}
    </div>)}
    {d.balances.map(b => <div key={b.reference}>{b.reference} · {b.businessOn} · {label(b.kind)} · <OpeningName kind={b.partyKind} id={b.partyId} /> · {amd(b.amount)}</div>)}
    {d.employees?.map(e => <div key={e.reference}>{e.reference} · {e.businessOn} · {label(e.kind)} {e.month} · <OpeningName kind={e.kind} id={e.employeeId} /> · {amd(e.amount)}</div>)}
    {d.loans?.map(l => <div key={l.reference}>{l.reference} · {l.businessOn} · {l.lender} · Principal {amd(l.principal)}</div>)}
  </Stack>;
}

export function OpeningHistory({ review }: { review: Review }) {
  const [selected, select] = useState<number>();
  return <Paper variant="outlined" sx={{ p: 2 }}>
    <Typography sx={{ fontWeight: 700 }}>Revision history · Server records</Typography>
    {review.history.slice().reverse().map(h => <Box key={h.revision} sx={{ mt: 1 }}>
      <Button onClick={() => select(selected === h.revision ? undefined : h.revision)}>
        #{h.revision} · {h.action} · {new Date(h.recordedAt).toLocaleString()}
      </Button> {h.reason}
      {selected === h.revision && <>
        <Typography>Actor: {h.actorUserId}</Typography>
        {h.entries.map(entry => {
          const prior = entry.previousId && review.history.flatMap(r => r.entries).find(e => e.factId === entry.previousId);
          return <div key={entry.factId}>{entry.reference} · {label(entry.kind)} · {prior && `${amd(prior.amount)} → `}{amd(entry.amount)}</div>;
        })}
        <Snapshot draft={h.draft} />
      </>}
    </Box>)}
  </Paper>;
}

type ReviewProps = { review: Review } & (
  | { readOnly: true; submit?: never; changed?: never }
  | { readOnly?: false; submit: (intent: Intent) => void; changed: (value: boolean) => void }
);

export function OpeningReview({ review, readOnly, submit, changed }: ReviewProps) {
  const [accepted, accept] = useState(false);
  const needsBinding = useContext(LocalFinanceProfile) && review.localConfirmationAllowed !== true;
  const [fact, select] = useState('');
  const [reason, explain] = useState('');
  const [amount, replace] = useState('');
  const [error, warn] = useState('');
  const draft = review.stage === 'draft';
  const current = review.positions.find(p => p.factId === fact);
  function correct() {
    if (!current || readOnly) return;
    try {
      submit({ path: 'corrections', factId: current.factId, amount: whole(amount, true), reason, confirm: true });
    } catch (e) { if (e instanceof Error) warn(e.message); }
  }
  return <>
    <Typography variant="h6">Server opening totals · {review.draft.startingOn}</Typography>
    <Box sx={{ display: 'grid', gap: 1, gridTemplateColumns: 'repeat(auto-fit,minmax(200px,1fr))' }}>
      {Object.entries(review.totals).map(([key, value]) => <Paper key={key} variant="outlined" sx={{ p: 1.25 }}>
        <Typography variant="body2">{label(key)}</Typography><strong>{amd(value)}</strong>
      </Paper>)}
    </Box>
    {draft ? <>
      <Snapshot draft={review.draft} />
      {!readOnly && <Alert severity="warning">Confirm once only. Verify every section and check for duplicate evidence under different references. No prior payments will be replayed.</Alert>}
      {!readOnly && needsBinding && <Alert severity="warning">
        Only the initial Director with verified employee linkage and provisioned finance access can confirm.
        You can still prepare and review this draft.
      </Alert>}
      {!readOnly && !needsBinding && <>
      <FormControlLabel control={<Checkbox checked={accepted} onChange={e => accept(e.target.checked)} />}
        label={`I checked revision ${review.revision} and all starting positions. Seal this opening.`} />
      <Button variant="contained" disabled={!accepted || !review.draft.employees || !review.draft.loans ||
        Object.values(review.totals).some(n => !Number.isSafeInteger(n))}
        onClick={() => submit({ path: 'confirm', confirm: true })}>Confirm opening once</Button>
      </>}
    </> : <>
      {review.stage === 'm1-m5-confirmed' && <Alert severity="warning">Earlier partial confirmation. This cannot be completed here.</Alert>}
      <Typography variant="h6">Current document balances</Typography>
      {review.documents.map(d => <div key={d.reference}>{d.reference} · Total {amd(d.total)} · Outstanding {amd(d.remaining)}</div>)}
      <Typography variant="h6">Current opening positions</Typography>
      <Typography>Effective opening amounts include corrections, not later payments. Remaining shows current due or available amounts where applicable. Use Cash & Bank for live account balances.</Typography>
      {!readOnly && current && <Paper variant="outlined" sx={{ p: 2 }}>
        <Stack spacing={1.5}>
          <strong>Correct {current.reference} · {label(current.kind)} · {positionContext(review.draft, current.reference)} · Was {amd(current.amount)}</strong>
          <TextField label="Replacement amount (AMD)" value={amount} helperText="Enter the full opening amount, not a difference. Zero removes the amount."
            onChange={e => replace(e.target.value)} />
          <TextField label="Correction reason" value={reason} onChange={e => explain(e.target.value)} />
          {error && <Alert severity="error">{error}</Alert>}
          <Button variant="contained" disabled={!reason.trim() || !amount} onClick={correct}>Confirm audited correction</Button>
          <Button onClick={() => { select(''); changed(false); }}>Cancel correction</Button>
        </Stack>
      </Paper>}
      {review.positions.map(p => <Paper variant="outlined" sx={{ p: 1 }} key={p.factId}>
        {readOnly ? <strong>{p.reference} · </strong> : <Button disabled={!!current} onClick={() => {
          select(p.factId); replace(''); explain(''); warn(''); changed(true);
        }}>Correct {p.reference}</Button>}
        {label(p.kind)} · {positionContext(review.draft, p.reference)} · Opening {amd(p.amount)}
        {p.remaining != null && ` · Remaining ${amd(p.remaining)}`}
      </Paper>)}
    </>}
  </>;
}
