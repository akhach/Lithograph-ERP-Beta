import { formatStoredDecimal } from '../../shared/money/formatStoredDecimal';
import type { Advance, ApplyBody, EligiblePeriod, RecordBody } from './salaryAdvanceClient';
import type { SalaryPage } from './salaryClient';

export const amd = (n: string) => `${formatStoredDecimal(n)} AMD`;
export const recordPurpose = 'Recording documents money already handed over. It does not send money or settle a salary period.';
export const applyPurpose = 'Applying an advance reduces salary due. It creates no account movement.';
export type Selection = { advance: Advance; advancePage: number; period: EligiblePeriod; periodPage: number };
export type AdvanceIntent = { kind: 'record'; body: RecordBody } | { kind: 'apply'; body: ApplyBody; selection: Selection };
export type FreshSelection = {
  advances: SalaryPage<Advance>; periods: SalaryPage<EligiblePeriod>; previous: Selection; amount: string;
};
