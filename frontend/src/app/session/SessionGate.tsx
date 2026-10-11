import { useCallback, useEffect, useMemo, useState, type ReactNode } from 'react';
import Box from '@mui/material/Box';
import { failureMessage, isSessionLoss, isUnreachable, sessionClient, type CurrentUser, type SessionClient } from '../api/client';
import { LoginPage } from '../auth/LoginPage';
import { SetupPage } from '../auth/SetupPage';
import { companyClient, defaultBranding, type Branding } from '../company/companyClient';
import { ErrorState, LoadingState } from '../../shared/states/AsyncStates';
import { AppRoutes } from '../AppRoutes';

type View =
  | { kind: 'loading' }
  | { kind: 'offline'; title: string; detail: string }
  | { kind: 'setup' }
  | { kind: 'login'; notice?: string }
  | { kind: 'ready'; user: CurrentUser };

export function SessionGate({
  client,
  brandingClient,
}: {
  client?: SessionClient;
  brandingClient?: { branding: () => Promise<Branding> };
}) {
  const api = useMemo(() => client ?? sessionClient, [client]);
  const loadBranding = useMemo(
    () => brandingClient?.branding ?? (client ? null : companyClient.branding),
    [brandingClient, client],
  );
  const [view, setView] = useState<View>({ kind: 'loading' });
  const [branding, setBranding] = useState<Branding>(defaultBranding);

  const applyRestore = useCallback((restored: { requiresSetup: boolean; user: CurrentUser | null }) => {
    if (restored.requiresSetup) {
      setView({ kind: 'setup' });
    } else if (restored.user) {
      setView({ kind: 'ready', user: restored.user });
    } else {
      setView({ kind: 'login' });
    }
  }, []);

  const failRestore = useCallback((error: unknown) => {
    if (isUnreachable(error)) {
      setView({
        kind: 'offline',
        title: 'Cannot reach the server',
        detail: 'Check that the application is running, then try again.',
      });
      return;
    }
    setView({
      kind: 'offline',
      title: 'The session could not be checked',
      detail: failureMessage(error),
    });
  }, []);

  useEffect(() => {
    if (view.kind !== 'ready' || !loadBranding) {
      return;
    }
    let cancelled = false;
    void loadBranding().then(
      (next) => {
        if (!cancelled) {
          setBranding(next);
        }
      },
      () => {
        if (!cancelled) {
          setBranding(defaultBranding);
        }
      },
    );
    return () => {
      cancelled = true;
    };
  }, [view.kind, loadBranding]);

  useEffect(() => {
    let cancelled = false;
    void api.restore().then(
      (restored) => {
        if (!cancelled) {
          applyRestore(restored);
        }
      },
      (error: unknown) => {
        if (!cancelled) {
          failRestore(error);
        }
      },
    );
    return () => {
      cancelled = true;
    };
  }, [api, applyRestore, failRestore]);

  function retry() {
    setView({ kind: 'loading' });
    void api.restore().then(applyRestore, failRestore);
  }

  async function logout() {
    try {
      await api.logout();
    } catch {
      // Local account state is cleared even when the server cannot be reached.
    }
    setView({ kind: 'login' });
  }

  const refreshAccess = useCallback(async () => {
    try {
      applyRestore(await api.restore());
    } catch (error) {
      failRestore(error);
    }
  }, [api, applyRestore, failRestore]);

  async function changePassword(currentPassword: string, newPassword: string) {
    try {
      await api.changePassword(currentPassword, newPassword);
    } catch (error) {
      if (isSessionLoss(error)) {
        setView({ kind: 'login', notice: error.message });
      }
      throw error;
    }
  }

  if (view.kind === 'loading') {
    return (
      <GateFrame>
        <LoadingState label="Checking the session" />
      </GateFrame>
    );
  }

  if (view.kind === 'offline') {
    return (
      <GateFrame>
        <ErrorState title={view.title} detail={view.detail} onRetry={retry} />
      </GateFrame>
    );
  }

  if (view.kind === 'setup') {
    return (
      <GateFrame>
        <SetupPage
          onSubmit={async (password) => {
            await api.setup(password);
            setView({ kind: 'login', notice: 'The director account is ready. Sign in to continue.' });
          }}
          onGoToLogin={() => setView({ kind: 'login' })}
        />
      </GateFrame>
    );
  }

  if (view.kind === 'login') {
    return (
      <GateFrame>
        <LoginPage
          notice={view.notice}
          onSubmit={async (username, password) => {
            const user = await api.login(username, password);
            setView({ kind: 'ready', user });
          }}
        />
      </GateFrame>
    );
  }

  return (
    <AppRoutes
      user={view.user}
      branding={branding}
      onLogout={logout}
      onChangePassword={changePassword}
      onAccessChanged={refreshAccess}
      onBrandingChange={setBranding}
    />
  );
}

function GateFrame({ children }: { children: ReactNode }) {
  return (
    <Box sx={{ minHeight: '100vh', display: 'flex', alignItems: 'center', justifyContent: 'center', p: 2 }}>
      <Box sx={{ width: '100%', maxWidth: 440, bgcolor: 'background.paper', border: 1, borderColor: 'divider', borderRadius: 1, p: 3 }}>
        {children}
      </Box>
    </Box>
  );
}
