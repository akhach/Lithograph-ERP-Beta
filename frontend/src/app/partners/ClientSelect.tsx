import { useEffect, useState } from 'react';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Checkbox from '@mui/material/Checkbox';
import FormControlLabel from '@mui/material/FormControlLabel';
import Typography from '@mui/material/Typography';
import { failureMessage } from '../api/client';
import { LabeledTextField } from '../../shared/form/LabeledTextField';
import { tokens } from '../../theme/tokens';
import { quickClientApi, type ClientSelectionItem, type QuickClientApi } from './partnersClient';

type ClientSelectProps = {
  selected: ClientSelectionItem | null;
  onSelect: (party: ClientSelectionItem) => void;
  api?: QuickClientApi;
};

export function ClientSelect({ selected, onSelect, api = quickClientApi }: ClientSelectProps) {
  const [search, setSearch] = useState('');
  const [page, setPage] = useState(1);
  const [items, setItems] = useState<ClientSelectionItem[]>([]);
  const [total, setTotal] = useState(0);
  const [showInactive, setShowInactive] = useState(false);
  const [inactivePage, setInactivePage] = useState(1);
  const [inactiveItems, setInactiveItems] = useState<ClientSelectionItem[]>([]);
  const [inactiveTotal, setInactiveTotal] = useState(0);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    let cancelled = false;
    api
      .searchClients(search, 'new', page)
      .then((result) => {
        if (cancelled) {
          return;
        }
        setItems((current) => (page === 1 ? result.items : [...current, ...result.items]));
        setTotal(result.total);
        setError(null);
      })
      .catch((caught: unknown) => {
        if (!cancelled) {
          setError(failureMessage(caught));
        }
      });
    return () => {
      cancelled = true;
    };
  }, [api, page, search]);

  useEffect(() => {
    if (!showInactive) {
      return;
    }
    let cancelled = false;
    api
      .searchClients(search, 'inactive', inactivePage)
      .then((result) => {
        if (cancelled) {
          return;
        }
        setInactiveItems((current) => (inactivePage === 1 ? result.items : [...current, ...result.items]));
        setInactiveTotal(result.total);
        setError(null);
      })
      .catch((caught: unknown) => {
        if (!cancelled) {
          setError(failureMessage(caught));
        }
      });
    return () => {
      cancelled = true;
    };
  }, [api, inactivePage, search, showInactive]);

  function changeSearch(value: string) {
    setSearch(value);
    setPage(1);
    setInactivePage(1);
    setItems([]);
    setInactiveItems([]);
  }

  const selectable = items.filter((item) => item.isActive);
  const unexpectedInactive = items.filter((item) => !item.isActive);

  return (
    <Box sx={{ display: 'grid', gap: 1 }}>
      <LabeledTextField id="client-search" label="Find a client" value={search} onChange={changeSearch} />
      <Typography sx={{ fontSize: tokens.size.body, color: 'text.secondary' }}>
        {selected
          ? `Selected client: ${selected.name} (${selected.kind === 'company' ? 'Company' : 'Contact'})`
          : 'No client selected'}
      </Typography>
      {error ? (
        <Typography role="alert" sx={{ fontSize: tokens.size.body }}>
          {error}
        </Typography>
      ) : null}
      <Box component="ul" aria-label="Active clients" sx={{ listStyle: 'none', m: 0, p: 0, display: 'grid', gap: 0.75 }}>
        {selectable.map((item) => (
          <li key={`${item.kind}-${item.id}`}>
            <Button type="button" variant="outlined" onClick={() => onSelect(item)}>
              {`Select ${item.kind === 'company' ? 'company' : 'contact'} ${item.name}`}
            </Button>
          </li>
        ))}
        {selectable.length === 0 ? (
          <Typography sx={{ fontSize: tokens.size.body, color: 'text.secondary' }}>No active clients match.</Typography>
        ) : null}
      </Box>
      {items.length < total ? (
        <Button type="button" variant="text" onClick={() => setPage((current) => current + 1)}>
          Load more active clients
        </Button>
      ) : null}
      {unexpectedInactive.map((item) => (
        <Typography key={`${item.kind}-${item.id}`} sx={{ fontSize: tokens.size.body }}>
          {`${item.name} · Inactive. Not available for new work.`}
        </Typography>
      ))}
      <FormControlLabel
        control={<Checkbox checked={showInactive} onChange={(event) => setShowInactive(event.target.checked)} />}
        label="Show inactive clients"
      />
      {showInactive ? (
        <Box component="ul" aria-label="Inactive clients" sx={{ listStyle: 'none', m: 0, p: 0, display: 'grid', gap: 0.5 }}>
          {inactiveItems.map((item) => (
            <Typography key={`${item.kind}-${item.id}`} component="li" sx={{ fontSize: tokens.size.body }}>
              {`${item.name} · Inactive. Not available for new work.`}
            </Typography>
          ))}
          {inactiveItems.length === 0 ? (
            <Typography sx={{ fontSize: tokens.size.body, color: 'text.secondary' }}>No inactive clients match.</Typography>
          ) : null}
        </Box>
      ) : null}
      {showInactive && inactiveItems.length < inactiveTotal ? (
        <Button type="button" variant="text" onClick={() => setInactivePage((current) => current + 1)}>
          Load more inactive clients
        </Button>
      ) : null}
    </Box>
  );
}
