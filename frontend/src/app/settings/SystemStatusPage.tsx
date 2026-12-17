import { useContext, useEffect, useState } from 'react';
import { Alert, Box, Button, Chip, Paper, Stack, Typography } from '@mui/material';
import { ApiRequestError } from '../api/client';
import { ServiceInterrupted } from '../shell/availability';
import { acknowledge, readStatus, type Incident } from './systemStatus';

function words(code: string) {
  return code.replace(/([a-z])([A-Z])/g, '$1 $2').replace('Https', 'HTTPS');
}

function time(value: string) {
  return <time dateTime={value}>{new Date(value).toISOString().slice(0, 19).replace('T', ' ')}</time>;
}

function IncidentRow({ item, onSeen }: { item: Incident; onSeen?: () => void }) {
  return (
    <Paper variant="outlined" sx={{ p: 2, display: 'flex', alignItems: 'center', flexWrap: 'wrap', gap: 2 }}>
      <Box sx={{ flex: '1 1 260px' }}>
        <Typography sx={{ fontWeight: 700 }}>{words(item.domain)} · {words(item.category)}</Typography>
        <Stack direction="row" spacing={1} sx={{ alignItems: 'center', mt: 0.75 }}>
          <Chip size="small" label={item.severity} color={item.recoveredUtc ? 'default' : item.severity === 'Warning' ? 'warning' : 'error'} />
          <Typography variant="body2">{words(item.evidence)}</Typography>
        </Stack>
      </Box>
      <Box sx={{ flex: '1 1 280px', fontVariantNumeric: 'tabular-nums' }}>
        <Typography variant="body2">First detected: {time(item.firstDetectedUtc)}</Typography>
        <Typography variant="body2">Last observed: {time(item.lastObservedUtc)}</Typography>
        {item.recoveredUtc && <Typography variant="body2">Recovered: {time(item.recoveredUtc)}</Typography>}
      </Box>
      <Stack spacing={0.5} sx={{ alignItems: 'flex-start', flex: '1 1 240px' }}>
        {!item.recoveredUtc && <Typography variant="body2">{words(item.guidance)}</Typography>}
        {item.acknowledgedUtc ? <Typography variant="body2">Seen: {time(item.acknowledgedUtc)}</Typography>
          : !onSeen ? <Typography variant="body2">Not acknowledged</Typography>
          : <Button variant="outlined" onClick={onSeen}>Mark as seen</Button>}
      </Stack>
    </Paper>
  );
}

type View =
  | { kind: 'loading' }
  | { kind: 'failed'; denied: boolean }
  | { kind: 'ready'; report: Awaited<ReturnType<typeof readStatus>>; changed: boolean };

function failure(error: unknown): View {
  return { kind: 'failed', denied: error instanceof ApiRequestError && [401, 403].includes(error.status) };
}

export function SystemStatusPage() {
  const interrupted = useContext(ServiceInterrupted);
  return interrupted ? <Typography sx={{ mt: 3 }}>System status is unavailable.</Typography> : <StatusReport />;
}

function StatusReport() {
  const [view, setView] = useState<View>({ kind: 'loading' });
  useEffect(() => {
    let cancelled = false;
    void readStatus().then(
      report => { if (!cancelled) setView({ kind: 'ready', report, changed: false }); },
      error => { if (!cancelled) setView(failure(error)); },
    );
    return () => { cancelled = true; };
  }, []);

  async function refresh(item?: Incident) {
    setView({ kind: 'loading' });
    try {
      let changed = false;
      if (item) {
        try {
          await acknowledge(item);
        } catch (error) {
          if (!(error instanceof ApiRequestError && error.status === 409)) throw error;
          changed = true;
        }
      }
      setView({ kind: 'ready', report: await readStatus(), changed });
    } catch (error) {
      setView(failure(error));
    }
  }

  return (
    <Stack spacing={2} sx={{ mt: 3, maxWidth: 1160 }}>
      <Stack direction="row" sx={{ alignItems: 'center' }} spacing={2}>
        <Typography component="h2" sx={{ fontWeight: 700, fontSize: 18 }}>System Status</Typography>
        <Button variant="outlined" disabled={view.kind === 'loading'} onClick={() => void refresh()}>
          {view.kind === 'loading' ? 'Checking…' : 'Refresh'}
        </Button>
      </Stack>
      {view.kind === 'failed' && <Alert severity="warning">
        {view.denied ? 'Access could not be verified. A current Director session is required.'
          : 'System status is unavailable. Refresh to check the current state.'}
      </Alert>}
      {view.kind === 'ready' && <>
        {view.changed && <Alert severity="info">The incident changed. Review the refreshed status before marking it as seen.</Alert>}
        <Typography>Availability at last refresh: <strong>{view.report.availability}</strong> · All times UTC</Typography>
        <Typography component="h3" sx={{ fontWeight: 700 }}>Active incidents ({view.report.active.length})</Typography>
        <Typography variant="body2">Marking an incident as seen is shared with other Directors. It does not resolve the incident.</Typography>
        {view.report.active.map(item => <IncidentRow key={item.occurrenceId} item={item} onSeen={() => void refresh(item)} />)}
        <Typography component="h3" sx={{ fontWeight: 700 }}>Recent recoveries ({view.report.recent.length})</Typography>
        <Typography variant="body2">Up to 100 recoveries from this run. History and acknowledgements reset on restart.</Typography>
        {view.report.recent.map(item => <IncidentRow key={item.occurrenceId} item={item} />)}
      </>}
    </Stack>
  );
}
