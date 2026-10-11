import { useEffect, useId, useRef, useState } from 'react';
import Box from '@mui/material/Box';
import { InitialsAvatar } from '../../shared/avatar/InitialsAvatar';
import { tokens } from '../../theme/tokens';
import { avatarColor } from '../people/avatarColors';
import type { OrderDraft } from './orderDraft';

export type TeamPerson = {
  id: string;
  fullName: string;
  initials: string;
  avatarColor: string;
  inactive?: boolean;
};

const roles = [
  { id: 'owner', label: 'Owner', multiple: false },
  { id: 'participant', label: 'Participants', multiple: true },
  { id: 'assignee', label: 'Assignee', multiple: false },
  { id: 'observer', label: 'Observers', multiple: true },
] as const;

export function TeamGrid({
  draft,
  people,
  readOnly,
  onChange,
}: {
  draft: OrderDraft;
  people: readonly TeamPerson[];
  readOnly: boolean;
  onChange: (next: OrderDraft) => void;
}) {
  const [openRole, setOpenRole] = useState<string | null>(null);
  return (
    <Box sx={{ display: 'grid', gridTemplateColumns: 'minmax(0, 1fr) minmax(0, 1fr)', gap: 1 }}>
      {roles.map((role) => (
        <RoleCell
          key={role.id}
          role={role}
          draft={draft}
          people={people}
          readOnly={readOnly}
          open={openRole === role.id}
          onOpenChange={(next) => setOpenRole(next ? role.id : null)}
          onChange={onChange}
        />
      ))}
    </Box>
  );
}

function RoleCell({
  role,
  draft,
  people,
  readOnly,
  open,
  onOpenChange,
  onChange,
}: {
  role: (typeof roles)[number];
  draft: OrderDraft;
  people: readonly TeamPerson[];
  readOnly: boolean;
  open: boolean;
  onOpenChange: (open: boolean) => void;
  onChange: (next: OrderDraft) => void;
}) {
  const cellRef = useRef<HTMLDivElement>(null);
  const panelRef = useRef<HTMLDivElement>(null);
  const onOpenChangeRef = useRef(onOpenChange);
  const panelId = useId();
  const selected = selectedIds(draft, role.id);
  const shown = people.filter((person) => selected.includes(person.id));
  const choices = people.filter((person) => !person.inactive || selected.includes(person.id));

  useEffect(() => {
    onOpenChangeRef.current = onOpenChange;
  }, [onOpenChange]);

  useEffect(() => {
    if (!open) {
      return undefined;
    }
    panelRef.current?.querySelector<HTMLElement>('[role="listbox"], input')?.focus();
    const onPointer = (event: PointerEvent) => {
      if (!cellRef.current?.contains(event.target as Node)) {
        onOpenChangeRef.current(false);
      }
    };
    const onKey = (event: KeyboardEvent) => {
      if (event.key !== 'Escape') {
        return;
      }
      event.stopPropagation();
      onOpenChangeRef.current(false);
    };
    document.addEventListener('pointerdown', onPointer);
    document.addEventListener('keydown', onKey);
    return () => {
      document.removeEventListener('pointerdown', onPointer);
      document.removeEventListener('keydown', onKey);
    };
  }, [open]);

  return (
    <Box ref={cellRef} sx={{ position: 'relative', minWidth: 0 }}>
      {readOnly ? (
        <Box>
          <Box component="div" sx={labelSx}>{role.label}</Box>
          <AvatarRow people={shown} />
        </Box>
      ) : (
        <Box
          component="button"
          type="button"
          aria-expanded={open}
          aria-haspopup="dialog"
          aria-controls={open ? panelId : undefined}
          aria-label={shown.length === 0 ? `Add ${role.label.toLowerCase()}` : `Edit ${role.label.toLowerCase()}`}
          onClick={() => onOpenChange(!open)}
          sx={{
            display: 'flex',
            flexDirection: 'column',
            alignItems: 'flex-start',
            gap: 0.25,
            p: 0,
            border: 0,
            bgcolor: 'transparent',
            color: 'text.primary',
            font: 'inherit',
            cursor: 'pointer',
            textAlign: 'left',
            '&:focus-visible': { outline: '2px solid', outlineColor: 'primary.main', outlineOffset: 2 },
          }}
        >
          <Box component="span" sx={labelSx}>{role.label}</Box>
          {shown.length === 0 ? <AddMark /> : <AvatarRow people={shown} />}
        </Box>
      )}
      {open ? (
        <Box
          ref={panelRef}
          id={panelId}
          role="dialog"
          aria-label={role.label}
          sx={{
            position: 'absolute',
            zIndex: 3,
            top: '100%',
            left: 0,
            mt: 0.5,
            width: '100%',
            maxWidth: '100%',
            p: 0.75,
            border: 1,
            borderColor: 'divider',
            borderRadius: 1,
            bgcolor: 'background.paper',
            boxShadow: 3,
          }}
        >
          {role.multiple ? (
            <ChoiceChecks
              label={role.label}
              choices={choices}
              selected={selected}
              onChange={(ids) => onChange(withIds(draft, role.id, ids))}
            />
          ) : (
            <ChoiceList
              label={role.label}
              choices={choices}
              selected={selected[0] ?? ''}
              onChange={(id) => {
                onChange(withIds(draft, role.id, id ? [id] : []));
                onOpenChange(false);
              }}
            />
          )}
        </Box>
      ) : null}
    </Box>
  );
}

function AvatarRow({ people }: { people: readonly TeamPerson[] }) {
  if (people.length === 0) {
    return null;
  }
  return (
    <Box sx={{ display: 'flex', flexWrap: 'wrap', gap: 0.5, minHeight: tokens.size.avatar }}>
      {people.map((person) => (
        <Box key={person.id} component="span" title={person.fullName} sx={{ display: 'inline-flex' }}>
          <InitialsAvatar initials={person.initials} color={avatarColor(person.avatarColor)} label={person.fullName} />
        </Box>
      ))}
    </Box>
  );
}

function AddMark() {
  return (
    <Box
      component="span"
      aria-hidden
      sx={{
        width: tokens.size.avatar,
        height: tokens.size.avatar,
        borderRadius: '50%',
        border: 1,
        borderColor: 'divider',
        display: 'inline-flex',
        alignItems: 'center',
        justifyContent: 'center',
        fontSize: 18,
        lineHeight: 1,
        color: 'text.secondary',
      }}
    >
      +
    </Box>
  );
}

function ChoiceList({
  label,
  choices,
  selected,
  onChange,
}: {
  label: string;
  choices: readonly TeamPerson[];
  selected: string;
  onChange: (id: string) => void;
}) {
  const options = [{ id: '', name: 'Unassigned' }, ...choices.map((person) => ({ id: person.id, name: personLabel(person) }))];
  const [cursor, setCursor] = useState(Math.max(0, options.findIndex((option) => option.id === selected)));
  return (
    <Box
      role="listbox"
      aria-label={label}
      aria-activedescendant={options[cursor] ? `team-option-${label}-${options[cursor].id || 'none'}` : undefined}
      tabIndex={0}
      onKeyDown={(event) => {
        if (event.key === 'ArrowDown') {
          event.preventDefault();
          setCursor((value) => Math.min(options.length - 1, value + 1));
        } else if (event.key === 'ArrowUp') {
          event.preventDefault();
          setCursor((value) => Math.max(0, value - 1));
        } else if (event.key === 'Enter' || event.key === ' ') {
          event.preventDefault();
          const option = options[cursor];
          if (option) {
            onChange(option.id);
          }
        }
      }}
      sx={{ display: 'flex', flexDirection: 'column', maxHeight: 220, overflowY: 'auto' }}
    >
      {options.map((option, index) => (
        <Box
          key={option.id || 'none'}
          id={`team-option-${label}-${option.id || 'none'}`}
          role="option"
          aria-selected={option.id === selected}
          onMouseEnter={() => setCursor(index)}
          onClick={() => onChange(option.id)}
          sx={{
            px: 0.75,
            py: 0.5,
            fontSize: tokens.size.body,
            borderRadius: 0.5,
            bgcolor: index === cursor ? 'action.hover' : 'transparent',
            fontWeight: option.id === selected ? 700 : 400,
            cursor: 'pointer',
            overflowWrap: 'anywhere',
          }}
        >
          {option.name}
        </Box>
      ))}
    </Box>
  );
}

function ChoiceChecks({
  label,
  choices,
  selected,
  onChange,
}: {
  label: string;
  choices: readonly TeamPerson[];
  selected: readonly string[];
  onChange: (ids: string[]) => void;
}) {
  return (
    <Box component="fieldset" sx={{ border: 0, m: 0, p: 0, minWidth: 0 }}>
      <Box component="legend" sx={{ fontSize: 12, px: 0.25, mb: 0.5 }}>{label}</Box>
      {choices.length === 0 ? (
        <Box sx={{ fontSize: tokens.size.body }}>No active employees.</Box>
      ) : choices.map((person) => {
        const checked = selected.includes(person.id);
        return (
          <Box key={person.id} component="label" sx={{ display: 'flex', alignItems: 'center', gap: 0.75, fontSize: tokens.size.body, py: 0.25 }}>
            <Box
              component="input"
              type="checkbox"
              checked={checked}
              onChange={() => onChange(checked ? selected.filter((id) => id !== person.id) : [...selected, person.id])}
            />
            {personLabel(person)}
          </Box>
        );
      })}
    </Box>
  );
}

function personLabel(person: TeamPerson) {
  return person.inactive ? `${person.fullName} (inactive)` : person.fullName;
}

function selectedIds(draft: OrderDraft, role: (typeof roles)[number]['id']): string[] {
  if (role === 'owner') {
    return draft.ownerId ? [draft.ownerId] : [];
  }
  if (role === 'assignee') {
    return draft.assigneeId ? [draft.assigneeId] : [];
  }
  if (role === 'participant') {
    return draft.participantIds;
  }
  return draft.observerIds;
}

function withIds(draft: OrderDraft, role: (typeof roles)[number]['id'], ids: string[]): OrderDraft {
  if (role === 'owner') {
    return { ...draft, ownerId: ids[0] ?? '' };
  }
  if (role === 'assignee') {
    return { ...draft, assigneeId: ids[0] ?? '' };
  }
  if (role === 'participant') {
    return { ...draft, participantIds: ids };
  }
  return { ...draft, observerIds: ids };
}

const labelSx = {
  fontSize: 12,
  fontWeight: 700,
  lineHeight: 1.2,
} as const;
