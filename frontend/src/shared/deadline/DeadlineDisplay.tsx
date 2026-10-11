import Box from '@mui/material/Box';
import { tokens } from '../../theme/tokens';

export const DISPLAY_TIME_ZONE = 'Asia/Yerevan';

const formatter = new Intl.DateTimeFormat('en-GB', {
  timeZone: DISPLAY_TIME_ZONE,
  day: '2-digit',
  month: 'short',
  year: 'numeric',
  hour: '2-digit',
  minute: '2-digit',
  hourCycle: 'h23',
});

type DeadlineDisplayProps = {
  value: string | Date | null;
};

export function DeadlineDisplay({ value }: DeadlineDisplayProps) {
  if (value === null) {
    return (
      <Box component="span" sx={{ fontSize: tokens.size.body, color: 'text.secondary' }}>
        No deadline
      </Box>
    );
  }

  const date = value instanceof Date ? value : new Date(value);
  if (Number.isNaN(date.getTime())) {
    return (
      <Box component="span" sx={{ fontSize: tokens.size.body, color: 'text.secondary' }}>
        Invalid deadline
      </Box>
    );
  }

  return (
    <Box component="time" dateTime={date.toISOString()} sx={{ fontSize: tokens.size.body }}>
      {formatter.format(date)}
    </Box>
  );
}
