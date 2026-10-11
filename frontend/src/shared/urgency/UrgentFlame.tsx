import Box from '@mui/material/Box';
import { indicatorColors, tokens } from '../../theme/tokens';

type UrgentFlameProps = {
  pressed: boolean;
  onPressedChange: (pressed: boolean) => void;
};

export function UrgentFlame({ pressed, onPressedChange }: UrgentFlameProps) {
  return (
    <Box
      component="button"
      type="button"
      aria-pressed={pressed}
      aria-label="Urgent"
      onClick={() => onPressedChange(!pressed)}
      sx={{
        width: tokens.size.control,
        height: tokens.size.control,
        display: 'inline-flex',
        alignItems: 'center',
        justifyContent: 'center',
        border: 1,
        borderColor: 'divider',
        borderRadius: 1,
        bgcolor: 'background.paper',
        cursor: 'pointer',
        p: 0,
      }}
    >
      <FlameSvg pressed={pressed} />
    </Box>
  );
}

export function UrgentIndicator() {
  return (
    <Box component="span" role="img" aria-label="Urgent" sx={{ display: 'inline-flex', flex: '0 0 auto' }}>
      <FlameSvg pressed />
    </Box>
  );
}

function FlameSvg({ pressed }: { pressed: boolean }) {
  return (
    <svg width="18" height="18" viewBox="0 0 24 24" aria-hidden="true">
      <path
        fill={pressed ? indicatorColors.urgentOn : indicatorColors.urgentOff}
        fillRule="evenodd"
        d="M12 1c.6 3.2 3.2 5.2 3.2 8.2 0 1.2-.5 2.2-1.2 2.9 2.2-.9 3.6-2.7 3.6-2.7 2.2 2.8 3.4 5 3.4 7.6 0 3.6-3.8 6-9 6s-9-2.4-9-6c0-3.4 2.2-5.8 2.2-5.8 1 1.8 2.2 2.6 2.2 2.6C7.4 11 9 7.2 12 1zm0 11.5c.8 1.5 2.2 2.3 2.2 3.9 0 1.8-1 3.2-2.2 3.2s-2.2-1.4-2.2-3.2c0-1.6 1.4-2.4 2.2-3.9z"
      />
    </svg>
  );
}
