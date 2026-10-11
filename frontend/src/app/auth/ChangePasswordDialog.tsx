import { useRef, useState, type FormEvent, type ReactNode } from 'react';
import Button from '@mui/material/Button';
import Dialog from '@mui/material/Dialog';
import DialogActions from '@mui/material/DialogActions';
import DialogContent from '@mui/material/DialogContent';
import DialogTitle from '@mui/material/DialogTitle';
import Typography from '@mui/material/Typography';
import { fieldError, failureMessage, isSessionLoss } from '../api/client';
import { tokens } from '../../theme/tokens';
import { PasswordField } from './PasswordField';
import { passwordRuleMessage } from './passwordRules';

type ChangePasswordDialogProps = {
  open: boolean;
  onClose: () => void;
  onSubmit: (currentPassword: string, newPassword: string) => Promise<void>;
};

export function ChangePasswordDialog({ open, onClose, onSubmit }: ChangePasswordDialogProps) {
  const [currentPassword, setCurrentPassword] = useState('');
  const [newPassword, setNewPassword] = useState('');
  const [confirm, setConfirm] = useState('');
  const [currentError, setCurrentError] = useState<string>();
  const [newError, setNewError] = useState<string>();
  const [confirmError, setConfirmError] = useState<string>();
  const [formError, setFormError] = useState<string>();
  const [done, setDone] = useState(false);
  const [busy, setBusy] = useState(false);
  const submitting = useRef(false);

  function close() {
    setCurrentPassword('');
    setNewPassword('');
    setConfirm('');
    setCurrentError(undefined);
    setNewError(undefined);
    setConfirmError(undefined);
    setFormError(undefined);
    setDone(false);
    onClose();
  }

  async function submit(event: FormEvent) {
    event.preventDefault();
    if (submitting.current) {
      return;
    }
    const nextNewError = passwordRuleMessage(newPassword);
    const nextConfirmError = newPassword !== confirm ? 'Enter the same password again.' : null;
    const nextCurrentError = currentPassword.length === 0 ? 'Enter your current password.' : null;
    setCurrentError(nextCurrentError ?? undefined);
    setNewError(nextNewError ?? undefined);
    setConfirmError(nextConfirmError ?? undefined);
    setFormError(undefined);
    if (nextCurrentError || nextNewError || nextConfirmError) {
      return;
    }

    submitting.current = true;
    setBusy(true);
    try {
      await onSubmit(currentPassword, newPassword);
      setCurrentPassword('');
      setNewPassword('');
      setConfirm('');
      setDone(true);
    } catch (error) {
      if (isSessionLoss(error)) {
        return;
      }
      setCurrentError(fieldError(error, 'currentPassword') ?? undefined);
      setNewError(fieldError(error, 'newPassword') ?? undefined);
      if (!fieldError(error, 'currentPassword') && !fieldError(error, 'newPassword')) {
        setFormError(failureMessage(error));
      }
    } finally {
      submitting.current = false;
      setBusy(false);
    }
  }

  return (
    <Dialog open={open} onClose={close} fullWidth maxWidth="xs" aria-labelledby="change-password-title">
      <BoxForm onSubmit={(event) => void submit(event)}>
        <DialogTitle id="change-password-title">Change password</DialogTitle>
        <DialogContent sx={{ display: 'grid', gap: 1.5 }}>
          <PasswordField
            id="current-password"
            label="Current password"
            value={currentPassword}
            onChange={setCurrentPassword}
            error={currentError}
            autoComplete="current-password"
            disabled={busy}
          />
          <PasswordField
            id="new-password"
            label="New password"
            value={newPassword}
            onChange={setNewPassword}
            error={newError}
            autoComplete="new-password"
            disabled={busy}
          />
          <PasswordField
            id="confirm-new-password"
            label="Confirm new password"
            value={confirm}
            onChange={setConfirm}
            error={confirmError}
            autoComplete="new-password"
            disabled={busy}
          />
          {formError ? (
            <Typography role="alert" sx={{ fontSize: tokens.size.body }}>
              {formError}
            </Typography>
          ) : null}
          {done ? (
            <Typography role="status" sx={{ fontSize: tokens.size.body }}>
              Password changed.
            </Typography>
          ) : null}
        </DialogContent>
        <DialogActions>
          <Button type="button" variant="text" onClick={close}>
            Close
          </Button>
          <Button type="submit" disabled={busy}>
            {busy ? 'Saving' : 'Save password'}
          </Button>
        </DialogActions>
      </BoxForm>
    </Dialog>
  );
}

function BoxForm({ onSubmit, children }: { onSubmit: (event: FormEvent) => void; children: ReactNode }) {
  return (
    <form onSubmit={onSubmit} noValidate>
      {children}
    </form>
  );
}
