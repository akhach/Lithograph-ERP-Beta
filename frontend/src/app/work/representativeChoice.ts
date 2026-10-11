import type { OrderDraft } from './orderDraft';

export function representativeCompanyId(customer: { kind: string; id: string } | null): string | null {
  return customer?.kind === 'company' ? customer.id : null;
}

export function representativeNote(customer: { kind: string; id: string } | null, draft: OrderDraft): string | null {
  if (!draft.representativeId) {
    return null;
  }
  if (!customer) {
    return 'This contact person needs a company client. Clear the contact or choose a company.';
  }
  if (customer.kind !== 'company') {
    return 'An individual client has no separate contact person. Clear the contact or choose a company.';
  }
  if (!draft.representativeHistorical && draft.representativeCompanyId !== customer.id) {
    return 'This contact person is not linked to the selected client. Clear the contact or choose another.';
  }
  if (!draft.representativeActive) {
    return 'This contact is inactive.';
  }
  if (draft.representativeHistorical) {
    return 'This contact is no longer at this company.';
  }
  return null;
}

export function representativeBlocksSave(customer: { kind: string; id: string } | null, draft: OrderDraft): boolean {
  if (!draft.representativeId) {
    return false;
  }
  if (!customer || customer.kind !== 'company') {
    return true;
  }
  return !draft.representativeHistorical && draft.representativeCompanyId !== customer.id;
}
