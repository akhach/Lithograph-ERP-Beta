import type { ReactNode } from 'react';
import Box from '@mui/material/Box';
import Typography from '@mui/material/Typography';
import { tokens } from '../../theme/tokens';
import { FolderLinks } from './FolderLinks';
import { GrowingDescription } from './GrowingDescription';
import { ImagePreview } from './ImagePreview';
import type { OrderDraft } from './orderDraft';
import { TeamGrid, type TeamPerson } from './TeamGrid';
import { projectFieldSx } from './projectFieldSx';
import type { UploadedImage } from './workClient';

export function ProjectColumns({
  draft,
  people,
  readOnly,
  canUpload,
  upload,
  onChange,
  orders,
  pricing,
  costs,
}: {
  draft: OrderDraft;
  people: readonly TeamPerson[];
  readOnly: boolean;
  canUpload: boolean;
  upload: (file: File) => Promise<UploadedImage>;
  onChange: (draft: OrderDraft) => void;
  orders: ReactNode;
  pricing?: ReactNode;
  costs?: ReactNode;
}) {
  return (
    <Box
      sx={{
        flex: '1 1 auto',
        minHeight: 0,
        minWidth: 0,
        display: 'grid',
        gridTemplateColumns: 'minmax(0, 1fr) minmax(0, 1.15fr) minmax(0, 1.1fr)',
        gap: 1,
        p: 1,
        overflow: 'hidden',
      }}
    >
      <Column label="Team, images, folders, and description">
        <TeamGrid draft={draft} people={people} readOnly={readOnly} onChange={onChange} />
        <ImagePreview
          images={draft.images}
          readOnly={readOnly}
          canUpload={canUpload}
          onChange={(images) => onChange({ ...draft, images })}
          upload={upload}
        />
        <Box sx={{ mt: 1 }}>
          <FolderLinks folders={draft.folders} readOnly={readOnly} onChange={(folders) => onChange({ ...draft, folders })} />
        </Box>
        <Box sx={{ mt: 1 }}>
          <Typography component="h2" sx={{ fontSize: tokens.size.body, fontWeight: 700, m: 0, mb: 0.5 }}>Description</Typography>
          <GrowingDescription value={draft.description} readOnly={readOnly} onChange={(description) => onChange({ ...draft, description })} />
        </Box>
      </Column>
      <Column label="Orders">{orders}</Column>
      <Column label="Project pricing, payments, and costs">
        {pricing ?? <Reserved title="Project pricing" message="Project pricing not available yet" />}
        <Reserved title="Customer payments" message="Shared customer payments not available yet" />
        {costs ?? <Reserved title="Actual costs" message="Project costs not available yet" />}
        <Reserved title="Supplier payments" message="Project costs not available yet" />
      </Column>
    </Box>
  );
}

function Column({ label, children }: { label: string; children: ReactNode }) {
  return (
    <Box
      component="section"
      aria-label={label}
      data-scroll="details-column"
      sx={{ overflowY: 'auto', overflowX: 'hidden', minWidth: 0, minHeight: 0, pr: 0.5 }}
    >
      {children}
    </Box>
  );
}

function Reserved({ title, message }: { title: string; message: string }) {
  return (
    <Box component="section" aria-label={title} sx={{ minHeight: 140, mb: 1, p: 1, border: 1, borderColor: 'divider', borderRadius: 1 }}>
      <Typography component="h2" sx={{ fontSize: tokens.size.body, fontWeight: 700, m: 0 }}>{title}</Typography>
      <Typography sx={{ mt: 1, fontSize: tokens.size.body }}>{message}</Typography>
    </Box>
  );
}

export function DeadlineField({ label, type, value, onChange }: { label: string; type: 'date' | 'time'; value: string; onChange: (value: string) => void }) {
  return (
    <Box sx={{ display: 'flex', flexDirection: 'column', gap: 0.25 }}>
      <Box component="label" sx={{ fontSize: 12 }}>{label}</Box>
      <Box component="input" aria-label={label} type={type} value={value} onChange={(event) => onChange(event.target.value)} sx={{ ...projectFieldSx, width: type === 'date' ? 150 : 120 }} />
    </Box>
  );
}
