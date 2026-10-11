import { fireEvent, render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { useState } from 'react';
import { describe, expect, it, vi } from 'vitest';
import CssBaseline from '@mui/material/CssBaseline';
import { ThemeProvider } from '@mui/material/styles';
import { MemoryRouter } from 'react-router';
import { ApiRequestError, type CurrentUser, type SessionClient } from '../api/client';
import { theme } from '../../theme/theme';
import { SessionGate } from './SessionGate';

const director: CurrentUser = {
  id: '00000000-0000-0000-0000-000000000001',
  username: 'director',
  roles: ['Director'],
  permissions: ['sales.view_selling_price'],
};

function renderGate(client: SessionClient) {
  return render(
    <ThemeProvider theme={theme}>
      <CssBaseline />
      <MemoryRouter>
        <SessionGate client={client} />
      </MemoryRouter>
    </ThemeProvider>,
  );
}

function client(overrides: Partial<SessionClient>): SessionClient {
  return {
    restore: async () => ({ requiresSetup: false, user: null }),
    setup: async () => undefined,
    login: async () => director,
    logout: async () => undefined,
    changePassword: async () => undefined,
    ...overrides,
  };
}

describe('session gate', () => {
  it('shows setup when the installation is new and does not treat a dead server as setup', async () => {
    const setItem = vi.spyOn(Storage.prototype, 'setItem');
    renderGate(client({ restore: async () => ({ requiresSetup: true, user: null }) }));

    expect(await screen.findByRole('heading', { name: 'Create the director account' })).toBeInTheDocument();
    expect(screen.getByText('director')).toBeInTheDocument();
    expect(screen.queryByRole('heading', { name: 'Orders' })).not.toBeInTheDocument();
    expect(setItem).not.toHaveBeenCalled();
    setItem.mockRestore();
  });

  it('shows a connection error with retry when the server cannot be reached', async () => {
    const user = userEvent.setup();
    let calls = 0;
    renderGate(
      client({
        restore: async () => {
          calls += 1;
          if (calls === 1) {
            throw new ApiRequestError(0, 'UNAVAILABLE', 'The server could not be reached.');
          }
          return { requiresSetup: true, user: null };
        },
      }),
    );

    expect(await screen.findByRole('alert')).toHaveTextContent('Cannot reach the server');
    expect(screen.queryByRole('heading', { name: 'Create the director account' })).not.toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Retry' }));
    expect(await screen.findByRole('heading', { name: 'Create the director account' })).toBeInTheDocument();
  });

  it('treats a proxy gateway failure as a connection error', async () => {
    renderGate(client({
      restore: async () => {
        throw new ApiRequestError(502, 'HTTP_ERROR', 'The request could not be completed.');
      },
    }));

    expect(await screen.findByRole('alert')).toHaveTextContent('Cannot reach the server');
    expect(screen.queryByRole('heading', { name: 'Create the director account' })).not.toBeInTheDocument();
    expect(screen.queryByRole('heading', { name: 'Sign in' })).not.toBeInTheDocument();
  });

  it('rejects a short password, creates the account once, and then offers sign-in', async () => {
    const user = userEvent.setup();
    const setup = vi.fn(async () => undefined);
    renderGate(client({ restore: async () => ({ requiresSetup: true, user: null }), setup }));

    expect(await screen.findByRole('heading', { name: 'Create the director account' })).toBeInTheDocument();
    await user.type(screen.getByLabelText(/^Password/), 'short');
    await user.type(screen.getByLabelText(/^Confirm password/), 'short');
    await user.click(screen.getByRole('button', { name: 'Create the director account' }));
    expect(screen.getByText('Password must be at least 8 characters.')).toBeInTheDocument();
    expect(setup).not.toHaveBeenCalled();

    await user.clear(screen.getByLabelText(/^Password/));
    await user.clear(screen.getByLabelText(/^Confirm password/));
    await user.type(screen.getByLabelText(/^Password/), 'Test-Director-1');
    await user.type(screen.getByLabelText(/^Confirm password/), 'different-1');
    await user.click(screen.getByRole('button', { name: 'Create the director account' }));
    expect(screen.getByText('Enter the same password again.')).toBeInTheDocument();

    await user.clear(screen.getByLabelText(/^Confirm password/));
    await user.type(screen.getByLabelText(/^Confirm password/), 'Test-Director-1');
    const button = screen.getByRole('button', { name: 'Create the director account' });
    fireEvent.click(button);
    fireEvent.click(button);
    expect(setup).toHaveBeenCalledTimes(1);
    expect(await screen.findByRole('heading', { name: 'Sign in' })).toBeInTheDocument();
    expect(screen.getByText('The director account is ready. Sign in to continue.')).toBeInTheDocument();
    expect(localStorage.length).toBe(0);
    expect(sessionStorage.length).toBe(0);
  });

  it('sends an already-finished setup to sign-in', async () => {
    const user = userEvent.setup();
    renderGate(
      client({
        restore: async () => ({ requiresSetup: true, user: null }),
        setup: async () => {
          throw new ApiRequestError(409, 'SETUP_ALREADY_COMPLETED', 'Setup has already been completed.');
        },
      }),
    );

    expect(await screen.findByLabelText(/^Password/)).toBeInTheDocument();
    await user.type(screen.getByLabelText(/^Password/), 'Test-Director-1');
    await user.type(screen.getByLabelText(/^Confirm password/), 'Test-Director-1');
    await user.click(screen.getByRole('button', { name: 'Create the director account' }));
    expect(await screen.findByText('Setup is already complete. Sign in with the director account.')).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Go to sign in' }));
    expect(screen.getByRole('heading', { name: 'Sign in' })).toBeInTheDocument();
  });

  it('shows one message for a bad password and a wait message when sign-in is limited', async () => {
    const user = userEvent.setup();
    const login = vi.fn(async () => {
      throw new ApiRequestError(401, 'INVALID_CREDENTIALS', 'Invalid username or password.');
    });
    renderGate(client({ login }));

    expect(await screen.findByRole('heading', { name: 'Sign in' })).toBeInTheDocument();
    expect(screen.getByText(/There is no public registration\./)).toBeInTheDocument();
    expect(screen.queryByRole('link', { name: /register/i })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /register/i })).not.toBeInTheDocument();
    await user.type(screen.getByLabelText(/^Username/), 'nobody');
    await user.type(screen.getByLabelText(/^Password/), 'wrong-password-1');
    await user.click(screen.getByRole('button', { name: 'Sign in' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('Invalid username or password.');

    login.mockImplementation(async () => {
      throw new ApiRequestError(429, 'LOGIN_RATE_LIMITED', 'Too many login attempts. Try again later.');
    });
    await user.click(screen.getByRole('button', { name: 'Sign in' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('Please wait before trying again.');
  });

  it('opens Orders after sign-in, restores that session, and returns to sign-in after logout', async () => {
    const user = userEvent.setup();
    function Harness() {
      const [signedIn, setSignedIn] = useState(true);
      const api = client({
        restore: async () => ({ requiresSetup: false, user: signedIn ? director : null }),
        logout: async () => {
          setSignedIn(false);
        },
      });
      return <SessionGate client={api} />;
    }

    render(
      <ThemeProvider theme={theme}>
        <CssBaseline />
        <MemoryRouter>
          <Harness />
        </MemoryRouter>
      </ThemeProvider>,
    );

    expect(await screen.findByRole('heading', { name: 'Orders' })).toBeInTheDocument();
    expect(screen.getByText('You do not have permission to view orders.')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Signed in as director' })).toHaveTextContent('DI');
    await user.click(screen.getByRole('button', { name: 'Signed in as director' }));
    await user.click(screen.getByRole('menuitem', { name: 'Logout' }));
    expect(await screen.findByRole('heading', { name: 'Sign in' })).toBeInTheDocument();
    expect(screen.queryByRole('heading', { name: 'Orders' })).not.toBeInTheDocument();
  });

  it('keeps the user signed in on a permission refusal and returns to sign-in when the session ends', async () => {
    const user = userEvent.setup();
    const changePassword = vi.fn(async () => {
      throw new ApiRequestError(403, 'FORBIDDEN', 'Missing permission.');
    });
    renderGate(client({ restore: async () => ({ requiresSetup: false, user: director }), changePassword }));

    expect(await screen.findByRole('heading', { name: 'Orders' })).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Signed in as director' }));
    await user.click(screen.getByRole('menuitem', { name: 'Change password' }));
    await user.type(screen.getByLabelText(/^Current password/), 'Test-Director-1');
    await user.type(screen.getByLabelText(/^New password/), 'Test-Director-2');
    await user.type(screen.getByLabelText(/^Confirm new password/), 'Test-Director-2');
    await user.click(screen.getByRole('button', { name: 'Save password' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('You do not have permission to do that.');
    expect(screen.getByRole('heading', { name: 'Orders', hidden: true })).toBeInTheDocument();

    changePassword.mockImplementation(async () => {
      throw new ApiRequestError(401, 'SESSION_EXPIRED', 'Your session has expired.');
    });
    await user.click(screen.getByRole('button', { name: 'Save password' }));
    expect(await screen.findByRole('heading', { name: 'Sign in' })).toBeInTheDocument();
    expect(screen.getByText('Your session has expired.')).toBeInTheDocument();
    expect(screen.queryByRole('heading', { name: 'Orders' })).not.toBeInTheDocument();
  });
});
