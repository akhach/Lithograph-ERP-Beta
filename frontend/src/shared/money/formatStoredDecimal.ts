const storedDecimalPattern = /^\d+(?:\.\d+)?$/;

/** Groups a stored decimal string and drops trailing fractional zeros. It does not parse through Number or round. */
export function formatStoredDecimal(value: string): string {
  if (!storedDecimalPattern.test(value)) {
    return value;
  }

  const [whole, fraction = ''] = value.split('.');
  const grouped = whole.replace(/\B(?=(\d{3})+(?!\d))/g, ',');
  const trimmed = fraction.replace(/0+$/, '');
  return trimmed.length === 0 ? grouped : `${grouped}.${trimmed}`;
}
