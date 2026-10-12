import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import CssBaseline from '@mui/material/CssBaseline';
import { ThemeProvider } from '@mui/material/styles';
import { ApiRequestError, type CurrentUser } from '../api/client';
import { theme } from '../../theme/theme';
import { ParametersPage } from './ParametersPage';
import {
  manageParametersPermission,
  newFieldVersionMessage,
  viewParametersPermission,
  type CatalogClient,
  type FieldDraft,
  type ParameterCategory,
} from './catalogClient';

const director: CurrentUser = {
  id: 'user-1',
  username: 'director',
  roles: ['Director'],
  permissions: [viewParametersPermission, manageParametersPermission],
};

const emptyClient = (): CatalogClient => ({
  listCategories: vi.fn(async () => []),
  createCategory: vi.fn(),
  renameCategory: vi.fn(),
  removeCategory: vi.fn(),
  reorderCategories: vi.fn(),
  addField: vi.fn(),
  updateField: vi.fn(),
  removeField: vi.fn(),
  reorderFields: vi.fn(),
});

function renderPage(user: CurrentUser, client: CatalogClient) {
  return render(
    <ThemeProvider theme={theme}>
      <CssBaseline />
      <ParametersPage user={user} client={client} />
    </ThemeProvider>,
  );
}

describe('Parameters', () => {
  it('explains the empty list and creates a category', async () => {
    const user = userEvent.setup();
    const created: ParameterCategory = {
      id: 'category-1',
      name: 'Length group',
      kind: 'material',
      sortOrder: 0,
      version: 1,
      archivedAt: null,
      fields: [],
    };
    const client = emptyClient();
    client.createCategory = vi.fn(async () => [created]);
    renderPage(director, client);
    expect(await screen.findByText('No categories yet.')).toBeInTheDocument();
    expect(screen.getByText(/No categories are installed with the application/)).toBeInTheDocument();
    await user.type(screen.getByRole('textbox', { name: 'New category' }), 'Length group');
    await user.click(screen.getByRole('button', { name: 'Create category' }));
    expect(await screen.findByRole('textbox', { name: 'Name for Length group' })).toHaveValue('Length group');
    expect(screen.getByRole('combobox', { name: 'Field type for new field' })).toHaveDisplayValue('Choose field type');
    expect(client.createCategory).toHaveBeenCalledWith('Length group', 'material');
  });

  it('asks for a new version when a used field changes unit', async () => {
    const user = userEvent.setup();
    const category: ParameterCategory = {
      id: 'category-1',
      name: 'Length group',
      kind: 'material',
      sortOrder: 0,
      version: 2,
      archivedAt: null,
      fields: [
        {
          id: 'field-1',
          label: 'Length',
          sortOrder: 0,
          isRequired: true,
          archivedAt: null,
          defaultText: null,
          defaultNumber: null,
          defaultBoolean: null,
          defaultWidth: null,
          defaultHeight: null,
          defaultChoiceId: null,
          versions: [
            {
              id: 'version-1',
              sequence: 1,
              fieldType: 'number',
              unit: 'mm',
              isCurrent: true,
              choices: [],
              values: [{ id: 'value-1', text: null, number: 12, boolean: null, width: null, height: null, choiceId: null }],
            },
          ],
        },
      ],
    };
    const client = emptyClient();
    client.listCategories = vi.fn(async () => [category]);
    client.updateField = vi.fn(async (_category: ParameterCategory, _fieldId: string, draft: FieldDraft) => {
      if (!draft.newVersion) {
        throw new ApiRequestError(400, 'VALIDATION_FAILED', 'One or more fields are invalid.', { unit: [newFieldVersionMessage] });
      }
      return [category];
    });
    renderPage(director, client);
    expect(await screen.findByText('12 mm · version 1')).toBeInTheDocument();
    const unit = screen.getByRole('textbox', { name: 'Unit for Length' });
    await user.clear(unit);
    await user.type(unit, 'cm');
    await user.click(screen.getByRole('button', { name: 'Save Length' }));
    expect(await screen.findByRole('alert')).toHaveTextContent(newFieldVersionMessage);
    await user.click(screen.getByRole('button', { name: 'Save Length as a new version' }));
    expect(client.updateField).toHaveBeenLastCalledWith(
      category,
      'field-1',
      expect.objectContaining({ unit: 'cm', newVersion: true, fieldType: 'number' }),
    );
  });

  it('shows stored values to a viewer and hides changes', async () => {
    const category: ParameterCategory = {
      id: 'category-1',
      name: 'Length group',
      kind: 'material',
      sortOrder: 0,
      version: 3,
      archivedAt: null,
      fields: [
        {
          id: 'field-1',
          label: 'Length',
          sortOrder: 0,
          isRequired: false,
          archivedAt: '2026-10-12T00:00:00Z',
          defaultText: null,
          defaultNumber: null,
          defaultBoolean: null,
          defaultWidth: null,
          defaultHeight: null,
          defaultChoiceId: null,
          versions: [
            {
              id: 'version-1',
              sequence: 1,
              fieldType: 'number',
              unit: 'mm',
              isCurrent: true,
              choices: [],
              values: [{ id: 'value-1', text: null, number: 12, boolean: null, width: null, height: null, choiceId: null }],
            },
          ],
        },
      ],
    };
    const client = emptyClient();
    client.listCategories = vi.fn(async () => [category]);
    const { unmount } = renderPage({ ...director, permissions: [viewParametersPermission] }, client);
    expect(await screen.findByText('12 mm · version 1')).toBeInTheDocument();
    expect(screen.getByText('Archived · Number, mm')).toBeInTheDocument();
    expect(screen.getByText('You can view categories and fields. You cannot change them.')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Create category' })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Save Length' })).not.toBeInTheDocument();
    unmount();
    renderPage({ ...director, permissions: [] }, client);
    expect(screen.getByText('You do not have permission to view parameters.')).toBeInTheDocument();
  });
});
