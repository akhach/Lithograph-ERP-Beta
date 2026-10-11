import Box from '@mui/material/Box';
import Typography from '@mui/material/Typography';
import { tokens } from '../../theme/tokens';

export function PlaceholderPage({ title, message = 'Not built yet.' }: { title: string; message?: string }) {
  return (
    <Box sx={{ p: 3 }}>
      <Typography component="h1" sx={{ fontSize: 20, fontWeight: 700, color: (theme) => theme.palette.brandInk.main }}>
        {title}
      </Typography>
      <Typography sx={{ mt: 1, fontSize: tokens.size.body }}>{message}</Typography>
    </Box>
  );
}
