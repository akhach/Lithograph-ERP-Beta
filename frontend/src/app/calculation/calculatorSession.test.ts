import { describe, expect, it } from 'vitest';
import { ApiRequestError } from '../api/client';
import { classifySaveFailure, evaluationMatches, type EvaluationIdentity } from './calculatorSession';

const expected: EvaluationIdentity = {
  generation: 2,
  orderId: 'order-1',
  orderTypeId: 'type-1',
  templateVersionId: 'version-1',
};

describe('order calculator draft checks', () => {
  it('keeps a result only when it matches the current inputs, order, type, and template', () => {
    const response = { orderId: 'order-1', orderTypeId: 'type-1', templateVersionId: 'version-1' };
    expect(evaluationMatches(expected, response, 2, false)).toBe(true);
    expect(evaluationMatches(expected, response, 1, false)).toBe(false);
    expect(evaluationMatches(expected, response, 2, true)).toBe(false);
    expect(evaluationMatches(expected, { ...response, orderId: 'order-2' }, 2, false)).toBe(false);
    expect(evaluationMatches(expected, { ...response, orderTypeId: 'type-2' }, 2, false)).toBe(false);
    expect(evaluationMatches(expected, { ...response, templateVersionId: 'version-2' }, 2, false)).toBe(false);
    expect(evaluationMatches({ ...expected, orderId: null }, { ...response, orderId: null }, 2, false)).toBe(true);
  });

  it('treats an uncertain save as the same attempt', () => {
    expect(classifySaveFailure(new TypeError('offline'))).toBe('uncertain');
    expect(classifySaveFailure(new ApiRequestError(0, 'UNAVAILABLE', 'The server could not be reached.'))).toBe('uncertain');
    expect(classifySaveFailure(new ApiRequestError(503, 'UNAVAILABLE', 'Try again.'))).toBe('uncertain');
    expect(classifySaveFailure(new ApiRequestError(409, 'IDEMPOTENCY_IN_PROGRESS', 'This request is still being saved. Try again.'))).toBe('uncertain');
    expect(classifySaveFailure(new ApiRequestError(422, 'IDEMPOTENCY_KEY_REUSED', 'This idempotency key was already used for a different request.'))).toBe('reused');
    expect(classifySaveFailure(new ApiRequestError(409, 'CONCURRENCY_CONFLICT', 'This record was changed by someone else. Reload and try again.'))).toBe('rejected');
  });
});
