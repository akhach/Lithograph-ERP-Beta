import { withDefaultDeadlineTime, wallTimeToUtcIso } from './orderDeadline';
import type { OrderDraft } from './orderDraft';
import type { OrderUpdate } from './workClient';

export function teamPayload(draft: OrderDraft): OrderUpdate['team'] {
  const slots: OrderUpdate['team'] = [];
  if (draft.ownerId) {
    slots.push({ role: 'owner', employeeId: draft.ownerId });
  }
  if (draft.assigneeId) {
    slots.push({ role: 'assignee', employeeId: draft.assigneeId });
  }
  for (const employeeId of draft.participantIds) {
    slots.push({ role: 'participant', employeeId });
  }
  for (const employeeId of draft.observerIds) {
    slots.push({ role: 'observer', employeeId });
  }
  return slots;
}

export function orderContent(draft: OrderDraft, timeZone: string, defaultDeadlineTime: string) {
  const quantity = Number(draft.quantity);
  const clock = withDefaultDeadlineTime(draft.deadlineDate, draft.deadlineTime, defaultDeadlineTime);
  return {
    orderTypeId: draft.orderTypeId,
    title: draft.title,
    description: draft.description.trim() ? draft.description : null,
    quantity,
    workState: draft.workState,
    deadline: clock.date ? wallTimeToUtcIso(clock.date, clock.time, timeZone) : null,
    isUrgent: draft.isUrgent,
    team: teamPayload(draft),
    folders: draft.folders.map((folder) => ({
      label: folder.label,
      folderPath: folder.folderPath,
      fileName: folder.fileName.trim() ? folder.fileName.trim() : null,
    })),
    images: draft.images.map((image) => ({ fileId: image.fileId })),
    representativeContactId: draft.representativeId ? draft.representativeId : null,
    checklist: draft.checklist.map((item) => ({
      id: item.key,
      parentId: item.parentKey,
      text: item.text,
      completed: item.completed,
      notes: item.notes.trim() ? item.notes : null,
      folderPath: item.folderPath.trim() ? item.folderPath.trim() : null,
      fileName: item.fileName.trim() ? item.fileName.trim() : null,
      employeeIds: item.assignees.map((assignee) => assignee.employeeId),
    })),
  };
}
