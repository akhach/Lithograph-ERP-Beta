import { apiFormRequest, apiRequest } from '../api/client';

export const viewWorkPermission = 'work.view_work';
export const createWorkPermission = 'work.create_work';
export const editWorkPermission = 'work.edit_work';
export const manageOrderTypesPermission = 'work.manage_order_types';
export const finishWorkPermission = 'work.finish_work';
export const reopenWorkPermission = 'work.reopen_work';
export const cancelWorkPermission = 'work.cancel_work';
export const uploadFilesPermission = 'files.upload';

export type OrderView = 'gallery' | 'list';

export type OrderGroupBy = 'deadline' | 'status';

export type OrderQuery = {
  search: string;
  inProgress: boolean;
  assignedToMe: boolean;
  page: number;
  pageSize: 50 | 100;
  groupBy: OrderGroupBy;
};

export type OrderAssignee = {
  initials: string;
  avatarColor: string;
  fullName: string;
};

export type OrderListItem = {
  id: string;
  recordType: 'order' | 'project';
  referenceNumber: string;
  title: string;
  clientName: string;
  derivedStatus: string;
  deadline: string | null;
  isUrgent: boolean;
  assignee: OrderAssignee | null;
  projectTitle: string | null;
  projectReferenceNumber: string | null;
  settlementState: string;
  subsection: string | null;
  overdue: boolean;
  previewFileId: string | null;
  version: number;
  agreedTotal?: number | null;
  agreedCurrency?: string | null;
};

export type OrderListGroup = {
  id: string;
  total: number;
  items: OrderListItem[];
};

export type OrderListPage = {
  items: OrderListItem[];
  page: number;
  pageSize: number;
  total: number;
  assignment: 'ready' | 'unlinked';
  groupBy: OrderGroupBy | null;
  groups: OrderListGroup[] | null;
  serverNow: string;
  timeZone: string;
  defaultDeadlineTime: string;
};

export type OrderMoveRequest = {
  version: number;
  mode: OrderGroupBy;
  target: string;
  deadline: string | null;
};

export type OrderMoveResult = {
  id: string;
  version: number;
  deadline: string | null;
  isUrgent: boolean;
  workState: string;
  changed: boolean;
};

export type WorkClient = {
  listOrders: (query: OrderQuery) => Promise<OrderListPage>;
  moveOrder?: (orderId: string, request: OrderMoveRequest) => Promise<OrderMoveResult>;
  getOrder?: (orderId: string) => Promise<OrderDetail>;
};

export type OrderParty = {
  kind: string;
  id: string;
  name: string;
};

export type OrderRepresentative = OrderParty & {
  isActive: boolean;
  linkedToCustomer: boolean;
};

export type CompanyContact = {
  id: string;
  name: string;
};

export type CompanyContactPage = {
  items: CompanyContact[];
  page: number;
  pageSize: number;
  total: number;
};

export type TeamMember = {
  role: string;
  employeeId: string;
  employeeName: string;
  employeeIsActive: boolean;
  initials: string;
  avatarColor: string;
};

export type ActivityEntry = {
  id: string;
  actorUserId: string;
  actorName: string;
  action: string;
  summary: string;
  at: string;
};

export type FolderLink = {
  id: string;
  label: string;
  folderPath: string;
  fileName: string | null;
  sortOrder: number;
};

export type OrderImage = {
  fileId: string;
  mediaType: string;
  width: number;
  height: number;
  sortOrder: number;
};

export type ChecklistAssignee = {
  employeeId: string;
  fullName: string;
  initials: string;
  avatarColor: string;
  isActive: boolean;
};

export type ChecklistItem = {
  id: string;
  parentId: string | null;
  sortOrder: number;
  text: string;
  completed: boolean;
  notes: string | null;
  folderPath: string | null;
  fileName: string | null;
  assignees: ChecklistAssignee[];
};

export type UploadedImage = {
  id: string;
  mediaType: string;
  width: number;
  height: number;
};

export type OrderDetail = {
  id: string;
  referenceNumber: string;
  kind: 'standalone' | 'project';
  projectId: string | null;
  projectReferenceNumber: string | null;
  customer: OrderParty;
  representative: OrderRepresentative | null;
  orderTypeId: string;
  orderTypeName: string;
  title: string;
  description: string | null;
  quantity: number;
  workState: string;
  workFinishedAt: string | null;
  cancelledAt: string | null;
  cancellationReason: string | null;
  deadline: string | null;
  isUrgent: boolean;
  settlementState: string;
  derivedStatus: string;
  version: number;
  team: TeamMember[];
  activity: ActivityEntry[];
  folders: FolderLink[];
  timeZone: string;
  defaultDeadlineTime: string;
  images: OrderImage[];
  checklist: ChecklistItem[];
  canApprovePrice?: boolean;
  agreedPrice?: AgreedPrice | null;
  receivable?: WorkReceivable | null;
};

export type AgreedPriceVersion = {
  id: string;
  sequence: number;
  amount: number;
  currency: string;
  taxTreatment: string;
  reason: string | null;
  agreedAt: string;
  sourceKind?: string;
  calculationResultId?: string | null;
  outputFieldId?: string | null;
};

export type AgreedPrice = {
  sequence: number;
  amount: number;
  currency: string;
  taxTreatment: string;
  cancellationTreatmentPending: boolean;
  history: AgreedPriceVersion[];
};

export type AgreedPriceInput = {
  expectedSequence: number;
  expectedOrderVersion: number;
  amount: number;
  currency: string;
  taxTreatment: string;
  reason: string | null;
  creditConfirmation?: string | null;
};

export type CreditPreviewLine = {
  receiptId: string;
  accountName: string | null;
  amount: number;
  postingSequence: number;
};

export type CreditPreview = {
  currentAmount: number;
  proposedAmount: number;
  currency: string;
  allocatedAmount: number;
  excessAmount: number;
  customerName: string;
  statement: string;
  noMovement: string;
  releases: CreditPreviewLine[];
  confirmation: string | null;
};

export type AcceptCalculationPriceInput = {
  expectedSequence: number;
  expectedOrderVersion: number;
  calculationResultId: string;
  outputFieldId: string;
  taxTreatment: string;
  reason: string | null;
  creditConfirmation?: string | null;
};

export type PriceApproval = {
  versionId: string;
  orderId: string | null;
  projectId: string | null;
  sequence: number;
};

export type ProjectAgreedPriceInput = {
  expectedSequence: number;
  expectedProjectVersion: number;
  amount: number;
  currency: string;
  taxTreatment: string;
  reason: string | null;
  creditConfirmation?: string | null;
};

export type OrderCreate = {
  kind: 'standalone' | 'project';
  projectId: string | null;
  customerKind: 'company' | 'contact' | null;
  customerId: string | null;
  representativeContactId: string | null;
  orderTypeId: string;
  title: string;
  description: string | null;
  quantity: number;
  workState: string;
  deadline: string | null;
  isUrgent: boolean;
  team: { role: string; employeeId: string }[];
  folders: { label: string; folderPath: string; fileName: string | null }[];
  images: { fileId: string }[];
  checklist: OrderUpdate['checklist'];
};

export type CreationClock = {
  timeZone: string;
  defaultDeadlineTime: string;
};

export type EligibleProject = {
  id: string;
  referenceNumber: string;
  title: string;
  customer: OrderParty;
  workFinished: boolean;
  team: TeamMember[];
};

export type EligibleProjectPage = {
  items: EligibleProject[];
  page: number;
  pageSize: number;
  total: number;
};

export type OrderUpdate = {
  representativeContactId: string | null;
  orderTypeId: string;
  title: string;
  description: string | null;
  quantity: number;
  workState: string;
  deadline: string | null;
  isUrgent: boolean;
  team: { role: string; employeeId: string }[];
  folders: { label: string; folderPath: string; fileName: string | null }[];
  images: { fileId: string }[];
  checklist: {
    id: string;
    parentId: string | null;
    text: string;
    completed: boolean;
    notes: string | null;
    folderPath: string | null;
    fileName: string | null;
    employeeIds: string[];
  }[];
  version: number;
};

export type OrderTypeOption = {
  id: string;
  name: string;
  isActive: boolean;
  version: number;
  calculatorTemplateId?: string | null;
};

export type AssignmentCandidate = {
  id: string;
  fullName: string;
  initials: string;
  avatarColor: string;
};

export type OrderDetailsClient = {
  getOrder: (orderId: string) => Promise<OrderDetail>;
  updateOrder: (orderId: string, body: OrderUpdate) => Promise<OrderDetail>;
  finishOrder: (orderId: string, version: number) => Promise<OrderDetail>;
  reopenOrder: (orderId: string, version: number, reason: string) => Promise<OrderDetail>;
  cancelOrder: (orderId: string, version: number, reason: string) => Promise<OrderDetail>;
  agreePrice?: (orderId: string, body: AgreedPriceInput, idempotencyKey: string) => Promise<OrderDetail>;
  previewOrderCredit?: (orderId: string, body: AgreedPriceInput) => Promise<CreditPreview>;
  acceptCalculationPrice?: (orderId: string, body: AcceptCalculationPriceInput, idempotencyKey: string) => Promise<OrderDetail>;
  previewCalculationCredit?: (orderId: string, body: AcceptCalculationPriceInput) => Promise<CreditPreview>;
  resolvePriceApproval?: (idempotencyKey: string) => Promise<PriceApproval>;
  listOrderTypes: () => Promise<OrderTypeOption[]>;
  listAssignmentCandidates: () => Promise<AssignmentCandidate[]>;
  searchCompanyContacts: (companyId: string, search: string, page: number, pageSize: number) => Promise<CompanyContactPage>;
  uploadImage: (file: File) => Promise<UploadedImage>;
};

export type OrderCreationMatch = {
  id: string;
  referenceNumber: string;
  version: number;
};

export type WorkReceivable = {
  obligationId?: string;
  amount: number;
  currency: string;
  cancellationTreatment: string;
  adjustments: { id: string; delta: number; reason: string; priceVersionId: string | null }[];
};

export type ProjectParty = {
  kind: string;
  id: string;
  name: string;
};

export type ProjectDetail = {
  id: string;
  referenceNumber: string;
  customer: ProjectParty;
  representative: ProjectParty | null;
  title: string;
  description: string | null;
  deadline: string | null;
  isUrgent: boolean;
  workFinishedAt: string | null;
  cancelledAt: string | null;
  cancellationReason: string | null;
  settlementState: string;
  derivedStatus: string;
  version: number;
  team: TeamMember[];
  activity: ActivityEntry[];
  images: OrderImage[];
  folders: FolderLink[];
  timeZone: string;
  defaultDeadlineTime: string;
  finishedChildCount: number;
  unfinishedChildCount: number;
  cancelledChildCount: number;
  canApprovePrice?: boolean;
  agreedPrice?: AgreedPrice | null;
  receivable?: WorkReceivable | null;
};

export type ProjectListItem = {
  id: string;
  referenceNumber: string;
  title: string;
  customerName: string;
  deadline: string | null;
  isUrgent: boolean;
  assigneeName: string | null;
  assigneeInitials: string | null;
  assigneeColor: string | null;
  finishedChildCount: number;
  unfinishedChildCount: number;
  cancelledChildCount: number;
  derivedStatus: string;
  settlementState: string;
};

export type ProjectListPage = {
  items: ProjectListItem[];
  page: number;
  pageSize: number;
  total: number;
};

export type ProjectOrderCard = {
  id: string;
  referenceNumber: string;
  title: string;
  workState: string;
  derivedStatus: string;
  assigneeName: string | null;
  assigneeInitials: string | null;
  assigneeColor: string | null;
  previewFileId: string | null;
};

export type ProjectOrderPage = {
  items: ProjectOrderCard[];
  page: number;
  pageSize: number;
  total: number;
  finishedCount: number;
  unfinishedCount: number;
  cancelledCount: number;
};

export type ProjectWriteBody = {
  customerKind?: string;
  customerId?: string;
  title: string;
  description: string | null;
  deadline: string | null;
  isUrgent: boolean;
  team: { role: string; employeeId: string }[];
  folders: { label: string; folderPath: string; fileName: string | null }[];
  images: { fileId: string }[];
  representativeContactId: string | null;
  version?: number;
};

export type ProjectClient = {
  listProjects: (search: string, page: number, pageSize: number) => Promise<ProjectListPage>;
  getProject: (projectId: string) => Promise<ProjectDetail>;
  listProjectOrders: (projectId: string, search: string, page: number, pageSize: number) => Promise<ProjectOrderPage>;
  createProject: (body: ProjectWriteBody, idempotencyKey: string) => Promise<ProjectDetail>;
  resolveProjectCreation: (idempotencyKey: string) => Promise<OrderCreationMatch>;
  updateProject: (projectId: string, body: ProjectWriteBody) => Promise<ProjectDetail>;
  finishProject: (projectId: string, version: number) => Promise<ProjectDetail>;
  reopenProject: (projectId: string, version: number, reason: string) => Promise<ProjectDetail>;
  cancelProject: (projectId: string, version: number, reason: string) => Promise<ProjectDetail>;
  agreeProjectPrice?: (projectId: string, body: ProjectAgreedPriceInput, idempotencyKey: string) => Promise<ProjectDetail>;
  previewProjectCredit?: (projectId: string, body: ProjectAgreedPriceInput) => Promise<CreditPreview>;
  resolvePriceApproval?: (idempotencyKey: string) => Promise<PriceApproval>;
  listAssignmentCandidates: () => Promise<AssignmentCandidate[]>;
  searchCompanyContacts: (companyId: string, search: string, page: number, pageSize: number) => Promise<CompanyContactPage>;
  uploadImage: (file: File) => Promise<UploadedImage>;
  readClock: () => Promise<CreationClock>;
};

export type NewOrderClient = OrderDetailsClient & {
  readClock: () => Promise<CreationClock>;
  searchProjects: (search: string, page: number, pageSize: number) => Promise<EligibleProjectPage>;
  createOrder: (body: OrderCreate, idempotencyKey: string) => Promise<OrderDetail>;
  resolveOrderCreation: (idempotencyKey: string) => Promise<OrderCreationMatch>;
  getProject: (projectId: string) => Promise<ProjectDetail>;
};

export type OrderTypeClient = {
  listOrderTypes: () => Promise<OrderTypeOption[]>;
  createOrderType: (name: string, isActive: boolean) => Promise<OrderTypeOption>;
  updateOrderType: (orderType: OrderTypeOption, name: string, isActive: boolean) => Promise<OrderTypeOption>;
};

function queryString(query: OrderQuery): string {
  const params = new URLSearchParams();
  if (query.search.trim().length > 0) {
    params.set('search', query.search);
  }
  params.set('inProgress', String(query.inProgress));
  params.set('assignedToMe', String(query.assignedToMe));
  params.set('page', String(query.page));
  params.set('pageSize', String(query.pageSize));
  if (query.inProgress) {
    params.set('groupBy', query.groupBy);
  }
  return params.toString();
}

export const workClient: WorkClient & NewOrderClient & OrderTypeClient & ProjectClient = {
  listOrders: (query) => apiRequest<OrderListPage>(`/api/work/orders?${queryString(query)}`, 'GET'),
  moveOrder: (orderId, request) => apiRequest<OrderMoveResult>(`/api/work/orders/${orderId}/move`, 'POST', request),
  getOrder: (orderId) => apiRequest<OrderDetail>(`/api/work/orders/${orderId}`, 'GET'),
  updateOrder: (orderId, body) => apiRequest<OrderDetail>(`/api/work/orders/${orderId}`, 'PUT', body),
  finishOrder: (orderId, version) => apiRequest<OrderDetail>(`/api/work/orders/${orderId}/finish`, 'POST', { reason: '', version }),
  reopenOrder: (orderId, version, reason) => apiRequest<OrderDetail>(`/api/work/orders/${orderId}/reopen`, 'POST', { reason, version }),
  cancelOrder: (orderId, version, reason) => apiRequest<OrderDetail>(`/api/work/orders/${orderId}/cancel`, 'POST', { reason, version }),
  agreePrice: (orderId, body, idempotencyKey) =>
    apiRequest<OrderDetail>(`/api/work/orders/${orderId}/agreed-price`, 'POST', body, { 'Idempotency-Key': idempotencyKey }),
  previewOrderCredit: (orderId, body) =>
    apiRequest<CreditPreview>(`/api/work/orders/${orderId}/agreed-price/credit-preview`, 'POST', body),
  acceptCalculationPrice: (orderId, body, idempotencyKey) =>
    apiRequest<OrderDetail>(`/api/work/orders/${orderId}/agreed-price/calculation`, 'POST', body, { 'Idempotency-Key': idempotencyKey }),
  previewCalculationCredit: (orderId, body) =>
    apiRequest<CreditPreview>(`/api/work/orders/${orderId}/agreed-price/calculation/credit-preview`, 'POST', body),
  resolvePriceApproval: (idempotencyKey) =>
    apiRequest<PriceApproval>(`/api/work/price-approvals/${idempotencyKey}`, 'GET'),
  listOrderTypes: () => apiRequest<OrderTypeOption[]>('/api/work/order-types', 'GET'),
  listAssignmentCandidates: () => apiRequest<AssignmentCandidate[]>('/api/work/assignment-candidates', 'GET'),
  searchCompanyContacts: (companyId, search, page, pageSize) => {
    const params = new URLSearchParams({
      companyId,
      page: String(page),
      pageSize: String(pageSize),
    });
    if (search.trim().length > 0) {
      params.set('search', search.trim());
    }
    return apiRequest<CompanyContactPage>(`/api/work/company-contacts?${params}`, 'GET');
  },
  uploadImage: (file) => {
    const form = new FormData();
    form.append('file', file);
    return apiFormRequest<UploadedImage>('/api/files', form);
  },
  readClock: () => apiRequest<CreationClock>('/api/work/creation-clock', 'GET'),
  searchProjects: (search, page, pageSize) => {
    const params = new URLSearchParams({ page: String(page), pageSize: String(pageSize) });
    if (search.trim().length > 0) {
      params.set('search', search.trim());
    }
    return apiRequest<EligibleProjectPage>(`/api/work/eligible-projects?${params}`, 'GET');
  },
  createOrder: (body, idempotencyKey) =>
    apiRequest<OrderDetail>('/api/work/orders', 'POST', body, { 'Idempotency-Key': idempotencyKey }),
  resolveOrderCreation: (idempotencyKey) =>
    apiRequest<OrderCreationMatch>(`/api/work/order-creations/${idempotencyKey}`, 'GET'),
  getProject: (projectId) => apiRequest<ProjectDetail>(`/api/work/projects/${projectId}`, 'GET'),
  listProjects: (search, page, pageSize) => {
    const params = new URLSearchParams({ page: String(page), pageSize: String(pageSize) });
    if (search.trim().length > 0) {
      params.set('search', search.trim());
    }
    return apiRequest<ProjectListPage>(`/api/work/projects?${params}`, 'GET');
  },
  listProjectOrders: (projectId, search, page, pageSize) => {
    const params = new URLSearchParams({ page: String(page), pageSize: String(pageSize) });
    if (search.trim().length > 0) {
      params.set('search', search.trim());
    }
    return apiRequest<ProjectOrderPage>(`/api/work/projects/${projectId}/orders?${params}`, 'GET');
  },
  createProject: (body, idempotencyKey) =>
    apiRequest<ProjectDetail>('/api/work/projects', 'POST', body, { 'Idempotency-Key': idempotencyKey }),
  resolveProjectCreation: (idempotencyKey) =>
    apiRequest<OrderCreationMatch>(`/api/work/project-creations/${idempotencyKey}`, 'GET'),
  updateProject: (projectId, body) => apiRequest<ProjectDetail>(`/api/work/projects/${projectId}`, 'PUT', body),
  finishProject: (projectId, version) => apiRequest<ProjectDetail>(`/api/work/projects/${projectId}/finish`, 'POST', { reason: '', version }),
  reopenProject: (projectId, version, reason) => apiRequest<ProjectDetail>(`/api/work/projects/${projectId}/reopen`, 'POST', { reason, version }),
  cancelProject: (projectId, version, reason) => apiRequest<ProjectDetail>(`/api/work/projects/${projectId}/cancel`, 'POST', { reason, version }),
  agreeProjectPrice: (projectId, body, idempotencyKey) =>
    apiRequest<ProjectDetail>(`/api/work/projects/${projectId}/agreed-price`, 'POST', body, { 'Idempotency-Key': idempotencyKey }),
  previewProjectCredit: (projectId, body) =>
    apiRequest<CreditPreview>(`/api/work/projects/${projectId}/agreed-price/credit-preview`, 'POST', body),
  createOrderType: (name, isActive) =>
    apiRequest<OrderTypeOption>('/api/work/order-types', 'POST', { name, isActive }),
  updateOrderType: (orderType, name, isActive) =>
    apiRequest<OrderTypeOption>(`/api/work/order-types/${orderType.id}`, 'PUT', { name, isActive, version: orderType.version }),
};

export function entryKey(item: OrderListItem): string {
  return `${item.recordType}:${item.id}`;
}
