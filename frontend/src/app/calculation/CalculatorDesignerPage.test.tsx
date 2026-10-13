import { act, render, screen, waitFor, within } from '@testing-library/react';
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

function stubClient(overrides: Partial<CalculationClient> = {}): CalculationClient {
  return {
    listTemplates: async () => [{ id: draft.id, name: draft.name, draftToken: 4, draftVersionId: draft.versionId, publishedVersionId: 'version-published' }],
    getTemplate: async () => draft,
    createTemplate: async () => draft,
    saveDraft: async () => draft,
    checkDraft: async () => undefined,
    publish: async () => draft,
    revise: async () => draft,
    release: async () => draft,
    testDraft: async () => {
      throw new Error('unused');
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
    ...overrides,
  };
}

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
    expect(savedElements.find((item) => item.key === 'area')?.formula).toBe('{f-width} * 2');
    expect(screen.getByLabelText('Label')).toHaveValue('Sheet area');
    expect(screen.getByRole('alert')).toHaveTextContent('One or more fields are invalid.');

    await user.click(screen.getByRole('button', { name: 'Test calculation' }));
    expect(screen.getByText('Save or discard unsaved changes before testing.')).toBeInTheDocument();
  });

  it('keeps another field’s references when a key is cleared and retyped', async () => {
    const user = userEvent.setup();
    const area = element({
      fieldId: 'f-product',
      key: 'product',
      label: 'Product',
      role: 'calculated',
      formula: '{f-width} * {f-s}',
      sortOrder: 2,
    });
    const narrow: TemplateDetail = {
      ...draft,
      name: 'Span',
      elements: [
        element({ fieldId: 'f-width', key: 'width', label: 'Width', role: 'input', sortOrder: 0 }),
        element({ fieldId: 'f-s', key: 's', label: 'Side', role: 'input', sortOrder: 1 }),
        area,
      ],
    };
    let savedFormula = '';
    let savedWidthId = '';
    let savedSideKey = '';
    const reloaded: TemplateDetail = {
      ...narrow,
      token: 5,
      elements: [
        element({ fieldId: 'f-width', key: 'span', label: 'Width', role: 'input', sortOrder: 0 }),
        element({ fieldId: 'f-s', key: 's', label: 'Side', role: 'input', sortOrder: 1 }),
        element({ ...area, formula: '{f-width} * {f-s}' }),
      ],
    };
    const client: CalculationClient = {
      listTemplates: async () => [{ id: narrow.id, name: narrow.name, draftToken: 4, draftVersionId: narrow.versionId, publishedVersionId: 'version-published' }],
      getTemplate: async () => reloaded,
      createTemplate: async () => narrow,
      saveDraft: async (_id, _name, _token, elements) => {
        savedFormula = elements.find((item) => item.key === 'product')?.formula ?? '';
        savedWidthId = elements.find((item) => item.key === 'span')?.fieldId ?? '';
        savedSideKey = elements.find((item) => item.fieldId === 'f-s')?.key ?? '';
        return reloaded;
      },
      checkDraft: async () => undefined,
      publish: async () => narrow,
      revise: async () => narrow,
      release: async () => narrow,
      testDraft: async () => {
        throw new Error('unused');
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
    await user.click(await screen.findByRole('button', { name: /Span/ }));
    const layout = screen.getByRole('region', { name: 'Template layout' });
    await user.click(within(layout).getByRole('button', { name: 'Select Width' }));
    const key = screen.getByLabelText('Key');
    await user.clear(key);
    await user.type(key, 'span');
    await user.tab();
    await user.click(within(layout).getByRole('button', { name: 'Select Product' }));
    expect(screen.getByLabelText('Formula')).toHaveValue('span * s');
    await user.click(screen.getByRole('button', { name: 'Save' }));
    expect(savedWidthId).toBe('f-width');
    expect(savedSideKey).toBe('s');
    expect(savedFormula).toBe('{f-width} * {f-s}');
    await user.click(within(screen.getByRole('region', { name: 'Template layout' })).getByRole('button', { name: 'Select Product' }));
    expect(screen.getByLabelText('Formula')).toHaveValue('span * s');
    await user.click(within(screen.getByRole('region', { name: 'Template layout' })).getByRole('button', { name: 'Select Side' }));
    expect(screen.getByLabelText('Key')).toHaveValue('s');
  });

  it('cancels a cleared, duplicate, or invalid key without moving another field', async () => {
    const user = userEvent.setup();
    const narrow: TemplateDetail = {
      ...draft,
      name: 'Span',
      elements: [
        element({ fieldId: 'f-width', key: 'width', label: 'Width', role: 'input', sortOrder: 0 }),
        element({ fieldId: 'f-s', key: 's', label: 'Side', role: 'input', sortOrder: 1 }),
        element({ fieldId: 'f-product', key: 'product', label: 'Product', role: 'calculated', formula: '{f-width} * {f-s}', sortOrder: 2 }),
      ],
    };
    renderDesigner(stubClient({ getTemplate: async () => narrow, listTemplates: async () => [{ id: narrow.id, name: narrow.name, draftToken: 4, draftVersionId: narrow.versionId, publishedVersionId: null }] }));
    await user.click(await screen.findByRole('button', { name: /Span/ }));
    const layout = screen.getByRole('region', { name: 'Template layout' });

    await user.click(within(layout).getByRole('button', { name: 'Select Width' }));
    const key = screen.getByLabelText('Key');
    await user.clear(key);
    await user.tab();
    expect(screen.getByLabelText('Key')).toHaveValue('width');

    await user.clear(screen.getByLabelText('Key'));
    await user.type(screen.getByLabelText('Key'), 's');
    await user.tab();
    expect(screen.getByLabelText('Key')).toHaveValue('width');

    await user.clear(screen.getByLabelText('Key'));
    await user.type(screen.getByLabelText('Key'), 'sum');
    await user.tab();
    expect(screen.getByLabelText('Key')).toHaveValue('width');

    await user.click(within(layout).getByRole('button', { name: 'Select Side' }));
    expect(screen.getByLabelText('Key')).toHaveValue('s');
    await user.click(within(layout).getByRole('button', { name: 'Select Product' }));
    expect(screen.getByLabelText('Formula')).toHaveValue('width * s');
  });

  it('asks before replacing a dirty draft with the published version', async () => {
    const user = userEvent.setup();
    const published: TemplateDetail = {
      ...draft,
      name: 'Notebooks published',
      versionId: 'version-published',
      sequence: 1,
      status: 'published',
      token: null,
      elements: [
        element({ fieldId: 'f-width', key: 'width', label: 'Width', role: 'input', sortOrder: 0 }),
        element({ fieldId: 'f-area', key: 'area', label: 'Area', role: 'calculated', formula: '{f-width} * 5', sortOrder: 1 }),
      ],
    };
    const loads: Array<string | undefined> = [];
    renderDesigner(
      stubClient({
        getTemplate: async (_id, versionId) => {
          loads.push(versionId);
          return versionId === 'version-published' ? published : draft;
        },
      }),
    );
    await user.click(await screen.findByRole('button', { name: /Notebooks/ }));
    const layout = screen.getByRole('region', { name: 'Template layout' });
    await user.clear(screen.getByLabelText('Template name'));
    await user.type(screen.getByLabelText('Template name'), 'Notebooks edited');
    await user.click(within(layout).getByRole('button', { name: 'Select Width' }));
    await user.clear(screen.getByLabelText('Label'));
    await user.type(screen.getByLabelText('Label'), 'Breadth');
    await user.click(within(layout).getByRole('button', { name: 'Select Area' }));
    const formula = screen.getByLabelText('Formula');
    await user.clear(formula);
    await user.type(formula, 'width * 2 + 1');

    await user.click(screen.getByRole('button', { name: 'Draft 2' }));
    expect(screen.queryByRole('dialog', { name: 'You have unsaved changes' })).not.toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'Published 1' }));
    const dialog = await screen.findByRole('dialog', { name: 'You have unsaved changes' });
    expect(loads).toEqual([undefined]);
    await user.click(within(dialog).getByRole('button', { name: 'Stay' }));
    expect(screen.queryByRole('dialog', { name: 'You have unsaved changes' })).not.toBeInTheDocument();
    expect(screen.getByLabelText('Template name')).toHaveValue('Notebooks edited');
    expect(within(layout).getByRole('button', { name: 'Select Breadth' })).toBeInTheDocument();
    expect(screen.getByLabelText('Formula')).toHaveValue('width * 2 + 1');
    expect(screen.getByLabelText('Version status')).toHaveTextContent('Draft');

    await user.click(screen.getByRole('button', { name: 'Published 1' }));
    await user.click(within(await screen.findByRole('dialog', { name: 'You have unsaved changes' })).getByRole('button', { name: 'Leave' }));
    expect(await screen.findByLabelText('Version status')).toHaveTextContent('Published');
    expect(screen.getByLabelText('Template name')).toHaveValue('Notebooks published');
    expect(screen.getByText('Published version. Revise to edit a new draft. This version stays as published.')).toBeInTheDocument();
    await user.click(within(screen.getByRole('region', { name: 'Template layout' })).getByRole('button', { name: 'Select Area' }));
    expect(screen.getByLabelText('Formula')).toHaveValue('width * 5');
    expect(loads).toEqual([undefined, 'version-published']);
  });

  it('ignores an older version load after a newer selection', async () => {
    const user = userEvent.setup();
    const versions: TemplateDetail['versions'] = [
      { id: 'version-published', sequence: 1, status: 'published' },
      { id: 'version-1', sequence: 2, status: 'draft' },
      { id: 'version-retired', sequence: 3, status: 'retired' },
    ];
    const opened: TemplateDetail = { ...draft, versions };
    const retired: TemplateDetail = {
      ...opened,
      name: 'Notebooks retired',
      versionId: 'version-retired',
      sequence: 3,
      status: 'retired',
      token: null,
    };
    const published: TemplateDetail = {
      ...opened,
      name: 'Notebooks published',
      versionId: 'version-published',
      sequence: 1,
      status: 'published',
      token: null,
    };
    let resolvePublished: (value: TemplateDetail) => void = () => undefined;
    let publishedStarted = false;
    renderDesigner(
      stubClient({
        getTemplate: (_id, versionId) => {
          if (versionId === 'version-published') {
            publishedStarted = true;
            return new Promise<TemplateDetail>((resolve) => {
              resolvePublished = resolve;
            });
          }
          if (versionId === 'version-retired') return Promise.resolve(retired);
          return Promise.resolve(opened);
        },
      }),
    );
    await user.click(await screen.findByRole('button', { name: /Notebooks/ }));
    await user.click(screen.getByRole('button', { name: 'Published 1' }));
    expect(publishedStarted).toBe(true);
    await user.click(screen.getByRole('button', { name: 'Retired 3' }));
    expect(await screen.findByText('Retired version. It cannot be edited.')).toBeInTheDocument();
    await act(async () => {
      resolvePublished(published);
      await Promise.resolve();
    });
    expect(screen.getByLabelText('Version status')).toHaveTextContent('Retired');
    expect(screen.getByLabelText('Template name')).toHaveValue('Notebooks retired');
  });

  it('blocks release authorization until a saved token is current', async () => {
    const user = userEvent.setup();
    const releases: { token: number; fieldId: string }[] = [];
    let saveCount = 0;
    renderDesigner(
      stubClient({
        saveDraft: async (_id, name) => {
          saveCount += 1;
          return { ...draft, name, token: 8 };
        },
        release: async (_id, token, fieldId) => {
          releases.push({ token, fieldId });
          return { ...draft, name: 'Notebooks saved', token: 8 };
        },
      }),
    );
    await user.click(await screen.findByRole('button', { name: /Notebooks/ }));
    const layout = screen.getByRole('region', { name: 'Template layout' });
    await user.click(within(layout).getByRole('button', { name: 'Select Width' }));
    await user.type(screen.getByLabelText('Default value'), '4');
    await user.click(within(layout).getByRole('button', { name: 'Select Area' }));
    await user.type(screen.getByLabelText('Formula'), ' + 1');
    expect(screen.getByText('Save or discard template changes before authorizing a release.')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Authorize release' })).toBeDisabled();
    expect(releases).toEqual([]);

    await user.clear(screen.getByLabelText('Template name'));
    await user.type(screen.getByLabelText('Template name'), 'Notebooks saved');
    await user.click(screen.getByRole('button', { name: 'Save' }));
    expect(saveCount).toBe(1);
    expect(releases).toEqual([]);
    await user.click(within(screen.getByRole('region', { name: 'Template layout' })).getByRole('button', { name: 'Select Area' }));
    expect(screen.queryByText('Save or discard template changes before authorizing a release.')).not.toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Authorize release' }));
    expect(releases).toEqual([{ token: 8, fieldId: 'f-area' }]);
  });

  it('keeps unsaved edits when a save conflicts and does not authorize that state', async () => {
    const user = userEvent.setup();
    const releases: number[] = [];
    renderDesigner(
      stubClient({
        saveDraft: async () => {
          throw new ApiRequestError(409, 'CONCURRENCY_CONFLICT', 'This record was changed by someone else. Reload and try again.');
        },
        release: async (_id, token) => {
          releases.push(token);
          return draft;
        },
      }),
    );
    await user.click(await screen.findByRole('button', { name: /Notebooks/ }));
    const layout = screen.getByRole('region', { name: 'Template layout' });
    await user.click(within(layout).getByRole('button', { name: 'Select Area' }));
    const formula = screen.getByLabelText('Formula');
    await user.clear(formula);
    await user.type(formula, 'width * 3');
    await user.click(screen.getByRole('button', { name: 'Save' }));
    expect(screen.getByRole('alert')).toHaveTextContent('This record was changed by someone else. Reload and try again.');
    expect(screen.getByLabelText('Formula')).toHaveValue('width * 3');
    expect(screen.getByText('Save or discard template changes before authorizing a release.')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Authorize release' })).toBeDisabled();
    expect(releases).toEqual([]);
  });

  it('keeps release disabled after a conflicting save until the draft is reloaded', async () => {
    const user = userEvent.setup();
    const releases: number[] = [];
    renderDesigner(
      stubClient({
        saveDraft: async () => {
          throw new ApiRequestError(409, 'CONCURRENCY_CONFLICT', 'This record was changed by someone else. Reload and try again.');
        },
        release: async (_id, token) => {
          releases.push(token);
          return draft;
        },
      }),
    );
    await user.click(await screen.findByRole('button', { name: /Notebooks/ }));
    const layout = screen.getByRole('region', { name: 'Template layout' });
    await user.click(within(layout).getByRole('button', { name: 'Select Area' }));
    const formula = screen.getByLabelText('Formula');
    expect(formula).toHaveValue('width * 2');
    await user.clear(formula);
    await user.type(formula, 'width * 3');
    await user.click(screen.getByRole('button', { name: 'Save' }));
    expect(screen.getByRole('alert')).toHaveTextContent('This record was changed by someone else. Reload and try again.');

    await user.clear(screen.getByLabelText('Formula'));
    await user.type(screen.getByLabelText('Formula'), 'width * 2');
    expect(screen.getByLabelText('Formula')).toHaveValue('width * 2');
    expect(screen.getByText('Save or discard template changes before authorizing a release.')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Authorize release' })).toBeDisabled();
    expect(releases).toEqual([]);

    await user.click(screen.getByRole('button', { name: 'Discard' }));
    await waitFor(() => {
      expect(screen.queryByLabelText('Formula')).not.toBeInTheDocument();
    });
    await user.click(within(screen.getByRole('region', { name: 'Template layout' })).getByRole('button', { name: 'Select Area' }));
    expect(screen.queryByText('Save or discard template changes before authorizing a release.')).not.toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Authorize release' })).toBeEnabled();
    await user.click(screen.getByRole('button', { name: 'Authorize release' }));
    expect(releases).toEqual([4]);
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
