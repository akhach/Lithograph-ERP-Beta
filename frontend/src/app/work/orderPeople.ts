import type { ChecklistPerson } from './Checklist';
import type { OrderDraft } from './orderDraft';
import type { TeamPerson } from './TeamGrid';
import type { AssignmentCandidate, TeamMember } from './workClient';

export function checklistPeople(draft: OrderDraft, candidates: readonly AssignmentCandidate[]): ChecklistPerson[] {
  const people = new Map<string, ChecklistPerson>();
  for (const candidate of candidates) {
    people.set(candidate.id, {
      id: candidate.id,
      fullName: candidate.fullName,
      initials: candidate.initials,
      avatarColor: candidate.avatarColor,
      active: true,
    });
  }
  for (const item of draft.checklist) {
    for (const assignee of item.assignees) {
      if (!people.has(assignee.employeeId)) {
        people.set(assignee.employeeId, {
          id: assignee.employeeId,
          fullName: assignee.fullName,
          initials: assignee.initials,
          avatarColor: assignee.avatarColor,
          active: assignee.isActive,
        });
      }
    }
  }
  return [...people.values()].sort((left, right) => left.fullName.localeCompare(right.fullName));
}

export function teamPeople(candidates: readonly AssignmentCandidate[], members: readonly TeamMember[]): TeamPerson[] {
  const people = new Map<string, TeamPerson>();
  for (const candidate of candidates) {
    people.set(candidate.id, {
      id: candidate.id,
      fullName: candidate.fullName,
      initials: candidate.initials,
      avatarColor: candidate.avatarColor,
    });
  }
  for (const member of members) {
    if (!people.has(member.employeeId)) {
      people.set(member.employeeId, {
        id: member.employeeId,
        fullName: member.employeeName,
        initials: member.initials,
        avatarColor: member.avatarColor,
        inactive: !member.employeeIsActive,
      });
    }
  }
  return [...people.values()].sort((left, right) => left.fullName.localeCompare(right.fullName));
}
