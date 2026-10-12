import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import CssBaseline from '@mui/material/CssBaseline';
import { ThemeProvider } from '@mui/material/styles';
import { MemoryRouter } from 'react-router';
import { theme } from '../../theme/theme';
import { describe, expect, it } from 'vitest';
import { ApiRequestError, type CurrentUser } from '../api/client';
import { CalculatorDesignerPage } from './CalculatorDesignerPage';
import type { CalculationClient, TemplateDetail, TemplateElement, TemplateElementWrite, TemplateTestResult } from './calculationClient';

const director: CurrentUser = {
  id: 'user-1',
  username: 'director',
  roles: ['Director'],
  permissions: ['calculation.design_templates', 'calculation.publish_templates', 'sales.view_selling_price', 'purchasing.view_supplier_prices'],
};

function element(patch: Partial<TemplateElement> & Pick<TemplateElement, 'fieldId' | 'key' | 'label' | 'role'>): TemplateElement {
  return {
    kind: 'number',
    unit: null,
    formula: null,
    inputDecimalPlaces: patch.role === 'input' ? 0 : null,
    constantValue: null,
    defaultValue: null,
    pinnedValue: null,
    valueRestricted: false,
    sensitivityClass: null,
    roundingMode: null,
    roundingDigits: null,
    forCustomerPrice: false,
    catalogFieldId: null,
    catalogVersionId: null,
    bindingReviewed: false,
    bindingNeedsReview: false,
    rateSourceKind: null,
    rateBasis: null,
    parentFieldId: null,
    sortOrder: 0,
    releaseCurrent: false,
    releaseRequired: false,
    ...patch,
  };
}

const draft: TemplateDetail = {
  id: 'template-1',
  name: 'Notebooks',
  versionId: 'version-1',
  sequence: 1,
  status: 'draft',
  token: 4,
  engineVersion: '2.0',
  versions: [
    { id: 'version-published', sequence: 1, status: 'published' },
    { id: 'version-1', sequence: 2, status: 'draft' },
  ],
  elements: [
    element({ fieldId: 'f-width', key: 'width', label: 'Width', role: 'input', sortOrder: 0 }),
    element({ fieldId: 'f-area', key: 'area', label: 'Area', role: 'calculated', formula: '{f-width} * 2', sortOrder: 1 }),
    element({
      fieldId: 'f-rate',
      key: 'rate',
      label: 'Supplier rate',
      role: 'rate_value',
      unit: 'AMD',
      valueRestricted: true,
      pinnedValue: '424242.125',
      rateSourceKind: 'supplier_quotation',
      rateBasis: 'unit',
      sortOrder: 2,
    }),
  ],
};

function renderDesigner(client: CalculationClient) {
  return render(
    <ThemeProvider theme={theme}>
      <CssBaseline />
      <MemoryRouter>
        <CalculatorDesignerPage user={director} client={client} catalogs={{ listCategories: async () => [] }} />
      </MemoryRouter>
    </ThemeProvider>,
  );
}

describe('Calculator designer', () => {
  it('saves keys for display, keeps field ids, and protects a dirty draft', async () => {
    const user = userEvent.setup();
    let savedElements: TemplateElementWrite[] = [];
    const client: CalculationClient = {
      listTemplates: async () => [{ id: draft.id, name: draft.name, draftToken: 4, draftVersionId: draft.versionId, publishedVersionId: 'version-published' }],
      getTemplate: async () => draft,
      createTemplate: async () => draft,
      saveDraft: async (_id, _name, _token, elements) => {
        savedElements = elements;
        throw new ApiRequestError(400, 'VALIDATION_FAILED', 'One or more fields are invalid.', { area: ['The formula could not be read.'] });
      },
      checkDraft: async () => undefined,
      publish: async () => draft,
      revise: async () => draft,
      release: async () => draft,
      testDraft: async () => {
        throw new Error('The test ran against a dirty draft.');
      },
      listUnits: async () => [],
      createUnit: async () => {
        throw new Error('unused');
      },
      renameUnit: async () => {
        throw new Error('unused');
      },
      retireUnit: async () => {
        throw new Error('unused');
      },
    };
    renderDesigner(client);
    await user.click(await screen.findByRole('button', { name: /Notebooks/ }));

    expect(screen.getByRole('region', { name: 'Components' })).toBeInTheDocument();
    expect(screen.getByRole('region', { name: 'Template layout' })).toBeInTheDocument();
    expect(screen.getByRole('region', { name: 'Field settings' })).toBeInTheDocument();
    expect(screen.getByLabelText('Version status')).toHaveTextContent('Draft');
    expect(screen.getByText('This draft does not change the published version until you publish it.')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Preview' })).not.toBeInTheDocument();
    expect(screen.queryByText(/example values/i)).not.toBeInTheDocument();
    expect(screen.queryByText('424242.125')).not.toBeInTheDocument();

    const layout = screen.getByRole('region', { name: 'Template layout' });
    await user.click(within(layout).getByRole('button', { name: 'Select Area' }));
    expect(screen.getByLabelText('Formula')).toHaveValue('width * 2');
    await user.click(within(layout).getByRole('button', { name: 'Select Width' }));
    const key = screen.getByLabelText('Key');
    await user.clear(key);
    await user.type(key, 'span');
    await user.tab();
    await user.click(within(layout).getByRole('button', { name: 'Select Area' }));
    expect(screen.getByLabelText('Formula')).toHaveValue('span * 2');

    const label = screen.getByLabelText('Label');
    await user.clear(label);
    await user.type(label, 'Sheet area');
    await user.click(screen.getByRole('button', { name: 'Save' }));
    expect(savedElements.find((item) => item.key === 'span')?.fieldId).toBe('f-width');
    expect(savedElements.find((item) => item.key === 'area')?.formula).toBe('span * 2');
    expect(screen.getByLabelText('Label')).toHaveValue('Sheet area');
    expect(screen.getByRole('alert')).toHaveTextContent('One or more fields are invalid.');

    await user.click(screen.getByRole('button', { name: 'Test calculation' }));
    expect(screen.getByText('Save or discard unsaved changes before testing.')).toBeInTheDocument();
  });

  it('runs an explicit test and drops the result when the draft changes', async () => {
    const user = userEvent.setup();
    const result: TemplateTestResult = {
      testCalculation: true,
      versionId: draft.versionId,
      token: 4,
      engineVersion: '2.0',
      fields: [
        { fieldId: 'f-area', key: 'area', label: 'Area', role: 'calculated', state: 'missing', value: null, unit: null, code: null, message: 'A required input has no value.' },
      ],
    };
    let tested = false;
    const client: CalculationClient = {
      listTemplates: async () => [{ id: draft.id, name: draft.name, draftToken: 4, draftVersionId: draft.versionId, publishedVersionId: 'version-published' }],
      getTemplate: async () => draft,
      createTemplate: async () => draft,
      saveDraft: async () => draft,
      checkDraft: async () => undefined,
      publish: async () => draft,
      revise: async () => draft,
      release: async () => draft,
      testDraft: async () => {
        tested = true;
        return result;
      },
      listUnits: async () => [],
      createUnit: async () => {
        throw new Error('unused');
      },
      renameUnit: async () => {
        throw new Error('unused');
      },
      retireUnit: async () => {
        throw new Error('unused');
      },
    };
    renderDesigner(client);
    await user.click(await screen.findByRole('button', { name: /Notebooks/ }));
    await user.click(screen.getByRole('button', { name: 'Test calculation' }));
    const dialog = await screen.findByRole('dialog', { name: 'Test calculation' });
    await user.click(within(dialog).getByRole('button', { name: 'Run test' }));
    expect(tested).toBe(true);
    expect(within(dialog).getByRole('region', { name: 'Test calculation results' })).toHaveTextContent('Test calculation');
    expect(within(dialog).getByText(/A required input has no value/)).toBeInTheDocument();
    await user.click(within(dialog).getByRole('button', { name: 'Close' }));
    const layout = await screen.findByRole('region', { name: 'Template layout' });
    await user.click(within(layout).getByRole('button', { name: 'Select Width' }));
    await user.type(screen.getByLabelText('Label'), 'x');
    await user.click(screen.getByRole('button', { name: 'Test calculation' }));
    expect(screen.getByText('Save or discard unsaved changes before testing.')).toBeInTheDocument();
    expect(screen.queryByText('A required input has no value.')).not.toBeInTheDocument();
  });
});
