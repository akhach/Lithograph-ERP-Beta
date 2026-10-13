import { useEffect, useMemo, useRef, useState } from 'react';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Dialog from '@mui/material/Dialog';
import DialogActions from '@mui/material/DialogActions';
import DialogContent from '@mui/material/DialogContent';
import DialogTitle from '@mui/material/DialogTitle';
import MenuItem from '@mui/material/MenuItem';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import { failureMessage, type CurrentUser } from '../api/client';
import { catalogClient, viewParametersPermission, type CatalogClient, type ParameterCategory } from '../catalog/catalogClient';
import { useLeaveGuard } from '../work/useLeaveGuard';
import { tokens } from '../../theme/tokens';
import {
  calculationClient,
  designTemplatesPermission,
  publishTemplatesPermission,
  type CalculationClient,
  type TemplateDetail,
  type TemplateElement,
  type TemplateElementWrite,
  type TemplateSummary,
  type TemplateTestResult,
  type UnitCode,
} from './calculationClient';
import { bindFormula, formulaForDisplay, formulaForWrite, isDecimalText, isDesignerKey, isWholeDecimalText } from './formulaText';

type CalculatorDesignerPageProps = {
  user: CurrentUser;
  client?: CalculationClient;
  catalogs?: Pick<CatalogClient, 'listCategories'>;
};

type DraftField = {
  clientKey: string;
  fieldId: string | null;
  key: string;
  label: string;
  role: string;
  kind: string;
  unit: string;
  formula: string;
  places: string;
  constantValue: string;
  defaultValue: string;
  pinnedValue: string;
  valueRestricted: boolean;
  sensitivityClass: string;
  roundingMode: string;
  roundingDigits: string;
  forCustomerPrice: boolean;
  catalogFieldId: string;
  catalogVersionId: string;
  bindingReviewed: boolean;
  bindingNeedsReview: boolean;
  rateSourceKind: string;
  rateBasis: string;
  parentFieldId: string | null;
  releaseCurrent: boolean;
  releaseRequired: boolean;
};

const roles = [
  ['input', 'Input'],
  ['constant', 'Constant'],
  ['calculated', 'Calculation'],
  ['catalog_value', 'Catalog value'],
  ['rate_value', 'Rate slot'],
  ['label', 'Label'],
  ['section', 'Section'],
  ['table', 'Table'],
  ['table_column', 'Table column'],
] as const;

const sensitivities = [
  ['', 'None'],
  ['selling_price', 'Selling price'],
  ['estimated_cost', 'Estimated cost'],
  ['supplier_price', 'Supplier price'],
] as const;

const valueRoles = new Set(['input', 'constant', 'calculated', 'catalog_value', 'rate_value']);

function integerSetting(text: string): number | null {
  const trimmed = text.trim();
  if (!/^-?\d+$/.test(trimmed)) {
    return null;
  }
  const negative = trimmed.startsWith('-');
  const digits = negative ? trimmed.slice(1) : trimmed;
  if (digits.length > 2) {
    return null;
  }
  let value = 0;
  for (const character of digits) {
    value = value * 10 + (character.charCodeAt(0) - 48);
  }
  return negative ? -value : value;
}

function blankField(role: string, clientKey: string): DraftField {
  return {
    clientKey,
    fieldId: null,
    key: '',
    label: '',
    role,
    kind: valueRoles.has(role) && role !== 'label' ? 'number' : '',
    unit: role === 'rate_value' ? 'AMD' : '',
    formula: '',
    places: '0',
    constantValue: '',
    defaultValue: '',
    pinnedValue: '',
    valueRestricted: false,
    sensitivityClass: '',
    roundingMode: '',
    roundingDigits: '',
    forCustomerPrice: false,
    catalogFieldId: '',
    catalogVersionId: '',
    bindingReviewed: false,
    bindingNeedsReview: false,
    rateSourceKind: role === 'rate_value' ? 'supplier_quotation' : '',
    rateBasis: role === 'rate_value' ? 'unit' : '',
    parentFieldId: null,
    releaseCurrent: false,
    releaseRequired: false,
  };
}

function fromElement(element: TemplateElement): DraftField {
  return {
    clientKey: element.fieldId,
    fieldId: element.fieldId,
    key: element.key ?? '',
    label: element.label,
    role: element.role,
    kind: element.kind ?? '',
    unit: element.unit ?? '',
    formula: element.formula ?? '',
    places: element.inputDecimalPlaces === null || element.inputDecimalPlaces === undefined ? '0' : String(element.inputDecimalPlaces),
    constantValue: element.constantValue ?? '',
    defaultValue: element.defaultValue ?? '',
    pinnedValue: element.pinnedValue ?? '',
    valueRestricted: element.valueRestricted,
    sensitivityClass: element.sensitivityClass ?? '',
    roundingMode: element.roundingMode ?? '',
    roundingDigits: element.roundingDigits === null || element.roundingDigits === undefined ? '' : String(element.roundingDigits),
    forCustomerPrice: element.forCustomerPrice,
    catalogFieldId: element.catalogFieldId ?? '',
    catalogVersionId: element.catalogVersionId ?? '',
    bindingReviewed: element.bindingReviewed,
    bindingNeedsReview: element.bindingNeedsReview,
    rateSourceKind: element.rateSourceKind ?? '',
    rateBasis: element.rateBasis ?? '',
    parentFieldId: element.parentFieldId,
    releaseCurrent: element.releaseCurrent,
    releaseRequired: element.releaseRequired,
  };
}

function toWrite(fields: DraftField[]): TemplateElementWrite[] {
  return fields.map((field, index) => {
    const parent = fields.find((item) => item.fieldId === field.parentFieldId || item.clientKey === field.parentFieldId);
    const numberSetting = field.role === 'input' && field.kind === 'number' ? integerSetting(field.places) : null;
    return {
      fieldId: field.fieldId,
      key: field.key.trim() ? field.key.trim() : null,
      label: field.label,
      role: field.role,
      kind: valueRoles.has(field.role) ? field.kind : null,
      unit: field.unit.trim() ? field.unit.trim() : null,
      formula: field.role === 'calculated' ? formulaForWrite(field.formula, identityFields(fields)) : null,
      inputDecimalPlaces: numberSetting,
      constantValue: field.role === 'constant' && !field.valueRestricted && field.constantValue.trim() ? field.constantValue.trim() : null,
      defaultValue: field.role === 'input' && !field.valueRestricted && field.defaultValue.trim() ? field.defaultValue.trim() : null,
      pinnedValue: field.role === 'rate_value' && !field.valueRestricted && field.pinnedValue.trim() ? field.pinnedValue.trim() : null,
      sensitivityClass: field.sensitivityClass || null,
      roundingMode: field.roundingMode || null,
      roundingDigits: field.roundingDigits.trim() ? integerSetting(field.roundingDigits) : null,
      forCustomerPrice: field.forCustomerPrice,
      catalogFieldId: field.catalogFieldId || null,
      catalogVersionId: field.catalogVersionId || null,
      bindingReviewed: field.bindingReviewed,
      rateSourceKind: field.rateSourceKind || null,
      rateBasis: field.rateBasis || null,
      parentFieldId: field.parentFieldId && !field.parentFieldId.startsWith('local-') ? field.parentFieldId : null,
      parentKey: parent?.key.trim() ? parent.key.trim() : null,
      sortOrder: index,
    };
  });
}

function identityFields(fields: DraftField[]) {
  return fields.map((field) => ({
    fieldId: field.clientKey,
    key: field.key.trim() ? field.key.trim() : null,
    storedId: field.fieldId,
  }));
}

function shownFormula(formula: string, fields: DraftField[]) {
  return formulaForDisplay(formula, identityFields(fields));
}

function snapshot(name: string, fields: DraftField[]) {
  return JSON.stringify({ name, fields });
}

function statusLabel(status: string) {
  if (status === 'published') return 'Published';
  if (status === 'retired') return 'Retired';
  return 'Draft';
}

export function CalculatorDesignerPage({ user, client = calculationClient, catalogs = catalogClient }: CalculatorDesignerPageProps) {
  const canDesign = user.permissions.includes(designTemplatesPermission);
  const canPublish = user.permissions.includes(publishTemplatesPermission);
  const canRead = canDesign || canPublish;
  const isDirector = user.roles.includes('Director');
  const canViewCatalog = user.permissions.includes(viewParametersPermission) || user.permissions.includes('catalog.manage_parameters');
  const [templates, setTemplates] = useState<TemplateSummary[] | null>(null);
  const [detail, setDetail] = useState<TemplateDetail | null>(null);
  const [name, setName] = useState('');
  const [fields, setFields] = useState<DraftField[]>([]);
  const [saved, setSaved] = useState('');
  const [selectedKey, setSelectedKey] = useState<string | null>(null);
  const [localSeq, setLocalSeq] = useState(1);
  const [units, setUnits] = useState<UnitCode[]>([]);
  const [categories, setCategories] = useState<ParameterCategory[]>([]);
  const [error, setError] = useState<string | null>(null);
  const [fieldErrors, setFieldErrors] = useState<Record<string, string[]>>({});
  const [notice, setNotice] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [testOpen, setTestOpen] = useState(false);
  const [testInputs, setTestInputs] = useState<Record<string, string>>({});
  const [testResult, setTestResult] = useState<TemplateTestResult | null>(null);
  const [testBlocked, setTestBlocked] = useState(false);
  const [unitsOpen, setUnitsOpen] = useState(false);
  const [pendingVersionId, setPendingVersionId] = useState<string | null>(null);
  const [unconfirmedSave, setUnconfirmedSave] = useState(false);
  const keyOriginRef = useRef<string | null>(null);
  const loadSeq = useRef(0);
  const guard = useLeaveGuard(Boolean(detail) && snapshot(name, fields) !== saved);

  useEffect(() => {
    if (!canRead) return undefined;
    let cancelled = false;
    void client.listTemplates().then(
      (rows) => {
        if (!cancelled) setTemplates(rows);
      },
      (caught: unknown) => {
        if (!cancelled) setError(failureMessage(caught));
      },
    );
    void client.listUnits().then(
      (rows) => {
        if (!cancelled) setUnits(rows);
      },
      () => undefined,
    );
    if (canViewCatalog) {
      void catalogs.listCategories().then(
        (rows) => {
          if (!cancelled) setCategories(rows);
        },
        () => undefined,
      );
    }
    return () => {
      cancelled = true;
    };
  }, [canRead, canViewCatalog, catalogs, client]);

  const selected = fields.find((field) => field.clientKey === selectedKey) ?? null;
  const readOnly = detail?.status !== 'draft';
  const dirty = Boolean(detail) && snapshot(name, fields) !== saved;
  const releaseBlocked = dirty || unconfirmedSave;
  const published = detail?.versions.some((version) => version.status === 'published') ?? false;

  function applyDetail(next: TemplateDetail) {
    const draftFields = next.elements.map((element) => fromElement(element));
    setDetail(next);
    setName(next.name);
    setFields(draftFields);
    setSaved(snapshot(next.name, draftFields));
    setSelectedKey(draftFields[0]?.clientKey ?? null);
    setError(null);
    setFieldErrors({});
    setTestResult(null);
    setTestOpen(false);
    setTestBlocked(false);
    setUnconfirmedSave(false);
  }

  function clearTest() {
    setTestResult(null);
    setTestOpen(false);
    setTestBlocked(false);
  }

  function updateSelected(patch: Partial<DraftField>) {
    if (!selected || readOnly) return;
    setFields((current) => current.map((field) => (field.clientKey === selected.clientKey ? { ...field, ...patch } : field)));
    clearTest();
  }

  function requestVersion(versionId: string) {
    if (!detail || versionId === detail.versionId) return;
    if (dirty) {
      setPendingVersionId(versionId);
      return;
    }
    void openTemplate(detail.id, versionId);
  }

  function stayHere() {
    setPendingVersionId(null);
    guard.stay();
  }

  function leaveHere() {
    if (pendingVersionId !== null && detail) {
      const versionId = pendingVersionId;
      setPendingVersionId(null);
      void openTemplate(detail.id, versionId);
      return;
    }
    guard.leave();
  }

  async function openTemplate(templateId: string, versionId?: string) {
    const seq = ++loadSeq.current;
    setBusy(true);
    try {
      const next = await client.getTemplate(templateId, versionId);
      if (seq !== loadSeq.current) return;
      applyDetail(next);
      setNotice(null);
    } catch (caught) {
      if (seq !== loadSeq.current) return;
      setError(failureMessage(caught));
    } finally {
      if (seq === loadSeq.current) setBusy(false);
    }
  }

  async function createTemplate() {
    const seq = ++loadSeq.current;
    setBusy(true);
    try {
      const created = await client.createTemplate(name.trim() || 'Untitled template', []);
      if (seq !== loadSeq.current) return;
      applyDetail(created);
      setTemplates(await client.listTemplates());
      setNotice('Draft created.');
    } catch (caught) {
      if (seq !== loadSeq.current) return;
      setError(failureMessage(caught));
    } finally {
      if (seq === loadSeq.current) setBusy(false);
    }
  }

  async function saveDraft() {
    if (!detail || detail.token === null) return;
    const seq = ++loadSeq.current;
    const templateId = detail.id;
    const token = detail.token;
    setBusy(true);
    try {
      const savedDetail = await client.saveDraft(templateId, name, token, toWrite(fields));
      if (seq !== loadSeq.current) return;
      applyDetail(savedDetail);
      setTemplates(await client.listTemplates());
      setNotice('Draft saved.');
    } catch (caught) {
      if (seq !== loadSeq.current) return;
      setUnconfirmedSave(true);
      setError(failureMessage(caught));
      setFieldErrors(caught && typeof caught === 'object' && 'errors' in caught ? ((caught as { errors?: Record<string, string[]> }).errors ?? {}) : {});
    } finally {
      if (seq === loadSeq.current) setBusy(false);
    }
  }

  async function checkDraft() {
    if (!detail || detail.token === null) return;
    setBusy(true);
    try {
      await client.checkDraft(detail.id, name, detail.token, toWrite(fields));
      setError(null);
      setFieldErrors({});
      setNotice('Formula checked. Nothing was saved.');
    } catch (caught) {
      setError(failureMessage(caught));
      setFieldErrors(caught && typeof caught === 'object' && 'errors' in caught ? ((caught as { errors?: Record<string, string[]> }).errors ?? {}) : {});
    } finally {
      setBusy(false);
    }
  }

  function requestTest() {
    if (dirty) {
      setTestBlocked(true);
      setTestOpen(false);
      return;
    }
    const inputs: Record<string, string> = {};
    for (const field of fields) {
      if (field.role === 'input' && !field.valueRestricted && field.fieldId) inputs[field.fieldId] = '';
    }
    setTestInputs(inputs);
    setTestResult(null);
    setTestBlocked(false);
    setTestOpen(true);
  }

  async function runTest() {
    if (!detail || detail.token === null) return;
    for (const field of fields) {
      if (field.role !== 'input' || field.valueRestricted || !field.fieldId) continue;
      const value = testInputs[field.fieldId] ?? '';
      if (field.kind === 'number' && !isDecimalText(value)) {
        setError('Enter sample numbers as exact decimal text.');
        return;
      }
      if (field.kind === 'number' && integerSetting(field.places) === 0 && !isWholeDecimalText(value)) {
        setError('Enter a whole number for a field with no decimal places.');
        return;
      }
    }
    setBusy(true);
    try {
      const result = await client.testDraft(
        detail.id,
        detail.token,
        Object.entries(testInputs)
          .filter(([, value]) => value.trim().length > 0)
          .map(([fieldId, value]) => ({ fieldId, value: value.trim() })),
      );
      setTestResult(result);
      setError(null);
    } catch (caught) {
      setError(failureMessage(caught));
    } finally {
      setBusy(false);
    }
  }

  async function publishDraft() {
    if (!detail || detail.token === null || dirty) return;
    const seq = ++loadSeq.current;
    const templateId = detail.id;
    const token = detail.token;
    setBusy(true);
    try {
      const next = await client.publish(templateId, token);
      if (seq !== loadSeq.current) return;
      applyDetail(next);
      setTemplates(await client.listTemplates());
      setNotice('Published. The previous published version is now retired.');
    } catch (caught) {
      if (seq !== loadSeq.current) return;
      setError(failureMessage(caught));
      setFieldErrors(caught && typeof caught === 'object' && 'errors' in caught ? ((caught as { errors?: Record<string, string[]> }).errors ?? {}) : {});
    } finally {
      if (seq === loadSeq.current) setBusy(false);
    }
  }

  async function revisePublished() {
    if (!detail) return;
    const seq = ++loadSeq.current;
    const templateId = detail.id;
    setBusy(true);
    try {
      const next = await client.revise(templateId);
      if (seq !== loadSeq.current) return;
      applyDetail(next);
      setTemplates(await client.listTemplates());
      setNotice('A draft revision is open. The published version is unchanged.');
    } catch (caught) {
      if (seq !== loadSeq.current) return;
      setError(failureMessage(caught));
    } finally {
      if (seq === loadSeq.current) setBusy(false);
    }
  }

  async function authorizeRelease(fieldId: string) {
    if (!detail || detail.token === null || dirty || unconfirmedSave) return;
    const seq = ++loadSeq.current;
    const templateId = detail.id;
    const token = detail.token;
    setBusy(true);
    try {
      const next = await client.release(templateId, token, fieldId);
      if (seq !== loadSeq.current) return;
      applyDetail(next);
      setNotice('Director authorization recorded for this draft.');
    } catch (caught) {
      if (seq !== loadSeq.current) return;
      setError(failureMessage(caught));
    } finally {
      if (seq === loadSeq.current) setBusy(false);
    }
  }

  async function discardDraft() {
    if (!detail) return;
    await openTemplate(detail.id, detail.status === 'draft' ? undefined : detail.versionId);
  }

  const catalogChoices = useMemo(
    () =>
      categories.flatMap((category) =>
        category.fields
          .filter((field) => field.archivedAt === null)
          .map((field) => ({
            fieldId: field.id,
            label: `${category.name} · ${field.label}`,
            versionId: field.versions.find((version) => version.isCurrent)?.id ?? '',
            unit: field.versions.find((version) => version.isCurrent)?.unit ?? '',
            fieldType: field.versions.find((version) => version.isCurrent)?.fieldType ?? '',
          })),
      ),
    [categories],
  );

  if (!canRead) {
    return <Typography sx={{ mt: 2, fontSize: tokens.size.body }}>You do not have permission to view calculator templates.</Typography>;
  }

  return (
    <Box sx={{ mt: 2, minWidth: 0, maxWidth: '100%', overflowX: 'hidden' }}>
      <Box sx={{ display: 'flex', flexWrap: 'wrap', gap: 1, alignItems: 'center', minWidth: 0 }}>
        <Typography component="h2" sx={{ fontSize: 20, fontWeight: 700, color: (theme) => theme.palette.brandInk.main }}>
          Calculator designer
        </Typography>
        {detail ? (
          <Typography component="span" aria-label="Version status" sx={{ px: 1, py: 0.25, borderRadius: 1, border: 1, borderColor: 'divider', fontSize: tokens.size.body, fontWeight: 700 }}>
            {statusLabel(detail.status)}
          </Typography>
        ) : null}
        <Box sx={{ flex: '1 1 160px' }} />
        {isDirector ? (
          <Button variant="outlined" onClick={() => setUnitsOpen(true)}>
            Units
          </Button>
        ) : null}
        {detail && canDesign && !readOnly ? (
          <Button variant="outlined" onClick={() => void checkDraft()} disabled={busy}>
            Check formula
          </Button>
        ) : null}
        {detail && canDesign && !readOnly ? (
          <Button variant="outlined" onClick={requestTest} disabled={busy}>
            Test calculation
          </Button>
        ) : null}
        {detail && canDesign && !readOnly ? (
          <Button variant="outlined" onClick={() => void saveDraft()} disabled={busy}>
            Save
          </Button>
        ) : null}
        {detail && canPublish && !readOnly ? (
          <Button onClick={() => void publishDraft()} disabled={busy || dirty}>
            Publish
          </Button>
        ) : null}
        {detail && canDesign && detail.status === 'published' ? (
          <Button onClick={() => void revisePublished()} disabled={busy}>
            Revise
          </Button>
        ) : null}
      </Box>
      {error ? (
        <Typography role="alert" sx={{ mt: 1, fontSize: tokens.size.body, color: 'error.main' }}>
          {error}
        </Typography>
      ) : null}
      {notice ? <Typography sx={{ mt: 1, fontSize: tokens.size.body }}>{notice}</Typography> : null}
      {testBlocked ? (
        <Box role="alert" sx={{ mt: 1, display: 'flex', flexWrap: 'wrap', gap: 1, alignItems: 'center' }}>
          <Typography sx={{ fontSize: tokens.size.body }}>Save or discard unsaved changes before testing.</Typography>
          <Button variant="outlined" onClick={() => void saveDraft()}>
            Save
          </Button>
          <Button variant="outlined" onClick={() => void discardDraft()}>
            Discard
          </Button>
        </Box>
      ) : null}
      {!detail ? (
        <Box sx={{ mt: 2, display: 'grid', gap: 1, maxWidth: 420, minWidth: 0 }}>
          <Typography sx={{ fontSize: tokens.size.body }}>Choose a template or start a draft. Publishing leaves earlier orders on their saved version.</Typography>
          {(templates ?? []).map((template) => (
            <Button key={template.id} variant="outlined" sx={{ justifyContent: 'flex-start' }} onClick={() => void openTemplate(template.id)}>
              {template.name}
              {template.draftVersionId ? ' · Draft' : ''}
              {template.publishedVersionId ? ' · Published' : ''}
            </Button>
          ))}
          {canDesign ? (
            <Box sx={{ display: 'flex', gap: 1, minWidth: 0 }}>
              <TextField size="small" label="Template name" value={name} onChange={(event) => setName(event.target.value)} sx={{ flex: '1 1 160px' }} />
              <Button onClick={() => void createTemplate()} disabled={busy}>
                New template
              </Button>
            </Box>
          ) : null}
        </Box>
      ) : (
        <Box sx={{ mt: 1, minWidth: 0 }}>
          <TextField
            size="small"
            label="Template name"
            value={name}
            disabled={readOnly || !canDesign}
            onChange={(event) => {
              setName(event.target.value);
              clearTest();
            }}
            sx={{ maxWidth: 360 }}
          />
          <Typography sx={{ mt: 1, fontSize: tokens.size.body }}>
            {detail.status === 'draft' && published
              ? 'This draft does not change the published version until you publish it.'
              : detail.status === 'published'
                ? 'Published version. Revise to edit a new draft. This version stays as published.'
                : detail.status === 'retired'
                  ? 'Retired version. It cannot be edited.'
                  : 'Draft. Calculations run only when you choose Test calculation.'}
          </Typography>
          <Box sx={{ display: 'flex', flexWrap: 'wrap', gap: 1, mt: 1 }}>
            {detail.versions.map((version) => (
              <Button key={version.id} variant={version.id === detail.versionId ? 'contained' : 'outlined'} onClick={() => requestVersion(version.id)}>
                {statusLabel(version.status)} {version.sequence}
              </Button>
            ))}
          </Box>
          <Box sx={{ mt: 1, display: 'flex', gap: 1, minWidth: 0, height: 'calc(100vh - 250px)', minHeight: 280, overflow: 'hidden' }}>
            <Box component="section" aria-label="Components" tabIndex={0} sx={{ flex: '1 1 200px', minWidth: 0, overflow: 'auto', border: 1, borderColor: 'divider', borderRadius: 1, p: 1 }}>
              <Typography sx={{ fontWeight: 700, fontSize: tokens.size.body }}>Components</Typography>
              {canDesign && !readOnly
                ? roles.map(([role, label]) => (
                    <Button
                      key={role}
                      fullWidth
                      variant="text"
                      sx={{ justifyContent: 'flex-start' }}
                      onClick={() => {
                        const clientKey = `local-${localSeq}`;
                        setLocalSeq((value) => value + 1);
                        const field = blankField(role, clientKey);
                        if (role === 'table_column') {
                          field.parentFieldId = fields.find((item) => item.role === 'table')?.fieldId ?? fields.find((item) => item.role === 'table')?.clientKey ?? null;
                        }
                        setFields((current) => [...current, field]);
                        setSelectedKey(clientKey);
                        clearTest();
                      }}
                    >
                      Add {label}
                    </Button>
                  ))
                : null}
              {fields.map((field) => (
                <Button
                  key={field.clientKey}
                  fullWidth
                  variant={field.clientKey === selectedKey ? 'contained' : 'text'}
                  sx={{ justifyContent: 'flex-start' }}
                  onClick={() => setSelectedKey(field.clientKey)}
                >
                  {field.label || field.key || roleLabel(field.role)}
                </Button>
              ))}
            </Box>
            <Box component="section" aria-label="Template layout" tabIndex={0} sx={{ flex: '2 1 280px', minWidth: 0, overflow: 'auto', border: 1, borderColor: 'divider', borderRadius: 1, p: 1 }}>
              <Typography sx={{ fontWeight: 700, fontSize: tokens.size.body }}>Template layout</Typography>
              {fields.length === 0 ? <Typography sx={{ fontSize: tokens.size.body }}>Add a component to start this template.</Typography> : null}
              {fields.map((field, index) => (
                <Box key={field.clientKey} sx={{ display: 'flex', gap: 1, alignItems: 'center', minWidth: 0, pl: field.role === 'table_column' ? 2 : 0 }}>
                  <Button aria-label={`Select ${field.label || field.key || 'field'}`} variant="text" sx={{ justifyContent: 'flex-start', flex: '1 1 auto', minWidth: 0 }} onClick={() => setSelectedKey(field.clientKey)}>
                    <Box sx={{ minWidth: 0, textAlign: 'left' }}>
                      <Typography sx={{ fontSize: tokens.size.body, overflowWrap: 'anywhere' }}>{field.label || 'Untitled field'}</Typography>
                      <Typography sx={{ fontSize: 12, color: 'text.secondary', overflowWrap: 'anywhere' }}>
                        {field.key || 'No key'} · {roleLabel(field.role)}
                        {field.unit ? ` · ${field.unit}` : ''}
                      </Typography>
                    </Box>
                  </Button>
                  {canDesign && !readOnly ? (
                    <>
                      <Button aria-label={`Move ${field.label || field.key || 'field'} up`} disabled={index === 0} onClick={() => moveField(index, -1)}>
                        Up
                      </Button>
                      <Button aria-label={`Move ${field.label || field.key || 'field'} down`} disabled={index === fields.length - 1} onClick={() => moveField(index, 1)}>
                        Down
                      </Button>
                    </>
                  ) : null}
                </Box>
              ))}
            </Box>
            <Box component="section" aria-label="Field settings" tabIndex={0} sx={{ flex: '1 1 240px', minWidth: 0, overflow: 'auto', border: 1, borderColor: 'divider', borderRadius: 1, p: 1 }}>
              <Typography sx={{ fontWeight: 700, fontSize: tokens.size.body }}>Field settings</Typography>
              {selected ? (
                <Box sx={{ display: 'grid', gap: 1, mt: 1, minWidth: 0 }}>
                  <TextField size="small" label="Label" value={selected.label} disabled={readOnly || !canDesign} onChange={(event) => updateSelected({ label: event.target.value })} />
                  {valueRoles.has(selected.role) ? (
                    <TextField
                      size="small"
                      label="Key"
                      value={selected.key}
                      disabled={readOnly || !canDesign}
                      onFocus={() => {
                        keyOriginRef.current = selected.key;
                      }}
                      onChange={(event) => updateSelected({ key: event.target.value })}
                      onBlur={(event) => {
                        const previous = keyOriginRef.current;
                        keyOriginRef.current = null;
                        if (previous === null) return;
                        const nextKey = event.currentTarget.value.trim();
                        const duplicate = fields.some((field) => field.clientKey !== selected.clientKey && field.key.trim() === nextKey);
                        if (!isDesignerKey(nextKey) || duplicate) {
                          updateSelected({ key: previous });
                          return;
                        }
                        if (nextKey !== event.currentTarget.value) updateSelected({ key: nextKey });
                      }}
                      helperText="Formulas show this key. The stored reference stays the field id."
                    />
                  ) : null}
                  {selected.role === 'input' || selected.role === 'constant' ? (
                    <TextField select size="small" label="Kind" value={selected.kind} disabled={readOnly || !canDesign || selected.valueRestricted} onChange={(event) => updateSelected({ kind: event.target.value })}>
                      <MenuItem value="number">Number</MenuItem>
                      <MenuItem value="boolean">Yes/no</MenuItem>
                    </TextField>
                  ) : null}
                  {valueRoles.has(selected.role) && selected.kind !== 'boolean' ? (
                    <TextField size="small" label="Unit" value={selected.unit} disabled={readOnly || !canDesign} onChange={(event) => updateSelected({ unit: event.target.value })} helperText="Use a unit code, or AMD for a currency amount." />
                  ) : null}
                  {selected.role === 'input' && selected.kind === 'number' ? (
                    <TextField select size="small" label="Decimal places" value={selected.places} disabled={readOnly || !canDesign} onChange={(event) => updateSelected({ places: event.target.value })}>
                      {['0', '1', '2', '3', '4', '5', '6', '7', '8'].map((place) => (
                        <MenuItem key={place} value={place}>
                          {place}
                        </MenuItem>
                      ))}
                    </TextField>
                  ) : null}
                  {selected.role === 'input' ? (
                    <TextField
                      size="small"
                      label={selected.kind === 'boolean' ? 'Default' : 'Default value'}
                      value={selected.valueRestricted ? '' : selected.defaultValue}
                      disabled={readOnly || !canDesign || selected.valueRestricted}
                      placeholder={selected.valueRestricted ? 'Restricted' : ''}
                      onChange={(event) => updateSelected({ defaultValue: event.target.value })}
                      helperText={selected.valueRestricted ? 'Restricted' : 'Exact decimal text. An empty default stays missing.'}
                    />
                  ) : null}
                  {selected.role === 'constant' ? (
                    <TextField
                      size="small"
                      label="Constant value"
                      value={selected.valueRestricted ? '' : selected.constantValue}
                      disabled={readOnly || !canDesign || selected.valueRestricted}
                      placeholder={selected.valueRestricted ? 'Restricted' : ''}
                      onChange={(event) => updateSelected({ constantValue: event.target.value })}
                      helperText={selected.valueRestricted ? 'Restricted' : 'Exact decimal text.'}
                    />
                  ) : null}
                  {selected.role === 'calculated' ? (
                    <>
                      <TextField
                        size="small"
                        label="Formula"
                        value={shownFormula(selected.formula, fields)}
                        disabled={readOnly || !canDesign}
                        multiline
                        minRows={3}
                        onChange={(event) => updateSelected({ formula: bindFormula(event.target.value, identityFields(fields), selected.formula) })}
                        error={Boolean(fieldErrors[selected.key]?.length)}
                        helperText={fieldErrors[selected.key]?.[0] ?? 'Keys are shown here. Saving stores field ids.'}
                      />
                      <TextField
                        select
                        size="small"
                        label="Insert field"
                        value=""
                        disabled={readOnly || !canDesign}
                        onChange={(event) => {
                          const referenced = fields.find((field) => field.clientKey === event.target.value);
                          if (!referenced) return;
                          const current = selected.formula.trim();
                          updateSelected({ formula: current ? `${selected.formula.trimEnd()} {${referenced.clientKey}}` : `{${referenced.clientKey}}` });
                        }}
                      >
                        <MenuItem value="">Choose a field</MenuItem>
                        {fields
                          .filter((field) => field.clientKey !== selected.clientKey && field.key.trim())
                          .map((field) => (
                            <MenuItem key={field.clientKey} value={field.clientKey}>
                              {field.key}
                            </MenuItem>
                          ))}
                      </TextField>
                      <TextField select size="small" label="Rounding mode" value={selected.roundingMode} disabled={readOnly || !canDesign} onChange={(event) => updateSelected({ roundingMode: event.target.value })}>
                        <MenuItem value="">None</MenuItem>
                        <MenuItem value="midpoint_away_from_zero">Nearest, midpoint away from zero</MenuItem>
                        <MenuItem value="away_from_zero">Away from zero</MenuItem>
                        <MenuItem value="toward_zero">Toward zero</MenuItem>
                      </TextField>
                      <TextField size="small" label="Rounding digits" value={selected.roundingDigits} disabled={readOnly || !canDesign} onChange={(event) => updateSelected({ roundingDigits: event.target.value })} helperText="A customer-price output uses 0 digits and AMD." />
                      <Button variant={selected.forCustomerPrice ? 'contained' : 'outlined'} disabled={readOnly || !canDesign} onClick={() => updateSelected({ forCustomerPrice: !selected.forCustomerPrice, roundingDigits: selected.forCustomerPrice ? selected.roundingDigits : '0', roundingMode: selected.roundingMode || 'midpoint_away_from_zero', unit: selected.unit || 'AMD' })}>
                        Customer-price output
                      </Button>
                      {selected.releaseRequired ? (
                        <Typography sx={{ fontSize: tokens.size.body }}>
                          {selected.releaseCurrent
                            ? 'Director authorization is current. A relevant change needs a new authorization before publication.'
                            : 'This output needs a current Director authorization before it can be published.'}
                        </Typography>
                      ) : (
                        <Typography sx={{ fontSize: tokens.size.body }}>This output does not currently require a separate Director release.</Typography>
                      )}
                      {isDirector && !readOnly && selected.fieldId ? (
                        <>
                          {releaseBlocked ? <Typography sx={{ fontSize: tokens.size.body }}>Save or discard template changes before authorizing a release.</Typography> : null}
                          {unconfirmedSave ? (
                            <Button variant="outlined" onClick={() => void discardDraft()} disabled={busy}>
                              Discard
                            </Button>
                          ) : null}
                          <Button variant="outlined" onClick={() => void authorizeRelease(selected.fieldId!)} disabled={busy || releaseBlocked}>
                            Authorize release
                          </Button>
                        </>
                      ) : null}
                    </>
                  ) : null}
                  {selected.role === 'catalog_value' ? (
                    <>
                      <TextField
                        select
                        size="small"
                        label="Catalog field"
                        value={selected.catalogFieldId}
                        disabled={readOnly || !canDesign || catalogChoices.length === 0}
                        onChange={(event) => {
                          const choice = catalogChoices.find((item) => item.fieldId === event.target.value);
                          updateSelected({
                            catalogFieldId: event.target.value,
                            catalogVersionId: choice?.versionId ?? '',
                            unit: choice?.fieldType === 'number' ? choice.unit : selected.unit,
                            bindingReviewed: true,
                            bindingNeedsReview: false,
                          });
                        }}
                      >
                        <MenuItem value="">Choose a field</MenuItem>
                        {catalogChoices.map((choice) => (
                          <MenuItem key={choice.fieldId} value={choice.fieldId}>
                            {choice.label}
                          </MenuItem>
                        ))}
                      </TextField>
                      {selected.bindingNeedsReview ? <Typography sx={{ fontSize: tokens.size.body }}>The catalog binding needs review before publication.</Typography> : null}
                      {selected.bindingNeedsReview && !readOnly ? (
                        <Button
                          variant="outlined"
                          onClick={() => {
                            const choice = catalogChoices.find((item) => item.fieldId === selected.catalogFieldId);
                            if (!choice?.versionId) return;
                            updateSelected({ catalogVersionId: choice.versionId, bindingReviewed: true, bindingNeedsReview: false, unit: choice.fieldType === 'number' ? choice.unit : selected.unit });
                          }}
                        >
                          Bind the current catalog version
                        </Button>
                      ) : null}
                    </>
                  ) : null}
                  {selected.role === 'rate_value' ? (
                    <>
                      <TextField select size="small" label="Rate source" value={selected.rateSourceKind} disabled={readOnly || !canDesign || selected.valueRestricted} onChange={(event) => updateSelected({ rateSourceKind: event.target.value })}>
                        <MenuItem value="supplier_quotation">Supplier quotation</MenuItem>
                        <MenuItem value="internal_rate">Internal rate</MenuItem>
                      </TextField>
                      <TextField select size="small" label="Basis" value={selected.rateBasis} disabled={readOnly || !canDesign || selected.valueRestricted} onChange={(event) => updateSelected({ rateBasis: event.target.value })}>
                        <MenuItem value="unit">Unit rate</MenuItem>
                        <MenuItem value="batch">Batch</MenuItem>
                      </TextField>
                      <TextField
                        size="small"
                        label="Pinned value"
                        value={selected.valueRestricted ? '' : selected.pinnedValue}
                        disabled={readOnly || !canDesign || selected.valueRestricted}
                        placeholder={selected.valueRestricted ? 'Restricted' : ''}
                        onChange={(event) => updateSelected({ pinnedValue: event.target.value })}
                        helperText={selected.valueRestricted ? 'Restricted. Supplier and internal rates stay hidden without supplier-price visibility.' : 'Optional exact decimal text. Price selection is not part of this designer.'}
                      />
                    </>
                  ) : null}
                  {selected.role === 'table_column' ? (
                    <TextField
                      select
                      size="small"
                      label="Table"
                      value={selected.parentFieldId ?? ''}
                      disabled={readOnly || !canDesign}
                      onChange={(event) => updateSelected({ parentFieldId: event.target.value })}
                    >
                      {fields
                        .filter((field) => field.role === 'table')
                        .map((field) => (
                          <MenuItem key={field.clientKey} value={field.fieldId ?? field.clientKey}>
                            {field.label || field.key || 'Table'}
                          </MenuItem>
                        ))}
                    </TextField>
                  ) : null}
                  {valueRoles.has(selected.role) ? (
                    <TextField select size="small" label="Sensitivity" value={selected.sensitivityClass} disabled={readOnly || !canDesign || selected.valueRestricted} onChange={(event) => updateSelected({ sensitivityClass: event.target.value })}>
                      {sensitivities.map(([value, label]) => (
                        <MenuItem key={value || 'none'} value={value}>
                          {label}
                        </MenuItem>
                      ))}
                    </TextField>
                  ) : null}
                  {selected.valueRestricted ? <Typography sx={{ fontSize: tokens.size.body }}>This restricted value stays hidden and is kept when you edit other fields.</Typography> : null}
                  {canDesign && !readOnly ? (
                    <Button color="inherit" disabled={selected.valueRestricted} onClick={() => removeField(selected.clientKey)}>
                      Remove field
                    </Button>
                  ) : null}
                </Box>
              ) : (
                <Typography sx={{ fontSize: tokens.size.body }}>Select a field.</Typography>
              )}
            </Box>
          </Box>
        </Box>
      )}
      <Dialog open={testOpen} onClose={() => setTestOpen(false)} fullWidth maxWidth="sm" transitionDuration={0}>
        <DialogTitle>Test calculation</DialogTitle>
        <DialogContent sx={{ display: 'grid', gap: 1 }}>
          <Typography sx={{ fontSize: tokens.size.body }}>Sample inputs are temporary. This does not save an order calculation, agreed price, receivable, or payment.</Typography>
          {fields
            .filter((field) => field.role === 'input' && !field.valueRestricted && field.fieldId)
            .map((field) => (
              <TextField
                key={field.fieldId}
                size="small"
                label={field.label || field.key}
                value={field.fieldId ? (testInputs[field.fieldId] ?? '') : ''}
                onChange={(event) => setTestInputs((current) => ({ ...current, [field.fieldId!]: event.target.value }))}
                helperText={field.kind === 'boolean' ? 'true or false. Leave empty when the input is missing.' : 'Exact decimal text. Leave empty when the input is missing.'}
              />
            ))}
          {testResult?.testCalculation ? (
            <Box component="section" aria-label="Test calculation results" sx={{ display: 'grid', gap: 0.5 }}>
              <Typography sx={{ fontWeight: 700, fontSize: tokens.size.body }}>Test calculation</Typography>
              {testResult.fields.map((field) => (
                <Typography key={field.fieldId} sx={{ fontSize: tokens.size.body, overflowWrap: 'anywhere' }}>
                  {field.label}: {field.state === 'value' ? `${field.value ?? ''}${field.unit ? ` ${field.unit}` : ''}` : field.message}
                </Typography>
              ))}
            </Box>
          ) : null}
        </DialogContent>
        <DialogActions>
          <Button variant="outlined" onClick={() => setTestOpen(false)}>
            Close
          </Button>
          <Button onClick={() => void runTest()} disabled={busy}>
            Run test
          </Button>
        </DialogActions>
      </Dialog>
      <UnitDialog
        open={unitsOpen}
        units={units}
        busy={busy}
        onClose={() => setUnitsOpen(false)}
        onCreate={async (code, label) => {
          setBusy(true);
          try {
            await client.createUnit(code, label);
            setUnits(await client.listUnits());
            setError(null);
          } catch (caught) {
            setError(failureMessage(caught));
          } finally {
            setBusy(false);
          }
        }}
        onRename={async (unit, label) => {
          setBusy(true);
          try {
            await client.renameUnit(unit.id, label, unit.version);
            setUnits(await client.listUnits());
          } catch (caught) {
            setError(failureMessage(caught));
          } finally {
            setBusy(false);
          }
        }}
        onRetire={async (unit) => {
          setBusy(true);
          try {
            await client.retireUnit(unit.id, unit.version);
            setUnits(await client.listUnits());
          } catch (caught) {
            setError(failureMessage(caught));
          } finally {
            setBusy(false);
          }
        }}
      />
      <Dialog open={guard.pendingTo !== null || pendingVersionId !== null} onClose={stayHere} transitionDuration={0}>
        <DialogTitle>You have unsaved changes</DialogTitle>
        <DialogContent>
          <Typography sx={{ fontSize: tokens.size.body }}>Leave this draft? Unsaved edits will be discarded.</Typography>
        </DialogContent>
        <DialogActions>
          <Button variant="outlined" onClick={stayHere}>
            Stay
          </Button>
          <Button onClick={leaveHere}>Leave</Button>
        </DialogActions>
      </Dialog>
    </Box>
  );

  function moveField(index: number, direction: -1 | 1) {
    setFields((current) => {
      const next = current.slice();
      const target = index + direction;
      const moving = next[index];
      const other = next[target];
      if (!moving || !other) return current;
      next[index] = other;
      next[target] = moving;
      return next;
    });
    clearTest();
  }

  function removeField(clientKey: string) {
    setFields((current) => current.filter((field) => field.clientKey !== clientKey));
    setSelectedKey(null);
    clearTest();
  }
}

function roleLabel(role: string) {
  return roles.find((item) => item[0] === role)?.[1] ?? role;
}

function UnitDialog({
  open,
  units,
  busy,
  onClose,
  onCreate,
  onRename,
  onRetire,
}: {
  open: boolean;
  units: UnitCode[];
  busy: boolean;
  onClose: () => void;
  onCreate: (code: string, label: string) => Promise<void>;
  onRename: (unit: UnitCode, label: string) => Promise<void>;
  onRetire: (unit: UnitCode) => Promise<void>;
}) {
  const [code, setCode] = useState('');
  const [label, setLabel] = useState('');
  return (
    <Dialog open={open} onClose={onClose} fullWidth maxWidth="sm">
      <DialogTitle>Units</DialogTitle>
      <DialogContent sx={{ display: 'grid', gap: 1 }}>
        <Typography sx={{ fontSize: tokens.size.body }}>Codes stay stable. A used code is retired, not deleted. A published template can keep a code it already uses.</Typography>
        {units.map((unit) => (
          <UnitRow key={unit.id} unit={unit} busy={busy} onRename={onRename} onRetire={onRetire} />
        ))}
        <Box sx={{ display: 'flex', gap: 1, flexWrap: 'wrap' }}>
          <TextField size="small" label="Code" value={code} onChange={(event) => setCode(event.target.value)} />
          <TextField size="small" label="Label" value={label} onChange={(event) => setLabel(event.target.value)} />
          <Button
            onClick={() => {
              void onCreate(code.trim(), label.trim()).then(() => {
                setCode('');
                setLabel('');
              });
            }}
            disabled={busy}
          >
            Add unit
          </Button>
        </Box>
      </DialogContent>
      <DialogActions>
        <Button variant="outlined" onClick={onClose}>
          Close
        </Button>
      </DialogActions>
    </Dialog>
  );
}

function UnitRow({
  unit,
  busy,
  onRename,
  onRetire,
}: {
  unit: UnitCode;
  busy: boolean;
  onRename: (unit: UnitCode, label: string) => Promise<void>;
  onRetire: (unit: UnitCode) => Promise<void>;
}) {
  const [label, setLabel] = useState(unit.label);
  return (
    <Box sx={{ display: 'flex', gap: 1, alignItems: 'center', flexWrap: 'wrap', minWidth: 0 }}>
      <Typography sx={{ fontSize: tokens.size.body, minWidth: 80 }}>{unit.code}</Typography>
      <TextField size="small" label="Label" value={label} onChange={(event) => setLabel(event.target.value)} disabled={unit.retired} />
      <Button variant="outlined" disabled={busy || unit.retired} onClick={() => void onRename(unit, label.trim())}>
        Rename
      </Button>
      {unit.retired ? (
        <Typography sx={{ fontSize: tokens.size.body }}>Retired</Typography>
      ) : (
        <Button variant="outlined" disabled={busy} onClick={() => void onRetire(unit)}>
          Retire
        </Button>
      )}
    </Box>
  );
}
