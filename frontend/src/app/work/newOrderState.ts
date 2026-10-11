import type { OrderDraft } from './orderDraft';
import type { EligibleProject, TeamMember } from './workClient';

const storageKey = 'new-order-draft';

export type NewOrderCustomer = {
  kind: 'company' | 'contact';
  id: string;
  name: string;
};

export type NewOrderState = {
  kind: 'standalone' | 'project';
  customer: NewOrderCustomer | null;
  project: EligibleProject | null;
  draft: OrderDraft;
};

export function blankOrderDraft(): OrderDraft {
  return {
    title: '',
    description: '',
    quantity: '1',
    orderTypeId: '',
    workState: 'needs_clarification',
    deadlineDate: '',
    deadlineTime: '',
    isUrgent: false,
    ownerId: '',
    assigneeId: '',
    participantIds: [],
    observerIds: [],
    folders: [],
    images: [],
    checklist: [],
    representativeId: '',
    representativeName: '',
    representativeCompanyId: '',
    representativeHistorical: false,
    representativeActive: true,
  };
}

export function blankNewOrder(): NewOrderState {
  return { kind: 'standalone', customer: null, project: null, draft: blankOrderDraft() };
}

export function readNewOrder(): NewOrderState | null {
  const raw = sessionStorage.getItem(storageKey);
  if (!raw) {
    return null;
  }
  try {
    const parsed = JSON.parse(raw) as NewOrderState;
    if (!parsed?.draft || (parsed.kind !== 'standalone' && parsed.kind !== 'project')) {
      return null;
    }
    return {
      ...parsed,
      draft: {
        ...blankOrderDraft(),
        ...parsed.draft,
        representativeId: parsed.draft.representativeId ?? '',
        representativeName: parsed.draft.representativeName ?? '',
        representativeCompanyId: parsed.draft.representativeCompanyId ?? '',
        representativeHistorical: parsed.draft.representativeHistorical ?? false,
        representativeActive: parsed.draft.representativeActive ?? true,
      },
    };
  } catch {
    return null;
  }
}

export function writeNewOrder(state: NewOrderState) {
  sessionStorage.setItem(storageKey, JSON.stringify(state));
}

export function clearNewOrder() {
  sessionStorage.removeItem(storageKey);
}

export function hasTeam(draft: OrderDraft) {
  return Boolean(draft.ownerId || draft.assigneeId || draft.participantIds.length > 0 || draft.observerIds.length > 0);
}

export function activeTeam(members: readonly TeamMember[]) {
  const active = members.filter((member) => member.employeeIsActive);
  const ids = (role: string) => active.filter((member) => member.role === role).map((member) => member.employeeId);
  return {
    copied: {
      ownerId: ids('owner')[0] ?? '',
      assigneeId: ids('assignee')[0] ?? '',
      participantIds: ids('participant'),
      observerIds: ids('observer'),
    },
    skippedInactive: members.length - active.length,
  };
}

export function sameNewOrder(left: NewOrderState, right: NewOrderState) {
  return JSON.stringify(left) === JSON.stringify(right);
}
