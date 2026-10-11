import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import CssBaseline from '@mui/material/CssBaseline';
import { ThemeProvider } from '@mui/material/styles';
import type { CurrentUser } from '../api/client';
import { theme } from '../../theme/theme';
import { CompanyPage } from './CompanyPage';
import {
  editCompanySettingsPermission,
  uploadFilesPermission,
  viewCompanySettingsPermission,
  type CompanyClient,
  type CompanyProfile,
} from './companyClient';

const profile: CompanyProfile = {
  id: 'company-1',
  name: 'Lithograph',
  primaryColor: '#000032',
  accentColor: '#FF3700',
  timeZone: 'Asia/Yerevan',
  defaultDeadline: '18:00',
  logoFileId: 'logo-1',
  version: 3,
  updatedAt: '2026-10-11T00:00:00Z',
};

const editor: CurrentUser = {
  id: 'user-1',
  username: 'director',
  roles: ['Director'],
  permissions: [viewCompanySettingsPermission, editCompanySettingsPermission, uploadFilesPermission],
};

function renderPage(user: CurrentUser, client: CompanyClient, onSaved = vi.fn()) {
  render(
    <ThemeProvider theme={theme}>
      <CssBaseline />
      <CompanyPage user={user} client={client} onSaved={onSaved} />
    </ThemeProvider>,
  );
  return onSaved;
}

describe('company settings', () => {
  it('saves the draft only when asked and cancel restores the saved values', async () => {
    const user = userEvent.setup();
    const client: CompanyClient = {
      branding: vi.fn(),
      get: vi.fn(async () => profile),
      save: vi.fn(async (body) => ({ ...profile, ...body, version: 4 })),
      upload: vi.fn(async () => ({ id: 'logo-2' })),
    };
    const onSaved = renderPage(editor, client);

    const name = await screen.findByRole('textbox', { name: 'Company name' });
    expect(screen.getByRole('img', { name: 'Saved company logo' })).toHaveAttribute('src', '/api/files/logo-1/content');
    expect(screen.getByText(/default for future entries/i)).toBeInTheDocument();
    expect(screen.queryByText(/preview/i)).not.toBeInTheDocument();
    expect(onSaved).not.toHaveBeenCalled();

    await user.clear(name);
    await user.type(name, 'North Press');
    await user.clear(screen.getByRole('textbox', { name: 'Primary color' }));
    await user.type(screen.getByRole('textbox', { name: 'Primary color' }), '#112233');
    expect(onSaved).not.toHaveBeenCalled();
    expect(client.save).not.toHaveBeenCalled();

    await user.click(screen.getByRole('button', { name: 'Cancel' }));
    expect(name).toHaveValue('Lithograph');
    expect(screen.getByRole('textbox', { name: 'Primary color' })).toHaveValue('#000032');
    expect(client.upload).not.toHaveBeenCalled();

    await user.clear(name);
    await user.type(name, 'North Press');
    await user.clear(screen.getByRole('textbox', { name: 'Primary color' }));
    await user.type(screen.getByRole('textbox', { name: 'Primary color' }), '#112233');
    const file = new File([new Uint8Array([1, 2, 3])], 'wide-logo.png', { type: 'image/png' });
    await user.upload(screen.getByLabelText('Logo'), file);
    expect(screen.getByText(/wide-logo.png will replace the saved logo when you save/i)).toBeInTheDocument();
    expect(screen.getAllByRole('img')).toHaveLength(1);
    expect(onSaved).not.toHaveBeenCalled();

    await user.click(screen.getByRole('button', { name: 'Save' }));
    await waitFor(() => expect(onSaved).toHaveBeenCalledWith(expect.objectContaining({ name: 'North Press', primaryColor: '#112233', logoFileId: 'logo-2' })));
    expect(client.upload).toHaveBeenCalledOnce();
    expect(client.save).toHaveBeenCalledWith(expect.objectContaining({ name: 'North Press', primaryColor: '#112233', logoFileId: 'logo-2', version: 3 }));
  });

  it('removes the logo without uploading when save is confirmed', async () => {
    const user = userEvent.setup();
    const client: CompanyClient = {
      branding: vi.fn(),
      get: vi.fn(async () => profile),
      save: vi.fn(async () => ({ ...profile, logoFileId: null, version: 4 })),
      upload: vi.fn(),
    };
    renderPage(editor, client);
    await screen.findByRole('img', { name: 'Saved company logo' });
    await user.click(screen.getByRole('button', { name: 'Remove logo' }));
    expect(screen.getByText(/will be removed when you save/i)).toBeInTheDocument();
    expect(screen.queryByRole('img', { name: 'Saved company logo' })).not.toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Save' }));
    await waitFor(() => expect(client.save).toHaveBeenCalledWith(expect.objectContaining({ logoFileId: null })));
    expect(client.upload).not.toHaveBeenCalled();
  });

  it('hides the form from a user who cannot view company settings', () => {
    const client: CompanyClient = {
      branding: vi.fn(),
      get: vi.fn(),
      save: vi.fn(),
      upload: vi.fn(),
    };
    renderPage({ ...editor, permissions: [] }, client);
    expect(screen.getByText('You do not have permission to view company settings.')).toBeInTheDocument();
    expect(client.get).not.toHaveBeenCalled();
    expect(screen.queryByRole('button', { name: 'Save' })).not.toBeInTheDocument();
  });
});
