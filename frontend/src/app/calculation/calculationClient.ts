import { apiRequest } from '../api/client';

export const designTemplatesPermission = 'calculation.design_templates';
export const publishTemplatesPermission = 'calculation.publish_templates';

export type TemplateStatus = 'draft' | 'published' | 'retired';

export type TemplateSummary = {
  id: string;
  name: string;
  draftToken: number | null;
  draftVersionId: string | null;
  publishedVersionId: string | null;
};

export type TemplateElement = {
  fieldId: string;
  key: string | null;
  label: string;
  role: string;
  kind: string | null;
  unit: string | null;
  formula: string | null;
  inputDecimalPlaces: number | null;
  constantValue: string | null;
  defaultValue: string | null;
  pinnedValue: string | null;
  valueRestricted: boolean;
  sensitivityClass: string | null;
  roundingMode: string | null;
  roundingDigits: number | null;
  forCustomerPrice: boolean;
  forEstimatedTotal: boolean;
  catalogFieldId: string | null;
  catalogVersionId: string | null;
  bindingReviewed: boolean;
  bindingNeedsReview: boolean;
  rateSourceKind: string | null;
  rateBasis: string | null;
  parentFieldId: string | null;
  sortOrder: number;
  releaseCurrent: boolean;
  releaseRequired: boolean;
};

export type TemplateVersionSummary = {
  id: string;
  sequence: number;
  status: TemplateStatus;
};

export type TemplateDetail = {
  id: string;
  name: string;
  versionId: string;
  sequence: number;
  status: TemplateStatus;
  token: number | null;
  engineVersion: string;
  elements: TemplateElement[];
  versions: TemplateVersionSummary[];
};

export type TemplateElementWrite = {
  fieldId?: string | null;
  key?: string | null;
  label?: string | null;
  role?: string | null;
  kind?: string | null;
  unit?: string | null;
  formula?: string | null;
  inputDecimalPlaces?: number | null;
  constantValue?: string | null;
  defaultValue?: string | null;
  pinnedValue?: string | null;
  sensitivityClass?: string | null;
  roundingMode?: string | null;
  roundingDigits?: number | null;
  forCustomerPrice?: boolean;
  forEstimatedTotal?: boolean;
  catalogFieldId?: string | null;
  catalogVersionId?: string | null;
  bindingReviewed?: boolean;
  rateSourceKind?: string | null;
  rateBasis?: string | null;
  parentFieldId?: string | null;
  parentKey?: string | null;
  localId?: string | null;
  sortOrder?: number;
};

export type UnitCode = {
  id: string;
  code: string;
  label: string;
  retired: boolean;
  version: number;
};

export type TemplateTestField = {
  fieldId: string;
  key: string | null;
  label: string;
  role: string;
  state: 'value' | 'missing' | 'error' | 'unavailable' | 'awaiting_price';
  value: string | null;
  unit: string | null;
  code: string | null;
  message: string | null;
};

export type TemplateTestResult = {
  testCalculation: boolean;
  versionId: string;
  token: number;
  engineVersion: string;
  fields: TemplateTestField[];
};

export type CalculationClient = {
  listTemplates: () => Promise<TemplateSummary[]>;
  getTemplate: (templateId: string, versionId?: string) => Promise<TemplateDetail>;
  createTemplate: (name: string, elements: TemplateElementWrite[]) => Promise<TemplateDetail>;
  saveDraft: (templateId: string, name: string, token: number, elements: TemplateElementWrite[]) => Promise<TemplateDetail>;
  checkDraft: (templateId: string, name: string, token: number, elements: TemplateElementWrite[]) => Promise<void>;
  publish: (templateId: string, token: number) => Promise<TemplateDetail>;
  revise: (templateId: string) => Promise<TemplateDetail>;
  release: (templateId: string, token: number, fieldId: string) => Promise<TemplateDetail>;
  testDraft: (templateId: string, token: number, inputs: { fieldId: string; value: string }[]) => Promise<TemplateTestResult>;
  listUnits: () => Promise<UnitCode[]>;
  createUnit: (code: string, label: string) => Promise<UnitCode>;
  renameUnit: (unitId: string, label: string, version: number) => Promise<UnitCode>;
  retireUnit: (unitId: string, version: number) => Promise<UnitCode>;
};

function draftBody(name: string, token: number | null, elements: TemplateElementWrite[]) {
  return { name, token, elements };
}

export const calculationClient: CalculationClient = {
  listTemplates: () => apiRequest<TemplateSummary[]>('/api/calculation/templates', 'GET'),
  getTemplate: (templateId, versionId) =>
    apiRequest<TemplateDetail>(
      versionId ? `/api/calculation/templates/${templateId}/versions/${versionId}` : `/api/calculation/templates/${templateId}`,
      'GET',
    ),
  createTemplate: (name, elements) => apiRequest<TemplateDetail>('/api/calculation/templates', 'POST', draftBody(name, null, elements)),
  saveDraft: (templateId, name, token, elements) =>
    apiRequest<TemplateDetail>(`/api/calculation/templates/${templateId}/draft`, 'PUT', draftBody(name, token, elements)),
  checkDraft: (templateId, name, token, elements) =>
    apiRequest<void>(`/api/calculation/templates/${templateId}/checks`, 'POST', draftBody(name, token, elements)),
  publish: (templateId, token) => apiRequest<TemplateDetail>(`/api/calculation/templates/${templateId}/publish`, 'POST', { token }),
  revise: (templateId) => apiRequest<TemplateDetail>(`/api/calculation/templates/${templateId}/revisions`, 'POST', {}),
  release: (templateId, token, fieldId) =>
    apiRequest<TemplateDetail>(`/api/calculation/templates/${templateId}/releases`, 'POST', { token, fieldId }),
  testDraft: (templateId, token, inputs) =>
    apiRequest<TemplateTestResult>(`/api/calculation/templates/${templateId}/test`, 'POST', { token, inputs }),
  listUnits: () => apiRequest<UnitCode[]>('/api/calculation/units', 'GET'),
  createUnit: (code, label) => apiRequest<UnitCode>('/api/calculation/units', 'POST', { code, label }),
  renameUnit: (unitId, label, version) => apiRequest<UnitCode>(`/api/calculation/units/${unitId}`, 'PUT', { label, version }),
  retireUnit: (unitId, version) => apiRequest<UnitCode>(`/api/calculation/units/${unitId}/retire`, 'POST', { version }),
};
