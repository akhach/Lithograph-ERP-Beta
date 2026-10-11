import { ApiRequestError, isUnreachable } from '../api/client';
import { utcIsoToWall, wallTimeToUtcIso } from './orderDeadline';

/** User-facing sentences shared with the dashboard move command (A-ORD-20, A-ORD-21). */
export const moveMessages = {
  remainingTimeToday: 'Choose a remaining time today. That deadline time has already passed.',
  stayInToday: 'Choose a time later today. This deadline would not stay in Today.',
  keepTodayTime: 'That deadline time is still later today, so it stays unchanged.',
  stayInNextSeven: 'Choose a date from tomorrow through seven days ahead. This deadline would not stay in Next 7 days.',
  stayInLater: 'Choose a date at least eight days ahead. This deadline would not stay in Later.',
  stayInPast: 'Choose a date and time that has already passed. This deadline would not stay in Past deadline.',
  awaitingPayment: 'Awaiting payment is not a move target.',
  paymentPending: 'Work finished · Payment pending is not a move target.',
  chooseTarget: 'Choose a deadline group or a work status.',
  conflict: 'This record was changed by someone else. Reload and try again.',
  unconfirmed: 'The move could not be confirmed. It was not reported as saved.',
} as const;

const activeStates = ['needs_clarification', 'pricing', 'in_production', 'on_hold'] as const;
const deadlineTargets = ['urgent', 'past_deadline', 'today', 'next_7_days', 'later', 'no_deadline'] as const;

export type MoveMode = 'deadline' | 'status';

export type MoveClock = {
  serverNow: string;
  timeZone: string;
  defaultDeadlineTime: string;
};

export type MoveSnapshot = {
  deadline: string | null;
  isUrgent: boolean;
  workState: string;
  version: number;
};

export type MoveRequest = {
  version: number;
  mode: MoveMode;
  target: string;
  deadline: string | null;
};

export type MovePlan =
  | { kind: 'noop' }
  | { kind: 'invalid'; message: string }
  | { kind: 'picker' }
  | { kind: 'apply'; deadline: string | null };

export type PickerDraft = {
  date: string;
  time: string;
  dateMin: string;
  dateMax: string | null;
  lockDate: boolean;
};

export type MoveOutcome = {
  outcome: 'saved' | 'unchanged' | 'conflict' | 'rejected' | 'unconfirmed';
  message: string;
  keepPicker: boolean;
};

export const deadlineMoveTargets = [
  ['urgent', 'Urgent'],
  ['past_deadline', 'Past deadline'],
  ['today', 'Today'],
  ['next_7_days', 'Next 7 days'],
  ['later', 'Later'],
  ['no_deadline', 'No deadline'],
  ['payment_pending', 'Work finished · Payment pending'],
] as const;

export const statusMoveTargets = [
  ['needs_clarification', 'Needs clarification'],
  ['pricing', 'Pricing'],
  ['in_production', 'In production'],
  ['on_hold', 'On hold'],
  ['awaiting_payment', 'Awaiting payment'],
] as const;

const targetLabels = Object.fromEntries([...deadlineMoveTargets, ...statusMoveTargets]);

export function moveTargetLabel(target: string): string {
  return targetLabels[target] ?? target;
}

export function canMoveRecord(order: { recordType: string; derivedStatus: string; subsection: string | null }): boolean {
  return order.recordType === 'order'
    && order.subsection !== 'payment_pending'
    && (activeStates as readonly string[]).includes(order.derivedStatus);
}

export function columnDropState(mode: MoveMode, target: string, sourceColumn: string): 'valid' | 'invalid' | 'same' {
  if (target === sourceColumn) {
    return 'same';
  }
  if (target === 'awaiting_payment' || target === 'payment_pending') {
    return 'invalid';
  }
  if (mode === 'deadline' && !(deadlineTargets as readonly string[]).includes(target)) {
    return 'invalid';
  }
  if (mode === 'status' && !(activeStates as readonly string[]).includes(target)) {
    return 'invalid';
  }
  return 'valid';
}

export function planMove(input: {
  mode: MoveMode;
  target: string;
  sourceColumn: string;
  order: { deadline: string | null };
  clock: MoveClock;
}): MovePlan {
  const drop = columnDropState(input.mode, input.target, input.sourceColumn);
  if (drop === 'same') {
    return { kind: 'noop' };
  }
  if (drop === 'invalid') {
    return { kind: 'invalid', message: invalidTargetMessage(input.target) };
  }
  if (input.mode === 'status' || input.target === 'urgent' || input.target === 'no_deadline') {
    return { kind: 'apply', deadline: null };
  }
  if (input.target === 'today' && !todayNeedsChoice(input.order.deadline, input.clock)) {
    return { kind: 'apply', deadline: null };
  }
  return { kind: 'picker' };
}

export function pickerDraft(target: string, deadline: string | null, clock: MoveClock): PickerDraft {
  const today = localDate(clock.serverNow, clock.timeZone);
  const time = preservedTime(deadline, clock);
  if (target === 'today') {
    return { date: today, time, dateMin: today, dateMax: today, lockDate: true };
  }
  if (target === 'next_7_days') {
    const first = addDays(today, 1);
    return { date: first, time, dateMin: first, dateMax: addDays(today, 7), lockDate: false };
  }
  if (target === 'later') {
    const first = addDays(today, 8);
    return { date: first, time, dateMin: first, dateMax: null, lockDate: false };
  }
  const past = suggestPast(deadline, clock);
  return { date: past.date, time: past.time, dateMin: '', dateMax: today, lockDate: false };
}

export function pickerInstruction(target: string): string {
  if (target === 'today') {
    return moveMessages.remainingTimeToday;
  }
  if (target === 'next_7_days') {
    return moveMessages.stayInNextSeven;
  }
  if (target === 'later') {
    return moveMessages.stayInLater;
  }
  return moveMessages.stayInPast;
}

export function pickerError(target: string, date: string, time: string, clock: MoveClock, deadline: string | null): string | null {
  if (!date || !time) {
    return rangeMessage(target);
  }
  const chosen = wallTimeToUtcIso(date, time, clock.timeZone);
  const now = Date.parse(clock.serverNow);
  const instant = Date.parse(chosen);
  const today = localDate(clock.serverNow, clock.timeZone);
  if (target === 'today') {
    if (date !== today || now > instant) {
      return moveMessages.stayInToday;
    }
    const canonical = Date.parse(canonicalToday(deadline, clock));
    if (now <= canonical && instant !== canonical) {
      return moveMessages.keepTodayTime;
    }
    return null;
  }
  if (target === 'past_deadline') {
    return now > instant ? null : moveMessages.stayInPast;
  }
  if (target === 'next_7_days') {
    return date >= addDays(today, 1) && date <= addDays(today, 7) ? null : moveMessages.stayInNextSeven;
  }
  if (target === 'later') {
    return date >= addDays(today, 8) ? null : moveMessages.stayInLater;
  }
  return moveMessages.chooseTarget;
}

export function pickerDeadline(date: string, time: string, timeZone: string): string {
  return wallTimeToUtcIso(date, time, timeZone);
}

export function savedMoveMatches(saved: MoveSnapshot, request: MoveRequest, before: MoveSnapshot, clock: MoveClock): boolean {
  const stateSame = saved.workState === before.workState;
  const urgentSame = saved.isUrgent === before.isUrgent;
  const deadlineSame = sameInstant(saved.deadline, before.deadline);
  if (request.mode === 'status') {
    return saved.workState === request.target && deadlineSame && urgentSame;
  }
  if (request.target === 'urgent') {
    return saved.isUrgent && deadlineSame && stateSame;
  }
  if (request.target === 'no_deadline') {
    return saved.deadline === null && saved.isUrgent === false && stateSame;
  }
  if (!stateSame || saved.isUrgent) {
    return false;
  }
  if (request.deadline === null && request.target === 'today') {
    if (!saved.deadline) {
      return false;
    }
    const wall = utcIsoToWall(saved.deadline, clock.timeZone);
    return wall.date === localDate(clock.serverNow, clock.timeZone) && wall.time === preservedTime(before.deadline, clock);
  }
  return sameInstant(saved.deadline, request.deadline);
}

export async function commitDashboardMove(input: {
  move: (orderId: string, request: MoveRequest) => Promise<{ changed: boolean }>;
  read: (orderId: string) => Promise<MoveSnapshot>;
  orderId: string;
  title: string;
  before: MoveSnapshot;
  request: MoveRequest;
  clock: MoveClock;
  checkOnly?: boolean;
}): Promise<MoveOutcome> {
  if (!input.checkOnly) {
    const posted = await postMove(input);
    if (posted !== 'uncertain') {
      return posted;
    }
  }

  const checked = await reconcile(input);
  if (checked !== 'retry') {
    return checked;
  }

  const retried = await postMove(input);
  if (retried !== 'uncertain') {
    return retried;
  }
  const again = await reconcile(input);
  return again === 'retry' ? unconfirmed() : again;
}

function invalidTargetMessage(target: string): string {
  if (target === 'awaiting_payment') {
    return moveMessages.awaitingPayment;
  }
  if (target === 'payment_pending') {
    return moveMessages.paymentPending;
  }
  return moveMessages.chooseTarget;
}

function rangeMessage(target: string): string {
  if (target === 'today') {
    return moveMessages.stayInToday;
  }
  if (target === 'next_7_days') {
    return moveMessages.stayInNextSeven;
  }
  if (target === 'later') {
    return moveMessages.stayInLater;
  }
  return moveMessages.stayInPast;
}

function todayNeedsChoice(deadline: string | null, clock: MoveClock): boolean {
  return Date.parse(clock.serverNow) > Date.parse(canonicalToday(deadline, clock));
}

function canonicalToday(deadline: string | null, clock: MoveClock): string {
  return wallTimeToUtcIso(localDate(clock.serverNow, clock.timeZone), preservedTime(deadline, clock), clock.timeZone);
}

function preservedTime(deadline: string | null, clock: MoveClock): string {
  return deadline ? utcIsoToWall(deadline, clock.timeZone).time : clock.defaultDeadlineTime.slice(0, 5);
}

function suggestPast(deadline: string | null, clock: MoveClock): { date: string; time: string } {
  if (deadline && Date.parse(deadline) < Date.parse(clock.serverNow)) {
    return utcIsoToWall(deadline, clock.timeZone);
  }
  return utcIsoToWall(new Date(Date.parse(clock.serverNow) - 60_000).toISOString(), clock.timeZone);
}

function localDate(iso: string, timeZone: string): string {
  return utcIsoToWall(iso, timeZone).date;
}

function addDays(date: string, days: number): string {
  const [year, month, day] = date.split('-').map(Number);
  const shifted = new Date(Date.UTC(year, month - 1, day));
  shifted.setUTCDate(shifted.getUTCDate() + days);
  return shifted.toISOString().slice(0, 10);
}

function sameInstant(left: string | null, right: string | null): boolean {
  if (left === null || right === null) {
    return left === right;
  }
  const first = Date.parse(left);
  const second = Date.parse(right);
  return Number.isFinite(first) && first === second;
}

async function postMove(input: {
  move: (orderId: string, request: MoveRequest) => Promise<{ changed: boolean }>;
  orderId: string;
  title: string;
  request: MoveRequest;
}): Promise<MoveOutcome | 'uncertain'> {
  try {
    const result = await input.move(input.orderId, input.request);
    return result.changed
      ? { outcome: 'saved', message: `Moved ${input.title}.`, keepPicker: false }
      : { outcome: 'unchanged', message: 'Already in this group.', keepPicker: false };
  } catch (error) {
    if (lostResponse(error)) {
      return 'uncertain';
    }
    if (error instanceof ApiRequestError && error.status === 409) {
      return { outcome: 'conflict', message: error.message || moveMessages.conflict, keepPicker: false };
    }
    if (error instanceof ApiRequestError) {
      const field = error.errors ? Object.keys(error.errors)[0] : undefined;
      const specific = field ? error.errors?.[field]?.[0] : undefined;
      return {
        outcome: 'rejected',
        message: specific || error.message,
        keepPicker: field === 'deadline',
      };
    }
    return 'uncertain';
  }
}

async function reconcile(input: {
  read: (orderId: string) => Promise<MoveSnapshot>;
  orderId: string;
  title: string;
  before: MoveSnapshot;
  request: MoveRequest;
  clock: MoveClock;
}): Promise<MoveOutcome | 'retry'> {
  try {
    const saved = await input.read(input.orderId);
    if (savedMoveMatches(saved, input.request, input.before, input.clock)) {
      return saved.version === input.before.version
        ? { outcome: 'unchanged', message: 'Already in this group.', keepPicker: false }
        : { outcome: 'saved', message: `Moved ${input.title}.`, keepPicker: false };
    }
    if (saved.version === input.before.version) {
      return 'retry';
    }
    return { outcome: 'conflict', message: moveMessages.conflict, keepPicker: false };
  } catch {
    return unconfirmed();
  }
}

function unconfirmed(): MoveOutcome {
  return { outcome: 'unconfirmed', message: moveMessages.unconfirmed, keepPicker: false };
}

function lostResponse(error: unknown): boolean {
  if (!(error instanceof ApiRequestError)) {
    return true;
  }
  return isUnreachable(error) || error.status === 408 || error.status >= 500;
}
