import type { CalculationSelection } from './orderCalculatorClient';

const prefix = 'order-calculator-draft:';

export type CalculatorDraft = {
  orderTypeId: string;
  templateVersionId: string;
  inputs: Record<string, string>;
  selections: CalculationSelection[];
};

export function calculatorHasEntries(draft: CalculatorDraft | null): boolean {
  if (!draft) {
    return false;
  }
  return Object.values(draft.inputs).some((value) => value.trim() !== '') || draft.selections.length > 0;
}

export function writeCalculatorDraft(orderId: string, draft: CalculatorDraft) {
  sessionStorage.setItem(prefix + orderId, JSON.stringify(draft));
}

export function readCalculatorDraft(orderId: string): CalculatorDraft | null {
  const stored = sessionStorage.getItem(prefix + orderId);
  if (!stored) {
    return null;
  }
  try {
    const parsed = JSON.parse(stored) as Partial<CalculatorDraft>;
    if (!parsed || typeof parsed.orderTypeId !== 'string' || typeof parsed.templateVersionId !== 'string') {
      return null;
    }
    return {
      orderTypeId: parsed.orderTypeId,
      templateVersionId: parsed.templateVersionId,
      inputs: parsed.inputs && typeof parsed.inputs === 'object' ? parsed.inputs : {},
      selections: Array.isArray(parsed.selections) ? parsed.selections : [],
    };
  } catch {
    return null;
  }
}

export function clearCalculatorDraft(orderId: string) {
  sessionStorage.removeItem(prefix + orderId);
}
