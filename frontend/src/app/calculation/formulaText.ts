export type FormulaField = {
  fieldId: string;
  key: string | null;
};

const fieldReference = /\{([A-Za-z0-9_-]{1,64})\}/g;

export function formulaForDisplay(formula: string | null | undefined, fields: FormulaField[]): string {
  if (!formula) {
    return '';
  }
  return formula.replace(fieldReference, (match, id: string) => fields.find((field) => field.fieldId === id)?.key ?? match);
}

export function isDecimalText(value: string): boolean {
  const text = value.trim();
  if (text.length === 0) {
    return true;
  }
  if (/[eE,]/.test(text)) {
    return false;
  }
  if (!/^[+-]?(?:\d+(?:\.\d+)?|\.\d+)$/.test(text)) {
    return false;
  }
  const digits = text.replace(/^[+-]/, '').replace('.', '').replace(/^0+/, '');
  return digits.length <= 28;
}

export function isWholeDecimalText(value: string): boolean {
  const text = value.trim();
  return text.length === 0 || /^[+-]?\d+$/.test(text);
}
