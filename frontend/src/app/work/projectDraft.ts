import { utcIsoToWall, wallTimeToUtcIso, withDefaultDeadlineTime } from './orderDeadline';
import { clearHeldDraft, readHeldDraft, sameDraft, writeHeldDraft, type OrderDraft } from './orderDraft';
import { teamPayload } from './orderPayload';
import type { ProjectDetail, ProjectWriteBody } from './workClient';

const holdId = (projectId: string) => `project:${projectId}`;

export function blankProjectDraft(): OrderDraft {
  return {
    title: '',
    description: '',
    quantity: '1',
    orderTypeId: '',
    workState: 'open',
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

export function draftFromProject(project: ProjectDetail): OrderDraft {
  const wall = project.deadline ? utcIsoToWall(project.deadline, project.timeZone) : { date: '', time: '' };
  const ids = (role: string) => project.team.filter((member) => member.role === role).map((member) => member.employeeId);
  return {
    title: project.title,
    description: project.description ?? '',
    quantity: '1',
    orderTypeId: '',
    workState: 'open',
    deadlineDate: wall.date,
    deadlineTime: wall.time,
    isUrgent: project.isUrgent,
    ownerId: ids('owner')[0] ?? '',
    assigneeId: ids('assignee')[0] ?? '',
    participantIds: ids('participant'),
    observerIds: ids('observer'),
    folders: project.folders
      .slice()
      .sort((left, right) => left.sortOrder - right.sortOrder)
      .map((folder) => ({
        key: folder.id,
        label: folder.label,
        folderPath: folder.folderPath,
        fileName: folder.fileName ?? '',
      })),
    images: project.images
      .slice()
      .sort((left, right) => left.sortOrder - right.sortOrder)
      .map((image) => ({
        key: image.fileId,
        fileId: image.fileId,
        mediaType: image.mediaType,
        width: image.width,
        height: image.height,
      })),
    checklist: [],
    representativeId: project.representative?.id ?? '',
    representativeName: project.representative?.name ?? '',
    representativeCompanyId: project.customer.kind === 'company' ? project.customer.id : '',
    representativeHistorical: false,
    representativeActive: true,
  };
}

export function heldProjectDraft(project: ProjectDetail, held: OrderDraft): OrderDraft {
  const saved = draftFromProject(project);
  return {
    ...saved,
    ...held,
    quantity: '1',
    orderTypeId: '',
    workState: 'open',
    checklist: [],
    folders: held.folders ?? saved.folders,
    images: Array.isArray(held.images) ? held.images : saved.images,
  };
}

export function sameProjectDraft(left: OrderDraft, right: OrderDraft) {
  return sameDraft(left, right);
}

export function readProjectHold(projectId: string) {
  return readHeldDraft(holdId(projectId));
}

export function writeProjectHold(projectId: string, version: number, draft: OrderDraft) {
  writeHeldDraft(holdId(projectId), version, draft);
}

export function clearProjectHold(projectId: string) {
  clearHeldDraft(holdId(projectId));
}

export function projectContent(draft: OrderDraft, timeZone: string, defaultDeadlineTime: string): ProjectWriteBody {
  const clock = withDefaultDeadlineTime(draft.deadlineDate, draft.deadlineTime, defaultDeadlineTime);
  return {
    title: draft.title,
    description: draft.description.trim() ? draft.description : null,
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
  };
}
