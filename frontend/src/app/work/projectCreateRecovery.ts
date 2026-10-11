import { ApiRequestError } from '../api/client';
import { classifyCreateFailure } from './orderCreateRecovery';

export { classifyCreateFailure };

export const uncertainProjectMessage =
  'The project may still be saving. Retry the original save before sending any later edits. A second project will not be created.';

export const reusedUnresolvedProjectMessage =
  'The saved project could not be found. Recovery did not succeed.';

export const reusedForbiddenProjectMessage =
  'The saved project cannot be opened with your current access. Recovery did not succeed.';

export const reusedUncheckedProjectMessage =
  'The saved project could not be checked. Recovery did not succeed.';

export function reusedResolvedProjectMessage(referenceNumber: string) {
  return `This key already saved ${referenceNumber}. Changes still on this draft were not saved onto that project.`;
}

export const recoveredProjectEditMessage =
  'This project was created from the original save. Edits made after that save are still in this draft and are not saved yet.';

const noticePrefix = 'project-create-notice:';

export function writeProjectNotice(projectId: string, message: string) {
  sessionStorage.setItem(noticePrefix + projectId, message);
}

export function takeProjectNotice(projectId: string): string | null {
  const message = sessionStorage.getItem(noticePrefix + projectId);
  if (message) {
    sessionStorage.removeItem(noticePrefix + projectId);
  }
  return message;
}

export function projectLookupFailure(error: unknown): 'unchecked' | 'forbidden' | 'missing' {
  if (!(error instanceof ApiRequestError) || error.status === 0 || error.status === 408 || error.status >= 500) {
    return 'unchecked';
  }
  return error.status === 403 ? 'forbidden' : 'missing';
}
