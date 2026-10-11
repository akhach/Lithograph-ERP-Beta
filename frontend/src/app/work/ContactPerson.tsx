import { useEffect, useState } from 'react';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Dialog from '@mui/material/Dialog';
import DialogActions from '@mui/material/DialogActions';
import DialogContent from '@mui/material/DialogContent';
import DialogTitle from '@mui/material/DialogTitle';
import Typography from '@mui/material/Typography';
import { failureMessage } from '../api/client';
import { tokens } from '../../theme/tokens';
import type { CompanyContactPage } from './workClient';

const pageSize = 20;

type ContactPersonProps = {
  customer: { kind: string; id: string; name: string } | null;
  contactId: string;
  contactName: string;
  readOnly: boolean;
  search: (companyId: string, search: string, page: number, pageSize: number) => Promise<CompanyContactPage>;
  onSelect: (contact: { id: string; name: string }) => void;
  onClear: () => void;
};

export function ContactPerson({ customer, contactId, contactName, readOnly, search, onSelect, onClear }: ContactPersonProps) {
  const [open, setOpen] = useState(false);
  const companyId = customer?.kind === 'company' ? customer.id : null;
  if (!companyId && !contactId) {
    return null;
  }
  if (readOnly) {
    return contactId ? (
      <Typography sx={{ fontSize: tokens.size.body, overflowWrap: 'anywhere' }}>{`Contact person ${contactName}`}</Typography>
    ) : null;
  }

  return (
    <Box sx={{ display: 'flex', alignItems: 'center', gap: 1, minWidth: 0, flexWrap: 'wrap' }}>
      <Typography sx={{ fontSize: tokens.size.body, overflowWrap: 'anywhere' }}>
        {contactId ? `Contact person ${contactName}` : 'No contact person'}
      </Typography>
      {companyId ? (
        <Button variant="outlined" onClick={() => setOpen(true)}>{contactId ? 'Change contact' : 'Choose contact'}</Button>
      ) : null}
      {contactId ? <Button variant="outlined" onClick={onClear}>Clear contact</Button> : null}
      <ContactDialog
        key={open ? companyId ?? 'closed' : 'closed'}
        open={open && companyId !== null}
        companyId={companyId ?? ''}
        search={search}
        onClose={() => setOpen(false)}
        onSelect={(contact) => {
          onSelect(contact);
          setOpen(false);
        }}
        onClear={() => {
          onClear();
          setOpen(false);
        }}
      />
    </Box>
  );
}

function ContactDialog({
  open,
  companyId,
  search,
  onClose,
  onSelect,
  onClear,
}: {
  open: boolean;
  companyId: string;
  search: ContactPersonProps['search'];
  onClose: () => void;
  onSelect: (contact: { id: string; name: string }) => void;
  onClear: () => void;
}) {
  const [query, setQuery] = useState('');
  const [page, setPage] = useState(1);
  const [result, setResult] = useState<CompanyContactPage | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [loading, setLoading] = useState(false);

  useEffect(() => {
    if (!open || companyId.length === 0) {
      return undefined;
    }
    let cancelled = false;
    void search(companyId, query, page, pageSize).then(
      (next) => {
        if (cancelled) {
          return;
        }
        setResult(next);
        setError(null);
        setLoading(false);
      },
      (caught: unknown) => {
        if (!cancelled) {
          setResult(null);
          setError(failureMessage(caught));
          setLoading(false);
        }
      },
    );
    return () => {
      cancelled = true;
    };
  }, [companyId, open, page, query, search]);

  return (
    <Dialog open={open} onClose={onClose} fullWidth maxWidth="sm">
      <DialogTitle>Choose a contact person</DialogTitle>
      <DialogContent>
        <Box
          component="input"
          aria-label="Find a contact"
          value={query}
          onChange={(event) => {
            setQuery(event.target.value);
            setPage(1);
          }}
          sx={{ boxSizing: 'border-box', width: '100%', minHeight: tokens.size.control, mt: 1, font: 'inherit', fontSize: tokens.size.body }}
        />
        {error ? <Typography role="alert" sx={{ mt: 1, fontSize: tokens.size.body }}>{error}</Typography> : null}
        <Box component="ul" aria-label="Company contacts" sx={{ listStyle: 'none', p: 0, m: 0, mt: 1 }}>
          {(result?.items ?? []).map((contact) => (
            <Box component="li" key={contact.id}>
              <Button onClick={() => onSelect(contact)}>{`Select ${contact.name}`}</Button>
            </Box>
          ))}
        </Box>
        {result && result.items.length === 0 ? (
          <Typography sx={{ mt: 1, fontSize: tokens.size.body }}>No active contact at this company matches that search.</Typography>
        ) : null}
        {result && result.total > result.pageSize ? (
          <Box sx={{ display: 'flex', gap: 1, mt: 1 }}>
            <Button disabled={loading || page <= 1} onClick={() => { setLoading(true); setPage((current) => current - 1); }}>Previous page</Button>
            <Button disabled={loading || page * result.pageSize >= result.total} onClick={() => { setLoading(true); setPage((current) => current + 1); }}>Next page</Button>
          </Box>
        ) : null}
      </DialogContent>
      <DialogActions>
        <Button variant="outlined" onClick={onClear}>No contact person</Button>
        <Button variant="outlined" onClick={onClose}>Close</Button>
      </DialogActions>
    </Dialog>
  );
}
