import type { StatusId } from '../../theme/statusColors';

const statusIds: Record<string, StatusId> = {
  needs_clarification: 'needsClarification',
  pricing: 'pricing',
  in_production: 'inProduction',
  on_hold: 'onHold',
  awaiting_payment: 'awaitingPayment',
  finished: 'finished',
  cancelled: 'cancelled',
  completed: 'completed',
};

export function orderStatusId(derivedStatus: string): StatusId | null {
  return statusIds[derivedStatus] ?? null;
}
