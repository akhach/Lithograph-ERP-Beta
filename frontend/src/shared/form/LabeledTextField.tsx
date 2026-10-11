import Button from '@mui/material/Button';
import InputAdornment from '@mui/material/InputAdornment';
import TextField from '@mui/material/TextField';

type LabeledTextFieldProps = {
  id: string;
  label: string;
  value: string;
  onChange: (value: string) => void;
  error?: string;
  required?: boolean;
  type?: 'text' | 'password';
  autoComplete?: string;
  disabled?: boolean;
  action?: { label: string; pressed?: boolean; onClick: () => void };
};

export function LabeledTextField({
  id,
  label,
  value,
  onChange,
  error,
  required = false,
  type = 'text',
  autoComplete = 'off',
  disabled = false,
  action,
}: LabeledTextFieldProps) {
  return (
    <TextField
      id={id}
      name={id}
      label={label}
      value={value}
      onChange={(event) => onChange(event.target.value)}
      required={required}
      error={Boolean(error)}
      helperText={error}
      autoComplete={autoComplete}
      disabled={disabled}
      type={type}
      size="small"
      fullWidth
      slotProps={{
        input: action
          ? {
              endAdornment: (
                <InputAdornment position="end">
                  <Button
                    type="button"
                    variant="text"
                    aria-pressed={action.pressed}
                    aria-label={action.label}
                    onClick={action.onClick}
                    disabled={disabled}
                    sx={{ minWidth: 64, px: 1 }}
                  >
                    {action.pressed ? 'Hide' : 'Show'}
                  </Button>
                </InputAdornment>
              ),
            }
          : undefined,
      }}
    />
  );
}
