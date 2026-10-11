const labels: Record<string, string> = {
  unavailable: 'Payment tracking unavailable',
  not_priced: 'Price not set',
  outstanding: 'Payment outstanding',
  settled: 'Settled',
};

export function settlementLabel(state: string): string | null {
  return labels[state] ?? null;
}
