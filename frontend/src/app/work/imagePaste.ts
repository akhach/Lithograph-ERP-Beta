export const maxImageBytes = 10_485_760;

/** Technical default matching Work:MaxImages. Independent of the folder-link cap. */
export const maxImages = 20;

const acceptedTypes = new Set(['image/jpeg', 'image/png', 'image/webp']);

export type PasteItem = {
  kind: string;
  type: string;
  getAsFile: () => File | null;
};

export function imageFilesFromPaste(data: { items?: ArrayLike<PasteItem> } | null): File[] {
  if (!data?.items) {
    return [];
  }
  const files: File[] = [];
  for (const item of Array.from(data.items)) {
    if (item.kind !== 'file' || !item.type.startsWith('image/')) {
      continue;
    }
    const file = item.getAsFile();
    if (file) {
      files.push(file);
    }
  }
  return files;
}

export function localImageError(file: File): string | null {
  if (file.size > maxImageBytes) {
    return 'The image is larger than 10,485,760 bytes.';
  }
  if (file.type && !acceptedTypes.has(file.type)) {
    return 'Only JPEG, PNG, and WebP images are accepted.';
  }
  return null;
}

export function claimPaste(seen: { current: number | null }, timeStamp: number): boolean {
  if (seen.current === timeStamp) {
    return false;
  }
  seen.current = timeStamp;
  return true;
}
