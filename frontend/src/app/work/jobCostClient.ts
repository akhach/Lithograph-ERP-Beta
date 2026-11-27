import { apiRequest } from '../api/client';

export const viewEstimatedCostPermission = 'costs.view_estimated';

export type OrderEstimate = {
  status: 'missing' | 'previous_order_type' | 'undesignated' | 'unavailable' | 'saved';
  resultSequence: number | null;
  orderTypeName: string | null;
  amount?: string | null;
  unit?: string | null;
};

export type ProjectEstimate = {
  status: 'not_derived';
};

export type JobCostLine = {
  allocationId: string;
  purchaseId: string;
  supplierName: string;
  purchasedOn: string;
  amount: string;
  scope: string;
  orderId: string | null;
  orderReference: string | null;
  orderTitle: string | null;
};

export type OrderActualCost = {
  currency: string;
  total: string;
  page: number;
  pageSize: number;
  totalCount: number;
  lines: JobCostLine[];
};

export type ProjectActualCost = {
  currency: string;
  directTotal: string;
  childTotal: string;
  total: string;
  page: number;
  pageSize: number;
  totalCount: number;
  lines: JobCostLine[];
};

export type WorkPurchaseSettlement = {
  purchaseId: string;
  supplierName: string;
  purchasedOn: string;
  payable: string;
  directPayments: string;
  advanceApplied: string;
  remaining: string;
  allocatedToThisWork?: string;
};

export type WorkSupplierSettlement = {
  currency: string;
  purchases: WorkPurchaseSettlement[];
};

export type JobCostClient = {
  orderEstimate: (orderId: string) => Promise<OrderEstimate>;
  projectEstimate: (projectId: string) => Promise<ProjectEstimate>;
  orderActual: (orderId: string, page: number) => Promise<OrderActualCost>;
  projectActual: (projectId: string, page: number) => Promise<ProjectActualCost>;
  orderSettlement: (orderId: string) => Promise<WorkSupplierSettlement>;
  projectSettlement: (projectId: string) => Promise<WorkSupplierSettlement>;
};

const pageSize = 50;

export const jobCostClient: JobCostClient = {
  orderEstimate: (orderId) => apiRequest(`/api/calculation/orders/${orderId}/estimated-cost`, 'GET'),
  projectEstimate: (projectId) => apiRequest(`/api/calculation/projects/${projectId}/estimated-cost`, 'GET'),
  orderActual: (orderId, page) => apiRequest(`/api/purchasing/orders/${orderId}/actual-cost?page=${page}&pageSize=${pageSize}`, 'GET'),
  projectActual: (projectId, page) => apiRequest(`/api/purchasing/projects/${projectId}/actual-cost?page=${page}&pageSize=${pageSize}`, 'GET'),
  orderSettlement: (orderId) => apiRequest(`/api/purchasing/orders/${orderId}/supplier-settlement`, 'GET'),
  projectSettlement: (projectId) => apiRequest(`/api/purchasing/projects/${projectId}/supplier-settlement`, 'GET'),
};
