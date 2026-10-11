import { utcIsoToWall } from './orderDeadline';
import type { OrderDetail } from './workClient';

export type DraftFolder = {
  key: string;
  label: string;
  folderPath: string;
  fileName: string;
};

export type DraftImage = {
  key: string;
  fileId: string;
  mediaType: string;
  width: number;
  height: number;
};

export type DraftAssignee = {
  employeeId: string;
  fullName: string;
  initials: string;
  avatarColor: string;
  isActive: boolean;
};

export type DraftChecklistItem = {
  key: string;
  parentKey: string | null;
  text: string;
  completed: boolean;
  notes: string;
  folderPath: string;
  fileName: string;
  assignees: DraftAssignee[];
};

export type OrderDraft = {
  title: string;
  description: string;
  quantity: string;
  orderTypeId: string;
  workState: string;
  deadlineDate: string;
  deadlineTime: string;
  isUrgent: boolean;
  ownerId: string;
  assigneeId: string;
  participantIds: string[];
  observerIds: string[];
  folders: DraftFolder[];
  images: DraftImage[];
  checklist: DraftChecklistItem[];
  representativeId: string;
  representativeName: string;
  representativeCompanyId: string;
  representativeHistorical: boolean;
  representativeActive: boolean;
};

const holdPrefix = 'order-draft:';

export function draftFromOrder(order: OrderDetail): OrderDraft {
  const wall = order.deadline ? utcIsoToWall(order.deadline, order.timeZone) : { date: '', time: '' };
  const ids = (role: string) => order.team.filter((member) => member.role === role).map((member) => member.employeeId);
  return {
    title: order.title,
    description: order.description ?? '',
    quantity: String(order.quantity),
    orderTypeId: order.orderTypeId,
    workState: order.workState,
    deadlineDate: wall.date,
    deadlineTime: wall.time,
    isUrgent: order.isUrgent,
    ownerId: ids('owner')[0] ?? '',
    assigneeId: ids('assignee')[0] ?? '',
    participantIds: ids('participant'),
    observerIds: ids('observer'),
    folders: order.folders
      .slice()
      .sort((left, right) => left.sortOrder - right.sortOrder)
      .map((folder) => ({
        key: folder.id,
        label: folder.label,
        folderPath: folder.folderPath,
        fileName: folder.fileName ?? '',
      })),
    images: (order.images ?? [])
      .slice()
      .sort((left, right) => left.sortOrder - right.sortOrder)
      .map((image) => ({
        key: image.fileId,
        fileId: image.fileId,
        mediaType: image.mediaType,
        width: image.width,
        height: image.height,
      })),
    representativeId: order.representative?.id ?? '',
    representativeName: order.representative?.name ?? '',
    representativeCompanyId: order.representative?.linkedToCustomer && order.customer.kind === 'company' ? order.customer.id : '',
    representativeHistorical: Boolean(order.representative && !order.representative.linkedToCustomer),
    representativeActive: order.representative?.isActive ?? true,
    checklist: (order.checklist ?? [])
      .slice()
      .sort((left, right) => left.sortOrder - right.sortOrder || left.id.localeCompare(right.id))
      .map((item) => ({
        key: item.id,
        parentKey: item.parentId,
        text: item.text,
        completed: item.completed,
        notes: item.notes ?? '',
        folderPath: item.folderPath ?? '',
        fileName: item.fileName ?? '',
        assignees: item.assignees.map((assignee) => ({
          employeeId: assignee.employeeId,
          fullName: assignee.fullName,
          initials: assignee.initials,
          avatarColor: assignee.avatarColor,
          isActive: assignee.isActive,
        })),
      })),
  };
}

export function heldDraftFor(order: OrderDetail, held: OrderDraft): OrderDraft {
  const saved = draftFromOrder(order);
  return {
    ...saved,
    ...held,
    representativeId: held.representativeId ?? saved.representativeId,
    representativeName: held.representativeName ?? saved.representativeName,
    representativeCompanyId: held.representativeCompanyId ?? saved.representativeCompanyId,
    representativeHistorical: held.representativeHistorical ?? saved.representativeHistorical,
    representativeActive: held.representativeActive ?? saved.representativeActive,
    folders: held.folders ?? saved.folders,
    images: Array.isArray(held.images) ? held.images : saved.images,
    checklist: Array.isArray(held.checklist) ? held.checklist : saved.checklist,
  };
}

export function sameDraft(left: OrderDraft, right: OrderDraft): boolean {
  return JSON.stringify(comparable(left)) === JSON.stringify(comparable(right));
}

export function readHeldDraft(orderId: string): { version: number; draft: OrderDraft } | null {
  try {
    const parsed = JSON.parse(sessionStorage.getItem(holdPrefix + orderId) ?? '') as { version?: unknown; draft?: OrderDraft };
    if (!parsed?.draft || typeof parsed.version !== 'number') {
      return null;
    }
    return { version: parsed.version, draft: parsed.draft };
  } catch {
    return null;
  }
}

export function writeHeldDraft(orderId: string, version: number, draft: OrderDraft) {
  sessionStorage.setItem(holdPrefix + orderId, JSON.stringify({ version, draft }));
}

export function clearHeldDraft(orderId: string) {
  sessionStorage.removeItem(holdPrefix + orderId);
}

function comparable(draft: OrderDraft) {
  return {
    title: draft.title,
    description: draft.description,
    quantity: draft.quantity,
    orderTypeId: draft.orderTypeId,
    workState: draft.workState,
    deadlineDate: draft.deadlineDate,
    deadlineTime: draft.deadlineTime,
    isUrgent: draft.isUrgent,
    ownerId: draft.ownerId,
    assigneeId: draft.assigneeId,
    participantIds: draft.participantIds,
    observerIds: draft.observerIds,
    folders: draft.folders.map((folder) => ({
      label: folder.label,
      folderPath: folder.folderPath,
      fileName: folder.fileName,
    })),
    images: (draft.images ?? []).map((image) => image.fileId),
    checklist: (draft.checklist ?? []).map((item) => ({
      key: item.key,
      parentKey: item.parentKey,
      text: item.text,
      completed: item.completed,
      notes: item.notes,
      folderPath: item.folderPath,
      fileName: item.fileName,
      assignees: (item.assignees ?? []).map((assignee) => assignee.employeeId),
    })),
    representativeId: draft.representativeId ?? '',
  };
}
