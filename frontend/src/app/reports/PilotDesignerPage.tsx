import { useRef, useState } from 'react';
import { Alert, Box, Button, Stack, TextField, Typography } from '@mui/material';
import { ApiRequestError, apiRequest } from '../api/client';

type Settings = {
  title: string;
  constraints: Record<string, string>;
  enabledInputs: string[];
  replaceableDefaults: Record<string, string>;
};
type Design = {
  id: string;
  revision: number;
  publishedVersion: number;
  draft: { settings: Settings };
  recipients: string[];
};
const base = '/api/reports/allocated-cost-templates/design';

export function PilotDesignerPage() {
  const [id, setId] = useState('');
  const [design, setDesign] = useState<Design | null>(null);
  const [title, setTitle] = useState('');
  const [order, setOrder] = useState('');
  const [busy, setBusy] = useState(false);
  const [conflict, setConflict] = useState(false);
  const [message, setMessage] = useState('');
  const [newTitle, setNewTitle] = useState('');
  const [projectId, setProjectId] = useState('');
  const [recipientId, setRecipientId] = useState('');
  const creating = useRef(false);
  const sharing = useRef(false);
  const matchesLookup = design !== null && id.trim().toLowerCase() === design.id.toLowerCase();
  const dirty = design !== null && (title !== design.draft.settings.title ||
    order !== (design.draft.settings.constraints.orderId ?? ''));

  function accept(next: Design) {
    if (!design || design.id.toLowerCase() !== next.id.toLowerCase()) setRecipientId('');
    setDesign(next);
    setTitle(next.draft.settings.title);
    setOrder(next.draft.settings.constraints.orderId ?? '');
    setConflict(false);
  }

  function discardDesign() {
    setDesign(null);
    setRecipientId('');
  }

  async function create() {
    if (creating.current || busy || !newTitle.trim() || !projectId.trim()) return;
    creating.current = true;
    setBusy(true); setMessage('');
    try {
      const next = await apiRequest<Design>(base, 'POST', {
        title: newTitle.trim(), constraints: { projectId: projectId.trim() },
        enabledInputs: [], replaceableDefaults: {},
      });
      setId(next.id);
      accept(next);
      setMessage('Project-scoped draft created; it is not published.');
    } catch (error) {
      if (error instanceof ApiRequestError && [401, 403].includes(error.status)) discardDesign();
      setMessage('Draft creation could not be confirmed. Check your access and inputs before trying again.');
    } finally {
      creating.current = false;
      setBusy(false);
    }
  }

  async function open() {
    setBusy(true); setMessage('');
    try {
      const next = await apiRequest<Design>(`${base}/${encodeURIComponent(id.trim())}`, 'GET');
      accept(next);
    } catch {
      discardDesign();
      setMessage('Template could not be opened. Check the ID and your access.');
    } finally { setBusy(false); }
  }

  async function write(publish: boolean) {
    if (!design || !matchesLookup) return;
    setBusy(true); setMessage('');
    try {
      const constraints = { ...design.draft.settings.constraints };
      if (order.trim()) constraints.orderId = order.trim();
      else delete constraints.orderId;
      const result = await apiRequest<Design>(`${base}/${design.id}${publish ? '/publish' : ''}`,
        publish ? 'POST' : 'PUT', publish ? { expectedRevision: design.revision } : {
          expectedRevision: design.revision,
          settings: { ...design.draft.settings, title, constraints },
        });
      accept(result);
      setMessage(publish ? 'Draft published.' : 'Draft saved; it is not published.');
    } catch (error) {
      if (error instanceof ApiRequestError && error.status === 409) {
        setConflict(true);
        setMessage('Stale revision. Your edits remain here but cannot be saved or published. Reopen the template to load the current draft; reopening discards these edits.');
      } else if (error instanceof ApiRequestError && [401, 403, 404].includes(error.status)) {
        discardDesign();
        setMessage('Template is unavailable or access was denied.');
      } else {
        setMessage('The request failed. Check the title and order ID, then try again.');
      }
    } finally { setBusy(false); }
  }

  async function changeRecipient(recipient: string, add: boolean) {
    if (!design || !matchesLookup || dirty || conflict || busy || sharing.current || !design.publishedVersion) return;
    const normalized = recipient.trim().toLowerCase();
    const alreadyPresent = design.recipients.some((item) => item.toLowerCase() === normalized);
    if (!normalized || alreadyPresent === add) return;
    sharing.current = true;
    setBusy(true); setMessage('');
    try {
      const recipients = add ? [...design.recipients, recipient.trim()]
        : design.recipients.filter((item) => item.toLowerCase() !== normalized);
      const result = await apiRequest<Design>(`${base}/${design.id}/recipients`, 'PUT',
        { expectedRevision: design.revision, recipients });
      accept(result);
      if (add) setRecipientId('');
      setMessage(add ? 'Recipient added.' : 'Recipient removed.');
    } catch (error) {
      if (error instanceof ApiRequestError && error.status === 409) {
        setConflict(true);
        setMessage('Stale revision. Reopen the template before changing recipients or writing the draft.');
      } else if (error instanceof ApiRequestError && [401, 403, 404].includes(error.status)) {
        discardDesign();
        setMessage('Template is unavailable or access was denied.');
      } else {
        setMessage('Recipient change could not be confirmed. Reopen the template before trying again.');
        setConflict(true);
      }
    } finally {
      sharing.current = false;
      setBusy(false);
    }
  }

  return <Box sx={{ p: 3 }}>
    <Typography component="h1" variant="h5">Report designer — synthetic Testing pilot</Typography>
    <Typography sx={{ my: 1 }}>For synthetic testing only. Not for operational use. Create a project-scoped draft or open an existing fixed-pilot template by ID.</Typography>
    {message && <Alert severity={conflict ? 'warning' : 'info'} sx={{ my: 2 }}>{message}</Alert>}
    <Typography variant="h6">Create project-scoped draft</Typography>
    <Stack direction="row" sx={{ gap: 2, my: 2, flexWrap: 'wrap' }}>
      <TextField label="New draft title" value={newTitle} disabled={busy} onChange={(e) => setNewTitle(e.target.value)} />
      <TextField label="Project ID" value={projectId} disabled={busy} onChange={(e) => setProjectId(e.target.value)} />
      <Button variant="outlined" disabled={busy || !newTitle.trim() || !projectId.trim()} onClick={() => { void create(); }}>Create draft</Button>
    </Stack>
    <Stack direction="row" sx={{ gap: 2, my: 2 }}>
      <TextField label="Template ID" value={id} disabled={busy} onChange={(e) => setId(e.target.value)} />
      <Button disabled={busy || !id.trim()} onClick={() => { void open(); }}>Open template</Button>
    </Stack>
    {design && <Stack spacing={2} sx={{ maxWidth: 700 }}>
      <Typography>Loaded template ID: {design.id}</Typography>
      {!matchesLookup && <Alert severity="warning">The lookup ID differs from the loaded template. Open the lookup ID before saving or publishing.</Alert>}
      <Typography>Draft revision {design.revision} · Latest published version {design.publishedVersion || 'none'}</Typography>
      <Typography>Only the title and order constraint can be edited here. Other draft settings and recipients are preserved. Constraints are not access controls.</Typography>
      <TextField label="Draft title" value={title} disabled={busy || conflict} onChange={(e) => setTitle(e.target.value)} />
      <TextField label="Order constraint ID (optional)" value={order} disabled={busy || conflict} onChange={(e) => setOrder(e.target.value)} />
      <Stack direction="row" spacing={2}>
        <Button variant="contained" disabled={busy || conflict || !matchesLookup || !dirty} onClick={() => { void write(false); }}>Save draft</Button>
        <Button variant="outlined" disabled={busy || conflict || !matchesLookup || dirty} onClick={() => { void write(true); }}>Publish draft</Button>
      </Stack>
      {dirty && <Typography>Save your changes before publishing.</Typography>}
      {design.publishedVersion > 0 && <>
        <Typography variant="h6">Recipients for published template</Typography>
        <Typography>Sharing does not grant the required work and actual-cost views.</Typography>
        {design.recipients.length === 0 ? <Typography>No recipients.</Typography> : design.recipients.map((recipient) =>
          <Stack key={recipient} direction="row" spacing={2} sx={{ alignItems: 'center' }}>
            <Typography>{recipient}</Typography>
            <Button aria-label={`Remove recipient ${recipient}`} disabled={busy || conflict || !matchesLookup || dirty}
              onClick={() => { void changeRecipient(recipient, false); }}>Remove</Button>
          </Stack>)}
        <Stack direction="row" spacing={2}>
          <TextField label="Recipient user ID" value={recipientId} disabled={busy || conflict}
            onChange={(event) => setRecipientId(event.target.value)} />
          <Button disabled={busy || conflict || !matchesLookup || dirty || !recipientId.trim() ||
            design.recipients.some((item) => item.toLowerCase() === recipientId.trim().toLowerCase())}
            onClick={() => { void changeRecipient(recipientId, true); }}>Add recipient</Button>
        </Stack>
        {dirty && <Typography>Save draft changes before changing recipients.</Typography>}
      </>}
    </Stack>}
  </Box>;
}
