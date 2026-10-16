import type { ReactNode } from 'react';
import Box from '@mui/material/Box';
import Typography from '@mui/material/Typography';
import { tokens } from '../../theme/tokens';
import { Checklist, type ChecklistPerson } from './Checklist';
import { FolderLinks } from './FolderLinks';
import { GrowingDescription } from './GrowingDescription';
import { ImagePreview } from './ImagePreview';
import type { OrderDraft } from './orderDraft';
import { settlementLabel } from './settlementLabel';
import { TeamGrid, type TeamPerson } from './TeamGrid';
import type { UploadedImage } from './workClient';

export function OrderColumns({
  draft,
  people,
  assignees,
  readOnly,
  canUpload,
  upload,
  onChange,
  activity,
  projectOrder,
  settlementState,
  pricing = null,
  calculator,
  costs,
}: {
  draft: OrderDraft;
  people: readonly TeamPerson[];
  assignees: readonly ChecklistPerson[];
  readOnly: boolean;
  canUpload: boolean;
  upload: (file: File) => Promise<UploadedImage>;
  onChange: (draft: OrderDraft) => void;
  activity: ReactNode;
  projectOrder: boolean;
  settlementState?: string;
  pricing?: ReactNode;
  calculator?: ReactNode;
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
      }}
    >
      <Column label="Team, folders, and description">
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
      <Column label="Checklist and activity">
        <Checklist
          items={draft.checklist}
          people={assignees}
          readOnly={readOnly}
          onChange={(checklist) => onChange({ ...draft, checklist })}
        />
        {activity}
      </Column>
      <Column label="Calculator and financial information">
        {pricing}
        {calculator ?? <Reserved title="Calculations" message="You do not have permission to use the calculator." minHeight={240} />}
        {projectOrder ? (
          <Box component="section" aria-label="Customer payments" sx={{ mb: 1, p: 1, border: 1, borderColor: 'divider', borderRadius: 1 }}>
            <Typography component="h2" sx={{ fontSize: tokens.size.body, fontWeight: 700, m: 0 }}>Customer payments</Typography>
            <Typography sx={{ mt: 0.5, fontSize: tokens.size.body }}>Payments are managed on the project.</Typography>
          </Box>
        ) : (
          <CustomerPayments state={settlementState} unavailable="Financial information not available yet" />
        )}
        {costs ?? <Reserved title="Actual costs" message="Financial information not available yet" minHeight={140} />}
        <Reserved title="Supplier payments" message="Financial information not available yet" minHeight={140} />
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

function CustomerPayments({ state, unavailable }: { state?: string; unavailable: string }) {
  const label = state && state !== 'unavailable' ? settlementLabel(state) : null;
  if (!label) {
    return <Reserved title="Customer payments" message={unavailable} minHeight={140} />;
  }
  return (
    <Box component="section" aria-label="Customer payments" sx={{ mb: 1, p: 1, border: 1, borderColor: 'divider', borderRadius: 1 }}>
      <Typography component="h2" sx={{ fontSize: tokens.size.body, fontWeight: 700, m: 0 }}>Customer payments</Typography>
      <Typography sx={{ mt: 0.5, fontSize: tokens.size.body }}>{label}</Typography>
    </Box>
  );
}

function Reserved({ title, message, minHeight }: { title: string; message: string; minHeight: number }) {
  return (
    <Box component="section" aria-label={title} sx={{ minHeight, mb: 1, p: 1, border: 1, borderColor: 'divider', borderRadius: 1 }}>
      <Typography component="h2" sx={{ fontSize: tokens.size.body, fontWeight: 700, m: 0 }}>{title}</Typography>
      <Typography sx={{ mt: 1, fontSize: tokens.size.body }}>{message}</Typography>
    </Box>
  );
}
