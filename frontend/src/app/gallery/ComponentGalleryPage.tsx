import { useState, type ReactNode } from 'react';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Typography from '@mui/material/Typography';
import { InitialsAvatar } from '../../shared/avatar/InitialsAvatar';
import { ConflictBanner } from '../../shared/conflict/ConflictBanner';
import { DeadlineDisplay } from '../../shared/deadline/DeadlineDisplay';
import { LabeledTextField } from '../../shared/form/LabeledTextField';
import { MoneyDisplay } from '../../shared/money/MoneyDisplay';
import { DetailsActionPanel } from '../../shared/panel/DetailsActionPanel';
import { StatusChip } from '../../shared/status/StatusChip';
import { statusIds } from '../../theme/statusColors';
import { EmptyState, ErrorState, LoadingState } from '../../shared/states/AsyncStates';
import { DataTable } from '../../shared/table/DataTable';
import { UrgentFlame } from '../../shared/urgency/UrgentFlame';
import { tokens } from '../../theme/tokens';
import { QuickClientCaller } from '../partners/QuickClientCaller';

const longText =
  'This example sentence is intentionally long so wrapping, overflow, and keyboard focus can be reviewed. It is not an order, a partner, a price, or any other application record.';

const exampleAvatars = [
  { initials: 'EX', color: '#F97316', label: 'Example EX' },
  { initials: 'AM', color: '#7C3AED', label: 'Example AM' },
  { initials: 'PL', color: '#0D9488', label: 'Example PL' },
  { initials: 'LE', color: '#DB2777', label: 'Example LE' },
] as const;

type ExampleRow = { id: string; name: string; note: string };

const exampleRows: ExampleRow[] = [
  {
    id: 'example-1',
    name: 'Example row with a long label that should wrap inside the cell',
    note: longText,
  },
];

export function ComponentGalleryPage() {
  return (
    <Box sx={{ p: 3, display: 'grid', gap: 3, maxWidth: 960 }}>
      <Box>
        <Typography component="h1" sx={{ fontSize: 20, fontWeight: 700 }}>
          Component gallery
        </Typography>
        <Typography sx={{ mt: 1, fontSize: tokens.size.body }}>
          Development only. Example data on this page is not application data.
        </Typography>
      </Box>

      <Section title="Avatars">
        <Box sx={{ display: 'flex', gap: 1.5, alignItems: 'center' }}>
          {exampleAvatars.map((avatar) => (
            <InitialsAvatar key={avatar.initials} initials={avatar.initials} color={avatar.color} label={avatar.label} />
          ))}
        </Box>
      </Section>

      <Section title="Status">
        <Box sx={{ display: 'flex', gap: 1, flexWrap: 'wrap' }}>
          {statusIds.map((status) => (
            <StatusChip key={status} status={status} />
          ))}
          <StatusChip status="inProduction" />
        </Box>
      </Section>

      <Section title="Deadline and urgency">
        <DeadlineExample />
      </Section>

      <Section title="Money">
        <Box sx={{ display: 'flex', gap: 3, flexWrap: 'wrap' }}>
          <MoneyDisplay amount="150000.50" currency="AMD" shown />
          <MoneyDisplay amount="86420.13" currency="AMD" shown={false} />
        </Box>
        <Typography sx={{ mt: 1, fontSize: tokens.size.body, color: 'text.secondary' }}>
          A hidden amount is display only. It is not permission enforcement.
        </Typography>
      </Section>

      <Section title="Table">
        <DataTable
          columns={[
            { id: 'name', header: 'Name', render: (row: ExampleRow) => row.name },
            { id: 'note', header: 'Note', render: (row: ExampleRow) => row.note },
          ]}
          rows={exampleRows}
          getRowKey={(row) => row.id}
          emptyTitle="No example rows"
        />
        <Box sx={{ mt: 2 }}>
          <DataTable
            columns={[{ id: 'name', header: 'Name', render: (row: ExampleRow) => row.name }]}
            rows={[]}
            getRowKey={(row) => row.id}
            emptyTitle="Nothing to show"
          />
        </Box>
      </Section>

      <Section title="New client">
        <QuickClientCaller />
      </Section>

      <Section title="Form">
        <ExampleForm />
      </Section>

      <Section title="Details panel">
        <DetailsActionPanel title="Example details" actions={<Button>Save example</Button>}>
          {longText}
        </DetailsActionPanel>
      </Section>

      <Section title="Loading, empty, and error">
        <Box sx={{ display: 'grid', gap: 2 }}>
          <LoadingState />
          <EmptyState title="Nothing here yet" detail="This empty state is an example." />
          <ErrorExample />
        </Box>
      </Section>

      <Section title="Conflict">
        <ConflictExample />
      </Section>
    </Box>
  );
}

function Section({ title, children }: { title: string; children: ReactNode }) {
  return (
    <Box component="section" aria-label={title} sx={{ display: 'grid', gap: 1.5 }}>
      <Typography component="h2" sx={{ fontSize: 16, fontWeight: 700 }}>
        {title}
      </Typography>
      {children}
    </Box>
  );
}

function DeadlineExample() {
  const [urgent, setUrgent] = useState(false);

  return (
    <Box sx={{ display: 'flex', alignItems: 'center', gap: 1 }}>
      <DeadlineDisplay value="2026-10-10T14:00:00.000Z" />
      <UrgentFlame pressed={urgent} onPressedChange={setUrgent} />
    </Box>
  );
}

function ExampleForm() {
  const [name, setName] = useState('');
  const [error, setError] = useState<string | undefined>();
  const [saved, setSaved] = useState(false);

  return (
    <Box
      component="form"
      noValidate
      onSubmit={(event) => {
        event.preventDefault();
        if (name.trim() === '') {
          setError('Enter a name.');
          setSaved(false);
          return;
        }
        setError(undefined);
        setSaved(true);
      }}
      sx={{ display: 'grid', gap: 1.5, maxWidth: 360 }}
    >
      <LabeledTextField id="example-name" label="Example name" value={name} onChange={setName} error={error} required />
      <Button type="submit">Check</Button>
      {saved ? <Typography sx={{ fontSize: tokens.size.body }}>Example accepted.</Typography> : null}
    </Box>
  );
}

function ErrorExample() {
  const [note, setNote] = useState<string | null>(null);

  return (
    <Box>
      <ErrorState title="Example failed to load" detail={longText} onRetry={() => setNote('Retry requested. Not built yet.')} />
      {note ? <Typography sx={{ mt: 1, fontSize: tokens.size.body }}>{note}</Typography> : null}
    </Box>
  );
}

function ConflictExample() {
  const [note, setNote] = useState<string | null>(null);

  return (
    <Box>
      <ConflictBanner onReload={() => setNote('Reload requested. Not built yet.')} />
      {note ? <Typography sx={{ mt: 1, fontSize: tokens.size.body }}>{note}</Typography> : null}
    </Box>
  );
}
