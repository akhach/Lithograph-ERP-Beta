import { useState } from 'react';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Typography from '@mui/material/Typography';
import { LabeledTextField } from '../../shared/form/LabeledTextField';
import { tokens } from '../../theme/tokens';
import { ClientSelect } from './ClientSelect';
import { NewClientDialog } from './NewClientDialog';
import { type QuickClientApi, type QuickClientParty } from './partnersClient';

type QuickClientCallerProps = {
  api?: QuickClientApi;
};

export function QuickClientCaller({ api }: QuickClientCallerProps) {
  const [title, setTitle] = useState('Brochure cover');
  const [note, setNote] = useState('Keep the Friday deadline');
  const [party, setParty] = useState<QuickClientParty | null>(null);
  const [open, setOpen] = useState(false);
  const [session, setSession] = useState(0);

  function choose(next: QuickClientParty) {
    if (!next.isActive) {
      return;
    }
    setParty(next);
    setOpen(false);
  }

  return (
    <Box component="section" aria-label="New client caller" sx={{ display: 'grid', gap: 1.5, maxWidth: 480 }}>
      <Typography sx={{ fontSize: tokens.size.body, color: 'text.secondary' }}>
        Development only. This is not an order screen. Creating a client writes a partner for the signed-in installation.
      </Typography>
      <LabeledTextField id="caller-draft-title" label="Draft title" value={title} onChange={setTitle} />
      <LabeledTextField id="caller-draft-note" label="Draft note" value={note} onChange={setNote} />
      <ClientSelect selected={party} onSelect={choose} api={api} />
      <Button
        type="button"
        onClick={() => {
          setSession((current) => current + 1);
          setOpen(true);
        }}
      >
        New client
      </Button>
      <NewClientDialog key={session} open={open} onClose={() => setOpen(false)} onSelect={choose} api={api} />
    </Box>
  );
}
