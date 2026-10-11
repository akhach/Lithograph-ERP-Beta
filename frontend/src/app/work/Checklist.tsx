import { useLayoutEffect, useRef, useState } from 'react';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Dialog from '@mui/material/Dialog';
import DialogActions from '@mui/material/DialogActions';
import DialogContent from '@mui/material/DialogContent';
import DialogTitle from '@mui/material/DialogTitle';
import Typography from '@mui/material/Typography';
import { avatarColor } from '../people/avatarColors';
import { tokens } from '../../theme/tokens';
import type { DraftAssignee, DraftChecklistItem } from './orderDraft';

/**
 * Progress counts every checkbox row once, including nested rows.
 * Completing a child does not complete its parent, and completing a parent does not complete its children.
 */
export type ChecklistPerson = {
  id: string;
  fullName: string;
  initials: string;
  avatarColor: string;
  active: boolean;
};

const checkboxSx = {
  width: 16,
  height: 16,
  m: 0,
  flex: '0 0 auto',
  accentColor: (theme: { palette: { primary: { main: string } } }) => theme.palette.primary.main,
};

export function Checklist({
  items,
  people,
  readOnly,
  onChange,
}: {
  items: readonly DraftChecklistItem[];
  people: readonly ChecklistPerson[];
  readOnly: boolean;
  onChange: (items: DraftChecklistItem[]) => void;
}) {
  const [expandedKeys, setExpandedKeys] = useState<ReadonlySet<string>>(new Set());
  const [pendingRemoval, setPendingRemoval] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const total = items.length;
  const completed = items.filter((item) => item.completed).length;

  function update(key: string, patch: Partial<DraftChecklistItem>) {
    onChange(items.map((item) => (item.key === key ? { ...item, ...patch } : item)));
  }

  function add(parentKey: string | null) {
    const key = crypto.randomUUID();
    onChange([
      ...items,
      { key, parentKey, text: '', completed: false, notes: '', folderPath: '', fileName: '', assignees: [] },
    ]);
    setExpandedKeys((current) => {
      const next = new Set(current);
      if (parentKey) {
        next.add(parentKey);
      }
      next.add(key);
      return next;
    });
  }

  function requestRemove(key: string) {
    const keys = subtreeKeys(items, key);
    if (keys.size > 1) {
      setPendingRemoval(key);
      return;
    }
    onChange(items.filter((item) => item.key !== key));
  }

  function confirmRemove() {
    if (!pendingRemoval) {
      return;
    }
    const keys = subtreeKeys(items, pendingRemoval);
    onChange(items.filter((item) => !keys.has(item.key)));
    setPendingRemoval(null);
    setExpandedKeys((current) => {
      const next = new Set(current);
      for (const key of keys) {
        next.delete(key);
      }
      return next;
    });
  }

  async function copyPath(path: string) {
    try {
      await navigator.clipboard.writeText(path);
      setNotice('Folder path copied. Explorer was not opened.');
    } catch {
      setNotice('The folder path could not be copied. Explorer was not opened.');
    }
  }

  return (
    <Box component="section" aria-label="Checklist" sx={{ mb: 1, minWidth: 0 }}>
      <Box sx={{ display: 'flex', alignItems: 'center', gap: 1, minWidth: 0, mb: 0.5 }}>
        <Typography component="h2" sx={{ fontSize: tokens.size.body, fontWeight: 700, m: 0 }}>Checklist</Typography>
        <Typography aria-label="Checklist progress" sx={{ fontSize: 12, color: 'text.secondary' }}>{`${completed} of ${total}`}</Typography>
        {readOnly ? null : (
          <TextButton label="Add item" accessibleName="Add checklist item" onClick={() => add(null)} />
        )}
      </Box>
      {total === 0 ? <Typography sx={{ fontSize: tokens.size.body }}>No checklist items.</Typography> : null}
      <ChecklistRows
        items={items}
        people={people}
        parentKey={null}
        depth={0}
        expandedKeys={expandedKeys}
        readOnly={readOnly}
        onToggleExpand={(key) => setExpandedKeys((current) => {
          const next = new Set(current);
          if (next.has(key)) {
            next.delete(key);
          } else {
            next.add(key);
          }
          return next;
        })}
        onComplete={(key, value) => update(key, { completed: value })}
        onEdit={update}
        onAddChild={(key) => add(key)}
        onMove={(key, direction) => onChange(moveSibling(items, key, direction))}
        onRemove={requestRemove}
        onCopy={(path) => void copyPath(path)}
      />
      {notice ? <Typography role="status" sx={{ mt: 0.5, fontSize: 12 }}>{notice}</Typography> : null}
      <Dialog open={pendingRemoval !== null} onClose={() => setPendingRemoval(null)} fullWidth maxWidth="xs">
        <DialogTitle>Remove checklist items</DialogTitle>
        <DialogContent>
          <Typography sx={{ fontSize: tokens.size.body }}>
            Remove this item and every nested item under it from the draft? Nothing is deleted until you save.
          </Typography>
        </DialogContent>
        <DialogActions>
          <Button onClick={() => setPendingRemoval(null)}>Cancel</Button>
          <Button color="error" onClick={confirmRemove}>Remove subtree</Button>
        </DialogActions>
      </Dialog>
    </Box>
  );
}

function ChecklistRows({
  items,
  people,
  parentKey,
  depth,
  expandedKeys,
  readOnly,
  onToggleExpand,
  onComplete,
  onEdit,
  onAddChild,
  onMove,
  onRemove,
  onCopy,
}: {
  items: readonly DraftChecklistItem[];
  people: readonly ChecklistPerson[];
  parentKey: string | null;
  depth: number;
  expandedKeys: ReadonlySet<string>;
  readOnly: boolean;
  onToggleExpand: (key: string) => void;
  onComplete: (key: string, completed: boolean) => void;
  onEdit: (key: string, patch: Partial<DraftChecklistItem>) => void;
  onAddChild: (key: string) => void;
  onMove: (key: string, direction: -1 | 1) => void;
  onRemove: (key: string) => void;
  onCopy: (path: string) => void;
}) {
  const siblings = items.filter((item) => item.parentKey === parentKey);
  return (
    <>
      {siblings.map((item, index) => {
        const expanded = expandedKeys.has(item.key);
        const label = item.text.trim() || 'New item';
        const shown = item.assignees.slice(0, 4);
        return (
          <Box key={item.key} sx={{ pl: depth === 0 ? 0 : 1.5, minWidth: 0, mt: 0.5 }}>
            <Box sx={{ display: 'flex', alignItems: 'center', gap: 0.5, minWidth: 0 }}>
              <Box
                component="input"
                type="checkbox"
                aria-label={`Completed: ${label}`}
                checked={item.completed}
                disabled={readOnly}
                onChange={(event) => onComplete(item.key, event.target.checked)}
                onClick={(event) => event.stopPropagation()}
                sx={checkboxSx}
              />
              <Box
                component="button"
                type="button"
                aria-expanded={expanded}
                aria-label={`Details for ${label}`}
                onClick={() => onToggleExpand(item.key)}
                sx={{
                  flex: '1 1 auto',
                  minWidth: 0,
                  display: 'flex',
                  alignItems: 'center',
                  gap: 0.5,
                  minHeight: 28,
                  px: 0.5,
                  textAlign: 'left',
                  font: 'inherit',
                  fontSize: tokens.size.body,
                  border: 0,
                  bgcolor: 'transparent',
                  color: 'text.primary',
                  cursor: 'pointer',
                  '&:focus-visible': { outline: '2px solid', outlineColor: 'primary.main', outlineOffset: 2 },
                }}
              >
                <Box component="span" aria-hidden="true" sx={{ flex: '0 0 auto', fontSize: 12 }}>{expanded ? '▾' : '▸'}</Box>
                <Box component="span" sx={{ flex: '1 1 auto', minWidth: 0, overflowWrap: 'anywhere' }}>{label}</Box>
                <Box component="span" sx={{ display: 'inline-flex', gap: 0.25, flex: '0 0 auto' }}>
                  {shown.map((assignee) => (
                    <SmallAvatar
                      key={assignee.employeeId}
                      initials={assignee.initials}
                      color={assignee.avatarColor}
                      label={assignee.isActive ? assignee.fullName : `${assignee.fullName} (inactive)`}
                    />
                  ))}
                  {item.assignees.length > shown.length ? (
                    <Box component="span" sx={{ fontSize: 11, color: 'text.secondary' }}>{`+${item.assignees.length - shown.length}`}</Box>
                  ) : null}
                </Box>
              </Box>
              {readOnly ? null : (
                <>
                  <TextButton label="Up" accessibleName={`Move ${label} earlier`} disabled={index === 0} onClick={() => onMove(item.key, -1)} />
                  <TextButton label="Down" accessibleName={`Move ${label} later`} disabled={index === siblings.length - 1} onClick={() => onMove(item.key, 1)} />
                </>
              )}
            </Box>
            {expanded ? (
              <Box sx={{ pl: 3, pt: 0.5, minWidth: 0, display: 'flex', flexDirection: 'column', gap: 0.5 }}>
                {readOnly ? (
                  <Typography sx={{ fontSize: tokens.size.body, overflowWrap: 'anywhere', whiteSpace: 'pre-wrap' }}>{item.text}</Typography>
                ) : (
                  <Field label={`Item text for ${label}`} value={item.text} onChange={(text) => onEdit(item.key, { text })} />
                )}
                <Typography sx={{ fontSize: 12, color: 'text.secondary' }}>Notes</Typography>
                {readOnly ? (
                  <Typography sx={{ fontSize: tokens.size.body, overflowWrap: 'anywhere', whiteSpace: 'pre-wrap' }}>{item.notes || 'No notes.'}</Typography>
                ) : (
                  <NotesField label={`Notes for ${label}`} value={item.notes} onChange={(notes) => onEdit(item.key, { notes })} />
                )}
                <Typography sx={{ fontSize: 12, color: 'text.secondary' }}>Assignments</Typography>
                {readOnly ? (
                  <Typography sx={{ fontSize: tokens.size.body }}>
                    {item.assignees.length === 0
                      ? 'No assignments.'
                      : item.assignees.map((assignee) => (assignee.isActive ? assignee.fullName : `${assignee.fullName} (inactive)`)).join(', ')}
                  </Typography>
                ) : (
                  <Box component="fieldset" aria-label={`Assignments for ${label}`} sx={{ border: 0, p: 0, m: 0, display: 'flex', flexWrap: 'wrap', gap: 0.75 }}>
                    {assignmentChoices(people, item.assignees).map((person) => {
                      const checked = item.assignees.some((assignee) => assignee.employeeId === person.id);
                      const name = person.active ? person.fullName : `${person.fullName} (inactive)`;
                      return (
                        <Box key={person.id} component="label" sx={{ display: 'flex', alignItems: 'center', gap: 0.5, fontSize: tokens.size.body }}>
                          <Box
                            component="input"
                            type="checkbox"
                            checked={checked}
                            onChange={() => onEdit(item.key, { assignees: nextAssignees(item.assignees, person, checked) })}
                            sx={checkboxSx}
                          />
                          {name}
                        </Box>
                      );
                    })}
                  </Box>
                )}
                <Typography sx={{ fontSize: 12, color: 'text.secondary' }}>Folder path</Typography>
                {readOnly ? (
                  <Typography sx={{ fontSize: tokens.size.body, overflowWrap: 'anywhere' }}>{item.folderPath || 'No folder path.'}</Typography>
                ) : (
                  <Field label={`Folder path for ${label}`} value={item.folderPath} onChange={(folderPath) => onEdit(item.key, { folderPath })} />
                )}
                <TextButton
                  label="Copy folder path"
                  accessibleName={`Copy folder path for ${label}`}
                  disabled={item.folderPath.trim().length === 0}
                  onClick={() => onCopy(item.folderPath.trim())}
                />
                <Typography sx={{ fontSize: 12, color: 'text.secondary' }}>File name</Typography>
                {readOnly ? (
                  <Typography sx={{ fontSize: tokens.size.body, overflowWrap: 'anywhere' }}>{item.fileName || 'No file name.'}</Typography>
                ) : (
                  <Field label={`File name for ${label}`} value={item.fileName} onChange={(fileName) => onEdit(item.key, { fileName })} />
                )}
                {readOnly ? null : (
                  <Box sx={{ display: 'flex', gap: 0.5, flexWrap: 'wrap' }}>
                    <TextButton label="Add sub-item" accessibleName={`Add sub-item under ${label}`} onClick={() => onAddChild(item.key)} />
                    <TextButton label="Remove" accessibleName={`Remove ${label}`} onClick={() => onRemove(item.key)} />
                  </Box>
                )}
              </Box>
            ) : null}
            {expanded ? (
              <ChecklistRows
                items={items}
                people={people}
                parentKey={item.key}
                depth={depth + 1}
                expandedKeys={expandedKeys}
                readOnly={readOnly}
                onToggleExpand={onToggleExpand}
                onComplete={onComplete}
                onEdit={onEdit}
                onAddChild={onAddChild}
                onMove={onMove}
                onRemove={onRemove}
                onCopy={onCopy}
              />
            ) : null}
          </Box>
        );
      })}
    </>
  );
}

function assignmentChoices(people: readonly ChecklistPerson[], assignees: readonly DraftAssignee[]): ChecklistPerson[] {
  const chosen = new Map<string, ChecklistPerson>();
  for (const person of people) {
    if (person.active || assignees.some((assignee) => assignee.employeeId === person.id)) {
      chosen.set(person.id, person);
    }
  }
  for (const assignee of assignees) {
    if (!chosen.has(assignee.employeeId)) {
      chosen.set(assignee.employeeId, {
        id: assignee.employeeId,
        fullName: assignee.fullName,
        initials: assignee.initials,
        avatarColor: assignee.avatarColor,
        active: assignee.isActive,
      });
    }
  }
  return [...chosen.values()].sort((left, right) => left.fullName.localeCompare(right.fullName));
}

function nextAssignees(current: readonly DraftAssignee[], person: ChecklistPerson, checked: boolean): DraftAssignee[] {
  if (checked) {
    return current.filter((assignee) => assignee.employeeId !== person.id);
  }
  if (!person.active) {
    return [...current];
  }
  return [
    ...current,
    {
      employeeId: person.id,
      fullName: person.fullName,
      initials: person.initials,
      avatarColor: person.avatarColor,
      isActive: true,
    },
  ];
}

function subtreeKeys(items: readonly DraftChecklistItem[], key: string): Set<string> {
  const keys = new Set<string>([key]);
  let grew = true;
  while (grew) {
    grew = false;
    for (const item of items) {
      if (item.parentKey && keys.has(item.parentKey) && !keys.has(item.key)) {
        keys.add(item.key);
        grew = true;
      }
    }
  }
  return keys;
}

function moveSibling(items: readonly DraftChecklistItem[], key: string, direction: -1 | 1): DraftChecklistItem[] {
  const item = items.find((candidate) => candidate.key === key);
  if (!item) {
    return [...items];
  }
  const siblings = items.filter((candidate) => candidate.parentKey === item.parentKey);
  const index = siblings.findIndex((candidate) => candidate.key === key);
  const swapped = siblings[index + direction];
  if (!swapped) {
    return [...items];
  }
  const next = [...items];
  const from = next.findIndex((candidate) => candidate.key === key);
  const to = next.findIndex((candidate) => candidate.key === swapped.key);
  next[from] = swapped;
  next[to] = item;
  return next;
}

function SmallAvatar({ initials, color, label }: { initials: string; color: string; label: string }) {
  return (
    <Box
      component="span"
      role="img"
      aria-label={label}
      sx={{
        width: 18,
        height: 18,
        minWidth: 18,
        borderRadius: '50%',
        display: 'inline-flex',
        alignItems: 'center',
        justifyContent: 'center',
        color: tokens.surface.paper,
        fontSize: 8,
        fontWeight: 700,
        lineHeight: 1,
      }}
      style={{ backgroundColor: avatarColor(color) }}
    >
      {initials.replace(/\s+/g, '').slice(0, 2).toUpperCase()}
    </Box>
  );
}

function NotesField({ label, value, onChange }: { label: string; value: string; onChange: (value: string) => void }) {
  const ref = useRef<HTMLTextAreaElement>(null);
  useLayoutEffect(() => {
    const node = ref.current;
    if (!node) {
      return;
    }
    node.style.height = '0px';
    node.style.height = `${node.scrollHeight}px`;
  }, [value]);

  return (
    <Box
      component="textarea"
      ref={ref}
      aria-label={label}
      value={value}
      rows={2}
      onChange={(event) => onChange(event.target.value)}
      style={{ resize: 'none', overflow: 'hidden' }}
      sx={fieldSx}
    />
  );
}

function Field({ label, value, onChange }: { label: string; value: string; onChange: (value: string) => void }) {
  return (
    <Box
      component="input"
      aria-label={label}
      value={value}
      onChange={(event) => onChange(event.target.value)}
      sx={fieldSx}
    />
  );
}

function TextButton({
  label,
  accessibleName,
  onClick,
  disabled = false,
}: {
  label: string;
  accessibleName: string;
  onClick: () => void;
  disabled?: boolean;
}) {
  return (
    <Box
      component="button"
      type="button"
      aria-label={accessibleName}
      disabled={disabled}
      onClick={onClick}
      sx={{
        flex: '0 0 auto',
        minHeight: 28,
        px: 0.75,
        font: 'inherit',
        fontSize: 12,
        border: 1,
        borderColor: 'divider',
        borderRadius: 1,
        bgcolor: 'background.paper',
        color: 'text.primary',
        cursor: disabled ? 'default' : 'pointer',
        '&:focus-visible': { outline: '2px solid', outlineColor: 'primary.main', outlineOffset: 2 },
      }}
    >
      {label}
    </Box>
  );
}

const fieldSx = {
  boxSizing: 'border-box',
  width: '100%',
  maxWidth: '100%',
  minHeight: 28,
  font: 'inherit',
  fontSize: tokens.size.body,
  px: 0.75,
  border: 1,
  borderColor: 'divider',
  borderRadius: 1,
  bgcolor: 'background.paper',
  color: 'text.primary',
} as const;
