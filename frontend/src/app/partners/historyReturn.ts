export function safeHistoryReturn(value: string | null): string | null {
  if (!value || value.startsWith('//') || value.includes('\\') || value.includes('://') || value.includes('..')) {
    return null;
  }
  if (!value.startsWith('/partners/companies/') && !value.startsWith('/partners/contacts/')) {
    return null;
  }
  return value;
}
