import { apiRequest } from '../api/client';

export const viewParametersPermission = 'catalog.view_parameters';
export const manageParametersPermission = 'catalog.manage_parameters';

export const newFieldVersionMessage =
  'This field has stored values. Save a new version so those values keep the current type and unit.';

export type CategoryKind = 'material' | 'service';

export type FieldType = 'text' | 'number' | 'choice' | 'dimensions' | 'yes_no';

export type FieldChoice = {
  id: string;
  label: string;
  sortOrder: number;
  archivedAt: string | null;
};

export type StoredFieldValue = {
  id: string;
  text: string | null;
  number: number | null;
  boolean: boolean | null;
  width: number | null;
  height: number | null;
  choiceId: string | null;
  itemId?: string | null;
};

export type FieldVersion = {
  id: string;
  sequence: number;
  fieldType: FieldType;
  unit: string | null;
  isCurrent: boolean;
  choices: FieldChoice[];
  values: StoredFieldValue[];
};

export type ParameterField = {
  id: string;
  label: string;
  sortOrder: number;
  isRequired: boolean;
  archivedAt: string | null;
  defaultText: string | null;
  defaultNumber: number | null;
  defaultBoolean: boolean | null;
  defaultWidth: number | null;
  defaultHeight: number | null;
  defaultChoiceId: string | null;
  versions: FieldVersion[];
};

export type ParameterCategory = {
  id: string;
  name: string;
  kind: CategoryKind;
  sortOrder: number;
  version: number;
  archivedAt: string | null;
  fields: ParameterField[];
};

export type ChoiceDraft = {
  id: string | null;
  label: string;
  isDefault: boolean;
};

export type FieldDraft = {
  label: string;
  fieldType: FieldType | '';
  unit: string;
  isRequired: boolean;
  newVersion: boolean;
  defaultText: string;
  defaultNumber: string;
  defaultBoolean: boolean | null;
  defaultWidth: string;
  defaultHeight: string;
  choices: ChoiceDraft[];
};

export type CatalogClient = {
  listCategories: () => Promise<ParameterCategory[]>;
  createCategory: (name: string, kind: CategoryKind) => Promise<ParameterCategory[]>;
  renameCategory: (category: ParameterCategory, name: string) => Promise<ParameterCategory[]>;
  removeCategory: (category: ParameterCategory) => Promise<ParameterCategory[]>;
  reorderCategories: (kind: CategoryKind, categories: ParameterCategory[]) => Promise<ParameterCategory[]>;
  addField: (category: ParameterCategory, draft: FieldDraft) => Promise<ParameterCategory[]>;
  updateField: (category: ParameterCategory, fieldId: string, draft: FieldDraft) => Promise<ParameterCategory[]>;
  removeField: (category: ParameterCategory, fieldId: string) => Promise<ParameterCategory[]>;
  reorderFields: (category: ParameterCategory, fieldIds: string[]) => Promise<ParameterCategory[]>;
};

function fieldBody(category: ParameterCategory, draft: FieldDraft) {
  return {
    expectedVersion: category.version,
    label: draft.label,
    fieldType: draft.fieldType,
    unit: draft.unit.trim() ? draft.unit.trim() : null,
    isRequired: draft.isRequired,
    newVersion: draft.newVersion,
    defaultText: draft.defaultText.trim() ? draft.defaultText.trim() : null,
    defaultNumber: draft.defaultNumber.trim() ? Number(draft.defaultNumber) : null,
    defaultBoolean: draft.defaultBoolean,
    defaultWidth: draft.defaultWidth.trim() ? Number(draft.defaultWidth) : null,
    defaultHeight: draft.defaultHeight.trim() ? Number(draft.defaultHeight) : null,
    defaultChoiceId: null,
    choices: draft.fieldType === 'choice' ? draft.choices.map((choice) => ({ id: choice.id, label: choice.label, isDefault: choice.isDefault })) : [],
  };
}

export const catalogClient: CatalogClient = {
  listCategories: () => apiRequest<ParameterCategory[]>('/api/catalog/categories', 'GET'),
  createCategory: (name, kind) => apiRequest<ParameterCategory[]>('/api/catalog/categories', 'POST', { name, kind }),
  renameCategory: (category, name) =>
    apiRequest<ParameterCategory[]>(`/api/catalog/categories/${category.id}`, 'PUT', { name, expectedVersion: category.version }),
  removeCategory: (category) =>
    apiRequest<ParameterCategory[]>(`/api/catalog/categories/${category.id}/remove`, 'POST', { expectedVersion: category.version }),
  reorderCategories: (kind, categories) =>
    apiRequest<ParameterCategory[]>('/api/catalog/categories/order', 'PUT', {
      kind,
      items: categories.map((category) => ({ id: category.id, expectedVersion: category.version })),
    }),
  addField: (category, draft) => apiRequest<ParameterCategory[]>(`/api/catalog/categories/${category.id}/fields`, 'POST', fieldBody(category, draft)),
  updateField: (category, fieldId, draft) =>
    apiRequest<ParameterCategory[]>(`/api/catalog/categories/${category.id}/fields/${fieldId}`, 'PUT', fieldBody(category, draft)),
  removeField: (category, fieldId) =>
    apiRequest<ParameterCategory[]>(`/api/catalog/categories/${category.id}/fields/${fieldId}/remove`, 'POST', { expectedVersion: category.version }),
  reorderFields: (category, fieldIds) =>
    apiRequest<ParameterCategory[]>(`/api/catalog/categories/${category.id}/fields/order`, 'PUT', {
      expectedVersion: category.version,
      fieldIds,
    }),
};

export type CatalogPage<T> = {
  items: T[];
  page: number;
  pageSize: number;
  total: number;
};

export type ItemQuery = {
  search: string;
  kind: 'all' | CategoryKind;
  categoryId: string | null;
  page: number;
  pageSize: 50 | 100;
};

export type CategoryOption = {
  id: string;
  name: string;
  kind: CategoryKind;
  archived: boolean;
  version: number;
};

export type ItemSummary = {
  id: string;
  name: string;
  kind: CategoryKind;
  categoryId: string;
  categoryName: string;
  version: number;
};

export type ItemChoice = {
  id: string;
  label: string;
  archived: boolean;
};

export type ItemStoredValue = {
  id: string | null;
  versionId: string;
  sequence: number;
  fieldType: FieldType;
  unit: string | null;
  isCurrent: boolean;
  readOnly: boolean;
  text: string | null;
  number: number | null;
  boolean: boolean | null;
  width: number | null;
  height: number | null;
  choiceId: string | null;
  choiceLabel: string | null;
};

export type ItemField = {
  id: string;
  label: string;
  sortOrder: number;
  isRequired: boolean;
  archived: boolean;
  defaultText: string | null;
  defaultNumber: number | null;
  defaultBoolean: boolean | null;
  defaultWidth: number | null;
  defaultHeight: number | null;
  defaultChoiceId: string | null;
  choices: ItemChoice[];
  values: ItemStoredValue[];
};

export type ItemDetail = {
  id: string;
  name: string;
  kind: CategoryKind;
  categoryId: string;
  categoryName: string;
  categoryArchived: boolean;
  version: number;
  fields: ItemField[];
};

export type ItemValueInput = {
  fieldId: string;
  versionId: string;
  text: string | null;
  number: number | null;
  boolean: boolean | null;
  width: number | null;
  height: number | null;
  choiceId: string | null;
};

export type MaterialsClient = {
  listItems: (query: ItemQuery) => Promise<CatalogPage<ItemSummary>>;
  getItem: (id: string) => Promise<ItemDetail>;
  createItem: (name: string, categoryId: string, values: ItemValueInput[]) => Promise<ItemDetail>;
  updateItem: (item: ItemDetail, name: string, values: ItemValueInput[]) => Promise<ItemDetail>;
  listCategoryOptions: (kind: ItemQuery['kind'], search: string, includeArchived: boolean, page: number) => Promise<CatalogPage<CategoryOption>>;
};

function itemQuery(query: ItemQuery) {
  const params = new URLSearchParams({
    search: query.search,
    kind: query.kind,
    page: String(query.page),
    pageSize: String(query.pageSize),
  });
  if (query.categoryId) {
    params.set('categoryId', query.categoryId);
  }
  return params;
}

export const materialsClient: MaterialsClient = {
  listItems: (query) => apiRequest<CatalogPage<ItemSummary>>(`/api/catalog/items?${itemQuery(query)}`, 'GET'),
  getItem: (id) => apiRequest<ItemDetail>(`/api/catalog/items/${id}`, 'GET'),
  createItem: (name, categoryId, values) => apiRequest<ItemDetail>('/api/catalog/items', 'POST', { name, categoryId, values }),
  updateItem: (item, name, values) =>
    apiRequest<ItemDetail>(`/api/catalog/items/${item.id}`, 'PUT', {
      name,
      categoryId: item.categoryId,
      expectedVersion: item.version,
      values,
    }),
  listCategoryOptions: (kind, search, includeArchived, page) => {
    const params = new URLSearchParams({
      search,
      kind,
      includeArchived: String(includeArchived),
      page: String(page),
      pageSize: '50',
    });
    return apiRequest<CatalogPage<CategoryOption>>(`/api/catalog/category-options?${params}`, 'GET');
  },
};
