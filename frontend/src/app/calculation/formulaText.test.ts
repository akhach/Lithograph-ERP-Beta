import { describe, expect, it } from 'vitest';
import { formulaForDisplay, isDecimalText } from './formulaText';

describe('formula text', () => {
  it('shows keys while the stored formula keeps field ids', () => {
    const shown = formulaForDisplay('{f-width} * {f-height}', [
      { fieldId: 'f-width', key: 'span' },
      { fieldId: 'f-height', key: 'height' },
    ]);
    expect(shown).toBe('span * height');
  });

  it('rejects exponent and binary-looking numbers without parsing them', () => {
    expect(isDecimalText('0.00000001')).toBe(true);
    expect(isDecimalText('-0.00000001')).toBe(true);
    expect(isDecimalText('12345678901234567890.12345678')).toBe(true);
    expect(isDecimalText('1E-08')).toBe(false);
    expect(isDecimalText('1,000')).toBe(false);
  });
});
