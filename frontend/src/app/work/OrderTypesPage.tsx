import { useEffect, useState } from 'react';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Typography from '@mui/material/Typography';
import { failureMessage, type CurrentUser } from '../api/client';
import { tokens } from '../../theme/tokens';
import { manageOrderTypesPermission, workClient, type OrderTypeClient, type OrderTypeOption } from './workClient';

type OrderTypesPageProps = {
  user: CurrentUser;
  client?: OrderTypeClient;
};

export function OrderTypesPage({ user, client = workClient }: OrderTypesPageProps) {
  const allowed = user.permissions.includes(manageOrderTypesPermission);
  const [types, setTypes] = useState<OrderTypeOption[] | null>(null);
  const [name, setName] = useState('');
  const [active, setActive] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  useEffect(() => {
    if (!allowed) {
      return undefined;
    }
    let cancelled = false;
    void client.listOrderTypes().then(
      (rows) => {
        if (!cancelled) {
          setTypes(rows);
          setError(null);
        }
      },
      (caught: unknown) => {
        if (!cancelled) {
          setError(failureMessage(caught));
        }
      },
    );
    return () => {
      cancelled = true;
    };
  }, [allowed, client]);

  if (!allowed) {
    return <Typography sx={{ mt: 2, fontSize: tokens.size.body }}>You do not have permission to manage order types.</Typography>;
  }

  async function create() {
    if (busy) {
      return;
    }
    setBusy(true);
    setError(null);
    try {
      const created = await client.createOrderType(name, active);
      setTypes((current) => [...(current ?? []), created].sort((left, right) => left.name.localeCompare(right.name)));
      setName('');
      setActive(true);
    } catch (caught) {
      setError(failureMessage(caught));
    } finally {
      setBusy(false);
    }
  }

  async function save(orderType: OrderTypeOption, nextName: string, nextActive: boolean) {
    if (busy) {
      return;
    }
    setBusy(true);
    setError(null);
    try {
      const saved = await client.updateOrderType(orderType, nextName, nextActive);
      setTypes((current) => (current ?? []).map((type) => (type.id === saved.id ? saved : type)));
    } catch (caught) {
      setError(failureMessage(caught));
    } finally {
      setBusy(false);
    }
  }

  return (
    <Box sx={{ mt: 2, maxWidth: 640 }}>
      <Typography component="h2" sx={{ fontSize: 16, fontWeight: 700 }}>Order types</Typography>
      <Typography sx={{ mt: 0.5, fontSize: tokens.size.body }}>
        An order needs an active order type. No types are installed with the application.
      </Typography>
      {error ? <Typography role="alert" sx={{ mt: 1, fontSize: tokens.size.body }}>{error}</Typography> : null}
      <Box sx={{ display: 'flex', flexWrap: 'wrap', gap: 1, alignItems: 'end', mt: 1 }}>
        <Box sx={{ display: 'flex', flexDirection: 'column', gap: 0.25, flex: '1 1 200px' }}>
          <Box component="label" htmlFor="new-order-type" sx={{ fontSize: 12 }}>New order type</Box>
          <Box
            component="input"
            id="new-order-type"
            aria-label="New order type"
            value={name}
            onChange={(event) => setName(event.target.value)}
            sx={fieldSx}
          />
        </Box>
        <Box component="label" sx={{ display: 'flex', alignItems: 'center', gap: 0.5, fontSize: tokens.size.body }}>
          <Box component="input" type="checkbox" aria-label="New type is active" checked={active} onChange={(event) => setActive(event.target.checked)} sx={checkboxSx} />
          Active
        </Box>
        <Button variant="contained" disabled={busy} onClick={() => void create()}>Create order type</Button>
      </Box>
      {types === null ? (
        <Typography sx={{ mt: 2, fontSize: tokens.size.body }}>Loading order types</Typography>
      ) : types.length === 0 ? (
        <Typography sx={{ mt: 2, fontSize: tokens.size.body }}>No order types yet.</Typography>
      ) : (
        <Box component="ul" aria-label="Order types" sx={{ listStyle: 'none', m: 0, mt: 2, p: 0, display: 'grid', gap: 1 }}>
          {types.map((type) => (
            <OrderTypeRow key={type.id} orderType={type} busy={busy} onSave={save} />
          ))}
        </Box>
      )}
    </Box>
  );
}

function OrderTypeRow({
  orderType,
  busy,
  onSave,
}: {
  orderType: OrderTypeOption;
  busy: boolean;
  onSave: (orderType: OrderTypeOption, name: string, active: boolean) => Promise<void>;
}) {
  const [name, setName] = useState(orderType.name);
  const [active, setActive] = useState(orderType.isActive);
  return (
    <Box component="li" sx={{ display: 'flex', flexWrap: 'wrap', gap: 1, alignItems: 'center' }}>
      <Box
        component="input"
        aria-label={`Name for ${orderType.name}`}
        value={name}
        onChange={(event) => setName(event.target.value)}
        sx={{ ...fieldSx, flex: '1 1 180px' }}
      />
      <Box component="label" sx={{ display: 'flex', alignItems: 'center', gap: 0.5, fontSize: tokens.size.body }}>
        <Box
          component="input"
          type="checkbox"
          aria-label={`Active ${orderType.name}`}
          checked={active}
          onChange={(event) => setActive(event.target.checked)}
          sx={checkboxSx}
        />
        Active
      </Box>
      <Button variant="outlined" disabled={busy} onClick={() => void onSave(orderType, name, active)}>Save order type</Button>
    </Box>
  );
}

const fieldSx = {
  boxSizing: 'border-box',
  minHeight: tokens.size.control,
  font: 'inherit',
  fontSize: tokens.size.body,
  px: 0.75,
  border: 1,
  borderColor: 'divider',
  borderRadius: 1,
  bgcolor: 'background.paper',
  color: 'text.primary',
} as const;

const checkboxSx = {
  width: 16,
  height: 16,
  accentColor: (theme: { palette: { primary: { main: string } } }) => theme.palette.primary.main,
};
