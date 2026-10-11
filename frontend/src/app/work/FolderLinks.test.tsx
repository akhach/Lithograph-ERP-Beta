import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import { FolderLinks } from './FolderLinks';

describe('folder links', () => {
  it('copies the folder path without the file name', async () => {
    const user = userEvent.setup();
    const writeText = vi.fn<(text: string) => Promise<void>>(async () => undefined);
    Object.defineProperty(navigator, 'clipboard', { configurable: true, value: { writeText } });
    render(
      <FolderLinks
        folders={[{ key: '1', label: 'Art', folderPath: '\\\\SERVER\\Jobs', fileName: 'cover.cdr' }]}
        readOnly={false}
        onChange={() => undefined}
      />,
    );
    await user.click(screen.getByRole('button', { name: 'Copy folder path for Art' }));
    expect(writeText).toHaveBeenCalledTimes(1);
    expect(writeText.mock.calls[0][0]).toBe('\\\\SERVER\\Jobs');
    expect(await screen.findByText('Folder path copied. Explorer was not opened.')).toBeInTheDocument();
  });
});
