import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Typography from '@mui/material/Typography';
import { indicatorColors, tokens } from '../../theme/tokens';

export function ConflictBanner({ onReload, reloadLabel = 'Reload' }: { onReload: () => void; reloadLabel?: string }) {
  return (
    <Box
      role="alert"
      sx={{
        display: 'flex',
        alignItems: 'center',
        justifyContent: 'space-between',
        gap: 2,
        flexWrap: 'wrap',
        p: 1.5,
        border: 1,
        borderRadius: 1,
        bgcolor: indicatorColors.conflictBackground,
        borderColor: indicatorColors.conflictBorder,
        color: indicatorColors.conflictForeground,
      }}
    >
      <Typography sx={{ fontSize: tokens.size.body }}>
        Someone else saved this record. Your changes were not applied.
      </Typography>
      <Button onClick={onReload}>{reloadLabel}</Button>
    </Box>
  );
}
