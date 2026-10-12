export const taxTreatments = [
  ['includes_tax', 'Includes tax'],
  ['no_tax', 'No tax charged'],
  ['not_recorded', 'Tax status not recorded'],
] as const;

export function taxLabel(treatment: string): string {
  return taxTreatments.find(([value]) => value === treatment)?.[1] ?? treatment;
}

export function formatAgreedAmount(amount: number, currency = 'AMD'): string {
  return `${new Intl.NumberFormat('en-US', { maximumFractionDigits: 0 }).format(amount)} ${currency}`;
}
