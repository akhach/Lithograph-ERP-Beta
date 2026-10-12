import { apiRequest } from '../api/client';

export const viewSellingPricePermission = 'sales.view_selling_price';

export const historyPageSize = 20;

export type HistorySubject = 'company' | 'contact';

export type HistoryView = 'company' | 'handled' | 'personal';

export type HistoryKind = 'project' | 'standalone' | 'project-order';

export type PartnerHistoryItem = {
  kind: HistoryKind;
  id: string;
  title: string;
  referenceNumber: string;
  quantity: number | null;
  description: string | null;
  orderTypeName: string | null;
  derivedStatus: string;
  recordedAt: string;
  deadline: string | null;
  projectId: string | null;
  projectTitle: string | null;
  projectReferenceNumber: string | null;
  agreedTotal?: number | null;
  agreedCurrency?: string | null;
};

export type PartnerHistoryPage = {
  subjectKind: HistorySubject;
  subjectId: string;
  subjectName: string;
  subjectActive: boolean;
  view: HistoryView;
  companyId: string | null;
  companyName: string | null;
  companyHistoryAvailable: boolean;
  companyHistoryNote: string;
  items: PartnerHistoryItem[];
  page: number;
  pageSize: number;
  total: number;
  timeZone: string;
  pricingNote?: string | null;
};

export type PartnerHistoryChildPage = {
  projectId: string;
  items: PartnerHistoryItem[];
  page: number;
  pageSize: number;
  total: number;
};

export type PartnerHistoryQuery = {
  subject: HistorySubject;
  id: string;
  view: HistoryView;
  search: string;
  page: number;
  pageSize: number;
};

export type PartnerHistoryClient = {
  listHistory: (query: PartnerHistoryQuery) => Promise<PartnerHistoryPage>;
  listChildren: (projectId: string, query: PartnerHistoryQuery) => Promise<PartnerHistoryChildPage>;
};

function historyParams(query: PartnerHistoryQuery): URLSearchParams {
  const params = new URLSearchParams({
    subject: query.subject,
    id: query.id,
    view: query.view,
    page: String(query.page),
    pageSize: String(query.pageSize),
  });
  if (query.search.trim().length > 0) {
    params.set('search', query.search.trim());
  }
  return params;
}

export const partnerHistoryClient: PartnerHistoryClient = {
  listHistory: (query) => apiRequest<PartnerHistoryPage>(`/api/work/partner-history?${historyParams(query)}`, 'GET'),
  listChildren: (projectId, query) =>
    apiRequest<PartnerHistoryChildPage>(`/api/work/partner-history/projects/${projectId}/orders?${historyParams(query)}`, 'GET'),
};
