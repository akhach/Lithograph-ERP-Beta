import { useState } from 'react';
import Box from '@mui/material/Box';
import Typography from '@mui/material/Typography';
import { tokens } from '../../theme/tokens';
import type { DraftFolder } from './orderDraft';

const maxFolders = 20;

export function FolderLinks({
  folders,
  readOnly,
  onChange,
}: {
  folders: readonly DraftFolder[];
  readOnly: boolean;
  onChange: (folders: DraftFolder[]) => void;
}) {
  const [expandedKey, setExpandedKey] = useState<string | null>(null);
  const [adding, setAdding] = useState(false);
  const [label, setLabel] = useState('');
  const [folderPath, setFolderPath] = useState('');
  const [fileName, setFileName] = useState('');
  const [notice, setNotice] = useState<string | null>(null);
  const [addError, setAddError] = useState<string | null>(null);

  async function copyPath(path: string) {
    try {
      await navigator.clipboard.writeText(path);
      setNotice('Folder path copied. Explorer was not opened.');
    } catch {
      setNotice('The folder path could not be copied. Explorer was not opened.');
    }
  }

  function addFolder() {
    const nextLabel = label.trim();
    const nextPath = folderPath.trim();
    if (!nextLabel || !nextPath) {
      setAddError('Enter a folder label and a folder path.');
      return;
    }
    if (folders.length >= maxFolders) {
      setAddError('There can be at most 20 folder links.');
      return;
    }
    onChange([...folders, { key: crypto.randomUUID(), label: nextLabel, folderPath: nextPath, fileName: fileName.trim() }]);
    setLabel('');
    setFolderPath('');
    setFileName('');
    setAddError(null);
    setAdding(false);
  }

  function update(key: string, patch: Partial<DraftFolder>) {
    onChange(folders.map((folder) => (folder.key === key ? { ...folder, ...patch } : folder)));
  }

  function move(index: number, direction: -1 | 1) {
    const next = folders.slice();
    const target = index + direction;
    const current = next[index];
    const swapped = next[target];
    if (!current || !swapped) {
      return;
    }
    next[index] = swapped;
    next[target] = current;
    onChange(next);
  }

  return (
    <Box sx={{ display: 'flex', flexDirection: 'column', gap: 0.75, minWidth: 0 }}>
      <Typography component="h2" sx={{ fontSize: tokens.size.body, fontWeight: 700, m: 0 }}>Folder links</Typography>
      {folders.length === 0 ? <Typography sx={{ fontSize: tokens.size.body }}>No folder links.</Typography> : null}
      {folders.map((folder, index) => {
        const expanded = expandedKey === folder.key;
        return (
          <Box key={folder.key} sx={{ minWidth: 0, border: 1, borderColor: 'divider', borderRadius: 1, px: 0.75, py: 0.5 }}>
            <Box sx={{ display: 'flex', alignItems: 'center', gap: 0.75, minWidth: 0 }}>
              <Box component="span" sx={{ fontSize: tokens.size.body, fontWeight: 700, flex: '0 0 auto', maxWidth: '30%', overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }} title={folder.label}>
                {folder.label}
              </Box>
              <Box
                component="span"
                title={folder.folderPath}
                sx={{ fontSize: tokens.size.body, flex: '1 1 auto', minWidth: 0, overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}
              >
                {folder.folderPath}
              </Box>
              {folder.fileName ? (
                <Box component="span" title={folder.fileName} sx={{ fontSize: 12, color: 'text.secondary', flex: '0 1 120px', minWidth: 0, overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}>
                  {folder.fileName}
                </Box>
              ) : null}
              <TextButton label="Copy" accessibleName={`Copy folder path for ${folder.label || 'folder'}`} onClick={() => void copyPath(folder.folderPath)} />
              {readOnly ? null : (
                <TextButton
                  label={expanded ? 'Close' : 'Edit'}
                  accessibleName={expanded ? `Close ${folder.label || 'folder'}` : `Edit ${folder.label || 'folder'}`}
                  pressed={expanded}
                  onClick={() => setExpandedKey(expanded ? null : folder.key)}
                />
              )}
            </Box>
            {expanded && !readOnly ? (
              <Box
                sx={{ display: 'flex', flexDirection: 'column', gap: 0.5, mt: 0.75 }}
                onKeyDown={(event) => {
                  if (event.key !== 'Escape') {
                    return;
                  }
                  event.stopPropagation();
                  setExpandedKey(null);
                }}
              >
                <Field label={`Label for ${folder.label || 'folder'}`} value={folder.label} onChange={(value) => update(folder.key, { label: value })} />
                <Field label={`Folder path for ${folder.label || 'folder'}`} value={folder.folderPath} onChange={(value) => update(folder.key, { folderPath: value })} />
                <Field label={`File name for ${folder.label || 'folder'}`} value={folder.fileName} onChange={(value) => update(folder.key, { fileName: value })} />
                <Box sx={{ display: 'flex', flexWrap: 'wrap', gap: 0.5 }}>
                  <TextButton disabled={index === 0} label="Up" accessibleName={`Move ${folder.label || 'folder'} up`} onClick={() => move(index, -1)} />
                  <TextButton disabled={index === folders.length - 1} label="Down" accessibleName={`Move ${folder.label || 'folder'} down`} onClick={() => move(index, 1)} />
                  <TextButton label="Remove" accessibleName={`Remove ${folder.label || 'folder'}`} onClick={() => onChange(folders.filter((item) => item.key !== folder.key))} />
                </Box>
              </Box>
            ) : null}
          </Box>
        );
      })}
      {notice ? <Typography role="status" sx={{ fontSize: tokens.size.body }}>{notice}</Typography> : null}
      {readOnly ? null : (
        <Box sx={{ display: 'flex', flexDirection: 'column', gap: 0.5 }}>
          <TextButton label="Add" accessibleName="Add folder link" disabled={folders.length >= maxFolders} pressed={adding} onClick={() => setAdding((value) => !value)} />
          {adding ? (
            <>
              <Field label="New folder label" value={label} onChange={setLabel} />
              <Field label="New folder path" value={folderPath} onChange={setFolderPath} />
              <Field label="New file name" value={fileName} onChange={setFileName} />
              {addError ? <Typography role="alert" sx={{ fontSize: tokens.size.body }}>{addError}</Typography> : null}
              <TextButton label="Add link" accessibleName="Save new folder link" onClick={addFolder} />
            </>
          ) : null}
        </Box>
      )}
    </Box>
  );
}

function Field({ label, value, onChange }: { label: string; value: string; onChange: (value: string) => void }) {
  return (
    <Box sx={{ display: 'flex', flexDirection: 'column', gap: 0.25, minWidth: 0 }}>
      <Box component="label" sx={{ fontSize: 12, color: 'text.secondary' }}>
        {label}
        <Box
          component="input"
          aria-label={label}
          value={value}
          onChange={(event) => onChange(event.target.value)}
          sx={{
            display: 'block',
            width: '100%',
            boxSizing: 'border-box',
            mt: 0.25,
            minHeight: tokens.size.control,
            font: 'inherit',
            fontSize: tokens.size.body,
            px: 0.75,
            border: 1,
            borderColor: 'divider',
            borderRadius: 1,
            bgcolor: 'background.paper',
            color: 'text.primary',
          }}
        />
      </Box>
    </Box>
  );
}

function TextButton({
  label,
  accessibleName,
  onClick,
  disabled = false,
  pressed = false,
}: {
  label: string;
  accessibleName: string;
  onClick: () => void;
  disabled?: boolean;
  pressed?: boolean;
}) {
  return (
    <Box
      component="button"
      type="button"
      aria-label={accessibleName}
      aria-pressed={pressed ? true : undefined}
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
