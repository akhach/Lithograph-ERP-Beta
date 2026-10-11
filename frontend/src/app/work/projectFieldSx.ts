import { tokens } from '../../theme/tokens';

export const projectFieldSx = {
  boxSizing: 'border-box',
  minHeight: tokens.size.control,
  maxWidth: '100%',
  font: 'inherit',
  fontSize: tokens.size.body,
  px: 0.75,
  border: 1,
  borderColor: 'divider',
  borderRadius: 1,
  bgcolor: 'background.paper',
  color: 'text.primary',
} as const;
