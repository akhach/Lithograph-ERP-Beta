/** Matches the backend length rule. Passwords are not trimmed or case-folded. */
export const passwordMinimumLength = 8;
export const passwordMaximumLength = 200;

export function passwordRuleMessage(password: string): string | null {
  if (
    password.length < passwordMinimumLength
    || password.length > passwordMaximumLength
    || password.trim().length === 0
  ) {
    return `Password must be at least ${passwordMinimumLength} characters.`;
  }
  return null;
}
