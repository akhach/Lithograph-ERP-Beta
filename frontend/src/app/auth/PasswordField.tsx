import { useState } from 'react';
import { LabeledTextField } from '../../shared/form/LabeledTextField';

type PasswordFieldProps = {
  id: string;
  label: string;
  value: string;
  onChange: (value: string) => void;
  error?: string;
  autoComplete: string;
  disabled?: boolean;
};

export function PasswordField({ id, label, value, onChange, error, autoComplete, disabled = false }: PasswordFieldProps) {
  const [visible, setVisible] = useState(false);

  return (
    <LabeledTextField
      id={id}
      label={label}
      value={value}
      onChange={onChange}
      error={error}
      required
      type={visible ? 'text' : 'password'}
      autoComplete={autoComplete}
      disabled={disabled}
      action={{
        label: `${visible ? 'Hide' : 'Show'} ${label}`,
        pressed: visible,
        onClick: () => setVisible((current) => !current),
      }}
    />
  );
}
