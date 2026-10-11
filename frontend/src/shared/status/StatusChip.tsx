import Box from '@mui/material/Box';
import { statusColors, type StatusId } from '../../theme/statusColors';
import { tokens } from '../../theme/tokens';

export function StatusChip({ status }: { status: StatusId }) {
  const color = statusColors[status];

  return (
    <Box
      component="span"
      sx={{
        display: 'inline-flex',
        alignItems: 'center',
        minHeight: 24,
        px: 1,
        borderRadius: 999,
        fontSize: tokens.size.body,
        fontWeight: 700,
        lineHeight: 1.2,
        whiteSpace: 'normal',
      }}
      style={{ backgroundColor: color.background, color: color.foreground }}
    >
      {color.label}
    </Box>
  );
}
