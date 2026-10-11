import { fireEvent, render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { useState } from 'react';
import { describe, expect, it, vi } from 'vitest';
import { ApiRequestError } from '../api/client';
import { ImagePreview } from './ImagePreview';
import { claimPaste } from './imagePaste';
import type { DraftImage } from './orderDraft';
import type { UploadedImage } from './workClient';

const first: DraftImage = { key: 'file-a', fileId: 'file-a', mediaType: 'image/png', width: 8, height: 4 };
const second: DraftImage = { key: 'file-b', fileId: 'file-b', mediaType: 'image/png', width: 4, height: 8 };

function Harness({
  initial,
  upload = vi.fn(async (): Promise<UploadedImage> => ({ id: 'file-c', mediaType: 'image/png', width: 2, height: 2 })),
  readOnly = false,
  canUpload = true,
}: {
  initial: DraftImage[];
  upload?: (file: File) => Promise<UploadedImage>;
  readOnly?: boolean;
  canUpload?: boolean;
}) {
  const [images, setImages] = useState(initial);
  return <ImagePreview images={images} readOnly={readOnly} canUpload={canUpload} onChange={setImages} upload={upload} />;
}

describe('Order image preview', () => {
  it('reorders and removes without uploading', async () => {
    const user = userEvent.setup();
    const upload = vi.fn();
    render(<Harness initial={[first, second]} upload={upload} />);
    expect(screen.getByRole('img', { name: 'Image 1 of 2' })).toHaveAttribute('src', '/api/files/file-a/content');
    expect(screen.getByText('1 of 2')).toBeInTheDocument();
    const preview = screen.getByLabelText(/Order images, 1 of 2/);
    preview.focus();
    await user.keyboard('{ArrowRight}');
    expect(screen.getByRole('img', { name: 'Image 2 of 2' })).toHaveAttribute('src', '/api/files/file-b/content');
    await user.keyboard('{ArrowLeft}');
    expect(screen.getByRole('img', { name: 'Image 1 of 2' })).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Move image 1 later' }));
    expect(screen.getByRole('img', { name: 'Image 2 of 2' })).toHaveAttribute('src', '/api/files/file-a/content');
    await user.click(screen.getByRole('button', { name: 'Remove image 2 of 2' }));
    expect(screen.getByRole('img', { name: 'Image 1 of 1' })).toHaveAttribute('src', '/api/files/file-b/content');
    expect(upload).not.toHaveBeenCalled();
  });

  it('uploads a pasted image once and shows a validation error without claiming success', async () => {
    const user = userEvent.setup();
    let release: (value: UploadedImage) => void = () => undefined;
    const upload = vi.fn(() => new Promise<UploadedImage>((resolve) => {
      release = resolve;
    }));
    render(<Harness initial={[]} upload={upload} />);
    const preview = screen.getByLabelText('Order images. Paste an image here.');
    const file = new File([new Uint8Array([1, 2, 3])], 'shot.png', { type: 'image/png' });
    const clipboard = {
      items: [{ kind: 'file', type: 'image/png', getAsFile: () => file }],
    };
    fireEvent.paste(preview, { clipboardData: clipboard });
    expect(await screen.findByText('Uploading 1 of 1…')).toBeInTheDocument();
    expect(upload).toHaveBeenCalledTimes(1);
    expect(screen.queryByText('Image added.')).not.toBeInTheDocument();
    release({ id: 'file-c', mediaType: 'image/png', width: 2, height: 2 });
    expect(await screen.findByText('Image added.')).toBeInTheDocument();
    expect(screen.getByRole('img', { name: 'Image 1 of 1' })).toHaveAttribute('src', '/api/files/file-c/content');

    const text = { items: [{ kind: 'string', type: 'text/plain', getAsFile: () => null }] };
    fireEvent.paste(preview, { clipboardData: text });
    expect(await screen.findByRole('alert')).toHaveTextContent('No image was pasted.');
    expect(upload).toHaveBeenCalledTimes(1);

    const huge = new File([new Uint8Array(10_485_761)], 'big.png', { type: 'image/png' });
    const input = document.querySelector('input[type="file"]');
    expect(input).not.toBeNull();
    fireEvent.change(input!, { target: { files: [huge] } });
    expect(await screen.findByRole('alert')).toHaveTextContent('The image is larger than 10,485,760 bytes.');
    expect(upload).toHaveBeenCalledTimes(1);
    await user.click(screen.getByRole('button', { name: 'Remove image 1 of 1' }));
    expect(screen.getByText('No images yet. Paste an image here.')).toBeInTheDocument();
  });

  it('shows the server error and does not add the image', async () => {
    const upload = vi.fn(async () => {
      throw new ApiRequestError(400, 'VALIDATION_FAILED', 'One or more fields are invalid.', {
        file: ['Only JPEG, PNG, and WebP images are accepted.'],
      });
    });
    render(<Harness initial={[]} upload={upload} />);
    const preview = screen.getByLabelText('Order images. Paste an image here.');
    const file = new File([new Uint8Array([1])], 'mark.png', { type: 'image/png' });
    fireEvent.paste(preview, { clipboardData: { items: [{ kind: 'file', type: 'image/png', getAsFile: () => file }] } });
    expect(await screen.findByRole('alert')).toHaveTextContent('Only JPEG, PNG, and WebP images are accepted.');
    expect(screen.queryByText('Image added.')).not.toBeInTheDocument();
    expect(upload).toHaveBeenCalledTimes(1);
  });

  it('ignores a repeated paste timestamp', () => {
    const seen = { current: null as number | null };
    expect(claimPaste(seen, 15)).toBe(true);
    expect(claimPaste(seen, 15)).toBe(false);
    expect(claimPaste(seen, 16)).toBe(true);
  });
});
