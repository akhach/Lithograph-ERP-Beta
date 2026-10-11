import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import CircularProgress from '@mui/material/CircularProgress';
import Typography from '@mui/material/Typography';
import { indicatorColors, tokens } from '../../theme/tokens';

export function LoadingState({ label = 'Loading' }: { label?: string }) {
  return (
    <Box role="status" sx={{ display: 'flex', alignItems: 'center', gap: 1.5, p: 2 }}>
      <CircularProgress size={20} aria-hidden />
      <Typography sx={{ fontSize: tokens.size.body }}>{label}</Typography>
    </Box>
  );
}

export function EmptyState({ title, detail }: { title: string; detail?: string }) {
  return (
    <Box
      role="status"
      sx={{
        p: 3,
        textAlign: 'center',
        bgcolor: 'background.paper',
        border: 1,
        borderColor: 'divider',
        borderRadius: 1,
      }}
    >
      <Typography sx={{ fontSize: tokens.size.body, fontWeight: 700 }}>{title}</Typography>
      {detail ? (
        <Typography sx={{ fontSize: tokens.size.body, color: 'text.secondary', mt: 0.5 }}>{detail}</Typography>
      ) : null}
    </Box>
  );
}

export function ErrorState({ title, detail, onRetry }: { title: string; detail?: string; onRetry?: () => void }) {
  return (
    <Box
      role="alert"
      sx={{
        p: 2,
        border: 1,
        borderRadius: 1,
        bgcolor: indicatorColors.errorBackground,
        borderColor: indicatorColors.errorBorder,
        color: indicatorColors.errorForeground,
      }}
    >
      <Typography sx={{ fontSize: tokens.size.body, fontWeight: 700 }}>{title}</Typography>
      {detail ? <Typography sx={{ fontSize: tokens.size.body, mt: 0.5 }}>{detail}</Typography> : null}
      {onRetry ? (
        <Button sx={{ mt: 1.5 }} onClick={onRetry}>
          Retry
        </Button>
      ) : null}
    </Box>
  );
}
