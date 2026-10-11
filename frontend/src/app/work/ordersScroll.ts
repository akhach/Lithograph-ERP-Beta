const prefix = 'orders-scroll:';

export function readScrollMap(key: string): Record<string, number> {
  try {
    const parsed = JSON.parse(sessionStorage.getItem(prefix + key) ?? '{}') as unknown;
    if (!parsed || typeof parsed !== 'object') {
      return {};
    }
    const positions: Record<string, number> = {};
    for (const [name, value] of Object.entries(parsed)) {
      if (typeof value === 'number' && Number.isFinite(value)) {
        positions[name] = value;
      }
    }
    return positions;
  } catch {
    return {};
  }
}

export function writeScrollMap(key: string, positions: Record<string, number>) {
  sessionStorage.setItem(prefix + key, JSON.stringify(positions));
}
