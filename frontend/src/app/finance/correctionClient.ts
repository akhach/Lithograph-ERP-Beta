import { apiRequest } from '../api/client';

export const correctionDeclaration =
  'This corrects a recording mistake. It does not mean the money moved again.';

export type CorrectionDraft = {
  action: 'void' | 'replace';
  targetTransferId: string | null;
  targetCorrectionId: string | null;
  sourceAccountId: string | null;
  destinationAccountId: string | null;
  amount: string | null;
  businessOn: string | null;
  reason: string;
  correctionDeclared: boolean;
};

export type TransferCorrection = {
  id: string;
  action: 'void' | 'replace';
  rootTransferId: string;
  reason: string;
  declaration: string;
  effect: 'voided' | 'replaced';
};

export type CorrectionsClient = {
  create: (draft: CorrectionDraft, idempotencyKey: string) => Promise<TransferCorrection>;
  resolve: (idempotencyKey: string) => Promise<TransferCorrection>;
};

export const correctionsClient: CorrectionsClient = {
  create: (draft, idempotencyKey) => apiRequest<TransferCorrection>('/api/finance/transfer-corrections', 'POST', {
    idempotencyKey,
    targetTransferId: draft.targetTransferId,
    targetCorrectionId: draft.targetCorrectionId,
    action: draft.action,
    sourceAccountId: draft.sourceAccountId,
    destinationAccountId: draft.destinationAccountId,
    amount: draft.amount,
    businessOn: draft.businessOn,
    reason: draft.reason,
    correctionDeclared: draft.correctionDeclared,
  }),
  resolve: (idempotencyKey) => apiRequest<TransferCorrection>(`/api/finance/transfer-corrections/recoveries/${idempotencyKey}`, 'GET'),
};
