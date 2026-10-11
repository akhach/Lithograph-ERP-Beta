export function wallTimeToUtcIso(date: string, time: string, timeZone: string): string {
  const [year, month, day] = date.split('-').map(Number);
  const [hour, minute] = time.split(':').map(Number);
  let utc = Date.UTC(year, month - 1, day, hour, minute, 0);
  for (let attempt = 0; attempt < 4; attempt += 1) {
    const shown = wallParts(utc, timeZone);
    const shownUtc = Date.UTC(shown.year, shown.month - 1, shown.day, shown.hour, shown.minute, shown.second);
    const target = Date.UTC(year, month - 1, day, hour, minute, 0);
    const delta = target - shownUtc;
    if (delta === 0) {
      break;
    }
    utc += delta;
  }
  return new Date(utc).toISOString();
}

export function utcIsoToWall(iso: string, timeZone: string): { date: string; time: string } {
  const shown = wallParts(Date.parse(iso), timeZone);
  return {
    date: `${shown.year}-${pad(shown.month)}-${pad(shown.day)}`,
    time: `${pad(shown.hour)}:${pad(shown.minute)}`,
  };
}

export function formatWall(iso: string, timeZone: string): string {
  return new Intl.DateTimeFormat('en-GB', {
    timeZone,
    year: 'numeric',
    month: 'short',
    day: '2-digit',
    hour: '2-digit',
    minute: '2-digit',
    hourCycle: 'h23',
  }).format(new Date(iso));
}

export function withDefaultDeadlineTime(date: string, time: string, defaultTime: string): { date: string; time: string } {
  if (!date) {
    return { date: '', time: '' };
  }
  return { date, time: time || defaultTime.slice(0, 5) };
}

function pad(value: number): string {
  return String(value).padStart(2, '0');
}

function wallParts(ms: number, timeZone: string): { year: number; month: number; day: number; hour: number; minute: number; second: number } {
  const formatted = new Intl.DateTimeFormat('en-US', {
    timeZone,
    hourCycle: 'h23',
    year: 'numeric',
    month: '2-digit',
    day: '2-digit',
    hour: '2-digit',
    minute: '2-digit',
    second: '2-digit',
  }).formatToParts(new Date(ms));
  const bag = Object.fromEntries(formatted.map((part) => [part.type, part.value]));
  let hour = Number(bag.hour);
  let day = Number(bag.day);
  let month = Number(bag.month);
  let year = Number(bag.year);
  if (hour === 24) {
    hour = 0;
    const shifted = new Date(Date.UTC(year, month - 1, day));
    shifted.setUTCDate(shifted.getUTCDate() + 1);
    year = shifted.getUTCFullYear();
    month = shifted.getUTCMonth() + 1;
    day = shifted.getUTCDate();
  }
  return {
    year,
    month,
    day,
    hour,
    minute: Number(bag.minute),
    second: Number(bag.second),
  };
}
