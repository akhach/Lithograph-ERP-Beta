import { useEffect, useRef, useState } from 'react';
import { Alert, Box, Button, MenuItem, Stack, Table, TableBody, TableCell, TableHead, TableRow, TextField, Typography } from '@mui/material';
import { ApiRequestError, apiRequest } from '../api/client';

type Input = 'projectId' | 'orderId' | 'supplierId' | 'purchasedFrom' | 'purchasedTo';
type Listed = { id: string; version: number; title: string };
type Opened = { id: string; version: number; openReceipt: string; definition: { settings: {
  title: string; enabledInputs: Input[]; replaceableDefaults: Partial<Record<Input, string>>;
} } };
type Row = { allocationId: string; purchaseId: string; purchasedOn: string; supplierId: string; supplierName: string;
  targetKind: string; targetReference: string; projectReference: string | null; amount: string; currency: string };
type Report = { totalCount: number; total: string; currency: string; page: number; pageSize: number; rows: Row[] };
const base = '/api/reports/allocated-cost-templates';
const inputs: { key: Input; label: string; type: string }[] = [
  { key: 'projectId', label: 'Project ID', type: 'text' },
  { key: 'orderId', label: 'Order ID', type: 'text' },
  { key: 'supplierId', label: 'Supplier ID', type: 'text' },
  { key: 'purchasedFrom', label: 'Purchased from', type: 'date' },
  { key: 'purchasedTo', label: 'Purchased to', type: 'date' },
];

export function PilotReportsPage() {
  const [list, setList] = useState<Listed[]>([]);
  const [opened, setOpened] = useState<Opened | null>(null);
  const [values, setValues] = useState<Partial<Record<Input, string>>>({});
  const [report, setReport] = useState<Report | null>(null);
  const [message, setMessage] = useState('');
  const [busy, setBusy] = useState(false);
  const [loadingList, setLoadingList] = useState(true);
  const sequence = useRef(0);

  useEffect(() => {
    let active = true;
    void apiRequest<Listed[]>(base, 'GET').then(
      (items) => { if (active) { setList(items); setLoadingList(false); } },
      () => { if (active) { setMessage('Templates could not be loaded.'); setLoadingList(false); } },
    );
    return () => { active = false; sequence.current += 1; };
  }, []);

  async function open(id: string) {
    const current = ++sequence.current;
    setOpened(null); setReport(null); setMessage(''); setBusy(true);
    try {
      const result = await apiRequest<Opened>(`${base}/${id}`, 'GET');
      if (current !== sequence.current) return;
      setOpened(result);
      setValues(result.definition.settings.replaceableDefaults);
    } catch {
      if (current === sequence.current) {
        setList([]);
        setMessage('This template is unavailable. Refresh the page to check available templates.');
      }
    } finally {
      if (current === sequence.current) setBusy(false);
    }
  }

  async function run(page: number) {
    if (!opened) return;
    const current = ++sequence.current;
    setReport(null); setMessage(''); setBusy(true);
    const query = new URLSearchParams({ page: String(page), pageSize: '50' });
    for (const input of inputs) {
      if (opened.definition.settings.enabledInputs.includes(input.key)) query.set(input.key, values[input.key] ?? '');
    }
    try {
      const result = await apiRequest<{ id: string; version: number; report: Report }>(
        `${base}/${opened.id}/versions/${opened.version}/run?${query}`, 'GET', undefined,
        { 'X-Report-Open-Receipt': opened.openReceipt },
      );
      if (current === sequence.current) setReport(result.report);
    } catch (error) {
      if (current !== sequence.current) return;
      if (error instanceof ApiRequestError && [401, 403, 404].includes(error.status)) {
        setList([]);
        setOpened(null); setValues({});
        setMessage('This template is unavailable. The report has been cleared.');
      } else {
        setMessage('The report could not be run. Check the inputs and try again.');
      }
    } finally {
      if (current === sequence.current) setBusy(false);
    }
  }

  return <Box sx={{ p: 3 }}>
    <Typography component="h1" variant="h5">Reports — synthetic Testing pilot</Typography>
    <Typography sx={{ my: 1 }}>For synthetic testing only. Not for operational use.</Typography>
    {message && <Alert severity="warning" sx={{ my: 2 }}>{message}</Alert>}
    <TextField select label="Shared template" value="" disabled={busy || list.length === 0}
      onChange={(event) => { void open(event.target.value); }} sx={{ minWidth: 280, my: 2 }}>
      {list.map((item) => <MenuItem key={item.id} value={item.id}>{item.title} (v{item.version})</MenuItem>)}
    </TextField>
    {loadingList ? <Typography>Loading shared templates…</Typography>
      : list.length === 0 && !message && <Typography>No eligible shared templates.</Typography>}
    {opened && <Stack spacing={2}>
      <Typography variant="h6">{opened.definition.settings.title} — version {opened.version}</Typography>
      <Typography>Defaults can be cleared or replaced. Saved constraints still apply.</Typography>
      <Stack direction="row" sx={{ gap: 2, flexWrap: 'wrap' }}>
        {inputs.filter((input) => opened.definition.settings.enabledInputs.includes(input.key)).map((input) =>
          <TextField key={input.key} label={input.label} type={input.type} value={values[input.key] ?? ''} disabled={busy}
            slotProps={input.type === 'date' ? { inputLabel: { shrink: true } } : undefined}
            onChange={(event) => { setReport(null); setValues((previous) => ({ ...previous, [input.key]: event.target.value })); }} />)}
      </Stack>
      <Box><Button variant="contained" disabled={busy} onClick={() => { void run(1); }}>Run report</Button></Box>
      {report && <>
        <Typography>Allocated purchase cost in scope: {report.total} {report.currency} · {report.totalCount} allocations</Typography>
        {report.rows.length === 0 ? <Typography>No allocations on this page.</Typography> :
          <Table size="small"><TableHead><TableRow>{['Allocation ID', 'Purchase ID', 'Date', 'Supplier ID', 'Supplier', 'Target kind', 'Target', 'Project', 'Amount', 'Currency'].map((label) => <TableCell key={label}>{label}</TableCell>)}</TableRow></TableHead>
            <TableBody>{report.rows.map((row) => <TableRow key={row.allocationId}>
              {[row.allocationId, row.purchaseId, row.purchasedOn, row.supplierId, row.supplierName, row.targetKind, row.targetReference, row.projectReference ?? '—', row.amount, row.currency].map((value, index) => <TableCell key={index}>{value}</TableCell>)}
            </TableRow>)}</TableBody></Table>}
        <Stack direction="row" spacing={2} sx={{ alignItems: 'center' }}>
          <Button disabled={busy || report.page <= 1} onClick={() => { void run(report.page - 1); }}>Previous</Button>
          <Typography>Page {report.page}</Typography>
          <Button disabled={busy || report.page * report.pageSize >= report.totalCount} onClick={() => { void run(report.page + 1); }}>Next</Button>
        </Stack>
      </>}
    </Stack>}
  </Box>;
}
