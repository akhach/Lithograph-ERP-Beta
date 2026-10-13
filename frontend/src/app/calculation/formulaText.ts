export type FormulaField = {
  fieldId: string;
  key: string | null;
};

const fieldReference = /\{([A-Za-z0-9_-]{1,64})\}/g;
const formulaToken = /\{([A-Za-z0-9_-]{1,64})\}|[A-Za-z_][A-Za-z0-9_]*/g;
const reservedKeys = new Set([
  'sum',
  'average',
  'min',
  'max',
  'round',
  'roundup',
  'rounddown',
  'power',
  'mod',
  'ceiling',
  'floor',
  'abs',
  'sqrt',
  'if',
  'and',
  'or',
  'not',
  'true',
  'false',
]);

export function isDesignerKey(key: string): boolean {
  return /^[a-z][a-z0-9_]{0,63}$/.test(key) && !reservedKeys.has(key);
}

export function formulaForDisplay(formula: string | null | undefined, fields: FormulaField[]): string {
  if (!formula) {
    return '';
  }
  return formula.replace(fieldReference, (match, id: string) => {
    const key = fields.find((field) => field.fieldId === id)?.key?.trim();
    return key ? key : match;
  });
}

export function bindFormula(display: string, fields: FormulaField[], previous: string): string {
  const previousIds = [...previous.matchAll(/\{([A-Za-z0-9_-]{1,64})\}/g)].map((match) => match[1]);
  let cursor = 0;
  return display.replace(formulaToken, (whole, braced: string | undefined) => {
    if (braced) {
      return fields.some((field) => field.fieldId === braced) ? `{${braced}}` : whole;
    }
    const matches = fields.filter((field) => field.key?.trim() === whole);
    if (matches.length === 1) {
      const id = matches[0].fieldId;
      const at = previousIds.indexOf(id, cursor);
      if (at >= 0) {
        cursor = at + 1;
      }
      return `{${id}}`;
    }
    if (matches.length > 1) {
      for (let index = cursor; index < previousIds.length; index += 1) {
        const id = previousIds[index];
        if (matches.some((field) => field.fieldId === id)) {
          cursor = index + 1;
          return `{${id}}`;
        }
      }
    }
    return whole;
  });
}

export function formulaForWrite(formula: string, fields: Array<FormulaField & { storedId: string | null }>): string {
  return formula.replace(fieldReference, (match, id: string) => {
    const field = fields.find((item) => item.fieldId === id);
    if (!field) {
      return match;
    }
    if (field.storedId) {
      return `{${field.storedId}}`;
    }
    const key = field.key?.trim();
    return key || match;
  });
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
