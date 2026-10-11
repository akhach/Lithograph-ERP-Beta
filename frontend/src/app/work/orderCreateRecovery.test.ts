import { describe, expect, it } from 'vitest';
import { ApiRequestError } from '../api/client';
import { classifyCreateFailure } from './orderCreateRecovery';

describe('create failure classification', () => {
  it('keeps validation separate from a reused idempotency key', () => {
    expect(classifyCreateFailure(new ApiRequestError(400, 'VALIDATION_FAILED', 'Enter a title.'))).toBe('rejected');
    expect(classifyCreateFailure(new ApiRequestError(422, 'IDEMPOTENCY_KEY_REUSED', 'This idempotency key was already used for a different request.'))).toBe('reused');
    expect(classifyCreateFailure(new ApiRequestError(422, 'UNSUPPORTED_OWNER', 'This image cannot be attached to that kind of record.'))).toBe('rejected');
    expect(classifyCreateFailure(new TypeError('network down'))).toBe('uncertain');
    expect(classifyCreateFailure(new ApiRequestError(409, 'IDEMPOTENCY_IN_PROGRESS', 'This request is still being saved. Try again.'))).toBe('uncertain');
  });
});
