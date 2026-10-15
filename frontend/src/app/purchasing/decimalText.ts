const decimalPattern = /^(?:0|[1-9]\d*)(?:\.(\d+))?$/;
const wholePattern = /^(?:0|[1-9]\d{0,11})$/;

type Scaled = { digits: bigint; scale: number };

/** Exact decimal multiply. It does not use floating point and does not round. */
export function multiplyDecimals(left: string, right: string): string | null {
  const a = parseDecimal(left);
  const b = parseDecimal(right);
  if (!a || !b || a.digits === 0n || b.digits === 0n) {
    return null;
  }
  return formatScaled(a.digits * b.digits, a.scale + b.scale);
}

/** Null when either value is not a decimal string. Comparison is numeric, so trailing zeros do not count as a difference. */
export function decimalsDiffer(left: string, right: string): boolean | null {
  const a = parseDecimal(left);
  const b = parseDecimal(right);
  if (!a || !b) {
    return null;
  }
  const scale = Math.max(a.scale, b.scale);
  const leftDigits = a.digits * 10n ** BigInt(scale - a.scale);
  const rightDigits = b.digits * 10n ** BigInt(scale - b.scale);
  return leftDigits !== rightDigits;
}

export function isWholeAmd(value: string, allowZero: boolean): boolean {
  const text = value.trim();
  if (!wholePattern.test(text)) {
    return false;
  }
  if (text === '0') {
    return allowZero;
  }
  return true;
}

export function sumWhole(values: readonly string[]): string | null {
  let total = 0n;
  for (const value of values) {
    if (!isWholeAmd(value, false)) {
      return null;
    }
    total += BigInt(value.trim());
  }
  if (total <= 0n || total > 999_999_999_999n) {
    return null;
  }
  return total.toString();
}

export function subtractWhole(total: string, amount: string): string | null {
  if (!isWholeAmd(total, false) || !isWholeAmd(amount, true)) {
    return null;
  }
  const left = BigInt(total.trim());
  const right = BigInt(amount.trim());
  if (right > left) {
    return null;
  }
  return (left - right).toString();
}

function parseDecimal(value: string): Scaled | null {
  const text = value.trim();
  const match = decimalPattern.exec(text);
  if (!match) {
    return null;
  }
  const fraction = match[1] ?? '';
  return { digits: BigInt(text.replace('.', '')), scale: fraction.length };
}

function formatScaled(digits: bigint, scale: number): string {
  const text = digits.toString().padStart(scale + 1, '0');
  if (scale === 0) {
    return text;
  }
  const whole = text.slice(0, text.length - scale);
  const fraction = text.slice(text.length - scale).replace(/0+$/, '');
  return fraction.length === 0 ? whole : `${whole}.${fraction}`;
}
