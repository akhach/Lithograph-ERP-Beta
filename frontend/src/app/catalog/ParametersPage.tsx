import { useEffect, useState } from 'react';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Typography from '@mui/material/Typography';
import { failureMessage, fieldError, type CurrentUser } from '../api/client';
import { tokens } from '../../theme/tokens';
import {
  catalogClient,
  manageParametersPermission,
  newFieldVersionMessage,
  viewParametersPermission,
  type CatalogClient,
  type CategoryKind,
  type FieldDraft,
  type FieldType,
  type FieldVersion,
  type ParameterCategory,
  type ParameterField,
  type StoredFieldValue,
} from './catalogClient';

type ParametersPageProps = {
  user: CurrentUser;
  client?: CatalogClient;
};

const fieldTypes: { value: FieldType; label: string }[] = [
  { value: 'text', label: 'Text' },
  { value: 'number', label: 'Number' },
  { value: 'choice', label: 'Choice' },
  { value: 'dimensions', label: 'Dimensions' },
  { value: 'yes_no', label: 'Yes/no' },
];

const emptyDraft = (): FieldDraft => ({
  label: '',
  fieldType: '',
  unit: '',
  isRequired: false,
  newVersion: false,
  defaultText: '',
  defaultNumber: '',
  defaultBoolean: null,
  defaultWidth: '',
  defaultHeight: '',
  choices: [{ id: null, label: '', isDefault: false }],
});

export function ParametersPage({ user, client = catalogClient }: ParametersPageProps) {
  const canView = user.permissions.includes(viewParametersPermission) || user.permissions.includes(manageParametersPermission);
  const canManage = user.permissions.includes(manageParametersPermission);
  const [categories, setCategories] = useState<ParameterCategory[] | null>(null);
  const [kind, setKind] = useState<CategoryKind>('material');
  const [name, setName] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  useEffect(() => {
    if (!canView) {
      return undefined;
    }
    let cancelled = false;
    void client.listCategories().then(
      (rows) => {
        if (!cancelled) {
          setCategories(rows);
          setError(null);
        }
      },
      (caught: unknown) => {
        if (!cancelled) {
          setError(catalogFailure(caught));
        }
      },
    );
    return () => {
      cancelled = true;
    };
  }, [canView, client]);

  if (!canView) {
    return <Typography sx={{ mt: 2, fontSize: tokens.size.body }}>You do not have permission to view parameters.</Typography>;
  }

  const visible = (categories ?? []).filter((category) => category.kind === kind);
  const active = visible.filter((category) => category.archivedAt === null).sort((left, right) => left.sortOrder - right.sortOrder);
  const archived = visible.filter((category) => category.archivedAt !== null);

  async function run(action: () => Promise<ParameterCategory[]>) {
    if (busy) {
      return;
    }
    setBusy(true);
    setError(null);
    try {
      setCategories(await action());
    } catch (caught) {
      setError(catalogFailure(caught));
      throw caught;
    } finally {
      setBusy(false);
    }
  }

  return (
    <Box sx={{ mt: 2, maxWidth: 720 }}>
      <Typography component="h2" sx={{ fontSize: 16, fontWeight: 700 }}>Parameters</Typography>
      <Typography sx={{ mt: 0.5, fontSize: tokens.size.body }}>
        Categories describe materials and services. No categories are installed with the application.
      </Typography>
      {error ? <Typography role="alert" sx={{ mt: 1, fontSize: tokens.size.body }}>{error}</Typography> : null}
      <Box sx={{ display: 'flex', gap: 1, mt: 1 }}>
        <Button variant={kind === 'material' ? 'contained' : 'outlined'} aria-pressed={kind === 'material'} onClick={() => setKind('material')}>Material</Button>
        <Button variant={kind === 'service' ? 'contained' : 'outlined'} aria-pressed={kind === 'service'} onClick={() => setKind('service')}>Service</Button>
      </Box>
      {canManage ? (
        <Box sx={{ display: 'flex', flexWrap: 'wrap', gap: 1, alignItems: 'end', mt: 1 }}>
          <Box sx={{ display: 'flex', flexDirection: 'column', gap: 0.25, flex: '1 1 200px' }}>
            <Box component="label" htmlFor="new-category" sx={{ fontSize: 12 }}>New category</Box>
            <Box
              component="input"
              id="new-category"
              aria-label="New category"
              value={name}
              onChange={(event) => setName(event.target.value)}
              sx={fieldSx}
            />
          </Box>
          <Button
            variant="contained"
            disabled={busy}
            onClick={() => {
              const next = name;
              settle(run(async () => {
                const saved = await client.createCategory(next, kind);
                setName('');
                return saved;
              }));
            }}
          >
            Create category
          </Button>
        </Box>
      ) : (
        <Typography sx={{ mt: 1, fontSize: tokens.size.body }}>You can view categories and fields. You cannot change them.</Typography>
      )}
      {categories === null ? (
        <Typography sx={{ mt: 2, fontSize: tokens.size.body }}>Loading parameters</Typography>
      ) : visible.length === 0 ? (
        <Typography sx={{ mt: 2, fontSize: tokens.size.body }}>No categories yet.</Typography>
      ) : (
        <Box component="ul" aria-label="Parameter categories" sx={{ listStyle: 'none', m: 0, mt: 2, p: 0, display: 'grid', gap: 1.5 }}>
          {active.map((category, index) => (
            <CategoryCard
              key={`${category.id}:${category.version}:${category.name}`}
              category={category}
              canManage={canManage}
              busy={busy}
              first={index === 0}
              last={index === active.length - 1}
              onRename={(next) => settle(run(() => client.renameCategory(category, next)))}
              onRemove={() => settle(run(() => client.removeCategory(category)))}
              onMove={(direction) => {
                const next = active.slice();
                const swap = index + direction;
                const current = next[index];
                next[index] = next[swap];
                next[swap] = current;
                return settle(run(() => client.reorderCategories(kind, next)));
              }}
              onAddField={(draft) => run(() => client.addField(category, draft))}
              onUpdateField={(fieldId, draft) => run(() => client.updateField(category, fieldId, draft))}
              onRemoveField={(fieldId) => settle(run(() => client.removeField(category, fieldId)))}
              onMoveField={(fieldId, direction) => {
                const fields = activeFields(category);
                const fieldIndex = fields.findIndex((field) => field.id === fieldId);
                const next = fields.slice();
                const swap = fieldIndex + direction;
                const current = next[fieldIndex];
                next[fieldIndex] = next[swap];
                next[swap] = current;
                settle(run(() => client.reorderFields(category, next.map((field) => field.id))));
              }}
            />
          ))}
          {archived.map((category) => (
            <ArchivedCategory key={category.id} category={category} />
          ))}
        </Box>
      )}
    </Box>
  );
}

function CategoryCard({
  category,
  canManage,
  busy,
  first,
  last,
  onRename,
  onRemove,
  onMove,
  onAddField,
  onUpdateField,
  onRemoveField,
  onMoveField,
}: {
  category: ParameterCategory;
  canManage: boolean;
  busy: boolean;
  first: boolean;
  last: boolean;
  onRename: (name: string) => void;
  onRemove: () => void;
  onMove: (direction: -1 | 1) => void;
  onAddField: (draft: FieldDraft) => Promise<void>;
  onUpdateField: (fieldId: string, draft: FieldDraft) => Promise<void>;
  onRemoveField: (fieldId: string) => void;
  onMoveField: (fieldId: string, direction: -1 | 1) => void;
}) {
  const [name, setName] = useState(category.name);
  const fields = activeFields(category);
  const retired = category.fields.filter((field) => field.archivedAt !== null);

  return (
    <Box component="li" sx={{ border: 1, borderColor: 'divider', borderRadius: 1, p: 1.5, bgcolor: 'background.paper' }}>
      <Box sx={{ display: 'flex', flexWrap: 'wrap', gap: 1, alignItems: 'center' }}>
        <Box
          component="input"
          aria-label={`Name for ${category.name}`}
          value={name}
          disabled={!canManage}
          onChange={(event) => setName(event.target.value)}
          sx={{ ...fieldSx, flex: '1 1 180px' }}
        />
        {canManage ? (
          <>
            <Button variant="outlined" disabled={busy} onClick={() => onRename(name)}>Save category</Button>
            <Button variant="outlined" disabled={busy || first} onClick={() => onMove(-1)}>Move {category.name} up</Button>
            <Button variant="outlined" disabled={busy || last} onClick={() => onMove(1)}>Move {category.name} down</Button>
            <Button variant="outlined" disabled={busy} onClick={() => onRemove()}>Remove {category.name}</Button>
          </>
        ) : null}
      </Box>
      <Box component="ul" aria-label={`Fields for ${category.name}`} sx={{ listStyle: 'none', m: 0, mt: 1.5, p: 0, display: 'grid', gap: 1 }}>
        {fields.map((field, index) => (
          <FieldEditor
            key={field.id}
            field={field}
            canManage={canManage}
            busy={busy}
            first={index === 0}
            last={index === fields.length - 1}
            onSave={(draft) => onUpdateField(field.id, draft)}
            onRemove={() => onRemoveField(field.id)}
            onMove={(direction) => onMoveField(field.id, direction)}
          />
        ))}
        {retired.map((field) => (
          <RetiredField key={field.id} field={field} />
        ))}
      </Box>
      {canManage ? <AddFieldForm categoryName={category.name} busy={busy} onAdd={onAddField} /> : null}
    </Box>
  );
}

function ArchivedCategory({ category }: { category: ParameterCategory }) {
  return (
    <Box component="li" sx={{ border: 1, borderColor: 'divider', borderRadius: 1, p: 1.5 }}>
      <Typography sx={{ fontSize: tokens.size.body, fontWeight: 700 }}>{category.name}</Typography>
      <Typography sx={{ fontSize: tokens.size.body }}>Archived category</Typography>
      <Box component="ul" aria-label={`Fields for ${category.name}`} sx={{ listStyle: 'none', m: 0, mt: 1, p: 0, display: 'grid', gap: 1 }}>
        {category.fields.map((field) => (
          <RetiredField key={field.id} field={field} />
        ))}
      </Box>
    </Box>
  );
}

function AddFieldForm({
  categoryName,
  busy,
  onAdd,
}: {
  categoryName: string;
  busy: boolean;
  onAdd: (draft: FieldDraft) => Promise<void>;
}) {
  const [draft, setDraft] = useState<FieldDraft>(emptyDraft);
  return (
    <Box sx={{ display: 'grid', gap: 1, mt: 1.5 }}>
      <Typography sx={{ fontSize: tokens.size.body, fontWeight: 700 }}>Add a field to {categoryName}</Typography>
      <FieldDraftFields
        draft={draft}
        labelFor="new field"
        onChange={setDraft}
      />
      <Box>
          <Button
            variant="contained"
            disabled={busy || draft.fieldType === ''}
            onClick={() => {
              void onAdd(draft).then(() => setDraft(emptyDraft())).catch(() => undefined);
            }}
          >
          Add field
        </Button>
      </Box>
    </Box>
  );
}

function FieldEditor({
  field,
  canManage,
  busy,
  first,
  last,
  onSave,
  onRemove,
  onMove,
}: {
  field: ParameterField;
  canManage: boolean;
  busy: boolean;
  first: boolean;
  last: boolean;
  onSave: (draft: FieldDraft) => Promise<void>;
  onRemove: () => void;
  onMove: (direction: -1 | 1) => void;
}) {
  const [draft, setDraft] = useState(() => draftFromField(field));
  const [needsVersion, setNeedsVersion] = useState(false);

  async function save(newVersion: boolean) {
    try {
      await onSave({ ...draft, newVersion });
      setNeedsVersion(false);
    } catch (caught) {
      const message = fieldError(caught, 'unit') ?? fieldError(caught, 'fieldType');
      setNeedsVersion(message === newFieldVersionMessage);
    }
  }

  return (
    <Box component="li" sx={{ display: 'grid', gap: 1 }}>
      <FieldDraftFields draft={draft} labelFor={field.label} disabled={!canManage} onChange={setDraft} />
      <StoredValues field={field} />
      {canManage ? (
        <Box sx={{ display: 'flex', flexWrap: 'wrap', gap: 1 }}>
          <Button variant="outlined" disabled={busy} onClick={() => void save(false)}>Save {field.label}</Button>
          {needsVersion ? (
            <Button variant="contained" disabled={busy} onClick={() => void save(true)}>Save {field.label} as a new version</Button>
          ) : null}
          <Button variant="outlined" disabled={busy || first} onClick={() => onMove(-1)}>Move {field.label} up</Button>
          <Button variant="outlined" disabled={busy || last} onClick={() => onMove(1)}>Move {field.label} down</Button>
          <Button variant="outlined" disabled={busy} onClick={() => onRemove()}>Remove {field.label}</Button>
        </Box>
      ) : null}
    </Box>
  );
}

function RetiredField({ field }: { field: ParameterField }) {
  const current = currentVersion(field);
  return (
    <Box component="li">
      <Typography sx={{ fontSize: tokens.size.body, fontWeight: 700 }}>{field.label}</Typography>
      <Typography sx={{ fontSize: tokens.size.body }}>
        Archived · {typeLabel(current.fieldType)}{current.unit ? `, ${current.unit}` : ''}
      </Typography>
      <StoredValues field={field} />
    </Box>
  );
}

function FieldDraftFields({
  draft,
  labelFor,
  disabled = false,
  onChange,
}: {
  draft: FieldDraft;
  labelFor: string;
  disabled?: boolean;
  onChange: (draft: FieldDraft) => void;
}) {
  const usesUnit = draft.fieldType === 'number' || draft.fieldType === 'dimensions';
  return (
    <Box sx={{ display: 'flex', flexWrap: 'wrap', gap: 1, alignItems: 'end' }}>
      <LabeledInput caption="Label" label={`Label for ${labelFor}`} value={draft.label} disabled={disabled} onChange={(label) => onChange({ ...draft, label })} />
      <Box sx={{ display: 'flex', flexDirection: 'column', gap: 0.25 }}>
        <Box component="label" sx={{ fontSize: 12 }} htmlFor={`type-${labelFor}`}>Field type</Box>
        <Box
          component="select"
          id={`type-${labelFor}`}
          aria-label={`Field type for ${labelFor}`}
          value={draft.fieldType}
          disabled={disabled}
          onChange={(event) => onChange({ ...draft, fieldType: event.target.value as FieldType | '' })}
          sx={fieldSx}
        >
          <option value="">Choose field type</option>
          {fieldTypes.map((type) => (
            <option key={type.value} value={type.value}>{type.label}</option>
          ))}
        </Box>
      </Box>
      {usesUnit ? (
        <LabeledInput caption="Unit" label={`Unit for ${labelFor}`} value={draft.unit} disabled={disabled} onChange={(unit) => onChange({ ...draft, unit })} />
      ) : null}
      <Box component="label" sx={{ display: 'flex', alignItems: 'center', gap: 0.5, fontSize: tokens.size.body, minHeight: tokens.size.control }}>
        <Box
          component="input"
          type="checkbox"
          aria-label={`Required ${labelFor}`}
          checked={draft.isRequired}
          disabled={disabled}
          onChange={(event) => onChange({ ...draft, isRequired: event.target.checked })}
          sx={checkboxSx}
        />
        Required
      </Box>
      <DefaultFields draft={draft} labelFor={labelFor} disabled={disabled} onChange={onChange} />
    </Box>
  );
}

function DefaultFields({
  draft,
  labelFor,
  disabled,
  onChange,
}: {
  draft: FieldDraft;
  labelFor: string;
  disabled: boolean;
  onChange: (draft: FieldDraft) => void;
}) {
  if (draft.fieldType === 'text') {
    return <LabeledInput caption="Default" label={`Default text for ${labelFor}`} value={draft.defaultText} disabled={disabled} onChange={(defaultText) => onChange({ ...draft, defaultText })} />;
  }
  if (draft.fieldType === 'number') {
    return <LabeledInput caption="Default" label={`Default number for ${labelFor}`} value={draft.defaultNumber} disabled={disabled} onChange={(defaultNumber) => onChange({ ...draft, defaultNumber })} />;
  }
  if (draft.fieldType === 'dimensions') {
    return (
      <>
        <LabeledInput caption="Default width" label={`Default width for ${labelFor}`} value={draft.defaultWidth} disabled={disabled} onChange={(defaultWidth) => onChange({ ...draft, defaultWidth })} />
        <LabeledInput caption="Default height" label={`Default height for ${labelFor}`} value={draft.defaultHeight} disabled={disabled} onChange={(defaultHeight) => onChange({ ...draft, defaultHeight })} />
      </>
    );
  }
  if (draft.fieldType === 'yes_no') {
    return (
      <Box sx={{ display: 'flex', flexDirection: 'column', gap: 0.25 }}>
        <Box component="label" sx={{ fontSize: 12 }}>Default</Box>
        <Box
          component="select"
          aria-label={`Default yes or no for ${labelFor}`}
          value={draft.defaultBoolean === null ? '' : draft.defaultBoolean ? 'yes' : 'no'}
          disabled={disabled}
          onChange={(event) => onChange({
            ...draft,
            defaultBoolean: event.target.value === '' ? null : event.target.value === 'yes',
          })}
          sx={fieldSx}
        >
          <option value="">No default</option>
          <option value="yes">Yes</option>
          <option value="no">No</option>
        </Box>
      </Box>
    );
  }
  if (draft.fieldType === 'choice') {
    return (
      <Box sx={{ display: 'grid', gap: 0.5, flex: '1 1 220px' }}>
        {draft.choices.map((choice, index) => (
          <Box key={choice.id ?? `new-${index}`} sx={{ display: 'flex', gap: 1, alignItems: 'center' }}>
            <LabeledInput
              caption="Choice"
              label={choice.id ? `Choice ${choice.label || index + 1} for ${labelFor}` : `New choice ${index + 1} for ${labelFor}`}
              value={choice.label}
              disabled={disabled}
              onChange={(label) => onChange({ ...draft, choices: draft.choices.map((item, itemIndex) => (itemIndex === index ? { ...item, label } : item)) })}
            />
            <Box component="label" sx={{ display: 'flex', alignItems: 'center', gap: 0.5, fontSize: tokens.size.body }}>
              <Box
                component="input"
                type="radio"
                name={`default-choice-${labelFor}`}
                aria-label={`Default choice ${index + 1} for ${labelFor}`}
                checked={choice.isDefault}
                disabled={disabled}
                onChange={() => onChange({ ...draft, choices: draft.choices.map((item, itemIndex) => ({ ...item, isDefault: itemIndex === index })) })}
                sx={checkboxSx}
              />
              Default
            </Box>
          </Box>
        ))}
        {disabled ? null : (
          <Button
            variant="text"
            onClick={() => onChange({ ...draft, choices: [...draft.choices, { id: null, label: '', isDefault: false }] })}
          >
            Add choice
          </Button>
        )}
      </Box>
    );
  }
  return null;
}

function StoredValues({ field }: { field: ParameterField }) {
  const rows = field.versions.flatMap((version) => version.values.map((value) => ({ version, value })));
  if (rows.length === 0) {
    return null;
  }
  return (
    <Box component="ul" aria-label={`Stored values for ${field.label}`} sx={{ listStyle: 'none', m: 0, p: 0 }}>
      {rows.map(({ version, value }) => (
        <Box component="li" key={value.id} sx={{ fontSize: tokens.size.body }}>
          {formatStoredValue(version, value)} · version {version.sequence}
        </Box>
      ))}
    </Box>
  );
}

function LabeledInput({
  caption,
  label,
  value,
  disabled,
  onChange,
}: {
  caption: string;
  label: string;
  value: string;
  disabled?: boolean;
  onChange: (value: string) => void;
}) {
  return (
    <Box sx={{ display: 'flex', flexDirection: 'column', gap: 0.25, flex: '1 1 140px' }}>
      <Box component="label" sx={{ fontSize: 12 }}>{caption}</Box>
      <Box
        component="input"
        aria-label={label}
        value={value}
        disabled={disabled}
        onChange={(event) => onChange(event.target.value)}
        sx={fieldSx}
      />
    </Box>
  );
}

function activeFields(category: ParameterCategory) {
  return category.fields.filter((field) => field.archivedAt === null).sort((left, right) => left.sortOrder - right.sortOrder);
}

function currentVersion(field: ParameterField): FieldVersion {
  return field.versions.find((version) => version.isCurrent) ?? field.versions[field.versions.length - 1];
}

function draftFromField(field: ParameterField): FieldDraft {
  const current = currentVersion(field);
  const active = current.choices.filter((choice) => choice.archivedAt === null);
  return {
    label: field.label,
    fieldType: current.fieldType,
    unit: current.unit ?? '',
    isRequired: field.isRequired,
    newVersion: false,
    defaultText: field.defaultText ?? '',
    defaultNumber: field.defaultNumber === null ? '' : String(field.defaultNumber),
    defaultBoolean: field.defaultBoolean,
    defaultWidth: field.defaultWidth === null ? '' : String(field.defaultWidth),
    defaultHeight: field.defaultHeight === null ? '' : String(field.defaultHeight),
    choices: active.length === 0
      ? [{ id: null, label: '', isDefault: false }]
      : active.map((choice) => ({ id: choice.id, label: choice.label, isDefault: choice.id === field.defaultChoiceId })),
  };
}

function typeLabel(fieldType: FieldType) {
  return fieldTypes.find((type) => type.value === fieldType)?.label ?? fieldType;
}

function formatStoredValue(version: FieldVersion, value: StoredFieldValue) {
  if (value.text !== null) {
    return value.text;
  }
  if (value.number !== null) {
    return `${value.number} ${version.unit ?? ''}`.trim();
  }
  if (value.boolean !== null) {
    return value.boolean ? 'Yes' : 'No';
  }
  if (value.width !== null && value.height !== null) {
    return `${value.width} × ${value.height} ${version.unit ?? ''}`.trim();
  }
  const choice = version.choices.find((item) => item.id === value.choiceId);
  return choice?.label ?? 'Choice';
}

function settle(work: Promise<unknown>) {
  void work.catch(() => undefined);
}

function catalogFailure(error: unknown) {
  return fieldError(error, 'unit')
    ?? fieldError(error, 'fieldType')
    ?? fieldError(error, 'name')
    ?? fieldError(error, 'label')
    ?? fieldError(error, 'choices')
    ?? fieldError(error, 'kind')
    ?? fieldError(error, 'defaultText')
    ?? fieldError(error, 'defaultNumber')
    ?? fieldError(error, 'defaultWidth')
    ?? fieldError(error, 'defaultHeight')
    ?? fieldError(error, 'defaultChoiceId')
    ?? failureMessage(error);
}

const fieldSx = {
  boxSizing: 'border-box',
  minHeight: tokens.size.control,
  font: 'inherit',
  fontSize: tokens.size.body,
  px: 0.75,
  border: 1,
  borderColor: 'divider',
  borderRadius: 1,
  bgcolor: 'background.paper',
  color: 'text.primary',
} as const;

const checkboxSx = {
  width: 16,
  height: 16,
  accentColor: (theme: { palette: { primary: { main: string } } }) => theme.palette.primary.main,
};
