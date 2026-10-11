/** Keys match the People avatar palette. White initials need these darker brights. */
export const avatarColorChoices = [
  { key: 'orange', label: 'Orange', hex: '#EA580C' },
  { key: 'violet', label: 'Violet', hex: '#7C3AED' },
  { key: 'teal', label: 'Teal', hex: '#0F766E' },
  { key: 'pink', label: 'Pink', hex: '#DB2777' },
  { key: 'blue', label: 'Blue', hex: '#1D4ED8' },
  { key: 'red', label: 'Red', hex: '#DC2626' },
  { key: 'green', label: 'Green', hex: '#15803D' },
  { key: 'amber', label: 'Amber', hex: '#B45309' },
] as const;

export type AvatarColorKey = (typeof avatarColorChoices)[number]['key'];

export function avatarColor(key: string): string {
  return avatarColorChoices.find((choice) => choice.key === key)?.hex ?? '#000032';
}
