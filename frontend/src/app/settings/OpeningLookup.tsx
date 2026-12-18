import { useContext, useEffect, useMemo, useState } from 'react';
import { Alert, Button, Dialog, DialogActions, DialogContent, DialogTitle, Stack, TextField, Typography } from '@mui/material';
import { failureMessage } from '../api/client';
import { expenseAdvanceClient } from '../finance/expenseAdvanceClient';
import { EmployeeReference } from '../finance/SalaryEmployeeReference';
import { personalContributionClient } from '../finance/personalContributionClient';
import { salaryAdvanceClient } from '../finance/salaryAdvanceClient';
import { salaryClient } from '../finance/salaryClient';
import { ClientSelect } from '../partners/ClientSelect';
import { partnersClient, quickClientApi } from '../partners/partnersClient';
import { purchaseClient } from '../purchasing/purchaseClient';
import { workClient } from '../work/workClient';
import { OpeningAccess } from './openingAccess';

type Option = { id: string; label: string; kind?: string };
type Work = { ownerId: string; expectedVersion: number; customerId: string; customerKind: string };

async function search(kind: string, query: string, page: number) {
  if (kind === 'order' || kind === 'project') {
    const result = await purchaseClient.searchTargets(kind, query, page);
    return { ...result, items: result.items.map(t => ({ id: t.id, label: `${t.referenceNumber} · ${t.title}` })) };
  }
  if (kind === 'supplier') {
    const result = await purchaseClient.listSuppliers(query, page);
    return { ...result, items: result.items.filter(s => s.active).map(s => ({ id: s.id, label: s.name })) };
  }
  if (kind === 'salaryAdvance' || kind === 'salaryArrears') {
    const result = await (kind === 'salaryAdvance' ? salaryAdvanceClient.recipients : salaryClient.employees)(query, page);
    return { ...result, items: result.items.map(e => ({ id: e.employeeId, label: e.employeeName })) };
  }
  const client = kind === 'expenseAdvance' ? expenseAdvanceClient : personalContributionClient;
  const result = await client.listEmployees(query, page);
  return { ...result, items: result.items.map(e => ({ id: e.id, label: e.fullName })) };
}

function work(kind: string, id: string) {
  return kind === 'project' ? workClient.getProject(id) : workClient.getOrder(id);
}

async function resolveName(kind: string, id: string, active: () => boolean) {
  if (kind === 'order' || kind === 'project') {
    const item = await work(kind, id);
    return `${item.referenceNumber} · ${item.title} · ${item.customer.name}`;
  }
  if (kind === 'company' || kind === 'contact' || kind === 'supplier') {
    return (await (kind === 'contact' ? partnersClient.getContact(id) : partnersClient.getCompany(id))).name;
  }
  // Employee pickers are paged and have no read-by-ID endpoint.
  for (let page = 1; active(); page++) {
    const result = await search(kind, '', page);
    const employee = result.items.find(e => e.id === id);
    if (employee) return employee.label;
    if (!result.pageSize || page * result.pageSize >= result.total) break;
  }
  return 'Name unavailable';
}

export function OpeningName({ kind, id }: { kind: string; id: string }) {
  const { check, permissions } = useContext(OpeningAccess);
  const [name, setName] = useState('');
  const partner = ['supplier', 'company', 'contact'].includes(kind);
  const readable = !partner || permissions.includes('partners.view_partners');
  useEffect(() => {
    if (!id || !readable) return;
    let active = true;
    void resolveName(kind, id, () => active).then(value => {
      if (active) setName(value);
    }, error => {
      if (active) { check(error); setName('Name unavailable'); }
    });
    return () => { active = false; };
  }, [kind, id, readable, check]);
  const employee = !partner && kind !== 'order' && kind !== 'project';
  return <span title={id}>{readable ? name || 'Looking up…' : kind}
    {employee ? <EmployeeReference id={id} /> : ` · ${id.slice(-8)}`}</span>;
}

type LookupProps = { kind: string; id: string; label: string } & (
  { onSelect: (option: Option) => void; sale?: never } | { onSelect?: never; sale: (work: Work) => void }
);

export function OpeningLookup({ kind, id, label, onSelect, sale }: LookupProps) {
  const { check, permissions } = useContext(OpeningAccess);
  const [open, setOpen] = useState(false);
  const [query, setQuery] = useState('');
  const [page, setPage] = useState(1);
  const [results, setResults] = useState<Awaited<ReturnType<typeof search>>>();
  const [error, setError] = useState('');
  const [busy, setBusy] = useState(false);
  const client = kind === 'company' || kind === 'contact';
  const clientApi = useMemo(() => ({
    ...quickClientApi, searchClients: async (...args: Parameters<typeof quickClientApi.searchClients>) => {
      try { return await quickClientApi.searchClients(...args); } catch (e) { check(e); throw e; }
    },
  }), [check]);
  useEffect(() => {
    if (!open || client) return;
    let active = true;
    const timer = setTimeout(() => {
      void search(kind, query, page).then(value => {
        if (active) setResults(value);
      }, e => {
        if (active) { check(e); setError(failureMessage(e)); }
      });
    }, 180);
    return () => { active = false; clearTimeout(timer); };
  }, [open, client, kind, query, page, check]);

  async function choose(item: Option) {
    if (sale) {
      setBusy(true);
      try {
        const target = await work(kind, item.id);
        if (target.cancelledAt || ('projectId' in target && target.projectId)) {
          setError('Select a non-cancelled project or standalone order.');
          return;
        }
        sale({ ownerId: item.id, expectedVersion: target.version,
          customerKind: target.customer.kind, customerId: target.customer.id });
      } catch (e) {
        check(e); setError(failureMessage(e)); return;
      } finally { setBusy(false); }
    } else onSelect(item);
    setOpen(false);
  }
  if (client && !permissions.includes('partners.view_partners')) {
    return <Typography>Partner visibility required to select a customer.</Typography>;
  }
  return <Stack sx={{ alignItems: 'start' }}>
    {id && <Typography><OpeningName key={kind + id} kind={kind} id={id} /></Typography>}
    <Button variant="outlined" onClick={() => {
      setQuery(''); setPage(1); setError(''); setResults(undefined); setOpen(true);
    }}>{id ? 'Change' : 'Choose'} {label}</Button>
    <Dialog open={open} fullWidth onClose={() => { if (!busy) setOpen(false); }}>
      <DialogTitle>Choose {label}</DialogTitle>
      <DialogContent dividers>
        {error && <Alert severity="warning">{error}</Alert>}
        {client ? <ClientSelect selected={null} api={clientApi} onSelect={c => void choose({ ...c, label: c.name })} /> :
          <Stack spacing={1}>
            <TextField label={`Search ${label}`} value={query} disabled={busy}
              onChange={e => { setQuery(e.target.value); setResults(undefined); setPage(1); setError(''); }} />
            {results?.items.map(item => <Button sx={{ justifyContent: 'start' }} key={item.id}
              disabled={busy} onClick={() => void choose(item)}>{item.label} · {item.id}</Button>)}
            {results && !results.items.length && <Typography>No matches on this page.</Typography>}
            {results && <Stack direction="row">
              <Button disabled={busy || page === 1} onClick={() => { setPage(page - 1); setResults(undefined); }}>Previous</Button>
              <Button disabled={busy || page * results.pageSize >= results.total}
                onClick={() => { setPage(page + 1); setResults(undefined); }}>Next page</Button>
            </Stack>}
          </Stack>}
      </DialogContent>
      <DialogActions><Button disabled={busy} onClick={() => setOpen(false)}>Cancel</Button></DialogActions>
    </Dialog>
  </Stack>;
}
