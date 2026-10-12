import { fireEvent, render, screen, within } from '@testing-library/react';
import { MemoryRouter } from 'react-router';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import CssBaseline from '@mui/material/CssBaseline';
import { ThemeProvider } from '@mui/material/styles';
import { ApiRequestError, type CurrentUser } from '../api/client';
import { theme } from '../../theme/theme';
import {
  invalidPartnerEmailMessage,
  createPartnersPermission,
  deactivatePartnersPermission,
  editPartnersPermission,
  viewPartnersPermission,
  type PartnerCompany,
  type PartnerContact,
  type PartnerQuery,
  type PartnersClient,
} from './partnersClient';
import { PartnersPage } from './PartnersPage';

const companyId = '11111111-1111-4111-8111-111111111111';

const company: PartnerCompany = {
  id: companyId,
  name: 'Արարատ',
  phone: '010 111 222',
  email: 'desk@example.test',
  isClient: true,
  isSupplier: false,
  stage: 'established',
  isActive: true,
  version: 1,
  mainContactName: 'Անի Պետրոսյան',
};

const contact: PartnerContact = {
  id: '22222222-2222-4222-8222-222222222222',
  name: 'Անի Պետրոսյան',
  phone: null,
  email: null,
  companyId,
  companyName: 'Արարատ',
  companyIsActive: true,
  isRepresentative: true,
  isClient: false,
  isSupplier: false,
  stage: 'potential',
  isActive: true,
  version: 1,
};

const director: CurrentUser = {
  id: 'user-director',
  username: 'director',
  roles: ['Director'],
  permissions: [viewPartnersPermission, createPartnersPermission, editPartnersPermission, deactivatePartnersPermission],
};

function pageOf<T>(items: T[], page = 1, total = items.length) {
  return { items, page, pageSize: 50, total };
}

function client(companies = pageOf([company]), contacts = pageOf([contact])): PartnersClient {
  return {
    listCompanies: vi.fn(async (query: PartnerQuery) => (query.pageSize === 100 ? pageOf([company], 1, 1) : companies)),
    getCompany: vi.fn(async () => ({ ...company, name: 'Արարատ հյուրանոց', version: 2 })),
    createCompany: vi.fn(async () => company),
    updateCompany: vi.fn(async () => company),
    listContacts: vi.fn(async () => contacts),
    getContact: vi.fn(async () => contact),
    createContact: vi.fn(async () => contact),
    updateContact: vi.fn(async () => contact),
  };
}

function renderPage(user: CurrentUser, api: PartnersClient = client()) {
  render(
    <ThemeProvider theme={theme}>
      <CssBaseline />
      <MemoryRouter>
        <PartnersPage user={user} client={api} />
      </MemoryRouter>
    </ThemeProvider>,
  );
  return api;
}

describe('business partners', () => {
  it('hides the workspace without view permission', () => {
    renderPage({ ...director, permissions: [] });

    expect(screen.getByRole('heading', { name: 'Business partners' })).toBeInTheDocument();
    expect(screen.getByText('You do not have permission to view business partners.')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'New company' })).not.toBeInTheDocument();
  });

  it('lists a company without its internal id', async () => {
    renderPage(director);

    expect(await screen.findByRole('button', { name: 'Edit Արարատ' })).toBeInTheDocument();
    expect(screen.getByText('Անի Պետրոսյան')).toBeInTheDocument();
    expect(screen.getByText('Client')).toBeInTheDocument();
    expect(screen.getByText('Established')).toBeInTheDocument();
    expect(screen.queryByText(companyId)).not.toBeInTheDocument();
    expect(screen.queryByText(/order history/i)).not.toBeInTheDocument();
    expect(screen.queryByText(/balance/i)).not.toBeInTheDocument();
  });

  it('reuses the idempotency key when a create is retried', async () => {
    const user = userEvent.setup();
    const api = client();
    api.createCompany = vi.fn()
      .mockRejectedValueOnce(new ApiRequestError(409, 'IDEMPOTENCY_IN_PROGRESS', 'This request is still being saved. Try again.'))
      .mockResolvedValueOnce(company);
    renderPage(director, api);

    await user.click(await screen.findByRole('button', { name: 'New company' }));
    await user.type(screen.getByLabelText(/^Name/), 'North Press');
    await user.click(screen.getByRole('button', { name: 'Save' }));
    expect(await screen.findByText('This request is still being saved. Try again.')).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Save' }));
    expect(api.createCompany).toHaveBeenCalledTimes(2);
    const firstKey = vi.mocked(api.createCompany).mock.calls[0][1];
    const secondKey = vi.mocked(api.createCompany).mock.calls[1][1];
    expect(firstKey).toBe(secondKey);
    expect(firstKey).toMatch(/^[0-9a-f-]{36}$/i);
    expect(vi.mocked(api.createCompany).mock.calls[0][0].name).toBe('North Press');
  });

  it('requests the next page from the server', async () => {
    const user = userEvent.setup();
    const api = client(pageOf([company], 1, 60));
    api.listCompanies = vi.fn(async (query: PartnerQuery) => (
      query.page === 2 ? pageOf([{ ...company, id: '33333333-3333-4333-8333-333333333333', name: 'Second page' }], 2, 60) : pageOf([company], 1, 60)
    ));
    renderPage(director, api);

    await user.click(await screen.findByRole('button', { name: 'Next' }));
    expect(await screen.findByRole('button', { name: 'Edit Second page' })).toBeInTheDocument();
    expect(api.listCompanies).toHaveBeenCalledWith(expect.objectContaining({ page: 2 }));
  });

  it('shows a conflict and reloads the current company', async () => {
    const user = userEvent.setup();
    const api = client();
    api.updateCompany = vi.fn(async () => {
      throw new ApiRequestError(409, 'CONCURRENCY_CONFLICT', 'This record was changed by someone else. Reload and try again.');
    });
    renderPage(director, api);

    await user.click(await screen.findByRole('button', { name: 'Edit Արարատ' }));
    const name = screen.getByLabelText(/^Name/);
    await user.clear(name);
    await user.type(name, 'Other name');
    await user.click(screen.getByRole('button', { name: 'Save' }));
    expect(await screen.findByText('Someone else saved this record. Your changes were not applied.')).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Reload' }));
    expect(await screen.findByDisplayValue('Արարատ հյուրանոց')).toBeInTheDocument();
    expect(api.getCompany).toHaveBeenCalledWith(companyId);
  });

  it('shows a contact relationship without copying a company role into history', async () => {
    const user = userEvent.setup();
    renderPage(director);

    await user.click(await screen.findByRole('tab', { name: 'Contacts' }));
    expect(await screen.findByRole('button', { name: 'Edit Անի Պետրոսյան' })).toBeInTheDocument();
    expect(screen.getByText("Roles describe this contact's own relationship. They are not copied from a company.")).toBeInTheDocument();
    expect(screen.getByText('Արարատ')).toBeInTheDocument();
    expect(screen.getAllByText('None').length).toBeGreaterThan(0);
    expect(screen.queryByText(/order history/i)).not.toBeInTheDocument();
  });

  it('loads a later company page and searches the company list', async () => {
    const user = userEvent.setup();
    const farId = '44444444-4444-4444-8444-444444444444';
    const api = client();
    api.listCompanies = vi.fn(async (query: PartnerQuery) => {
      if (query.search === 'Far') {
        return pageOf([{ ...company, id: farId, name: 'Far Company' }], 1, 1);
      }
      if (query.page === 2) {
        return pageOf([{ ...company, id: farId, name: 'Far Company' }], 2, 120);
      }
      return pageOf([company], query.page, 120);
    });
    renderPage(director, api);

    await user.click(await screen.findByRole('tab', { name: 'Contacts' }));
    await user.click(await screen.findByRole('combobox', { name: 'Company' }));
    await user.click(await screen.findByRole('option', { name: 'Load more' }));
    await user.click(await screen.findByRole('option', { name: 'Far Company' }));
    expect(api.listContacts).toHaveBeenCalledWith(expect.objectContaining({ companyId: farId, page: 1 }));
    expect(api.listCompanies).toHaveBeenCalledWith(expect.objectContaining({ page: 2, pageSize: 50, active: 'all' }));

    const companyFilter = screen.getByRole('combobox', { name: 'Company' });
    await user.click(companyFilter);
    expect(await screen.findByRole('option', { name: 'All companies' })).toBeInTheDocument();
    fireEvent.change(companyFilter, { target: { value: 'Far' } });
    await vi.waitFor(() => {
      expect(api.listCompanies).toHaveBeenCalledWith(expect.objectContaining({ search: 'Far', active: 'all' }));
    });
  });

  it('rejects a malformed email and leaves the request unsent', async () => {
    const user = userEvent.setup();
    const api = client();
    renderPage(director, api);

    await user.click(await screen.findByRole('button', { name: 'New company' }));
    await user.type(screen.getByLabelText(/^Name/), 'North Press');
    await user.type(screen.getByLabelText(/^Email/), 'desk');
    await user.click(screen.getByRole('button', { name: 'Save' }));
    expect(await screen.findByText(invalidPartnerEmailMessage)).toBeInTheDocument();
    expect(api.createCompany).not.toHaveBeenCalled();
    expect(screen.getByLabelText(/^Email/)).toHaveValue('desk');
  });

  it('discards unsaved edits when Cancel is used', async () => {
    const user = userEvent.setup();
    const api = client();
    renderPage(director, api);

    await user.click(await screen.findByRole('button', { name: 'Edit Արարատ' }));
    const name = screen.getByLabelText(/^Name/);
    await user.clear(name);
    await user.type(name, 'Unsaved name');
    await user.click(screen.getByRole('button', { name: 'Cancel' }));
    expect(screen.queryByLabelText(/^Name/)).not.toBeInTheDocument();
    expect(api.updateCompany).not.toHaveBeenCalled();
    await user.click(screen.getByRole('button', { name: 'Edit Արարատ' }));
    expect(screen.getByLabelText(/^Name/)).toHaveValue('Արարատ');
    expect(screen.getByLabelText(/^Email/)).toHaveValue('desk@example.test');
  });

  it('keeps an inactive company that is outside the loaded page', async () => {
    const user = userEvent.setup();
    const outsideId = '55555555-5555-4555-8555-555555555555';
    const outside: PartnerContact = {
      ...contact,
      companyId: outsideId,
      companyName: 'Far Inactive',
      companyIsActive: false,
    };
    const api = client(pageOf([company]), pageOf([outside]));
    api.listCompanies = vi.fn(async () => pageOf([], 1, 0));
    api.updateContact = vi.fn(async () => outside);
    renderPage(director, api);

    await user.click(await screen.findByRole('tab', { name: 'Contacts' }));
    await user.click(await screen.findByRole('button', { name: 'Edit Անի Պետրոսյան' }));
    const editor = screen.getByRole('region', { name: 'Contact' });
    expect(within(editor).getByRole('combobox', { name: 'Company' })).toHaveValue('Far Inactive (inactive)');
    expect(within(editor).getByText(/This company is inactive. The existing link stays until you choose another company./)).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Save' }));
    expect(api.updateContact).toHaveBeenCalledWith(outside.id, expect.objectContaining({ companyId: outsideId, isRepresentative: true }));
    expect(api.listCompanies).not.toHaveBeenCalledWith(expect.objectContaining({ pageSize: 100 }));
  });
});
