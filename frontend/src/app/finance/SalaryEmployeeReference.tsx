import { Box, Typography } from '@mui/material';

export function EmployeeReference({ id }: { id: string }) {
  // A prefix or suffix can collide, including between employees on different pages.
  return <Typography component="span" variant="caption" sx={{ display: 'block', overflowWrap: 'anywhere' }}>
    Employee reference: <Box component="span" sx={{ fontFamily: 'monospace' }}>{id}</Box>
  </Typography>;
}
