import { apiRequest } from '../api/client';

export const useCalculatorPermission = 'calculation.use';

export type CalculatorField = {
  fieldId: string;
  key: string | null;
  label: string;
  role: string;
  kind: string | null;
  unit: string | null;
  inputDecimalPlaces: number | null;
  rateSourceKind: string | null;
  rateBasis: string | null;
};

export type CalculatorDefinition = {
  orderId: string | null;
  orderTypeId: string;
  templateId: string;
  templateVersionId: string;
  engineMajor: number;
  engineMinor: number;
  engineVersion: string;
  fields: CalculatorField[];
};

export type CalculationInput = {
  fieldId: string;
  value: string;
};

export type CalculationSelection = {
  fieldId: string;
  sourceKind: string;
  versionId: string;
  quantityUnitConfirmed: boolean;
  costBasisConfirmed: boolean;
};

export type EvaluationRequest = {
  templateVersionId: string;
  inputs: CalculationInput[];
  selections?: CalculationSelection[];
};

export type RateFact = {
  sourceKind: string;
  versionId: string;
  sequence: number;
  amount: string;
  currency: string;
  priceBasis: string;
  quotedBatchQuantity: string | null;
  quantityFrom: string | null;
  quantityTo: string | null;
  taxTreatment: string | null;
  validFrom: string | null;
  validTo: string | null;
  quantityUnitConfirmed: boolean;
  costBasisConfirmed: boolean;
  supplierId?: string | null;
  supplierName?: string | null;
  supplierActive?: boolean | null;
  itemId?: string | null;
  itemName?: string | null;
  rateName?: string | null;
  authorizedAt?: string | null;
  reused?: boolean;
  quantityUnit?: string | null;
};

export type CalculationState = {
  fieldId: string;
  key: string | null;
  label: string;
  role: string;
  state: string;
  value: string | null;
  unit: string | null;
  code: string | null;
  message: string | null;
  provenance: string | null;
  rate: RateFact | null;
  released?: boolean | null;
  agreedPriceEligible?: boolean;
};

export type EvaluationResult = {
  orderCalculation: boolean;
  orderId: string | null;
  orderTypeId: string;
  templateId: string;
  templateVersionId: string;
  engineMajor: number;
  engineMinor: number;
  engineVersion: string;
  fields: CalculationState[];
};

export type RatePage<T> = {
  items: T[];
  page: number;
  pageSize: number;
  total: number;
};

export type QuotationOption = {
  quotationId: string;
  versionId: string;
  sequence: number;
  isCurrent: boolean;
  supplierId: string;
  supplierName: string;
  supplierActive: boolean;
  itemId: string | null;
  itemName: string | null;
  currency: string;
  priceBasis: string;
  quotedBatchQuantity: string | null;
  quantityFrom: string | null;
  quantityTo: string | null;
  taxTreatment: string;
  validFrom: string | null;
  validTo: string | null;
  amount: string;
};

export type PurchasePriceOption = {
  priceId: string;
  versionId: string;
  sequence: number;
  isCurrent: boolean;
  supplierId: string;
  supplierName: string;
  supplierActive: boolean;
  amount: string;
  currency: string;
  priceBasis: string;
  quantityUnit: string;
  quotedBatchQuantity: string | null;
  quantityFrom: string | null;
  quantityTo: string | null;
  taxTreatment: string;
  purchaseId?: string;
  purchaseLineId?: string;
  purchasedOn?: string;
  sourceSpecifications?: string | null;
};

export type InternalRateOption = {
  rateId: string;
  versionId: string;
  sequence: number;
  isCurrent: boolean;
  kind: string;
  name: string;
  currency: string;
  priceBasis: string;
  validFrom: string | null;
  validTo: string | null;
  amount: string;
};

export type SaveCalculationRequest = {
  expectedSequence: number;
  expectedOrderVersion: number;
  templateVersionId: string;
  inputs: CalculationInput[];
  selections: CalculationSelection[];
};

export type SavedCalculation = {
  orderId: string;
  resultId: string;
  sequence: number;
  isCurrent: boolean;
  orderTypeId: string;
  orderTypeName: string;
  previousType: boolean;
  templateVersionId: string;
  engineMajor: number;
  engineMinor: number;
  engineVersion: string;
  calculatedAt: string;
  fields: CalculationState[];
};

export type CalculationHistoryItem = {
  sequence: number;
  isCurrent: boolean;
  orderTypeId: string;
  orderTypeName: string;
  previousType: boolean;
  templateVersionId: string;
  engineMajor: number;
  engineMinor: number;
  engineVersion: string;
  calculatedAt: string;
};

export type CalculationHistory = {
  items: CalculationHistoryItem[];
  page: number;
  pageSize: number;
  total: number;
  latestSequence: number;
};

export type OrderCalculatorClient = {
  loadOrder: (orderId: string) => Promise<CalculatorDefinition>;
  loadOrderType: (orderTypeId: string) => Promise<CalculatorDefinition>;
  evaluateOrder: (orderId: string, body: EvaluationRequest) => Promise<EvaluationResult>;
  evaluateOrderType: (orderTypeId: string, body: EvaluationRequest) => Promise<EvaluationResult>;
  quotations: (search: string, page: number) => Promise<RatePage<QuotationOption>>;
  internalRates: (search: string, page: number) => Promise<RatePage<InternalRateOption>>;
  purchasePrices: (search: string, page: number) => Promise<RatePage<PurchasePriceOption>>;
  save: (orderId: string, body: SaveCalculationRequest, idempotencyKey: string) => Promise<SavedCalculation>;
  history: (orderId: string, page: number) => Promise<CalculationHistory>;
  read: (orderId: string, sequence: number) => Promise<SavedCalculation>;
};

function pageQuery(search: string, page: number) {
  const params = new URLSearchParams({ page: String(page), pageSize: '50' });
  if (search.trim()) {
    params.set('search', search.trim());
  }
  return params.toString();
}

export const orderCalculatorClient: OrderCalculatorClient = {
  loadOrder: (orderId) => apiRequest<CalculatorDefinition>(`/api/calculation/orders/${orderId}/calculator`, 'GET'),
  loadOrderType: (orderTypeId) => apiRequest<CalculatorDefinition>(`/api/calculation/order-types/${orderTypeId}/calculator`, 'GET'),
  evaluateOrder: (orderId, body) => apiRequest<EvaluationResult>(`/api/calculation/orders/${orderId}/evaluations`, 'POST', body),
  evaluateOrderType: (orderTypeId, body) => apiRequest<EvaluationResult>(`/api/calculation/order-types/${orderTypeId}/evaluations`, 'POST', body),
  quotations: (search, page) => apiRequest<RatePage<QuotationOption>>(`/api/calculation/rate-options/quotations?${pageQuery(search, page)}`, 'GET'),
  internalRates: (search, page) => apiRequest<RatePage<InternalRateOption>>(`/api/calculation/rate-options/internal-rates?${pageQuery(search, page)}`, 'GET'),
  purchasePrices: (search, page) => apiRequest<RatePage<PurchasePriceOption>>(`/api/calculation/rate-options/purchase-prices?${pageQuery(search, page)}`, 'GET'),
  save: (orderId, body, idempotencyKey) =>
    apiRequest<SavedCalculation>(`/api/calculation/orders/${orderId}/results`, 'POST', body, { 'Idempotency-Key': idempotencyKey }),
  history: (orderId, page) => apiRequest<CalculationHistory>(`/api/calculation/orders/${orderId}/results?page=${page}&pageSize=50`, 'GET'),
  read: (orderId, sequence) => apiRequest<SavedCalculation>(`/api/calculation/orders/${orderId}/results/${sequence}`, 'GET'),
};
