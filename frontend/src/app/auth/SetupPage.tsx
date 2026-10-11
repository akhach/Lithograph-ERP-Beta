import { useRef, useState, type FormEvent } from 'react';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Typography from '@mui/material/Typography';
import { ApiRequestError, failureMessage, fieldError } from '../api/client';
import { tokens } from '../../theme/tokens';
import { PasswordField } from './PasswordField';
import { passwordRuleMessage } from './passwordRules';

type SetupPageProps = {
  onSubmit: (password: string) => Promise<void>;
  onGoToLogin: () => void;
};

export function SetupPage({ onSubmit, onGoToLogin }: SetupPageProps) {
  const [password, setPassword] = useState('');
  const [confirm, setConfirm] = useState('');
  const [passwordError, setPasswordError] = useState<string>();
  const [confirmError, setConfirmError] = useState<string>();
  const [formError, setFormError] = useState<string>();
  const [alreadyComplete, setAlreadyComplete] = useState(false);
  const [busy, setBusy] = useState(false);
  const submitting = useRef(false);

  async function submit(event: FormEvent) {
    event.preventDefault();
    if (submitting.current) {
      return;
    }
    const nextPasswordError = passwordRuleMessage(password);
    const nextConfirmError = password !== confirm ? 'Enter the same password again.' : null;
    setPasswordError(nextPasswordError ?? undefined);
    setConfirmError(nextConfirmError ?? undefined);
    setFormError(undefined);
    if (nextPasswordError || nextConfirmError) {
      return;
    }

    submitting.current = true;
    setBusy(true);
    try {
      await onSubmit(password);
      setPassword('');
      setConfirm('');
    } catch (error) {
      if (error instanceof ApiRequestError && error.code === 'SETUP_ALREADY_COMPLETED') {
        setAlreadyComplete(true);
        return;
      }
      setPasswordError(fieldError(error, 'password') ?? undefined);
      setFormError(fieldError(error, 'password') ? undefined : failureMessage(error));
    } finally {
      submitting.current = false;
      setBusy(false);
    }
  }

  return (
    <Box component="form" onSubmit={(event) => void submit(event)} noValidate>
      <Typography component="h1" sx={{ fontSize: 20, fontWeight: 700, color: 'primary.main' }}>
        Create the director account
      </Typography>
      <Typography sx={{ mt: 1, fontSize: tokens.size.body }}>
        This creates the first administrator for this installation. The username is director.
      </Typography>
      <Typography sx={{ mt: 1, fontSize: tokens.size.body, fontWeight: 700 }}>director</Typography>
      <Box sx={{ mt: 2, display: 'grid', gap: 1.5 }}>
        <PasswordField
          id="setup-password"
          label="Password"
          value={password}
          onChange={setPassword}
          error={passwordError}
          autoComplete="new-password"
          disabled={busy || alreadyComplete}
        />
        <PasswordField
          id="setup-confirm"
          label="Confirm password"
          value={confirm}
          onChange={setConfirm}
          error={confirmError}
          autoComplete="new-password"
          disabled={busy || alreadyComplete}
        />
      </Box>
      {formError ? (
        <Typography role="alert" sx={{ mt: 1, fontSize: tokens.size.body, color: 'error.main' }}>
          {formError}
        </Typography>
      ) : null}
      {alreadyComplete ? (
        <Box role="status" sx={{ mt: 2 }}>
          <Typography sx={{ fontSize: tokens.size.body }}>
            Setup is already complete. Sign in with the director account.
          </Typography>
          <Button type="button" sx={{ mt: 1.5 }} onClick={onGoToLogin}>
            Go to sign in
          </Button>
        </Box>
      ) : (
        <Button type="submit" disabled={busy} sx={{ mt: 1 }} aria-busy={busy}>
          {busy ? 'Creating the account' : 'Create the director account'}
        </Button>
      )}
    </Box>
  );
}
