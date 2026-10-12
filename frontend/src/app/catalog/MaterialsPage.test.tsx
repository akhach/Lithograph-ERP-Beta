import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router';
import { describe, expect, it, vi } from 'vitest';
import CssBaseline from '@mui/material/CssBaseline';
import { ThemeProvider } from '@mui/material/styles';
import { ApiRequestError, type CurrentUser } from '../api/client';
import { theme } from '../../theme/theme';
import { MaterialsPage } from './MaterialsPage';
import {
  manageParametersPermission,
  viewParametersPermission,
  type CatalogPage,
  type CategoryOption,
  type ItemDetail,
  type ItemSummary,
  type MaterialsClient,
} from './catalogClient';

const director: CurrentUser = {
  id: 'user-1',
  username: 'director',
  roles: ['Director'],
  permissions: [viewParametersPermission, manageParametersPermission],
};

const paper: ItemSummary = {
  id: 'item-paper',
  name: 'Offset paper',
  kind: 'material',
  categoryId: 'paper',
  categoryName: 'Paper',
  version: 1,
};

const service: ItemSummary = {
  id: 'item-service',
  name: 'Wire binding',
  kind: 'service',
  categoryId: 'finishing',
  categoryName: 'Finishing',
  version: 1,
};

const categories: CatalogPage<CategoryOption> = {
  items: [
    { id: 'paper', name: 'Paper', kind: 'material', archived: false, version: 1 },
    { id: 'finishing', name: 'Finishing', kind: 'service', archived: false, version: 1 },
  ],
  page: 1,
  pageSize: 50,
  total: 2,
};

const detail: ItemDetail = {
  id: paper.id,
  name: paper.name,
  kind: 'material',
  categoryId: 'paper',
  categoryName: 'Paper',
  categoryArchived: false,
  version: 2,
  fields: [
    {
      id: 'weight',
      label: 'Weight',
      sortOrder: 0,
      isRequired: true,
      archived: false,
      defaultText: null,
      defaultNumber: null,
      defaultBoolean: null,
      defaultWidth: null,
      defaultHeight: null,
      defaultChoiceId: null,
      choices: [],
      values: [{
        id: 'weight-value',
        versionId: 'weight-v1',
        sequence: 1,
        fieldType: 'number',
        unit: 'gsm',
        isCurrent: true,
        readOnly: false,
        text: null,
        number: 80,
        boolean: null,
        width: null,
        height: null,
        choiceId: null,
        choiceLabel: null,
      }],
    },
    {
      id: 'length',
      label: 'Length',
      sortOrder: 1,
      isRequired: false,
      archived: true,
      defaultText: null,
      defaultNumber: null,
      defaultBoolean: null,
      defaultWidth: null,
      defaultHeight: null,
      defaultChoiceId: null,
      choices: [],
      values: [{
        id: 'length-value',
        versionId: 'length-v1',
        sequence: 1,
        fieldType: 'number',
        unit: 'mm',
        isCurrent: true,
        readOnly: true,
        text: null,
        number: 12,
        boolean: null,
        width: null,
        height: null,
        choiceId: null,
        choiceLabel: null,
      }],
    },
  ],
};

function pageOf(items: ItemSummary[], total = items.length, page = 1): CatalogPage<ItemSummary> {
  return { items, page, pageSize: 50, total };
}

function renderPage(user: CurrentUser, client: MaterialsClient) {
  return render(
    <ThemeProvider theme={theme}>
      <CssBaseline />
      <MemoryRouter>
        <MaterialsPage user={user} client={client} />
      </MemoryRouter>
    </ThemeProvider>,
  );
}

describe('Materials and services', () => {
  it('filters by category, keeps an archived value read-only, and pages on the server', async () => {
    const user = userEvent.setup();
    const listItems = vi.fn(async (query: { categoryId: string | null; page: number }) => {
      if (query.page === 2) {
        return pageOf([{ ...paper, id: 'item-last', name: 'Roll 051' }], 51, 2);
      }
      const items = query.categoryId === 'paper' ? [paper] : [paper, service];
      return pageOf(items, query.categoryId === 'paper' ? 1 : 51);
    });
    const client: MaterialsClient = {
      listItems,
      getItem: vi.fn(async () => detail),
      createItem: vi.fn(),
      updateItem: vi.fn(async () => {
        throw new ApiRequestError(400, 'VALIDATION_FAILED', 'One or more fields are invalid.', { values: ['Weight is required.'] });
      }),
      listCategoryOptions: vi.fn(async () => categories),
    };
    renderPage(director, client);

    expect(await screen.findByRole('button', { name: 'Offset paper' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Wire binding' })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Add parameter' })).toHaveAttribute('href', '/settings/parameters');
    expect(screen.queryByText(/preview/i)).not.toBeInTheDocument();

    await user.selectOptions(screen.getByRole('combobox', { name: 'Category' }), 'paper');
    expect(await screen.findByRole('button', { name: 'Offset paper' })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Wire binding' })).not.toBeInTheDocument();
    expect(listItems).toHaveBeenCalledWith(expect.objectContaining({ categoryId: 'paper', page: 1 }));

    await user.selectOptions(screen.getByRole('combobox', { name: 'Category' }), '');
    await user.click(await screen.findByRole('button', { name: 'Next page' }));
    expect(listItems).toHaveBeenCalledWith(expect.objectContaining({ page: 2, pageSize: 50 }));
    expect(await screen.findByRole('button', { name: 'Roll 051' })).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'Previous page' }));
    await user.click(await screen.findByRole('button', { name: 'Offset paper' }));
    expect(await screen.findByRole('heading', { name: 'Edit values' })).toBeInTheDocument();
    expect(screen.getByText('12 mm · version 1')).toBeInTheDocument();
    expect(screen.getByText('Length (archived)')).toBeInTheDocument();
    expect(screen.queryByRole('textbox', { name: 'Length' })).not.toBeInTheDocument();
    expect(screen.getByRole('textbox', { name: 'Weight' })).toHaveValue('80');

    await user.clear(screen.getByRole('textbox', { name: 'Weight' }));
    await user.click(screen.getByRole('button', { name: 'Save values' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('Weight is required.');
  });

  it('discards a draft on cancel and asks before leaving it', async () => {
    const user = userEvent.setup({ delay: null });
    const updateItem = vi.fn();
    const binding: ItemDetail = {
      ...detail,
      id: service.id,
      name: service.name,
      kind: 'service',
      categoryId: 'finishing',
      categoryName: 'Finishing',
      fields: [],
    };
    const client: MaterialsClient = {
      listItems: vi.fn(async () => pageOf([paper, service])),
      getItem: vi.fn(async (id: string) => (id === service.id ? binding : detail)),
      createItem: vi.fn(),
      updateItem,
      listCategoryOptions: vi.fn(async () => categories),
    };
    renderPage(director, client);

    await user.click(await screen.findByRole('button', { name: 'Offset paper' }));
    expect(await screen.findByRole('button', { name: 'Close' })).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Close' }));
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    expect(screen.queryByRole('heading', { name: 'Edit values' })).not.toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'Offset paper' }));
    const weight = await screen.findByRole('textbox', { name: 'Weight' });
    await user.clear(weight);
    await user.type(weight, '90');
    await user.click(screen.getByRole('button', { name: 'Cancel' }));
    expect(screen.getByRole('textbox', { name: 'Weight' })).toHaveValue('80');
    expect(updateItem).not.toHaveBeenCalled();

    await user.clear(screen.getByRole('textbox', { name: 'Weight' }));
    await user.type(screen.getByRole('textbox', { name: 'Weight' }), '90');
    await user.click(screen.getByRole('link', { name: 'Add parameter' }));
    expect(await screen.findByRole('dialog', { name: 'You have unsaved changes' })).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Stay' }));
    await waitFor(() => {
      expect(screen.queryByRole('dialog', { name: 'You have unsaved changes' })).not.toBeInTheDocument();
    });
    expect(screen.getByRole('textbox', { name: 'Weight' })).toHaveValue('90');

    await user.click(screen.getByRole('button', { name: 'Wire binding' }));
    expect(await screen.findByRole('dialog', { name: 'You have unsaved changes' })).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Stay' }));
    await waitFor(() => {
      expect(screen.queryByRole('dialog', { name: 'You have unsaved changes' })).not.toBeInTheDocument();
    });
    expect(screen.getByRole('textbox', { name: 'Weight' })).toHaveValue('90');

    await user.click(screen.getByRole('button', { name: 'Close' }));
    await user.click(await screen.findByRole('button', { name: 'Leave' }));
    await waitFor(() => {
      expect(screen.queryByRole('heading', { name: 'Edit values' })).not.toBeInTheDocument();
    });
    expect(updateItem).not.toHaveBeenCalled();
  });

  it('hides the page without catalog permission', () => {
    const client: MaterialsClient = {
      listItems: vi.fn(),
      getItem: vi.fn(),
      createItem: vi.fn(),
      updateItem: vi.fn(),
      listCategoryOptions: vi.fn(),
    };
    renderPage({ ...director, permissions: [] }, client);
    expect(screen.getByText('You do not have permission to view materials and services.')).toBeInTheDocument();
    expect(client.listItems).not.toHaveBeenCalled();
  });
});
