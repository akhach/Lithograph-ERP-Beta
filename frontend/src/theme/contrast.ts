import { tokens } from './tokens';

const textContrast = 4.5;
const indicatorContrast = 3;

export function normalizeHex(value: string): string | null {
  const trimmed = value.trim();
  if (!/^#[0-9A-Fa-f]{6}$/.test(trimmed)) {
    return null;
  }
  return trimmed.toUpperCase();
}

export function contrastRatio(first: string, second: string): number {
  const lighter = Math.max(relativeLuminance(first), relativeLuminance(second));
  const darker = Math.min(relativeLuminance(first), relativeLuminance(second));
  return (lighter + 0.05) / (darker + 0.05);
}

/** Text on a filled brand button. Light fills get dark text. */
export function contrastText(background: string): string {
  return contrastRatio('#FFFFFF', background) >= textContrast ? '#FFFFFF' : tokens.text.primary;
}

/** Brand color used as text or a border on the white surface. */
export function inkOnPaper(color: string): string {
  return contrastRatio(color, tokens.surface.paper) >= textContrast ? color : tokens.text.primary;
}

/** A line or focus ring. A very light color falls back so the indicator stays visible. */
export function markOnPaper(color: string, surface: string): string {
  return contrastRatio(color, surface) >= indicatorContrast ? color : tokens.text.primary;
}

function relativeLuminance(hex: string): number {
  const channels = [1, 3, 5].map((offset) => {
    const value = Number.parseInt(hex.slice(offset, offset + 2), 16) / 255;
    return value <= 0.04045 ? value / 12.92 : ((value + 0.055) / 1.055) ** 2.4;
  });
  return 0.2126 * channels[0] + 0.7152 * channels[1] + 0.0722 * channels[2];
}
