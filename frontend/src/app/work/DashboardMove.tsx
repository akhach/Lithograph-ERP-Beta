import { useState } from 'react';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Dialog from '@mui/material/Dialog';
import DialogActions from '@mui/material/DialogActions';
import DialogContent from '@mui/material/DialogContent';
import DialogTitle from '@mui/material/DialogTitle';
import Menu from '@mui/material/Menu';
import MenuItem from '@mui/material/MenuItem';
import Typography from '@mui/material/Typography';
import { indicatorColors, tokens } from '../../theme/tokens';
import {
  deadlineMoveTargets,
  moveTargetLabel,
  pickerInstruction,
  statusMoveTargets,
  type MoveMode,
  type PickerDraft,
} from './movePlan';
import type { OrderListItem } from './workClient';

export function MovePicker({
  title,
  target,
  draft,
  message,
  busy,
  onCancel,
  onConfirm,
  onDraft,
}: {
  title: string;
  target: string;
  draft: PickerDraft;
  message: string | null;
  busy: boolean;
  onCancel: () => void;
  onConfirm: () => void;
  onDraft: (patch: Partial<PickerDraft>) => void;
}) {
  return (
    <Dialog open onClose={onCancel} fullWidth maxWidth="xs" aria-labelledby="move-picker-title">
      <DialogTitle id="move-picker-title" sx={{ fontSize: 20, fontWeight: 700 }}>
        {`Move ${title} to ${moveTargetLabel(target)}`}
      </DialogTitle>
      <DialogContent sx={{ display: 'flex', flexDirection: 'column', gap: 1 }}>
        <Typography sx={{ fontSize: tokens.size.body }}>{pickerInstruction(target)}</Typography>
        <ClockField
          label="Deadline date"
          type="date"
          value={draft.date}
          min={draft.dateMin}
          max={draft.dateMax}
          disabled={draft.lockDate || busy}
          onChange={(date) => onDraft({ date })}
        />
        <ClockField
          label="Deadline time"
          type="time"
          value={draft.time}
          disabled={busy}
          onChange={(time) => onDraft({ time })}
        />
        {message ? <Typography role="alert" sx={{ fontSize: tokens.size.body }}>{message}</Typography> : null}
      </DialogContent>
      <DialogActions>
        <Button variant="outlined" onClick={onCancel} disabled={busy}>Cancel</Button>
        <Button variant="contained" onClick={onConfirm} disabled={busy}>Move here</Button>
      </DialogActions>
    </Dialog>
  );
}

function ClockField({
  label,
  type,
  value,
  min,
  max,
  disabled,
  onChange,
}: {
  label: string;
  type: 'date' | 'time';
  value: string;
  min?: string;
  max?: string | null;
  disabled?: boolean;
  onChange: (value: string) => void;
}) {
  return (
    <Box component="label" sx={{ fontSize: 12 }}>
      {label}
      <Box
        component="input"
        type={type}
        aria-label={label}
        value={value}
        min={min || undefined}
        max={max || undefined}
        disabled={disabled}
        onChange={(event) => onChange(event.target.value)}
        sx={{
          display: 'block',
          boxSizing: 'border-box',
          width: '100%',
          mt: 0.25,
          minHeight: tokens.size.control,
          font: 'inherit',
          fontSize: tokens.size.body,
          px: 0.75,
        }}
      />
    </Box>
  );
}

export function MoveMenu({
  order,
  columnId,
  mode,
  disabled,
  onChoose,
}: {
  order: OrderListItem;
  columnId: string;
  mode: MoveMode;
  disabled: boolean;
  onChoose: (target: string) => void;
}) {
  const [anchor, setAnchor] = useState<HTMLElement | null>(null);
  const targets = mode === 'status' ? statusMoveTargets : deadlineMoveTargets;
  return (
    <>
      <Button
        type="button"
        size="small"
        variant="outlined"
        aria-label={`Move ${order.title}`}
        aria-haspopup="menu"
        aria-expanded={anchor ? true : undefined}
        disabled={disabled}
        draggable
        onDragStart={(event) => {
          event.preventDefault();
          event.stopPropagation();
        }}
        onClick={(event) => {
          event.preventDefault();
          event.stopPropagation();
          setAnchor(event.currentTarget);
        }}
        sx={{ position: 'relative', zIndex: 2, fontSize: tokens.size.body, minHeight: 28, py: 0.25, px: 1, alignSelf: 'flex-start' }}
      >
        Move
      </Button>
      <Menu anchorEl={anchor} open={Boolean(anchor)} onClose={() => setAnchor(null)}>
        {targets.map(([id, label]) => {
          const invalid = id === 'awaiting_payment' || id === 'payment_pending';
          const name = id === columnId
            ? `${label}, already in this group`
            : invalid
              ? `${label}, not a move target`
              : label;
          return (
            <MenuItem
              key={id}
              onClick={() => {
                setAnchor(null);
                onChoose(id);
              }}
              sx={{ fontSize: tokens.size.body, color: invalid ? indicatorColors.errorForeground : undefined, whiteSpace: 'normal' }}
            >
              {name}
            </MenuItem>
          );
        })}
      </Menu>
    </>
  );
}
