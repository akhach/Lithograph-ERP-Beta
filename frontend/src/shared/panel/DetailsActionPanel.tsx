import type { ReactNode } from 'react';
import { useId } from 'react';
import Box from '@mui/material/Box';
import Typography from '@mui/material/Typography';
import { tokens } from '../../theme/tokens';

type DetailsActionPanelProps = {
  title: string;
  actions?: ReactNode;
  children: ReactNode;
};

export function DetailsActionPanel({ title, actions, children }: DetailsActionPanelProps) {
  const titleId = useId();

  return (
    <Box
      component="section"
      aria-labelledby={titleId}
      sx={{ bgcolor: 'background.paper', border: 1, borderColor: 'divider', borderRadius: 1 }}
    >
      <Box
        sx={{
          display: 'flex',
          alignItems: 'center',
          justifyContent: 'space-between',
          gap: 2,
          px: 2,
          minHeight: 52,
          borderBottom: 1,
          borderColor: 'divider',
        }}
      >
        <Typography id={titleId} component="h2" sx={{ fontSize: 16, fontWeight: 700 }}>
          {title}
        </Typography>
        {actions ? <Box sx={{ display: 'flex', gap: 1, flexShrink: 0 }}>{actions}</Box> : null}
      </Box>
      <Box sx={{ p: 2, fontSize: tokens.size.body }}>{children}</Box>
    </Box>
  );
}
