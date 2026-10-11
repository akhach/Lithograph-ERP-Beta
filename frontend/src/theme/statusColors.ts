/** Fixed status colors. They stay the same when brand colors change. */
export const statusColors = {
  needsClarification: { label: 'Needs clarification', background: '#FEF3C7', foreground: '#92400E' },
  pricing: { label: 'Pricing', background: '#EDE9FE', foreground: '#5B21B6' },
  inProduction: { label: 'In production', background: '#CCFBF1', foreground: '#115E59' },
  onHold: { label: 'On hold', background: '#E5E7EB', foreground: '#374151' },
  awaitingPayment: { label: 'Awaiting payment', background: '#DBEAFE', foreground: '#1E3A8A' },
  finished: { label: 'Finished', background: '#E0E7FF', foreground: '#3730A3' },
  completed: { label: 'Completed', background: '#DCFCE7', foreground: '#166534' },
  cancelled: { label: 'Cancelled', background: '#FFE4E6', foreground: '#9F1239' },
} as const;

export type StatusId = keyof typeof statusColors;

export const statusIds = Object.keys(statusColors) as StatusId[];
