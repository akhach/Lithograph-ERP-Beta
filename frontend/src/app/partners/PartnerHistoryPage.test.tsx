import { fireEvent, render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter, Route, Routes } from 'react-router';
import { describe, expect, it, vi } from 'vitest';
import { ThemeProvider } from '@mui/material/styles';
import type { CurrentUser } from '../api/client';
import { theme } from '../../theme/theme';
import { viewWorkPermission } from '../work/workClient';
import { PartnerHistoryPage } from './PartnerHistoryPage';
import { viewPartnersPermission, type PartnerCompany, type PartnerContact, type PartnersClient } from './partnersClient';
import {
  type PartnerHistoryClient,
  type PartnerHistoryItem,
  type PartnerHistoryPage as HistoryPage,
} from './partnerHistoryClient';

const companyId = '11111111-1111-4111-8111-111111111111';
const contactId = '22222222-2222-4222-8222-222222222222';
const projectId = '33333333-3333-4333-8333-333333333333';
const childId = '44444444-4444-4444-8444-444444444444';
const orderId = '55555555-5555-4555-8555-555555555555';

const user: CurrentUser = {
  id: 'user-1',
  username: 'director',
  roles: ['Director'],
  permissions: [viewPartnersPermission, viewWorkPermission],
};

const company: PartnerCompany = {
  id: companyId,
  name: 'North Press',
  phone: '010 111 222',
  email: 'desk@example.test',
  isClient: true,
  isSupplier: false,
  stage: 'established',
  isActive: true,
  version: 1,
  mainContactName: null,
};

const contact: PartnerContact = {
  id: contactId,
  name: 'Nareh Desk',
  phone: null,
  email: null,
  companyId,
  companyName: 'North Press',
  companyIsActive: true,
  isRepresentative: true,
  isClient: false,
  isSupplier: false,
  stage: 'potential',
  isActive: true,
  version: 1,
};

function item(partial: Partial<PartnerHistoryItem> & Pick<PartnerHistoryItem, 'id' | 'kind' | 'title'>): PartnerHistoryItem {
  return {
    referenceNumber: 'ORD-2026-000001',
    quantity: partial.kind === 'project' ? null : 2,
    description: partial.kind === 'project' ? null : 'Matte cover',
    orderTypeName: partial.kind === 'project' ? null : 'Brochure',
    derivedStatus: 'in_production',
    recordedAt: '2026-10-11T10:00:00.000Z',
    deadline: null,
    projectId: null,
    projectTitle: null,
    projectReferenceNumber: null,
    ...partial,
  };
}

function historyPage(items: PartnerHistoryItem[], extra: Partial<HistoryPage> = {}): HistoryPage {
  return {
    subjectKind: 'company',
    subjectId: companyId,
    subjectName: 'North Press',
    subjectActive: true,
    view: 'company',
    companyId,
    companyName: 'North Press',
    companyHistoryAvailable: true,
    companyHistoryNote: 'Company history is the work for North Press.',
    items,
    page: 1,
    pageSize: 20,
    total: items.length,
    timeZone: 'Asia/Yerevan',
    ...extra,
  };
}

function renderHistory(
  partners: Partial<PartnersClient>,
  history: Partial<PartnerHistoryClient>,
  entry: string,
) {
  const partnerApi = {
    listCompanies: vi.fn(),
    getCompany: vi.fn(async () => company),
    createCompany: vi.fn(),
    updateCompany: vi.fn(),
    listContacts: vi.fn(),
    getContact: vi.fn(async () => contact),
    createContact: vi.fn(),
    updateContact: vi.fn(),
    ...partners,
  };
  const historyApi = {
    listHistory: vi.fn(async () => historyPage([])),
    listChildren: vi.fn(async () => ({ projectId, items: [], page: 1, pageSize: 20, total: 0 })),
    ...history,
  };
  render(
    <ThemeProvider theme={theme}>
      <MemoryRouter initialEntries={[entry]}>
        <Routes>
          <Route path="/partners/companies/:companyId" element={<PartnerHistoryPage user={user} subject="company" partners={partnerApi} history={historyApi} />} />
          <Route path="/partners/contacts/:contactId" element={<PartnerHistoryPage user={user} subject="contact" partners={partnerApi} history={historyApi} />} />
          <Route path="/orders/:orderId" element={<div>Order details</div>} />
          <Route path="/projects/:projectId" element={<div>Project details</div>} />
        </Routes>
      </MemoryRouter>
    </ThemeProvider>,
  );
  return historyApi;
}

describe('partner history', () => {
  it('shows company work once, expands project orders, and keeps the return path', async () => {
    const userEventApi = userEvent.setup();
    const project = item({
      id: projectId,
      kind: 'project',
      title: 'Lobby refresh',
      referenceNumber: 'PRJ-2026-000001',
      agreedTotal: 260000,
      agreedCurrency: 'AMD',
    });
    const standalone = item({
      id: orderId,
      kind: 'standalone',
      title: 'Window graphic',
      referenceNumber: 'ORD-2026-000009',
      agreedTotal: 150000,
      agreedCurrency: 'AMD',
    });
    const child = item({ id: childId, kind: 'project-order', title: 'Cover', projectId, projectTitle: 'Lobby refresh' });
    const historyApi = renderHistory({}, {
      listHistory: vi.fn(async () => historyPage([project, standalone], { total: 25, pageSize: 20 })),
      listChildren: vi.fn(async () => ({ projectId, items: [child], page: 2, pageSize: 1, total: 3 })),
    }, `/partners/companies/${companyId}`);

    expect(await screen.findByRole('heading', { name: 'North Press' })).toBeInTheDocument();
    expect(screen.getByText('Company history is the work for North Press.')).toBeInTheDocument();
    expect(screen.queryByText('Pricing not available yet')).not.toBeInTheDocument();
    expect(screen.getByText('Agreed price 150,000 AMD')).toBeInTheDocument();
    expect(screen.getByText('Agreed price 260,000 AMD')).toBeInTheDocument();
    expect(screen.getByText('Specifications: Matte cover')).toBeInTheDocument();
    expect(screen.getByText('Quantity 2')).toBeInTheDocument();
    expect(screen.queryByText('Cover')).not.toBeInTheDocument();
    expect(screen.queryByText(/paid/i)).not.toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Lobby refresh' })).toHaveAttribute(
      'href',
      `/projects/${projectId}?historyReturn=${encodeURIComponent(`/partners/companies/${companyId}`)}`,
    );

    await userEventApi.click(screen.getByRole('button', { name: 'Show orders' }));
    expect(await screen.findByRole('link', { name: 'Cover' })).toHaveAttribute(
      'href',
      expect.stringContaining(`/orders/${childId}?historyReturn=`),
    );
    expect(historyApi.listChildren).toHaveBeenCalledWith(projectId, expect.objectContaining({ page: 1, view: 'company' }));
    expect(screen.getByText('ORD-2026-000001')).toBeInTheDocument();
    expect(within(screen.getByRole('article', { name: 'Cover' })).queryByText(/Agreed price/)).not.toBeInTheDocument();
    await userEventApi.click(within(screen.getByRole('group', { name: 'History pages' })).getByRole('button', { name: 'Next' }));
    expect(historyApi.listHistory).toHaveBeenCalledWith(expect.objectContaining({ page: 2 }));
  });

  it('keeps company history separate from personal orders and hides pricing without the note', async () => {
    const unlinked: PartnerContact = { ...contact, companyId: null, companyName: null, companyIsActive: null, isClient: true };
    const personal = item({ id: orderId, kind: 'standalone', title: 'Garen card' });
    const historyApi = renderHistory({ getContact: vi.fn(async () => unlinked) }, {
      listHistory: vi.fn(async (query) => historyPage(
        query.view === 'personal' ? [personal] : [],
        {
          subjectKind: 'contact',
          subjectId: contactId,
          subjectName: 'Nareh Desk',
          view: query.view,
          companyId: null,
          companyName: null,
          companyHistoryAvailable: false,
          companyHistoryNote: 'This contact is not linked to a company, so there is no company history.',
          pricingNote: undefined,
        },
      )),
    }, `/partners/contacts/${contactId}`);

    expect(await screen.findByRole('heading', { name: 'Nareh Desk' })).toBeInTheDocument();
    expect(screen.getByText('This contact is not linked to a company, so there is no company history.')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Company history' })).toBeDisabled();
    expect(await screen.findByText('Garen card')).toBeInTheDocument();
    expect(screen.queryByText('Window graphic')).not.toBeInTheDocument();
    expect(screen.queryByText('Pricing not available yet')).not.toBeInTheDocument();
    expect(historyApi.listHistory).toHaveBeenCalledWith(expect.objectContaining({ view: 'personal', id: contactId }));

    fireEvent.change(screen.getByRole('textbox', { name: 'Search this history' }), { target: { value: 'card' } });
    expect(historyApi.listHistory).toHaveBeenCalledWith(expect.objectContaining({ search: 'card', page: 1, view: 'personal' }));
  });
});
