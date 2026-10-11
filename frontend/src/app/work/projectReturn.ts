export function safeProjectReturn(value: string | null): string | null {
  if (!value || !value.startsWith('/projects/') || value.startsWith('//') || value.includes('\\') || value.includes('://')) {
    return null;
  }
  return value;
}

export function withProjectReturn(orderId: string, search: string): string {
  const back = safeProjectReturn(new URLSearchParams(search).get('projectReturn'));
  if (!back) {
    return `/orders/${orderId}`;
  }
  return `/orders/${orderId}?projectReturn=${encodeURIComponent(back)}`;
}
