import { ApiRequestError } from '../api/client';

export const expenseAdvanceNotice = 'A mistaken expense advance cannot yet be corrected.';

export const issueExpenseAdvanceMeaning =
  'This records company money already given to an employee. It is one outgoing movement. It does not instruct a bank to send money.';

export const issueExpenseAdvanceLabel = 'Issue expense advance';

export const checkExpenseAdvanceLabel = 'Check whether the advance was recorded.';

export const uncertainExpenseAdvanceMessage =
  'This advance may still be finishing. Check the original advance before changing it. A second advance was not sent.';

export const expenseAdvanceNotRecordedMessage =
  'This advance was not recorded. Check again with the original advance. A new advance was not sent.';

export const reusedExpenseAdvanceMessage =
  'This advance key was already used for a different request. Check again. A new advance was not sent.';

export const expenseAdvanceRefreshMessage =
  'Advance recorded; its figures could not be refreshed.';

export const expenseAdvanceLockedMessage =
  'This expense advance is still unresolved. Stay here until it is confirmed.';

export const returnExpenseAdvanceMeaning =
  'This records unused cash the employee actually returned. It is one incoming movement. It does not instruct a bank to send money.';

export const returnExpenseAdvanceLabel = 'Record returned cash';

export const checkExpenseAdvanceReturnLabel = 'Check whether the return was recorded.';

export const uncertainExpenseAdvanceReturnMessage =
  'This return may still be finishing. Check the original return before changing it. A second return was not sent.';

export const expenseAdvanceReturnNotRecordedMessage =
  'This return was not recorded. Check again with the original return. A new return was not sent.';

export const reusedExpenseAdvanceReturnMessage =
  'This return key was already used for a different request. Check again. A new return was not sent.';

export const expenseAdvanceReturnRefreshMessage =
  'Return recorded; its figures could not be refreshed.';

export const expenseAdvanceReturnLockedMessage =
  'This cash return is still unresolved. Stay here until it is confirmed.';

export const applyExpenseAdvanceMeaning =
  'Applying this advance reduces the amount the employee holds and the amount still owed on this purchase. No company cash moves and no cost is added.';

export const applyExpenseAdvanceLabel = 'Apply employee advance';

export const checkExpenseAdvanceApplicationLabel = 'Check whether the application was recorded.';

export const uncertainExpenseAdvanceApplicationMessage =
  'This application may still be finishing. Check the original application before changing it. A second application was not sent.';

export const expenseAdvanceApplicationNotRecordedMessage =
  'This application was not recorded. Check again with the original application. A new application was not sent.';

export const reusedExpenseAdvanceApplicationMessage =
  'This application key was already used for a different request. Check again. A new application was not sent.';

export const expenseAdvanceApplicationRefreshMessage =
  'Application recorded; purchase details could not be refreshed.';

export const expenseAdvanceApplicationLockedMessage =
  'This employee-advance application is still unresolved. Stay on this purchase until it is confirmed.';

export type ExpenseAdvanceFailureKind = 'rejected' | 'uncertain' | 'reused' | 'recoverable';

export function classifyExpenseAdvanceFailure(error: unknown): ExpenseAdvanceFailureKind {
  if (!(error instanceof ApiRequestError)) {
    return 'uncertain';
  }
  if (error.code === 'IDEMPOTENCY_IN_PROGRESS' || error.status === 0 || error.status === 408 || error.status >= 500) {
    return 'uncertain';
  }
  if (error.status === 422 && error.code === 'IDEMPOTENCY_KEY_REUSED') {
    return 'reused';
  }
  if (error.status === 403 || error.status === 404) {
    return 'recoverable';
  }
  return 'rejected';
}
