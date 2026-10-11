import Box from '@mui/material/Box';
import { tokens } from '../../theme/tokens';

type InitialsAvatarProps = {
  initials: string;
  color: string;
  label: string;
  decorative?: boolean;
};

export function InitialsAvatar({ initials, color, label, decorative = false }: InitialsAvatarProps) {
  const shown = initials.replace(/\s+/g, '').slice(0, 2).toUpperCase();

  return (
    <Box
      component="span"
      role={decorative ? undefined : 'img'}
      aria-hidden={decorative ? true : undefined}
      aria-label={decorative ? undefined : label}
      sx={{
        width: tokens.size.avatar,
        height: tokens.size.avatar,
        minWidth: tokens.size.avatar,
        minHeight: tokens.size.avatar,
        borderRadius: '50%',
        display: 'inline-flex',
        alignItems: 'center',
        justifyContent: 'center',
        color: tokens.surface.paper,
        fontSize: 11,
        fontWeight: 700,
        lineHeight: 1,
        flexShrink: 0,
      }}
      style={{ backgroundColor: color }}
    >
      {shown}
    </Box>
  );
}
