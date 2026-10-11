import { useRef, useState } from 'react';
import Box from '@mui/material/Box';
import Typography from '@mui/material/Typography';
import { fieldError, failureMessage } from '../api/client';
import { tokens } from '../../theme/tokens';
import { claimPaste, imageFilesFromPaste, localImageError, maxImages } from './imagePaste';
import type { DraftImage } from './orderDraft';
import type { UploadedImage } from './workClient';

const stageHeight = 104;

export function ImagePreview({
  images,
  readOnly,
  canUpload,
  onChange,
  upload,
}: {
  images: readonly DraftImage[];
  readOnly: boolean;
  canUpload: boolean;
  onChange: (images: DraftImage[]) => void;
  upload: (file: File) => Promise<UploadedImage>;
}) {
  const [index, setIndex] = useState(0);
  const [busy, setBusy] = useState(false);
  const [progress, setProgress] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const [failedId, setFailedId] = useState<string | null>(null);
  const inputRef = useRef<HTMLInputElement>(null);
  const pasteStamp = useRef<number | null>(null);
  const imagesRef = useRef(images);
  const pending = useRef<File[]>([]);
  const running = useRef(false);
  const visible = images.length === 0 ? 0 : Math.min(index, images.length - 1);
  const current = images[visible];
  const canChange = !readOnly;
  const canAdd = canChange && canUpload;

  async function addFiles(files: File[]) {
    if (!canAdd || files.length === 0) {
      return;
    }
    pending.current.push(...files);
    if (running.current) {
      return;
    }
    running.current = true;
    imagesRef.current = images;
    setBusy(true);
    setError(null);
    setNotice(null);
    let added = 0;
    let failed = false;
    try {
      while (pending.current.length > 0) {
        const file = pending.current.shift();
        if (!file) {
          break;
        }
        const position = added + 1;
        setProgress(`Uploading ${position} of ${position + pending.current.length}…`);
        const problem = localImageError(file);
        if (problem) {
          setError(problem);
          pending.current = [];
          failed = true;
          break;
        }
        if (imagesRef.current.length >= maxImages) {
          setError(`An order or project can have at most ${maxImages} images.`);
          pending.current = [];
          failed = true;
          break;
        }
        try {
          const uploaded = await upload(file);
          if (!uploaded.id) {
            setError('The image could not be uploaded.');
            pending.current = [];
            failed = true;
            break;
          }
          const next = [
            ...imagesRef.current,
            {
              key: uploaded.id,
              fileId: uploaded.id,
              mediaType: uploaded.mediaType,
              width: uploaded.width,
              height: uploaded.height,
            },
          ];
          imagesRef.current = next;
          onChange(next);
          setIndex(next.length - 1);
          setFailedId(null);
          added += 1;
        } catch (uploadError) {
          setError(fieldError(uploadError, 'file') ?? failureMessage(uploadError));
          pending.current = [];
          failed = true;
        }
      }
      if (!failed && added > 0) {
        setNotice(added === 1 ? 'Image added.' : `${added} images added.`);
      }
    } finally {
      setProgress(null);
      setBusy(false);
      running.current = false;
    }
  }

  function onPaste(event: React.ClipboardEvent<HTMLElement>) {
    const files = imageFilesFromPaste(event.clipboardData);
    if (files.length === 0) {
      if (canAdd) {
        setNotice(null);
        setError('No image was pasted.');
      }
      return;
    }
    event.preventDefault();
    event.stopPropagation();
    if (!claimPaste(pasteStamp, event.timeStamp)) {
      return;
    }
    if (!canAdd) {
      setNotice(null);
      setError('You do not have permission to add images.');
      return;
    }
    void addFiles(files);
  }

  function move(direction: -1 | 1) {
    const target = visible + direction;
    const item = images[visible];
    const swapped = images[target];
    if (!item || !swapped) {
      return;
    }
    const next = images.slice();
    next[visible] = swapped;
    next[target] = item;
    onChange(next);
    setIndex(target);
  }

  function remove() {
    if (!current) {
      return;
    }
    onChange(images.filter((image) => image.key !== current.key));
    setIndex(visible >= images.length - 1 ? Math.max(0, visible - 1) : visible);
  }

  function onKeyDown(event: React.KeyboardEvent<HTMLElement>) {
    if (event.key !== 'ArrowLeft' && event.key !== 'ArrowRight') {
      return;
    }
    const target = event.target;
    if (target instanceof HTMLElement && target.closest('input, textarea, select, button')) {
      return;
    }
    event.preventDefault();
    setIndex(event.key === 'ArrowLeft' ? Math.max(0, visible - 1) : Math.min(images.length - 1, visible + 1));
  }

  const label = images.length === 0
    ? canAdd ? 'Order images. Paste an image here.' : 'Order images'
    : canAdd
      ? `Order images, ${visible + 1} of ${images.length}. Paste an image here.`
      : `Order images, ${visible + 1} of ${images.length}`;

  return (
    <Box sx={{ mt: 1, minWidth: 0 }} onKeyDown={onKeyDown}>
      <Typography component="h2" sx={{ fontSize: tokens.size.body, fontWeight: 700, m: 0, mb: 0.5 }}>Images</Typography>
      <Box
        tabIndex={0}
        aria-label={label}
        onPaste={onPaste}
        sx={{
          height: stageHeight,
          display: 'flex',
          alignItems: 'center',
          justifyContent: 'center',
          overflow: 'hidden',
          border: 1,
          borderColor: 'divider',
          borderRadius: 1,
          bgcolor: '#f3f4f6',
          backgroundImage: 'linear-gradient(45deg, #e5e7eb 25%, transparent 25%), linear-gradient(-45deg, #e5e7eb 25%, transparent 25%), linear-gradient(45deg, transparent 75%, #e5e7eb 75%), linear-gradient(-45deg, transparent 75%, #e5e7eb 75%)',
          backgroundSize: '16px 16px',
          backgroundPosition: '0 0, 0 8px, 8px -8px, -8px 0',
          '&:focus-visible': { outline: '2px solid', outlineColor: 'primary.main', outlineOffset: 2 },
        }}
      >
        {current && failedId !== current.fileId ? (
          <Box
            component="img"
            alt={`Image ${visible + 1} of ${images.length}`}
            src={`/api/files/${current.fileId}/content`}
            onError={() => setFailedId(current.fileId)}
            sx={{ maxWidth: '100%', maxHeight: '100%', objectFit: 'contain' }}
          />
        ) : (
          <Typography sx={{ fontSize: tokens.size.body, textAlign: 'center', px: 1 }}>
            {current ? 'Image unavailable' : canAdd ? 'No images yet. Paste an image here.' : 'No images yet.'}
          </Typography>
        )}
      </Box>
      <Box sx={{ display: 'flex', flexWrap: 'wrap', alignItems: 'center', gap: 0.5, mt: 0.5 }}>
        <TextButton label="Previous" accessibleName="Previous image" disabled={images.length < 2 || visible === 0} onClick={() => setIndex(visible - 1)} />
        <Typography aria-live="polite" sx={{ fontSize: 12, minWidth: 48, textAlign: 'center' }}>
          {images.length === 0 ? '0 images' : `${visible + 1} of ${images.length}`}
        </Typography>
        <TextButton label="Next" accessibleName="Next image" disabled={images.length < 2 || visible >= images.length - 1} onClick={() => setIndex(visible + 1)} />
        {canAdd ? (
          <TextButton label="Add" accessibleName="Add images" disabled={busy} onClick={() => inputRef.current?.click()} />
        ) : null}
        {canChange && current ? (
          <>
            <TextButton label="Earlier" accessibleName={`Move image ${visible + 1} earlier`} disabled={visible === 0 || busy} onClick={() => move(-1)} />
            <TextButton label="Later" accessibleName={`Move image ${visible + 1} later`} disabled={visible >= images.length - 1 || busy} onClick={() => move(1)} />
            <TextButton label="Remove" accessibleName={`Remove image ${visible + 1} of ${images.length}`} disabled={busy} onClick={remove} />
          </>
        ) : null}
      </Box>
      <Box
        component="input"
        ref={inputRef}
        type="file"
        accept="image/jpeg,image/png,image/webp"
        multiple
        aria-hidden
        tabIndex={-1}
        onChange={(event) => {
          const selected = Array.from(event.target.files ?? []);
          event.target.value = '';
          void addFiles(selected);
        }}
        sx={{ display: 'none' }}
      />
      {progress ? <Typography role="status" sx={{ fontSize: tokens.size.body }}>{progress}</Typography> : null}
      {notice ? <Typography role="status" sx={{ fontSize: tokens.size.body }}>{notice}</Typography> : null}
      {error ? <Typography role="alert" sx={{ fontSize: tokens.size.body }}>{error}</Typography> : null}
    </Box>
  );
}

function TextButton({
  label,
  accessibleName,
  onClick,
  disabled = false,
}: {
  label: string;
  accessibleName: string;
  onClick: () => void;
  disabled?: boolean;
}) {
  return (
    <Box
      component="button"
      type="button"
      aria-label={accessibleName}
      disabled={disabled}
      onClick={onClick}
      sx={{
        flex: '0 0 auto',
        minHeight: 28,
        px: 0.75,
        font: 'inherit',
        fontSize: 12,
        border: 1,
        borderColor: 'divider',
        borderRadius: 1,
        bgcolor: 'background.paper',
        color: 'text.primary',
        cursor: disabled ? 'default' : 'pointer',
        '&:focus-visible': { outline: '2px solid', outlineColor: 'primary.main', outlineOffset: 2 },
      }}
    >
      {label}
    </Box>
  );
}
