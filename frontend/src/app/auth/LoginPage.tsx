import { useRef, useState, type FormEvent } from 'react';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Typography from '@mui/material/Typography';
import { ApiRequestError, failureMessage, fieldError } from '../api/client';
import { LabeledTextField } from '../../shared/form/LabeledTextField';
import { tokens } from '../../theme/tokens';
import { PasswordField } from './PasswordField';

type LoginPageProps = {
  notice?: string;
  onSubmit: (username: string, password: string) => Promise<void>;
};

export function LoginPage({ notice, onSubmit }: LoginPageProps) {
  const [username, setUsername] = useState('');
  const [password, setPassword] = useState('');
  const [usernameError, setUsernameError] = useState<string>();
  const [passwordError, setPasswordError] = useState<string>();
  const [formError, setFormError] = useState<string>();
  const [busy, setBusy] = useState(false);
  const submitting = useRef(false);

  async function submit(event: FormEvent) {
    event.preventDefault();
    if (submitting.current) {
      return;
    }
    const nextUsernameError = username.trim().length === 0 ? 'Enter your username.' : undefined;
    const nextPasswordError = password.length === 0 ? 'Enter your password.' : undefined;
    setUsernameError(nextUsernameError);
    setPasswordError(nextPasswordError);
    setFormError(undefined);
    if (nextUsernameError || nextPasswordError) {
      return;
    }

    submitting.current = true;
    setBusy(true);
    try {
      await onSubmit(username, password);
      setPassword('');
    } catch (error) {
      if (error instanceof ApiRequestError && error.code === 'LOGIN_RATE_LIMITED') {
        setFormError('Please wait before trying again. Too many sign-in attempts.');
        return;
      }
      setUsernameError(fieldError(error, 'username') ?? undefined);
      setPasswordError(fieldError(error, 'password') ?? undefined);
      if (!fieldError(error, 'username') && !fieldError(error, 'password')) {
        setFormError(failureMessage(error));
      }
    } finally {
      submitting.current = false;
      setBusy(false);
    }
  }

  return (
    <Box component="form" onSubmit={(event) => void submit(event)} noValidate>
      <Typography component="h1" sx={{ fontSize: 20, fontWeight: 700, color: 'primary.main' }}>
        Sign in
      </Typography>
      <Typography sx={{ mt: 1, fontSize: tokens.size.body }}>
        Use your Lithograph username. There is no public registration.
      </Typography>
      {notice ? (
        <Typography role="status" sx={{ mt: 1.5, fontSize: tokens.size.body }}>
          {notice}
        </Typography>
      ) : null}
      <Box sx={{ mt: 2, display: 'grid', gap: 1.5 }}>
        <LabeledTextField
          id="login-username"
          label="Username"
          value={username}
          onChange={setUsername}
          error={usernameError}
          required
          autoComplete="username"
          disabled={busy}
        />
        <PasswordField
          id="login-password"
          label="Password"
          value={password}
          onChange={setPassword}
          error={passwordError}
          autoComplete="current-password"
          disabled={busy}
        />
      </Box>
      {formError ? (
        <Typography role="alert" sx={{ mt: 1, fontSize: tokens.size.body }}>
          {formError}
        </Typography>
      ) : null}
      <Button type="submit" disabled={busy} sx={{ mt: 1 }} aria-busy={busy}>
        {busy ? 'Signing in' : 'Sign in'}
      </Button>
    </Box>
  );
}
