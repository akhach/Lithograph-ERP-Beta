import { createContext, useContext } from 'react';

// Presentation only. The synthetic development flag is not a local profile.
export const LocalFinanceProfile = createContext(false);

export function SyntheticNotice({ placement }: { placement?: 'beforeStage' | 'afterTitle' }) {
  if (useContext(LocalFinanceProfile)) return null;
  if (placement === 'beforeStage') return 'Synthetic testing only · ';
  if (placement === 'afterTitle') return ' · Synthetic testing only';
  return 'Synthetic testing only. ';
}
