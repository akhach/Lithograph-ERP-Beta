/** Adjustable implementation defaults (P-01). Brand colors are A-UI-01. */
export const tokens = {
  brand: {
    primary: '#000032',
    accent: '#FF3700',
  },
  surface: {
    page: '#F3F4F6',
    paper: '#FFFFFF',
    line: '#E5E7EB',
  },
  text: {
    primary: '#1C1C1C',
    secondary: '#4B5563',
  },
  size: {
    avatar: 28,
    control: 36,
    body: 14,
  },
  focus: '2px solid #000032',
} as const;

/** Fixed indicator colors. These do not follow the brand colors. */
export const indicatorColors = {
  urgentOn: '#C2410C',
  urgentOff: '#9CA3AF',
  errorBackground: '#FEF2F2',
  errorBorder: '#FECACA',
  errorForeground: '#7F1D1D',
  conflictBackground: '#FFF7ED',
  conflictBorder: '#FDBA74',
  conflictForeground: '#9A3412',
} as const;
