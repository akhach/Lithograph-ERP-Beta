import { describe, expect, it } from 'vitest';
import { bindFormula, formulaForDisplay, formulaForWrite, isDecimalText, isDesignerKey } from './formulaText';

describe('formula text', () => {
  it('shows keys while the stored formula keeps field ids', () => {
    const shown = formulaForDisplay('{f-width} * {f-height}', [
      { fieldId: 'f-width', key: 'span' },
      { fieldId: 'f-height', key: 'height' },
    ]);
    expect(shown).toBe('span * height');
  });

  it('keeps a blank key from erasing a stored field id', () => {
    expect(
      formulaForDisplay('{f-width} * {f-s}', [
        { fieldId: 'f-width', key: '' },
        { fieldId: 'f-s', key: 's' },
      ]),
    ).toBe('{f-width} * s');
  });

  it('binds a displayed formula to the field that owned the reference', () => {
    expect(
      bindFormula('span * s', [
        { fieldId: 'f-width', key: 'span' },
        { fieldId: 'f-s', key: 's' },
      ], '{f-width} * {f-s}'),
    ).toBe('{f-width} * {f-s}');
    expect(
      bindFormula('s * s', [
        { fieldId: 'f-width', key: 's' },
        { fieldId: 'f-s', key: 's' },
      ], '{f-width} * {f-s}'),
    ).toBe('{f-width} * {f-s}');
    expect(
      formulaForWrite('{local-1} * {f-width}', [
        { fieldId: 'local-1', key: 'height', storedId: null },
        { fieldId: 'f-width', key: 'span', storedId: 'f-width' },
      ]),
    ).toBe('height * {f-width}');
    expect(isDesignerKey('span')).toBe(true);
    expect(isDesignerKey('s')).toBe(true);
    expect(isDesignerKey('')).toBe(false);
    expect(isDesignerKey('sum')).toBe(false);
    expect(isDesignerKey('Span')).toBe(false);
  });

  it('rejects exponent and binary-looking numbers without parsing them', () => {
    expect(isDecimalText('0.00000001')).toBe(true);
    expect(isDecimalText('-0.00000001')).toBe(true);
    expect(isDecimalText('12345678901234567890.12345678')).toBe(true);
    expect(isDecimalText('1E-08')).toBe(false);
    expect(isDecimalText('1,000')).toBe(false);
  });
});
