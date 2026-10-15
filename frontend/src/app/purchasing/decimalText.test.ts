import { describe, expect, it } from 'vitest';
import { decimalsDiffer, isWholeAmd, multiplyDecimals, subtractWhole, sumWhole } from './decimalText';

describe('purchase decimal text', () => {
  it('multiplies exact decimal strings and ignores trailing zeros in comparison', () => {
    expect(multiplyDecimals('2.5', '10.5')).toBe('26.25');
    expect(multiplyDecimals('2', '60000')).toBe('120000');
    expect(multiplyDecimals('2.000000', '60000.000000')).toBe('120000');
    expect(multiplyDecimals('1.123456', '1.000001')).toBe('1.123457123456');
    expect(multiplyDecimals('999999999999', '999999999999.999999')).toBe('999999999998999999000000.000001');
    expect(multiplyDecimals('0.000001', '0.000001')).toBe('0.000000000001');
    expect(multiplyDecimals('1.1234567', '1')).toBe('1.1234567');
    expect(decimalsDiffer('26.25', '26')).toBe(true);
    expect(decimalsDiffer('120000.000000000000', '120000')).toBe(false);
    expect(decimalsDiffer('2.5', '')).toBeNull();
  });

  it('adds and subtracts whole AMD without rounding', () => {
    expect(isWholeAmd('26', false)).toBe(true);
    expect(isWholeAmd('0', true)).toBe(true);
    expect(isWholeAmd('0', false)).toBe(false);
    expect(isWholeAmd('20.4', true)).toBe(false);
    expect(isWholeAmd('1000000000000', false)).toBe(false);
    expect(sumWhole(['26', '120000'])).toBe('120026');
    expect(sumWhole(['26.25'])).toBeNull();
    expect(subtractWhole('120000', '20000')).toBe('100000');
    expect(subtractWhole('120000', '0')).toBe('120000');
    expect(subtractWhole('120000', '120001')).toBeNull();
  });
});
