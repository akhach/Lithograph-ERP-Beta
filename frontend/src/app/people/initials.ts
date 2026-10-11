export function suggestInitials(fullName: string): string {
  const words = fullName.trim().split(/\s+/).filter((word) => word.length > 0);
  const leading = words
    .map((word) => [...word].find((character) => /\p{L}/u.test(character)) ?? '')
    .filter((letter) => letter.length > 0);
  if (leading.length === 0) {
    return '';
  }
  if (leading.length === 1) {
    return [...words.join('')].filter((character) => /\p{L}/u.test(character)).slice(0, 2).join('').toUpperCase();
  }
  return `${leading[0]}${leading[leading.length - 1]}`.toUpperCase();
}
