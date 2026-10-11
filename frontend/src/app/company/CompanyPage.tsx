import { useEffect, useId, useRef, useState, type FormEvent } from 'react';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import { ApiRequestError, failureMessage, fieldError, type CurrentUser } from '../api/client';
import { ErrorState, LoadingState } from '../../shared/states/AsyncStates';
import { indicatorColors, tokens } from '../../theme/tokens';
import { normalizeHex } from '../../theme/contrast';
import {
  companyClient,
  editCompanySettingsPermission,
  toBranding,
  uploadFilesPermission,
  viewCompanySettingsPermission,
  type Branding,
  type CompanyClient,
  type CompanyProfile,
} from './companyClient';

type CompanyPageProps = {
  user: CurrentUser;
  client?: CompanyClient;
  onSaved?: (branding: Branding) => void;
};

const hexPattern = /^#[0-9A-Fa-f]{6}$/;

export function CompanyPage({ user, client = companyClient, onSaved }: CompanyPageProps) {
  const canView = user.permissions.includes(viewCompanySettingsPermission);
  const canEdit = user.permissions.includes(editCompanySettingsPermission);
  const canUpload = user.permissions.includes(uploadFilesPermission);
  const formId = useId();
  const fileInput = useRef<HTMLInputElement>(null);
  const draftFile = useRef<File | null>(null);
  const draftUploadId = useRef<string | null>(null);
  const draftRemove = useRef(false);
  const [profile, setProfile] = useState<CompanyProfile | null>(null);
  const [name, setName] = useState('');
  const [primaryColor, setPrimaryColor] = useState('');
  const [accentColor, setAccentColor] = useState('');
  const [timeZone, setTimeZone] = useState('');
  const [deadline, setDeadline] = useState('');
  const [selectedFile, setSelectedFile] = useState<File | null>(null);
  const [removeLogo, setRemoveLogo] = useState(false);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [actionError, setActionError] = useState<string | null>(null);
  const [fieldErrors, setFieldErrors] = useState<Record<string, string | null>>({});
  const [saving, setSaving] = useState(false);
  const [reload, setReload] = useState(0);

  useEffect(() => {
    if (!canView) {
      return;
    }
    let cancelled = false;
    void client.get().then(
      (next) => {
        if (!cancelled) {
          applyProfile(next);
          setLoadError(null);
        }
      },
      (error: unknown) => {
        if (!cancelled) {
          setLoadError(failureMessage(error));
        }
      },
    );
    return () => {
      cancelled = true;
    };
  }, [canView, client, reload]);

  function applyProfile(next: CompanyProfile) {
    setProfile(next);
    setName(next.name);
    setPrimaryColor(next.primaryColor);
    setAccentColor(next.accentColor);
    setTimeZone(next.timeZone);
    setDeadline(next.defaultDeadline);
    setSelectedFile(null);
    setRemoveLogo(false);
    draftFile.current = null;
    draftUploadId.current = null;
    draftRemove.current = false;
    setFieldErrors({});
    if (fileInput.current) {
      fileInput.current.value = '';
    }
  }

  if (!canView) {
    return (
      <Typography sx={{ mt: 2, fontSize: tokens.size.body }}>
        You do not have permission to view company settings.
      </Typography>
    );
  }

  if (loadError) {
    return <ErrorState title="Company settings could not be loaded" detail={loadError} onRetry={() => setReload((value) => value + 1)} />;
  }

  if (!profile) {
    return <LoadingState label="Loading company settings" />;
  }

  async function save(event: FormEvent) {
    event.preventDefault();
    if (!profile || !canEdit || saving) {
      return;
    }
    setSaving(true);
    setActionError(null);
    setFieldErrors({});
    try {
      let logoFileId = draftRemove.current ? null : profile.logoFileId;
      if (draftUploadId.current) {
        logoFileId = draftUploadId.current;
      } else if (draftFile.current) {
        const uploaded = await client.upload(draftFile.current);
        logoFileId = uploaded.id;
        draftUploadId.current = uploaded.id;
      }
      const saved = await client.save({
        name,
        primaryColor,
        accentColor,
        timeZone,
        defaultDeadline: deadline,
        logoFileId,
        version: profile.version,
      });
      applyProfile(saved);
      onSaved?.(toBranding(saved));
    } catch (error) {
      setFieldErrors({
        name: fieldError(error, 'name'),
        primaryColor: fieldError(error, 'primaryColor'),
        accentColor: fieldError(error, 'accentColor'),
        timeZone: fieldError(error, 'timeZone'),
        defaultDeadline: fieldError(error, 'defaultDeadline'),
        logoFileId: fieldError(error, 'logoFileId'),
      });
      setActionError(failureMessage(error));
      if (error instanceof ApiRequestError && error.status === 409) {
        try {
          applyProfile(await client.get());
        } catch (reloadError) {
          setActionError(failureMessage(reloadError));
        }
      }
    } finally {
      setSaving(false);
    }
  }

  const savedLogo = profile.logoFileId && !removeLogo ? profile.logoFileId : null;

  return (
    <Box
      component="form"
      onSubmit={(event) => void save(event)}
      sx={{ maxWidth: 560, mt: 2, display: 'flex', flexDirection: 'column', gap: 2 }}
    >
      <Typography sx={{ fontSize: tokens.size.body }}>
        These settings are for this installation's operating company.
      </Typography>
      <TextField
        id={`${formId}-name`}
        name="company-name"
        label="Company name"
        value={name}
        onChange={(event) => setName(event.target.value)}
        required
        disabled={!canEdit || saving}
        error={Boolean(fieldErrors.name)}
        helperText={fieldErrors.name}
        size="small"
        fullWidth
        slotProps={{ htmlInput: { maxLength: 200 } }}
      />
      <Box>
        <Typography component="label" htmlFor={`${formId}-logo`} sx={{ display: 'block', fontSize: tokens.size.body, fontWeight: 600 }}>
          Logo
        </Typography>
        {savedLogo ? (
          <Box
            component="img"
            alt="Saved company logo"
            src={`/api/files/${savedLogo}/content`}
            sx={{ display: 'block', mt: 1, maxHeight: 48, maxWidth: 180, width: 'auto', height: 'auto', objectFit: 'contain' }}
          />
        ) : removeLogo ? null : (
          <Typography sx={{ mt: 0.5, fontSize: tokens.size.body }}>No logo is saved. The header shows the company name.</Typography>
        )}
        {canEdit && canUpload ? (
          <Box sx={{ display: 'flex', flexWrap: 'wrap', gap: 1, alignItems: 'center', mt: 1 }}>
            <input
              ref={fileInput}
              id={`${formId}-logo`}
              type="file"
              accept="image/png,image/jpeg,image/webp,.png,.jpg,.jpeg,.webp"
              disabled={saving}
              onChange={(event) => {
                const next = event.target.files?.[0] ?? null;
                draftFile.current = next;
                draftUploadId.current = null;
                draftRemove.current = false;
                setSelectedFile(next);
                setRemoveLogo(false);
              }}
            />
            {profile.logoFileId ? (
              <Button
                type="button"
                variant="outlined"
                disabled={saving}
                onClick={() => {
                  draftRemove.current = true;
                  draftFile.current = null;
                  draftUploadId.current = null;
                  setRemoveLogo(true);
                  setSelectedFile(null);
                  if (fileInput.current) {
                    fileInput.current.value = '';
                  }
                }}
              >
                Remove logo
              </Button>
            ) : null}
          </Box>
        ) : null}
        {selectedFile ? (
          <Typography sx={{ mt: 0.5, fontSize: tokens.size.body }}>{selectedFile.name} will replace the saved logo when you save.</Typography>
        ) : null}
        {removeLogo ? (
          <Typography sx={{ mt: 0.5, fontSize: tokens.size.body }}>The logo will be removed when you save.</Typography>
        ) : null}
        {fieldErrors.logoFileId ? (
          <Typography sx={{ mt: 0.5, fontSize: tokens.size.body, color: indicatorColors.errorForeground }}>{fieldErrors.logoFileId}</Typography>
        ) : null}
        {canEdit && !canUpload ? (
          <Typography sx={{ mt: 0.5, fontSize: tokens.size.body }}>
            Changing the logo also requires permission to upload images.
          </Typography>
        ) : null}
      </Box>
      <ColorField
        id={`${formId}-primary`}
        label="Primary color"
        pickerLabel="Primary color picker"
        value={primaryColor}
        fallback="#000032"
        onChange={setPrimaryColor}
        error={fieldErrors.primaryColor}
        disabled={!canEdit || saving}
      />
      <ColorField
        id={`${formId}-accent`}
        label="Accent color"
        pickerLabel="Accent color picker"
        value={accentColor}
        fallback="#FF3700"
        onChange={setAccentColor}
        error={fieldErrors.accentColor}
        disabled={!canEdit || saving}
      />
      <TextField
        id={`${formId}-zone`}
        name="time-zone"
        label="Operational time zone"
        value={timeZone}
        onChange={(event) => setTimeZone(event.target.value)}
        disabled={!canEdit || saving}
        error={Boolean(fieldErrors.timeZone)}
        helperText={fieldErrors.timeZone ?? 'An IANA time zone, such as Asia/Yerevan. Changing it does not rewrite timestamps that are already stored.'}
        size="small"
        fullWidth
      />
      <TextField
        id={`${formId}-deadline`}
        name="default-deadline"
        label="Default deadline time"
        type="time"
        value={deadline}
        onChange={(event) => setDeadline(event.target.value)}
        disabled={!canEdit || saving}
        error={Boolean(fieldErrors.defaultDeadline)}
        helperText={fieldErrors.defaultDeadline ?? 'Default for future entries. Saving it does not change dates that are already stored.'}
        size="small"
        fullWidth
        slotProps={{ inputLabel: { shrink: true } }}
      />
      {actionError ? (
        <Typography role="alert" sx={{ fontSize: tokens.size.body, color: indicatorColors.errorForeground }}>
          {actionError}
        </Typography>
      ) : null}
      {canEdit ? (
        <Box sx={{ display: 'flex', gap: 1 }}>
          <Button type="submit" disabled={saving}>
            Save
          </Button>
          <Button type="button" variant="outlined" disabled={saving} onClick={() => profile && applyProfile(profile)}>
            Cancel
          </Button>
        </Box>
      ) : null}
    </Box>
  );
}

function ColorField({
  id,
  label,
  pickerLabel,
  value,
  fallback,
  onChange,
  error,
  disabled,
}: {
  id: string;
  label: string;
  pickerLabel: string;
  value: string;
  fallback: string;
  onChange: (value: string) => void;
  error?: string | null;
  disabled: boolean;
}) {
  const valid = hexPattern.test(value);
  return (
    <Box sx={{ display: 'flex', gap: 1, alignItems: 'flex-start' }}>
      <TextField
        id={id}
        name={id}
        label={label}
        value={value}
        onChange={(event) => onChange(event.target.value)}
        disabled={disabled}
        error={Boolean(error)}
        helperText={error ?? 'Hex color as #RRGGBB.'}
        size="small"
        fullWidth
        slotProps={{ htmlInput: { maxLength: 7, spellCheck: false } }}
      />
      <Box
        component="input"
        type="color"
        aria-label={pickerLabel}
        value={(valid ? normalizeHex(value) ?? fallback : fallback).toLowerCase()}
        disabled={disabled}
        onChange={(event) => onChange(event.target.value.toUpperCase())}
        sx={{ width: 36, height: 36, mt: 0.5, p: 0, border: '1px solid', borderColor: 'divider', bgcolor: 'background.paper', cursor: 'pointer' }}
      />
    </Box>
  );
}
