import { fireEvent, render, screen, within } from '@testing-library/react';
import { describe, expect, it } from 'vitest';
import userEvent from '@testing-library/user-event';
import CssBaseline from '@mui/material/CssBaseline';
import { ThemeProvider } from '@mui/material/styles';
import { MemoryRouter } from 'react-router';
import { AppRoutes } from './AppRoutes';
import type { CurrentUser } from './api/client';
import { navItems } from './navItems';
import { theme } from '../theme/theme';

const director: CurrentUser = {
  id: '00000000-0000-0000-0000-000000000001',
  username: 'director',
  roles: ['Director'],
  permissions: [],
};

function renderAt(path: string) {
  return render(
    <ThemeProvider theme={theme}>
      <CssBaseline />
      <MemoryRouter initialEntries={[path]}>
        <AppRoutes user={director} onLogout={async () => undefined} onChangePassword={async () => undefined} onAccessChanged={async () => undefined} />
      </MemoryRouter>
    </ThemeProvider>,
  );
}

describe('application shell', () => {
  it('opens on Orders and keeps New order unavailable', () => {
    renderAt('/');

    expect(screen.getByRole('heading', { name: 'Orders' })).toBeInTheDocument();
    expect(screen.getByText('You do not have permission to view orders.')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'New order' })).not.toBeInTheDocument();
    expect(screen.queryByText('Not built yet.')).not.toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Orders' })).toHaveAttribute('aria-current', 'page');
  });

  it('keeps every primary section as a placeholder', async () => {
    const user = userEvent.setup();
    renderAt('/');

    const nav = screen.getByRole('navigation', { name: 'Primary' });
    for (const item of navItems) {
      await user.click(within(nav).getByRole('link', { name: item.label }));
      expect(screen.getByRole('heading', { name: item.label })).toBeInTheDocument();
      if (item.to === '/settings') {
        expect(screen.getByRole('link', { name: 'Users & permissions' })).toBeInTheDocument();
        expect(screen.getByRole('link', { name: 'Employees' })).toBeInTheDocument();
        expect(screen.getByRole('link', { name: 'Company' })).toBeInTheDocument();
        expect(screen.getByRole('link', { name: 'Order types' })).toBeInTheDocument();
        expect(screen.getByRole('link', { name: 'Parameters' })).toBeInTheDocument();
        expect(screen.getByText('You do not have permission to administer users or roles.')).toBeInTheDocument();
        expect(screen.queryByText('Not built yet.')).not.toBeInTheDocument();
        expect(screen.queryByText(/preview/i)).not.toBeInTheDocument();
        await user.click(screen.getByRole('link', { name: 'Employees' }));
        expect(screen.getByText('You do not have permission to view employees.')).toBeInTheDocument();
        await user.click(screen.getByRole('link', { name: 'Company' }));
        expect(screen.getByText('You do not have permission to view company settings.')).toBeInTheDocument();
      } else if (item.to === '/partners') {
        expect(screen.getByRole('heading', { name: 'Business partners' })).toBeInTheDocument();
        expect(screen.getByText('You do not have permission to view business partners.')).toBeInTheDocument();
        expect(screen.queryByText('Not built yet.')).not.toBeInTheDocument();
      } else if (item.to === '/') {
        expect(screen.getByRole('heading', { name: 'Orders' })).toBeInTheDocument();
        expect(screen.getByText('You do not have permission to view orders.')).toBeInTheDocument();
        expect(screen.queryByText('Not built yet.')).not.toBeInTheDocument();
        expect(screen.queryByRole('button', { name: 'New order' })).not.toBeInTheDocument();
      } else if (item.to === '/projects') {
        expect(screen.getByRole('heading', { name: 'Projects' })).toBeInTheDocument();
        expect(screen.getByText('You do not have permission to view projects.')).toBeInTheDocument();
        expect(screen.queryByText('Not built yet.')).not.toBeInTheDocument();
        expect(screen.queryByRole('link', { name: 'New project' })).not.toBeInTheDocument();
      } else if (item.to === '/cash') {
        expect(screen.getByRole('heading', { name: 'Cash & Bank' })).toBeInTheDocument();
        expect(screen.getByRole('tab', { name: 'Accounts' })).toBeInTheDocument();
        expect(screen.getByRole('tab', { name: 'Transactions' })).toBeDisabled();
        expect(screen.getByRole('tab', { name: 'Employees' })).toBeDisabled();
        expect(screen.getByText('You do not have permission to view accounts.')).toBeInTheDocument();
        expect(screen.queryByRole('button', { name: 'Add account' })).not.toBeInTheDocument();
        expect(screen.queryByText('Not built yet.')).not.toBeInTheDocument();
      } else if (item.to === '/purchasing') {
        expect(screen.getByRole('heading', { name: 'Purchasing' })).toBeInTheDocument();
        expect(screen.getByRole('tab', { name: 'Materials & services' })).toBeInTheDocument();
        expect(screen.getByText('You do not have permission to view materials and services.')).toBeInTheDocument();
        expect(screen.queryByText('Not built yet.')).not.toBeInTheDocument();
        expect(screen.queryByText(/preview/i)).not.toBeInTheDocument();
      } else {
        expect(screen.getByText('Not built yet.')).toBeInTheDocument();
      }
    }
  });

  it('reaches the primary navigation from the keyboard', async () => {
    const user = userEvent.setup();
    renderAt('/');

    await user.tab();
    expect(screen.getByRole('link', { name: 'Skip to content' })).toHaveFocus();

    await user.tab();
    expect(screen.getByRole('link', { name: 'Lithograph' })).toHaveFocus();

    await user.tab();
    expect(screen.getByRole('link', { name: 'Orders' })).toHaveFocus();
  });

  it('shows a saved logo in the header and falls back to the company name', () => {
    const longName = 'North Press '.repeat(12).trim();
    render(
      <ThemeProvider theme={theme}>
        <CssBaseline />
        <MemoryRouter>
          <AppRoutes
            user={director}
            branding={{ name: longName, primaryColor: '#112233', accentColor: '#ABCDEF', logoFileId: 'logo-1' }}
            onLogout={async () => undefined}
            onChangePassword={async () => undefined}
          />
        </MemoryRouter>
      </ThemeProvider>,
    );

    const mark = screen.getByRole('link', { name: longName });
    const image = mark.querySelector('img');
    expect(image).toHaveAttribute('src', '/api/files/logo-1/content');
    expect(image).toHaveStyle({ maxHeight: '36px', objectFit: 'contain' });
    fireEvent.error(image!);
    expect(mark).toHaveTextContent(longName);
    expect(screen.queryByText(/preview/i)).not.toBeInTheDocument();
  });
});
