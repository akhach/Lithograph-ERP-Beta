import { useRef, useState, type FormEvent } from 'react';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Dialog from '@mui/material/Dialog';
import DialogActions from '@mui/material/DialogActions';
import DialogContent from '@mui/material/DialogContent';
import DialogTitle from '@mui/material/DialogTitle';
import FormControl from '@mui/material/FormControl';
import FormHelperText from '@mui/material/FormHelperText';
import InputLabel from '@mui/material/InputLabel';
import MenuItem from '@mui/material/MenuItem';
import Select from '@mui/material/Select';
import ToggleButton from '@mui/material/ToggleButton';
import ToggleButtonGroup from '@mui/material/ToggleButtonGroup';
import Typography from '@mui/material/Typography';
import { ApiRequestError, failureMessage, fieldError } from '../api/client';
import { LabeledTextField } from '../../shared/form/LabeledTextField';
import { tokens } from '../../theme/tokens';
import {
  partnerEmailError,
  quickClientApi,
  type PartnerStage,
  type QuickClientApi,
  type QuickClientMatch,
  type QuickClientParty,
} from './partnersClient';

type ClientKind = 'company' | 'individual';

type NewClientDialogProps = {
  open: boolean;
  onClose: () => void;
  onSelect: (party: QuickClientParty, representative?: QuickClientParty | null) => void;
  api?: QuickClientApi;
};

const stageHelper = 'Choose Potential or Established.';

export function NewClientDialog({ open, onClose, onSelect, api = quickClientApi }: NewClientDialogProps) {
  const keyRef = useRef(crypto.randomUUID());
  const savingRef = useRef(false);
  const [kind, setKind] = useState<ClientKind>('company');
  const [name, setName] = useState('');
  const [phone, setPhone] = useState('');
  const [email, setEmail] = useState('');
  const [stage, setStage] = useState<'' | PartnerStage>('');
  const [representativeName, setRepresentativeName] = useState('');
  const [representativePhone, setRepresentativePhone] = useState('');
  const [representativeEmail, setRepresentativeEmail] = useState('');
  const [errors, setErrors] = useState<Record<string, string | undefined>>({});
  const [formError, setFormError] = useState<string | null>(null);
  const [matches, setMatches] = useState<QuickClientMatch[] | null>(null);
  const [truncated, setTruncated] = useState(false);
  const [saving, setSaving] = useState(false);

  function edit<T>(assign: (value: T) => void) {
    return (value: T) => {
      assign(value);
      setMatches(null);
      setTruncated(false);
      setFormError(null);
    };
  }

  async function save(confirmSeparate: boolean) {
    if (savingRef.current) {
      return;
    }
    const nextErrors: Record<string, string | undefined> = {};
    if (name.trim().length === 0) {
      nextErrors.name = kind === 'company' ? 'Enter the company name.' : "Enter the person's name.";
    }
    if (stage !== 'potential' && stage !== 'established') {
      nextErrors.stage = stageHelper;
    }
    const emailError = partnerEmailError(email);
    if (emailError) {
      nextErrors.email = emailError;
    }
    if (kind === 'company') {
      const representativeEmailError = partnerEmailError(representativeEmail);
      if (representativeEmailError) {
        nextErrors.representativeEmail = representativeEmailError;
      }
      if (representativeName.trim().length === 0 && (representativePhone.trim().length > 0 || representativeEmail.trim().length > 0)) {
        nextErrors.representativeName = "Enter the representative's name.";
      }
    }
    setErrors(nextErrors);
    if (Object.values(nextErrors).some(Boolean) || stage === '') {
      return;
    }

    savingRef.current = true;
    setSaving(true);
    setFormError(null);
    try {
      const result = await api.create(
        {
          kind,
          name,
          phone: phone.length === 0 ? null : phone,
          email: email.length === 0 ? null : email,
          stage,
          representativeName: kind === 'company' && representativeName.length > 0 ? representativeName : null,
          representativePhone: kind === 'company' && representativePhone.length > 0 ? representativePhone : null,
          representativeEmail: kind === 'company' && representativeEmail.length > 0 ? representativeEmail : null,
          confirmSeparate,
        },
        keyRef.current,
      );
      if (result.outcome === 'confirmation') {
        setMatches(result.matches);
        setTruncated(result.truncated);
        setFormError(result.message);
        return;
      }
      if (!result.party.isActive) {
        setFormError('Inactive clients cannot be selected for new work.');
        return;
      }
      onSelect(result.party, result.representative);
    } catch (caught) {
      if (caught instanceof ApiRequestError && caught.code === 'IDEMPOTENCY_KEY_REUSED') {
        keyRef.current = crypto.randomUUID();
        setFormError('This form changed after a save was started. Submit again to create the client.');
        return;
      }
      const known: Record<string, string | undefined> = {
        name: fieldError(caught, 'name') ?? undefined,
        email: fieldError(caught, 'email') ?? undefined,
        phone: fieldError(caught, 'phone') ?? undefined,
        stage: fieldError(caught, 'stage') ?? undefined,
        representativeName: fieldError(caught, 'representativeName') ?? undefined,
        representativePhone: fieldError(caught, 'representativePhone') ?? undefined,
        representativeEmail: fieldError(caught, 'representativeEmail') ?? undefined,
        kind: fieldError(caught, 'kind') ?? undefined,
      };
      if (Object.values(known).some(Boolean)) {
        setErrors(known);
        return;
      }
      setFormError(failureMessage(caught));
    } finally {
      savingRef.current = false;
      setSaving(false);
    }
  }

  function choose(match: QuickClientMatch) {
    if (!match.selectable) {
      return;
    }
    onSelect({
      kind: match.partyKind,
      id: match.partyId,
      name: match.partyName,
      isActive: true,
    });
  }

  return (
    <Dialog
      open={open}
      onClose={onClose}
      fullWidth
      maxWidth="sm"
      scroll="paper"
      transitionDuration={0}
      aria-labelledby="new-client-title"
    >
      <Box
        component="form"
        noValidate
        onSubmit={(event: FormEvent) => {
          event.preventDefault();
          void save(matches !== null);
        }}
      >
        <DialogTitle id="new-client-title" sx={{ pb: 0 }}>
          New client
        </DialogTitle>
        <DialogContent sx={{ display: 'grid', gap: 1.5 }}>
          <Typography sx={{ fontSize: tokens.size.body, color: 'text.secondary' }}>
            Create a company or an individual client.
          </Typography>
          <ToggleButtonGroup
            exclusive
            fullWidth
            value={kind}
            aria-label="Client type"
            onChange={(_event, value: ClientKind | null) => {
              if (value) {
                edit(setKind)(value);
              }
            }}
            sx={{
              '& .MuiToggleButton-root': { gap: 1, textTransform: 'none', fontWeight: 700 },
              '& .Mui-selected': {
                backgroundColor: tokens.brand.primary,
                color: '#fff',
                '&:hover': { backgroundColor: tokens.brand.primary },
              },
            }}
          >
            <ToggleButton value="company" aria-label="Company">
              <BuildingMark />
              Company
            </ToggleButton>
            <ToggleButton value="individual" aria-label="Individual">
              <PersonMark />
              Individual
            </ToggleButton>
          </ToggleButtonGroup>

          <LabeledTextField
            id="new-client-name"
            label={kind === 'company' ? 'Company name' : "Person's name"}
            value={name}
            onChange={edit(setName)}
            error={errors.name}
            required
            disabled={saving}
          />
          <FormControl required error={Boolean(errors.stage)} disabled={saving}>
            <InputLabel id="new-client-stage-label" shrink>
              Stage
            </InputLabel>
            <Select
              labelId="new-client-stage-label"
              id="new-client-stage"
              label="Stage"
              value={stage}
              displayEmpty
              onChange={(event) => edit(setStage)(event.target.value as '' | PartnerStage)}
            >
              <MenuItem value="">Choose</MenuItem>
              <MenuItem value="potential">Potential</MenuItem>
              <MenuItem value="established">Established</MenuItem>
            </Select>
            <FormHelperText>{errors.stage ?? stageHelper}</FormHelperText>
          </FormControl>
          <LabeledTextField id="new-client-phone" label="Phone" value={phone} onChange={edit(setPhone)} error={errors.phone} disabled={saving} />
          <LabeledTextField id="new-client-email" label="Email" value={email} onChange={edit(setEmail)} error={errors.email} disabled={saving} />

          {kind === 'company' ? (
            <Box sx={{ display: 'grid', gap: 1.5 }}>
              <Typography sx={{ fontSize: tokens.size.body, fontWeight: 700 }}>Representative (optional)</Typography>
              <Typography sx={{ fontSize: tokens.size.body, color: 'text.secondary' }}>
                A representative is saved with this company and is not given a personal Client role.
              </Typography>
              <LabeledTextField
                id="new-client-representative-name"
                label="Representative name"
                value={representativeName}
                onChange={edit(setRepresentativeName)}
                error={errors.representativeName}
                disabled={saving}
              />
              <LabeledTextField
                id="new-client-representative-phone"
                label="Representative phone"
                value={representativePhone}
                onChange={edit(setRepresentativePhone)}
                error={errors.representativePhone}
                disabled={saving}
              />
              <LabeledTextField
                id="new-client-representative-email"
                label="Representative email"
                value={representativeEmail}
                onChange={edit(setRepresentativeEmail)}
                error={errors.representativeEmail}
                disabled={saving}
              />
            </Box>
          ) : (
            <Typography sx={{ fontSize: tokens.size.body, color: 'text.secondary' }}>
              This creates one client contact, not a company.
            </Typography>
          )}

          <Typography sx={{ fontSize: tokens.size.body }}>Client role. Will be assigned. The new record is active.</Typography>

          {matches ? (
            <Box component="ul" aria-label="Similar partners" sx={{ listStyle: 'none', m: 0, p: 0, display: 'grid', gap: 1 }}>
              {matches.map((match) => (
                <Box
                  key={`${match.matchKind}-${match.partyId}-${match.matchedName}`}
                  component="li"
                  sx={{ border: `1px solid ${tokens.surface.line}`, borderRadius: 1, p: 1.25, display: 'grid', gap: 0.5 }}
                >
                  <Typography sx={{ fontSize: tokens.size.body, fontWeight: 700 }}>{match.matchedName}</Typography>
                  <Typography sx={{ fontSize: tokens.size.body, color: 'text.secondary' }}>{matchSummary(match)}</Typography>
                  {match.selectable ? (
                    <Button type="button" variant="outlined" onClick={() => choose(match)} disabled={saving}>
                      {selectLabel(match)}
                    </Button>
                  ) : (
                    <Typography sx={{ fontSize: tokens.size.body }}>{blockedReason(match)}</Typography>
                  )}
                </Box>
              ))}
              {truncated ? (
                <Typography sx={{ fontSize: tokens.size.body, color: 'text.secondary' }}>Showing the first 20 matches.</Typography>
              ) : null}
            </Box>
          ) : null}
          {formError ? (
            <Typography role="alert" sx={{ fontSize: tokens.size.body }}>
              {formError}
            </Typography>
          ) : null}
        </DialogContent>
        <DialogActions sx={{ justifyContent: 'space-between', px: 3, pb: 1 }}>
          <Button type="button" variant="outlined" onClick={onClose} disabled={saving}>
            Cancel
          </Button>
          <Button type="submit" disabled={saving}>
            {saving ? 'Saving' : matches ? 'Create a separate record' : 'Create & select'}
          </Button>
        </DialogActions>
        <Typography sx={{ px: 3, pb: 2, fontSize: tokens.size.body, color: 'text.secondary' }}>
          The form you were filling in will be preserved.
        </Typography>
      </Box>
    </Dialog>
  );
}

function matchSummary(match: QuickClientMatch): string {
  const roles = [match.isClient ? 'Client' : null, match.isSupplier ? 'Supplier' : null].filter(Boolean);
  const role = roles.length > 0 ? roles.join(', ') : 'No client role';
  const status = match.isActive ? 'Active' : 'Inactive';
  const stage = match.stage === 'established' ? 'Established' : 'Potential';
  const contact = [match.phone, match.email].filter(Boolean).join(' · ');
  return [match.context, role, status, stage, contact].filter(Boolean).join(' · ');
}

function selectLabel(match: QuickClientMatch): string {
  if (match.matchKind === 'representative' || match.matchKind === 'company') {
    return `Select company ${match.partyName}`;
  }
  if (match.matchKind === 'individual') {
    return `Select individual ${match.partyName}`;
  }
  return `Select contact ${match.partyName}`;
}

function blockedReason(match: QuickClientMatch): string {
  if (!match.isActive) {
    return 'Inactive. This client cannot be selected for new work.';
  }
  if (!match.isClient) {
    return 'No client role. Creating a separate record does not add Client to this partner.';
  }
  return 'This partner cannot be selected for new work.';
}

function BuildingMark() {
  return (
    <svg aria-hidden="true" width="18" height="18" viewBox="0 0 24 24" fill="currentColor">
      <path d="M3 21V5.5L12 2l9 3.5V21h-6v-6H9v6H3zm2-2h2v-2H5v2zm0-4h2v-2H5v2zm0-4h2V9H5v2zm4 8h2v-2H9v2zm0-4h2v-2H9v2zm0-4h2V9H9v2zm0-4h2V5H9v2zm4 12h2v-2h-2v2zm0-4h2v-2h-2v2zm4 8h2v-2h-2v2zm0-4h2v-2h-2v2zm0-4h2V9h-2v2z" />
    </svg>
  );
}

function PersonMark() {
  return (
    <svg aria-hidden="true" width="18" height="18" viewBox="0 0 24 24" fill="currentColor">
      <path d="M12 12a4 4 0 1 0-4-4 4 4 0 0 0 4 4zm0 2c-4.4 0-8 2.2-8 5v1h16v-1c0-2.8-3.6-5-8-5z" />
    </svg>
  );
}
