import { ApiRequestError } from '../api/client';

export const draftPauseMs = 400;

export const uncertainCalculationMessage =
  'The calculation may still be saving. Retry the original save before changing the calculation. A second result will not be created.';

export type SaveFailureKind = 'rejected' | 'uncertain' | 'reused';

export type EvaluationIdentity = {
  generation: number;
  orderId: string | null;
  orderTypeId: string;
  templateVersionId: string;
};

export type EvaluationTarget = {
  orderId?: string | null;
  orderTypeId: string;
  templateVersionId: string;
};

export function evaluationMatches(expected: EvaluationIdentity, response: EvaluationTarget, generation: number, closed: boolean): boolean {
  if (closed || generation !== expected.generation) {
    return false;
  }
  return (response.orderId ?? null) === expected.orderId
    && response.orderTypeId === expected.orderTypeId
    && response.templateVersionId === expected.templateVersionId;
}

export function classifySaveFailure(error: unknown): SaveFailureKind {
  if (!(error instanceof ApiRequestError)) {
    return 'uncertain';
  }
  if (error.code === 'IDEMPOTENCY_IN_PROGRESS' || error.status === 0 || error.status === 408 || error.status >= 500) {
    return 'uncertain';
  }
  if (error.status === 422 && error.code === 'IDEMPOTENCY_KEY_REUSED') {
    return 'reused';
  }
  return 'rejected';
}
