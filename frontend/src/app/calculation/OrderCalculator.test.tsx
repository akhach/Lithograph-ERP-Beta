import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { useState } from 'react';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import CssBaseline from '@mui/material/CssBaseline';
import { ThemeProvider } from '@mui/material/styles';
import { theme } from '../../theme/theme';
import { ApiRequestError } from '../api/client';
import {
  acceptanceLockedMessage,
  approvingPriceLabel,
  checkApprovalLabel,
  reusedMissingMessage,
  reusedUncheckedMessage,
  uncertainAcceptanceMessage,
} from './acceptanceRecovery';
import { OrderCalculator } from './OrderCalculator';
import type { PriceAcceptance } from './AcceptSavedPrice';
import type { AcceptCalculationPriceInput } from '../work/workClient';
import type {
  CalculatorDefinition,
  EvaluationResult,
  OrderCalculatorClient,
  SavedCalculation,
} from './orderCalculatorClient';

const orderTypeId = 'type-1';
const templateVersionId = 'version-1';

function definition(typeId = orderTypeId, versionId = templateVersionId, fieldId = 'width-1'): CalculatorDefinition {
  return {
    orderId: 'order-1',
    orderTypeId: typeId,
    templateId: 'template-1',
    templateVersionId: versionId,
    engineMajor: 3,
    engineMinor: 0,
    engineVersion: '3.0',
    fields: [
      { fieldId, key: 'width', label: 'Width', role: 'input', kind: 'number', unit: null, inputDecimalPlaces: 2, rateSourceKind: null, rateBasis: null },
      { fieldId: 'price-1', key: 'price', label: 'Selling price', role: 'calculated', kind: 'number', unit: 'AMD', inputDecimalPlaces: null, rateSourceKind: null, rateBasis: null },
    ],
  };
}

function evaluation(value: string, versionId = templateVersionId): EvaluationResult {
  return {
    orderCalculation: true,
    orderId: 'order-1',
    orderTypeId,
    templateId: 'template-1',
    templateVersionId: versionId,
    engineMajor: 3,
    engineMinor: 0,
    engineVersion: '3.0',
    fields: [
      { fieldId: 'price-1', key: 'price', label: 'Selling price', role: 'calculated', state: 'value', value, unit: 'AMD', code: null, message: null, provenance: null, rate: null },
    ],
  };
}

function savedResult(): SavedCalculation {
  return {
    orderId: 'order-1',
    resultId: 'result-1',
    sequence: 1,
    isCurrent: true,
    orderTypeId,
    orderTypeName: 'Brochure',
    previousType: false,
    templateVersionId,
    engineMajor: 3,
    engineMinor: 0,
    engineVersion: '3.0',
    calculatedAt: '2026-10-15T00:00:00Z',
    fields: evaluation('20.25').fields,
  };
}

function client(overrides: Partial<OrderCalculatorClient> = {}): OrderCalculatorClient {
  return {
    loadOrder: vi.fn(async () => definition()),
    loadOrderType: vi.fn(async () => definition()),
    evaluateOrder: vi.fn(async () => evaluation('20.25')),
    evaluateOrderType: vi.fn(async () => evaluation('20.25')),
    quotations: vi.fn(async () => ({ items: [], page: 1, pageSize: 50, total: 0 })),
    internalRates: vi.fn(async () => ({ items: [], page: 1, pageSize: 50, total: 0 })),
    purchasePrices: vi.fn(async () => ({ items: [], page: 1, pageSize: 50, total: 0 })),
    save: vi.fn(),
    history: vi.fn(async () => ({ items: [], page: 1, pageSize: 50, total: 0, latestSequence: 0 })),
    read: vi.fn(),
    ...overrides,
  };
}

function renderCalculator(calculator: OrderCalculatorClient, props: Partial<Parameters<typeof OrderCalculator>[0]> = {}) {
  return render(
    <ThemeProvider theme={theme}>
      <CssBaseline />
      <OrderCalculator mode="order" orderId="order-1" orderTypeId={orderTypeId} orderVersion={3} canChooseRates client={calculator} {...props} />
    </ThemeProvider>,
  );
}

describe('Order calculator', () => {
  beforeEach(() => {
    sessionStorage.clear();
  });

  it('shows a draft separately from a saved result and does not offer price acceptance', async () => {
    const calculator = client({
      history: vi.fn(async () => ({
        items: [{
          sequence: 1,
          isCurrent: true,
          orderTypeId,
          orderTypeName: 'Brochure',
          previousType: false,
          templateVersionId,
          engineMajor: 3,
          engineMinor: 0,
          engineVersion: '3.0',
          calculatedAt: '2026-10-15T00:00:00Z',
        }],
        page: 1,
        pageSize: 50,
        total: 1,
        latestSequence: 1,
      })),
      read: vi.fn(async () => savedResult()),
    });
    renderCalculator(calculator);
    expect(await screen.findByRole('heading', { name: 'Draft' })).toBeInTheDocument();
    expect(screen.getByText('Not saved')).toBeInTheDocument();
    expect(await screen.findByText('Saved calculation 1')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Save calculation' })).toBeEnabled();
    expect(screen.queryByRole('button', { name: 'Accept as agreed price' })).not.toBeInTheDocument();
    expect(screen.getByRole('region', { name: 'Draft calculation' }).querySelector('button[type="submit"]')).toBeNull();
  });

  it('disables calculation save while order edits are unconfirmed', async () => {
    renderCalculator(client(), { orderDirty: true });
    expect(await screen.findByRole('button', { name: 'Save calculation' })).toBeDisabled();
    expect(screen.getByText('Save or discard order changes before saving a calculation.')).toBeInTheDocument();
  });

  it('ignores an evaluation that belongs to older inputs', async () => {
    const user = userEvent.setup({ delay: null });
    const calls: { value: string; resolve: (result: EvaluationResult) => void }[] = [];
    const evaluateOrder = vi.fn((_orderId: string, body: { inputs: { value: string }[] }) => new Promise<EvaluationResult>((resolve) => {
      calls.push({ value: body.inputs.map((input) => input.value).join(','), resolve });
    }));
    renderCalculator(client({ evaluateOrder }));
    const width = await screen.findByRole('textbox', { name: 'Width' });
    await user.type(width, '2');
    await waitFor(() => expect(calls.some((call) => call.value === '2')).toBe(true));
    const first = calls.find((call) => call.value === '2')!;
    await user.type(width, '0');
    await waitFor(() => expect(calls.some((call) => call.value === '20')).toBe(true));
    calls.find((call) => call.value === '20')!.resolve(evaluation('9'));
    expect(await screen.findByText('Selling price: 9 AMD')).toBeInTheDocument();
    first.resolve(evaluation('4'));
    await waitFor(() => expect(screen.queryByText('Selling price: 4 AMD')).not.toBeInTheDocument());
    expect(screen.getByText('Selling price: 9 AMD')).toBeInTheDocument();
  });

  it('drops entries that do not belong to the saved order type', async () => {
    const user = userEvent.setup();
    const loadOrder = vi.fn()
      .mockResolvedValueOnce(definition())
      .mockResolvedValueOnce({
        ...definition('type-2', 'version-2', 'copies-1'),
        fields: [
          { fieldId: 'copies-1', key: 'copies', label: 'Copies', role: 'input', kind: 'number', unit: null, inputDecimalPlaces: 0, rateSourceKind: null, rateBasis: null },
        ],
      });
    function Harness() {
      const [typeId, setTypeId] = useState(orderTypeId);
      return (
        <>
          <button type="button" onClick={() => setTypeId('type-2')}>Use saved type</button>
          <OrderCalculator mode="order" orderId="order-1" orderTypeId={typeId} orderVersion={4} canChooseRates client={client({ loadOrder })} />
        </>
      );
    }
    render(
      <ThemeProvider theme={theme}>
        <CssBaseline />
        <Harness />
      </ThemeProvider>,
    );
    const width = await screen.findByRole('textbox', { name: 'Width' });
    await user.type(width, '2');
    await user.click(screen.getByRole('button', { name: 'Use saved type' }));
    expect(await screen.findByText('Entries that do not belong to this order type were not copied.')).toBeInTheDocument();
    expect(screen.queryByRole('textbox', { name: 'Width' })).not.toBeInTheDocument();
    expect(screen.getByRole('textbox', { name: 'Copies' })).toHaveValue('');
  });

  it('offers the published rate slot for manual selection', async () => {
    const loaded = definition();
    loaded.fields.push({
      fieldId: 'sheet-1',
      key: 'sheet',
      label: 'Sheet rate',
      role: 'rate_value',
      kind: 'number',
      unit: 'AMD',
      inputDecimalPlaces: null,
      rateSourceKind: 'supplier_quotation',
      rateBasis: 'unit',
    });
    render(
      <ThemeProvider theme={theme}>
        <CssBaseline />
        <OrderCalculator mode="order" orderId="order-1" orderTypeId={orderTypeId} orderVersion={4} canChooseRates client={client({ loadOrder: async () => loaded })} />
      </ThemeProvider>,
    );
    expect(await screen.findByRole('button', { name: 'Choose supplier quotation' })).toBeInTheDocument();
    expect(screen.queryByRole('textbox', { name: 'Sheet rate' })).not.toBeInTheDocument();
  });

  it('lists purchase-price versions without treating a purchase date as a validity period', async () => {
    const user = userEvent.setup({ delay: null });
    const loaded = definition();
    loaded.fields.push({
      fieldId: 'bought-1',
      key: 'bought',
      label: 'Bought rate',
      role: 'rate_value',
      kind: 'number',
      unit: 'AMD',
      inputDecimalPlaces: null,
      rateSourceKind: 'purchase',
      rateBasis: 'unit',
    });
    const purchasePrices = vi.fn(async () => ({
      items: [{
        priceId: 'price-1',
        versionId: 'version-1',
        sequence: 1,
        isCurrent: false,
        supplierId: 'supplier-1',
        supplierName: 'Price mill',
        supplierActive: true,
        amount: '12.125',
        currency: 'AMD',
        priceBasis: 'per sheet',
        quantityUnit: 'sheet',
        quotedBatchQuantity: null,
        quantityFrom: null,
        quantityTo: null,
        taxTreatment: 'excluded',
      }],
      page: 1,
      pageSize: 50,
      total: 1,
    }));
    render(
      <ThemeProvider theme={theme}>
        <CssBaseline />
        <OrderCalculator mode="order" orderId="order-1" orderTypeId={orderTypeId} orderVersion={4} canChooseRates client={client({ loadOrder: async () => loaded, purchasePrices })} />
      </ThemeProvider>,
    );
    await user.click(await screen.findByRole('button', { name: 'Choose purchase price' }));
    expect(await screen.findByRole('heading', { name: 'Purchase prices' })).toBeInTheDocument();
    expect(screen.getByText('A recorded purchase date is not a validity period. The calculation uses the version you select.')).toBeInTheDocument();
    expect(await screen.findByRole('button', { name: /Price mill, earlier version, version 1, 12.125 AMD/ })).toBeInTheDocument();
    expect(screen.queryByText(/recorded from/)).not.toBeInTheDocument();
  });

  it('accepts only the selected saved output and keeps that result selected', async () => {
    const user = userEvent.setup({ delay: null });
    const accept = vi.fn(async () => undefined);
    const history = vi.fn()
      .mockResolvedValueOnce(historyPage([1, 2], 2))
      .mockResolvedValue(historyPage([1, 2, 3], 3));
    const read = vi.fn(async (_orderId: string, sequence: number) => priced(sequence, false));
    const save = vi.fn(async () => {
      throw new ApiRequestError(409, 'CONCURRENCY_CONFLICT', 'Reload this order.');
    });
    renderCalculator(client({ history, read, save }), { priceAcceptance: acceptance({ accept }) });
    expect(await screen.findByText('Saved calculation 2')).toBeInTheDocument();
    expect(screen.getByText('Calculation 2, Selling price, 150000 AMD')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Accept as agreed price' })).toBeEnabled();
    await user.click(screen.getByRole('button', { name: 'Earlier calculation 1' }));
    expect(await screen.findByText('Saved calculation 1')).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Save calculation' }));
    await screen.findByRole('alert');
    expect(screen.getByText('Saved calculation 1')).toBeInTheDocument();
    expect(screen.queryByText('Saved calculation 3')).not.toBeInTheDocument();
    await user.click(screen.getByRole('combobox', { name: 'Tax treatment' }));
    await user.click(screen.getByRole('option', { name: 'Includes tax' }));
    await user.click(screen.getByRole('button', { name: 'Accept as agreed price' }));
    await waitFor(() => expect(accept).toHaveBeenCalledTimes(1));
    expect(accept).toHaveBeenCalledWith({
      expectedSequence: 0,
      expectedOrderVersion: 3,
      calculationResultId: 'result-1',
      outputFieldId: 'price-1',
      taxTreatment: 'includes_tax',
      reason: null,
    }, expect.any(String));
  });

  it('requires an explicit output when more than one selling price can be accepted', async () => {
    const user = userEvent.setup({ delay: null });
    const accept = vi.fn(async () => undefined);
    const saved = priced(1, false);
    saved.fields.push({ ...saved.fields[0], fieldId: 'price-2', label: 'Second price', value: '80000' });
    renderCalculator(client({
      history: vi.fn(async () => historyPage([1], 1)),
      read: vi.fn(async () => saved),
    }), { priceAcceptance: acceptance({ accept }) });
    expect(await screen.findByRole('combobox', { name: 'Selling price' })).toBeInTheDocument();
    expect(screen.queryByText(/Calculation 1, Selling price/)).not.toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Accept as agreed price' })).toBeDisabled();
    await user.click(screen.getByRole('combobox', { name: 'Selling price' }));
    await user.click(screen.getByRole('option', { name: 'Second price: 80000 AMD' }));
    expect(screen.getByText('Calculation 1, Second price, 80000 AMD')).toBeInTheDocument();
    expect(accept).not.toHaveBeenCalled();
  });

  it('disables acceptance while the order draft is unconfirmed', async () => {
    const accept = vi.fn(async () => undefined);
    renderCalculator(client({
      history: vi.fn(async () => historyPage([1], 1)),
      read: vi.fn(async () => priced(1, false)),
    }), { priceAcceptance: acceptance({ accept, blocked: true }) });
    expect(await screen.findByRole('button', { name: 'Accept as agreed price' })).toBeDisabled();
    expect(screen.getByText('Save or discard order changes before approving a price.')).toBeInTheDocument();
    expect(accept).not.toHaveBeenCalled();
  });

  it('retries an uncertain acceptance with the original key', async () => {
    const user = userEvent.setup({ delay: null });
    const accept = vi.fn()
      .mockRejectedValueOnce(new ApiRequestError(503, 'UNAVAILABLE', 'Try again.'))
      .mockResolvedValueOnce(undefined);
    renderCalculator(client({
      history: vi.fn(async () => historyPage([1], 1)),
      read: vi.fn(async () => priced(1, false)),
    }), { priceAcceptance: acceptance({ accept }) });
    await user.click(await screen.findByRole('combobox', { name: 'Tax treatment' }));
    await user.click(screen.getByRole('option', { name: 'Includes tax' }));
    await user.click(screen.getByRole('button', { name: 'Accept as agreed price' }));
    expect(await screen.findByRole('button', { name: 'Retry the original acceptance' })).toBeInTheDocument();
    expect(screen.getByText(uncertainAcceptanceMessage)).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Retry the original acceptance' }));
    await waitFor(() => expect(accept).toHaveBeenCalledTimes(2));
    expect(accept.mock.calls[0][1]).toBe(accept.mock.calls[1][1]);
    expect(accept.mock.calls[0][0]).toEqual(accept.mock.calls[1][0]);
  });

  it('ignores a second acceptance while the first request is still running', async () => {
    const user = userEvent.setup({ delay: null });
    let release: (() => void) | undefined;
    const accept = vi.fn(() => new Promise<void>((resolve) => {
      release = resolve;
    }));
    renderCalculator(client({
      history: vi.fn(async () => historyPage([1], 1)),
      read: vi.fn(async () => priced(1, false)),
    }), { priceAcceptance: acceptance({ accept }) });
    await chooseAcceptanceTax(user);
    const form = screen.getByRole('form', { name: 'Accept saved calculation' });
    fireEvent.submit(form);
    fireEvent.submit(form);
    await waitFor(() => expect(accept).toHaveBeenCalledTimes(1));
    expect(screen.getByRole('button', { name: approvingPriceLabel })).toBeDisabled();
    expect(screen.getByRole('combobox', { name: 'Tax treatment' })).toHaveAttribute('aria-disabled', 'true');
    expect(screen.getByRole('textbox', { name: 'Reason' })).toBeDisabled();
    release?.();
    expect(await screen.findByRole('button', { name: 'Accept as agreed price' })).toBeEnabled();
    expect(accept).toHaveBeenCalledTimes(1);
  });

  it('recovers a committed acceptance when the response is lost', async () => {
    const user = userEvent.setup({ delay: null });
    const accept = vi.fn(async () => {
      throw new TypeError('Failed to fetch');
    });
    const resolve = vi.fn(async () => true);
    renderCalculator(client({
      history: vi.fn(async () => historyPage([1], 1)),
      read: vi.fn(async () => priced(1, false)),
    }), { priceAcceptance: acceptance({ accept, resolve }) });
    await chooseAcceptanceTax(user);
    await user.click(screen.getByRole('button', { name: 'Accept as agreed price' }));
    expect(await screen.findByRole('button', { name: checkApprovalLabel })).toBeInTheDocument();
    expect(screen.getByText(uncertainAcceptanceMessage)).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: checkApprovalLabel }));
    await waitFor(() => expect(resolve).toHaveBeenCalledTimes(1));
    expect(accept).toHaveBeenCalledTimes(1);
    expect(calledWith(resolve, 0)[0]).toBe(sent(accept, 0).key);
    expect(screen.queryByRole('button', { name: checkApprovalLabel })).not.toBeInTheDocument();
  });

  it('looks up a reused acceptance key without another approval', async () => {
    const user = userEvent.setup({ delay: null });
    const accept = vi.fn(async () => {
      throw new ApiRequestError(422, 'IDEMPOTENCY_KEY_REUSED', 'This idempotency key was already used for a different request.');
    });
    const resolve = vi.fn(async () => true);
    renderCalculator(client({
      history: vi.fn(async () => historyPage([1], 1)),
      read: vi.fn(async () => priced(1, false)),
    }), { priceAcceptance: acceptance({ accept, resolve }) });
    await chooseAcceptanceTax(user);
    await user.click(screen.getByRole('button', { name: 'Accept as agreed price' }));
    await waitFor(() => expect(resolve).toHaveBeenCalledTimes(1));
    expect(accept).toHaveBeenCalledTimes(1);
    expect(calledWith(resolve, 0)[0]).toBe(sent(accept, 0).key);
    expect(screen.queryByRole('button', { name: 'Accept as agreed price' })).toBeInTheDocument();
    expect(screen.queryByText(reusedMissingMessage)).not.toBeInTheDocument();
  });

  it('keeps the original acceptance key when the approval lookup fails and then succeeds', async () => {
    const user = userEvent.setup({ delay: null });
    const accept = vi.fn(async () => {
      throw new ApiRequestError(422, 'IDEMPOTENCY_KEY_REUSED', 'This idempotency key was already used for a different request.');
    });
    const resolve = vi.fn()
      .mockRejectedValueOnce(new TypeError('Failed to fetch'))
      .mockResolvedValueOnce(true);
    renderCalculator(client({
      history: vi.fn(async () => historyPage([1], 1)),
      read: vi.fn(async () => priced(1, false)),
    }), { priceAcceptance: acceptance({ accept, resolve }) });
    await chooseAcceptanceTax(user);
    await user.click(screen.getByRole('button', { name: 'Accept as agreed price' }));
    expect(await screen.findByText(reusedUncheckedMessage)).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Accept as agreed price' })).not.toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: checkApprovalLabel }));
    await waitFor(() => expect(resolve).toHaveBeenCalledTimes(2));
    expect(accept).toHaveBeenCalledTimes(1);
    expect(calledWith(resolve, 0)[0]).toBe(sent(accept, 0).key);
    expect(calledWith(resolve, 1)[0]).toBe(sent(accept, 0).key);
  });

  it('keeps the pending acceptance when another saved calculation is opened', async () => {
    const user = userEvent.setup({ delay: null });
    let release: (() => void) | undefined;
    const accept = vi.fn(() => new Promise<void>((resolve) => {
      release = resolve;
    }));
    const read = vi.fn(async (_orderId: string, sequence: number) => priced(sequence, false));
    renderCalculator(client({
      history: vi.fn(async () => historyPage([1, 2], 2)),
      read,
    }), { priceAcceptance: acceptance({ accept }) });
    expect(await screen.findByText('Saved calculation 2')).toBeInTheDocument();
    await chooseAcceptanceTax(user);
    fireEvent.submit(screen.getByRole('form', { name: 'Accept saved calculation' }));
    await waitFor(() => expect(accept).toHaveBeenCalledTimes(1));
    expect(screen.getByText(acceptanceLockedMessage)).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Earlier calculation 1' })).toBeDisabled();
    fireEvent.click(screen.getByRole('button', { name: 'Earlier calculation 1' }));
    expect(screen.getByText('Saved calculation 2')).toBeInTheDocument();
    expect(read.mock.calls.filter((call) => call[1] === 1)).toHaveLength(0);
    const submitted = sent(accept, 0).body;
    release?.();
    await screen.findByRole('button', { name: 'Accept as agreed price' });
    expect(accept).toHaveBeenCalledTimes(1);
    expect(submitted.calculationResultId).toBe('result-2');
  });

  it('keeps an uncertain acceptance on the opened calculation', async () => {
    const user = userEvent.setup({ delay: null });
    const accept = vi.fn()
      .mockRejectedValueOnce(new ApiRequestError(503, 'UNAVAILABLE', 'Try again.'))
      .mockResolvedValueOnce(undefined);
    const read = vi.fn(async (_orderId: string, sequence: number) => priced(sequence, false));
    renderCalculator(client({
      history: vi.fn(async () => historyPage([1, 2], 2)),
      read,
    }), { priceAcceptance: acceptance({ accept }) });
    expect(await screen.findByText('Saved calculation 2')).toBeInTheDocument();
    await chooseAcceptanceTax(user);
    await user.click(screen.getByRole('button', { name: 'Accept as agreed price' }));
    expect(await screen.findByText(acceptanceLockedMessage)).toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: 'Earlier calculation 1' }));
    expect(screen.getByText('Saved calculation 2')).toBeInTheDocument();
    expect(read.mock.calls.filter((call) => call[1] === 1)).toHaveLength(0);
    await user.click(screen.getByRole('button', { name: 'Retry the original acceptance' }));
    await waitFor(() => expect(accept).toHaveBeenCalledTimes(2));
    expect(sent(accept, 1).body.calculationResultId).toBe('result-2');
    expect(sent(accept, 1).key).toBe(sent(accept, 0).key);
    expect(sent(accept, 1).body).toEqual(sent(accept, 0).body);
  });

  it('checks again when a reused acceptance is not on this order', async () => {
    const user = userEvent.setup({ delay: null });
    const accept = vi.fn(async () => {
      throw new ApiRequestError(422, 'IDEMPOTENCY_KEY_REUSED', 'This idempotency key was already used for a different request.');
    });
    const resolve = vi.fn()
      .mockResolvedValueOnce(false)
      .mockResolvedValueOnce(true);
    renderCalculator(client({
      history: vi.fn(async () => historyPage([1], 1)),
      read: vi.fn(async () => priced(1, false)),
    }), { priceAcceptance: acceptance({ accept, resolve }) });
    await chooseAcceptanceTax(user);
    await user.click(screen.getByRole('button', { name: 'Accept as agreed price' }));
    expect(await screen.findByText(reusedMissingMessage)).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Accept as agreed price' })).not.toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: checkApprovalLabel }));
    await waitFor(() => expect(resolve).toHaveBeenCalledTimes(2));
    expect(accept).toHaveBeenCalledTimes(1);
    expect(calledWith(resolve, 1)[0]).toBe(sent(accept, 0).key);
  });

  it('leaves an ordinary price rejection editable', async () => {
    const user = userEvent.setup({ delay: null });
    const accept = vi.fn()
      .mockRejectedValueOnce(new ApiRequestError(422, 'VALIDATION_FAILED', 'Enter a whole AMD amount from 1 to 999,999,999,999.', {
        amount: ['Enter a whole AMD amount from 1 to 999,999,999,999.'],
      }))
      .mockResolvedValueOnce(undefined);
    const resolve = vi.fn(async () => true);
    renderCalculator(client({
      history: vi.fn(async () => historyPage([1], 1)),
      read: vi.fn(async () => priced(1, false)),
    }), { priceAcceptance: acceptance({ accept, resolve }) });
    await chooseAcceptanceTax(user);
    await user.click(screen.getByRole('button', { name: 'Accept as agreed price' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('Enter a whole AMD amount from 1 to 999,999,999,999.');
    expect(screen.getByRole('combobox', { name: 'Tax treatment' })).not.toHaveAttribute('aria-disabled', 'true');
    expect(screen.queryByText(acceptanceLockedMessage)).not.toBeInTheDocument();
    expect(resolve).not.toHaveBeenCalled();
    await user.click(screen.getByRole('button', { name: 'Accept as agreed price' }));
    await waitFor(() => expect(accept).toHaveBeenCalledTimes(2));
    expect(sent(accept, 0).key).not.toBe(sent(accept, 1).key);
  });
});

function calledWith(mock: { mock: { calls: readonly unknown[][] } }, index: number): readonly unknown[] {
  const call = mock.mock.calls[index];
  if (!call) {
    throw new Error('The acceptance was not called.');
  }
  return call;
}

function sent(mock: { mock: { calls: readonly unknown[][] } }, index: number): { body: AcceptCalculationPriceInput; key: string } {
  const call = calledWith(mock, index);
  return { body: call[0] as AcceptCalculationPriceInput, key: call[1] as string };
}

async function chooseAcceptanceTax(user: ReturnType<typeof userEvent.setup>) {
  await user.click(await screen.findByRole('combobox', { name: 'Tax treatment' }));
  await user.click(screen.getByRole('option', { name: 'Includes tax' }));
}

function acceptance(overrides: Partial<PriceAcceptance> = {}): PriceAcceptance {
  return {
    enabled: true,
    blocked: false,
    priceSequence: 0,
    orderVersion: 3,
    accept: vi.fn(async () => undefined),
    resolve: vi.fn(async () => false),
    ...overrides,
  };
}

function historyPage(sequences: number[], current: number) {
  return {
    items: sequences.map((sequence) => ({
      sequence,
      isCurrent: sequence === current,
      orderTypeId,
      orderTypeName: 'Brochure',
      previousType: false,
      templateVersionId,
      engineMajor: 3,
      engineMinor: 0,
      engineVersion: '3.0',
      calculatedAt: '2026-10-15T00:00:00Z',
    })),
    page: 1,
    pageSize: 50,
    total: sequences.length,
    latestSequence: current,
  };
}

function priced(sequence: number, previousType: boolean): SavedCalculation {
  return {
    ...savedResult(),
    resultId: `result-${sequence}`,
    sequence,
    isCurrent: !previousType,
    previousType,
    fields: [{
      fieldId: 'price-1',
      key: 'price',
      label: 'Selling price',
      role: 'calculated',
      state: 'value',
      value: '150000',
      unit: 'AMD',
      code: null,
      message: null,
      provenance: null,
      rate: null,
      agreedPriceEligible: !previousType,
    }],
  };
}
