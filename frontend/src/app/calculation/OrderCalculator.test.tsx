import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { useState } from 'react';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import CssBaseline from '@mui/material/CssBaseline';
import { ThemeProvider } from '@mui/material/styles';
import { theme } from '../../theme/theme';
import { OrderCalculator } from './OrderCalculator';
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
    expect(screen.queryByRole('button', { name: /accept price/i })).not.toBeInTheDocument();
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
});
