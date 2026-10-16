import { useEffect, useRef, useState } from 'react';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Checkbox from '@mui/material/Checkbox';
import Dialog from '@mui/material/Dialog';
import DialogContent from '@mui/material/DialogContent';
import DialogTitle from '@mui/material/DialogTitle';
import FormControlLabel from '@mui/material/FormControlLabel';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import { ApiRequestError, failureMessage } from '../api/client';
import { tokens } from '../../theme/tokens';
import {
  classifySaveFailure,
  draftPauseMs,
  evaluationMatches,
  uncertainCalculationMessage,
  type EvaluationIdentity,
} from './calculatorSession';
import {
  orderCalculatorClient,
  type CalculationSelection,
  type CalculationState,
  type CalculatorDefinition,
  type CalculatorField,
  type EvaluationResult,
  type InternalRateOption,
  type OrderCalculatorClient,
  type PurchasePriceOption,
  type QuotationOption,
  type RateFact,
  type SaveCalculationRequest,
  type SavedCalculation,
  type CalculationHistory,
} from './orderCalculatorClient';
import {
  clearCalculatorDraft,
  readCalculatorDraft,
  type CalculatorDraft,
} from './orderCalculatorDraft';
import { AcceptSavedPrice, type PriceAcceptance } from './AcceptSavedPrice';
import { acceptanceLockedMessage } from './acceptanceRecovery';

const copiedMessage = 'Entries that do not belong to this order type were not copied.';
const dirtyMessage = 'Save or discard order changes before saving a calculation.';
const savedTypeMessage = 'This calculator still uses the saved order type. Save the order before calculating the new type.';
const createFirstMessage = 'Create the order before saving a calculation.';
const priceReviewMessage = 'Order type changed—review agreed price.';

export function OrderCalculator({
  mode,
  orderId,
  orderTypeId,
  orderVersion = 0,
  orderDirty = false,
  savedTypeDiffers = false,
  hasAgreedPrice = false,
  canChooseRates,
  client = orderCalculatorClient,
  priceAcceptance,
  onDraftChange,
  onStale,
}: {
  mode: 'order' | 'new';
  orderId?: string;
  orderTypeId: string;
  orderVersion?: number;
  orderDirty?: boolean;
  savedTypeDiffers?: boolean;
  hasAgreedPrice?: boolean;
  canChooseRates: boolean;
  client?: OrderCalculatorClient;
  priceAcceptance?: PriceAcceptance;
  onDraftChange?: (draft: CalculatorDraft) => void;
  onStale?: () => void;
}) {
  const [definition, setDefinition] = useState<CalculatorDefinition | null>(null);
  const [inputs, setInputs] = useState<Record<string, string>>({});
  const [selections, setSelections] = useState<CalculationSelection[]>([]);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [typeNote, setTypeNote] = useState<string | null>(null);
  const [draftResult, setDraftResult] = useState<EvaluationResult | null>(null);
  const [draftError, setDraftError] = useState<string | null>(null);
  const [history, setHistory] = useState<CalculationHistory | null>(null);
  const [saved, setSaved] = useState<SavedCalculation | null>(null);
  const [saveError, setSaveError] = useState<string | null>(null);
  const [saving, setSaving] = useState(false);
  const [uncertain, setUncertain] = useState(false);
  const [chooser, setChooser] = useState<CalculatorField | null>(null);
  const [historyToken, setHistoryToken] = useState(0);
  const [pendingSave, setPendingSave] = useState<SaveCalculationRequest | null>(null);
  const generation = useRef(0);
  const closed = useRef(false);
  const inputsRef = useRef(inputs);
  const selectionsRef = useRef(selections);
  const saveKey = useRef(crypto.randomUUID());
  const handoffOrder = useRef<string | null>(null);
  const pinnedSequence = useRef<number | null>(null);
  const pinnedOrder = useRef<string | null>(null);
  const acceptanceLockedRef = useRef(false);
  const [acceptanceLocked, setAcceptanceLocked] = useState(false);

  function setAcceptanceUnresolved(unresolved: boolean) {
    acceptanceLockedRef.current = unresolved;
    setAcceptanceLocked(unresolved);
  }

  useEffect(() => {
    closed.current = false;
    return () => {
      closed.current = true;
    };
  }, []);

  useEffect(() => {
    inputsRef.current = inputs;
    selectionsRef.current = selections;
  }, [inputs, selections]);

  useEffect(() => {
    let cancelled = false;
    const request = mode === 'order' && orderId
      ? client.loadOrder(orderId)
      : client.loadOrderType(orderTypeId);
    void request.then(
      (loaded) => {
        if (cancelled || loaded.orderTypeId !== orderTypeId) {
          return;
        }
        const allowed = new Set(loaded.fields.map((field) => field.fieldId));
        const nextInputs: Record<string, string> = {};
        let dropped = false;
        for (const [fieldId, value] of Object.entries(inputsRef.current)) {
          if (allowed.has(fieldId)) {
            nextInputs[fieldId] = value;
          } else if (value.trim() !== '') {
            dropped = true;
          }
        }
        let nextSelections = selectionsRef.current.filter((selection) => allowed.has(selection.fieldId));
        if (nextSelections.length !== selectionsRef.current.length) {
          dropped = true;
        }
        if (orderId && handoffOrder.current !== orderId) {
          handoffOrder.current = orderId;
          const stored = readCalculatorDraft(orderId);
          if (stored && stored.orderTypeId === loaded.orderTypeId && stored.templateVersionId === loaded.templateVersionId) {
            for (const [fieldId, value] of Object.entries(stored.inputs)) {
              if (allowed.has(fieldId)) {
                nextInputs[fieldId] = value;
              } else if (value.trim() !== '') {
                dropped = true;
              }
            }
            nextSelections = canChooseRates
              ? stored.selections.filter((selection) => allowed.has(selection.fieldId))
              : [];
          } else if (stored) {
            clearCalculatorDraft(orderId);
            dropped = true;
          }
        }
        if (!canChooseRates) {
          nextSelections = [];
        }
        setInputs(nextInputs);
        setSelections(nextSelections);
        setDefinition(loaded);
        setDraftResult(null);
        setLoadError(null);
        setTypeNote(dropped ? copiedMessage : null);
      },
      (error) => {
        if (!cancelled) {
          setLoadError(failureMessage(error));
        }
      },
    );
    return () => {
      cancelled = true;
    };
  }, [canChooseRates, client, mode, orderId, orderTypeId]);

  useEffect(() => {
    if (!definition) {
      return;
    }
    onDraftChange?.({
      orderTypeId: definition.orderTypeId,
      templateVersionId: definition.templateVersionId,
      inputs,
      selections: canChooseRates ? selections : [],
    });
  }, [canChooseRates, definition, inputs, onDraftChange, selections]);

  useEffect(() => {
    if (mode !== 'order' || !orderId) {
      return undefined;
    }
    let cancelled = false;
    if (pinnedOrder.current !== orderId) {
      pinnedOrder.current = orderId;
      pinnedSequence.current = null;
      acceptanceLockedRef.current = false;
      setAcceptanceLocked(false);
    }
    void client.history(orderId, 1).then(
      (page) => {
        if (cancelled) {
          return;
        }
        setHistory(page);
        const sequence = pinnedSequence.current ?? page.items.find((item) => item.isCurrent)?.sequence;
        if (sequence == null) {
          setSaved(null);
          return;
        }
        void client.read(orderId, sequence).then(
          (result) => {
            if (cancelled || result.orderId !== orderId || result.sequence !== sequence) {
              return;
            }
            if (pinnedSequence.current !== null && pinnedSequence.current !== result.sequence) {
              return;
            }
            if (pinnedSequence.current === null) {
              pinnedSequence.current = result.sequence;
            }
            setSaved(result);
          },
          (error) => {
            if (!cancelled) {
              setSaveError(failureMessage(error));
            }
          },
        );
      },
      (error) => {
        if (!cancelled) {
          setSaveError(failureMessage(error));
        }
      },
    );
    return () => {
      cancelled = true;
    };
  }, [client, historyToken, mode, orderId]);

  useEffect(() => {
    if (!definition || definition.orderTypeId !== orderTypeId) {
      return undefined;
    }
    const ticket = generation.current + 1;
    generation.current = ticket;
    const expected: EvaluationIdentity = {
      generation: ticket,
      orderId: mode === 'order' ? orderId ?? null : null,
      orderTypeId: definition.orderTypeId,
      templateVersionId: definition.templateVersionId,
    };
    const body = {
      templateVersionId: definition.templateVersionId,
      inputs: Object.entries(inputs)
        .filter(([, value]) => value.trim() !== '')
        .map(([fieldId, value]) => ({ fieldId, value })),
      selections: canChooseRates ? selections.filter((selection) => selection.quantityUnitConfirmed && selection.costBasisConfirmed) : [],
    };
    const timer = window.setTimeout(() => {
      const request = mode === 'order' && orderId
        ? client.evaluateOrder(orderId, body)
        : client.evaluateOrderType(definition.orderTypeId, body);
      void request.then(
        (result) => {
          if (evaluationMatches(expected, result, generation.current, closed.current)) {
            setDraftResult(result);
            setDraftError(null);
          }
        },
        (error) => {
          if (generation.current === ticket && !closed.current) {
            setDraftError(failureMessage(error));
            setDraftResult(null);
          }
        },
      );
    }, draftPauseMs);
    return () => window.clearTimeout(timer);
  }, [canChooseRates, client, definition, inputs, mode, orderId, orderTypeId, selections]);

  function chooseRate(field: CalculatorField, versionId: string) {
    setSelections((current) => [
      ...current.filter((selection) => selection.fieldId !== field.fieldId),
      {
        fieldId: field.fieldId,
        sourceKind: field.rateSourceKind ?? '',
        versionId,
        quantityUnitConfirmed: false,
        costBasisConfirmed: false,
      },
    ]);
    setChooser(null);
  }

  function confirm(fieldId: string, patch: Partial<Pick<CalculationSelection, 'quantityUnitConfirmed' | 'costBasisConfirmed'>>) {
    setSelections((current) => current.map((selection) => (
      selection.fieldId === fieldId ? { ...selection, ...patch } : selection
    )));
  }

  async function saveCalculation() {
    if (mode !== 'order' || !orderId || !definition || orderDirty || (uncertain && pendingSave === null)) {
      return;
    }
    const body = pendingSave ?? {
      expectedSequence: history?.latestSequence ?? 0,
      expectedOrderVersion: orderVersion,
      templateVersionId: definition.templateVersionId,
      inputs: Object.entries(inputs)
        .filter(([, value]) => value.trim() !== '')
        .map(([fieldId, value]) => ({ fieldId, value })),
      selections: canChooseRates ? selections.filter((selection) => selection.quantityUnitConfirmed && selection.costBasisConfirmed) : [],
    };
    setPendingSave(body);
    setSaving(true);
    setSaveError(null);
    try {
      const result = await client.save(orderId, body, saveKey.current);
      if (closed.current || result.orderId !== orderId) {
        return;
      }
      saveKey.current = crypto.randomUUID();
      setPendingSave(null);
      setUncertain(false);
      clearCalculatorDraft(orderId);
      pinnedSequence.current = result.sequence;
      setSaved(result);
      setHistoryToken((value) => value + 1);
    } catch (error) {
      const kind = classifySaveFailure(error);
      if (kind === 'uncertain') {
        setUncertain(true);
        setSaveError(uncertainCalculationMessage);
        return;
      }
      setPendingSave(null);
      saveKey.current = crypto.randomUUID();
      setUncertain(false);
      setSaveError(failureMessage(error));
      if (error instanceof ApiRequestError && error.status === 409) {
        onStale?.();
        setHistoryToken((value) => value + 1);
      }
    } finally {
      if (!closed.current) {
        setSaving(false);
      }
    }
  }

  async function openSaved(sequence: number) {
    if (!orderId) {
      return;
    }
    if (acceptanceLockedRef.current && sequence !== pinnedSequence.current) {
      setAcceptanceLocked(true);
      return;
    }
    pinnedSequence.current = sequence;
    try {
      const result = await client.read(orderId, sequence);
      if (!closed.current && result.orderId === orderId && result.sequence === sequence) {
        setSaved(result);
      }
    } catch (error) {
      if (!closed.current) {
        setSaveError(failureMessage(error));
      }
    }
  }

  const reviewPrice = hasAgreedPrice && Boolean(history?.items.some((item) => item.previousType));
  const saveDisabled = mode !== 'order' || !definition || !history || orderDirty || saving || (uncertain && pendingSave === null);

  return (
    <Box component="section" aria-label="Calculations" sx={{ mb: 1, p: 1, border: 1, borderColor: 'divider', borderRadius: 1, minWidth: 0 }}>
      <Typography component="h2" sx={{ fontSize: tokens.size.body, fontWeight: 700, m: 0 }}>Calculations</Typography>
      {savedTypeDiffers ? <Typography role="status" sx={{ mt: 0.75, fontSize: tokens.size.body }}>{savedTypeMessage}</Typography> : null}
      {typeNote ? <Typography role="status" sx={{ mt: 0.75, fontSize: tokens.size.body }}>{typeNote}</Typography> : null}
      {reviewPrice ? <Typography role="status" sx={{ mt: 0.75, fontSize: tokens.size.body }}>{priceReviewMessage}</Typography> : null}
      {loadError ? <Typography role="alert" sx={{ mt: 0.75, fontSize: tokens.size.body }}>{loadError}</Typography> : null}
      <Box component="section" aria-label="Draft calculation" sx={{ mt: 1, minWidth: 0 }}>
        <Typography component="h3" sx={{ fontSize: tokens.size.body, fontWeight: 700, m: 0 }}>Draft</Typography>
        <Typography sx={{ fontSize: 12, color: 'text.secondary' }}>Not saved</Typography>
        {definition?.fields.filter((field) => field.role === 'input').map((field) => (
          <Box key={field.fieldId} sx={{ mt: 1 }}>
            {field.kind === 'boolean' ? (
              <FormControlLabel
                label={field.label}
                control={(
                  <Checkbox
                    checked={inputs[field.fieldId] === 'true'}
                    disabled={uncertain}
                    onChange={(event) => setInputs((current) => ({ ...current, [field.fieldId]: event.target.checked ? 'true' : 'false' }))}
                  />
                )}
              />
            ) : (
              <TextField
                label={field.label}
                value={inputs[field.fieldId] ?? ''}
                disabled={uncertain}
                size="small"
                fullWidth
                slotProps={{ htmlInput: { inputMode: 'decimal', 'aria-label': field.label } }}
                onChange={(event) => setInputs((current) => ({ ...current, [field.fieldId]: event.target.value }))}
              />
            )}
          </Box>
        ))}
        {canChooseRates ? definition?.fields.filter((field) => field.role === 'rate_value').map((field) => {
          const selection = selections.find((item) => item.fieldId === field.fieldId);
          const fact = draftResult?.fields.find((item) => item.fieldId === field.fieldId)?.rate;
          return (
            <Box key={field.fieldId} sx={{ mt: 1, minWidth: 0 }}>
              <Typography sx={{ fontSize: tokens.size.body, fontWeight: 700 }}>{field.label}</Typography>
              <Button size="small" disabled={uncertain} onClick={() => setChooser(field)}>
                {rateButton(field.rateSourceKind)}
              </Button>
              {fact ? <Typography sx={{ mt: 0.5, fontSize: tokens.size.body, overflowWrap: 'anywhere' }}>{describeRate(fact)}</Typography> : null}
              {selection ? (
                <Box sx={{ display: 'flex', flexDirection: 'column' }}>
                  <FormControlLabel
                    label="Quantity unit confirmed"
                    control={(
                      <Checkbox
                        checked={selection.quantityUnitConfirmed}
                        disabled={uncertain}
                        onChange={(event) => confirm(field.fieldId, { quantityUnitConfirmed: event.target.checked })}
                      />
                    )}
                  />
                  <FormControlLabel
                    label="Calculation cost basis confirmed"
                    control={(
                      <Checkbox
                        checked={selection.costBasisConfirmed}
                        disabled={uncertain}
                        onChange={(event) => confirm(field.fieldId, { costBasisConfirmed: event.target.checked })}
                      />
                    )}
                  />
                </Box>
              ) : null}
            </Box>
          );
        }) : null}
        {draftError ? <Typography role="alert" sx={{ mt: 1, fontSize: tokens.size.body }}>{draftError}</Typography> : null}
        <ResultList fields={draftResult?.fields ?? []} />
        {mode === 'new' ? <Typography sx={{ mt: 1, fontSize: tokens.size.body }}>{createFirstMessage}</Typography> : null}
        {mode === 'order' ? (
          <Box sx={{ mt: 1 }}>
            {orderDirty ? <Typography role="status" sx={{ mb: 0.75, fontSize: tokens.size.body }}>{dirtyMessage}</Typography> : null}
            <Button variant="contained" disabled={saveDisabled} onClick={() => void saveCalculation()}>
              {uncertain ? 'Retry the original save' : 'Save calculation'}
            </Button>
          </Box>
        ) : null}
        {saveError ? <Typography role="alert" sx={{ mt: 0.75, fontSize: tokens.size.body }}>{saveError}</Typography> : null}
      </Box>
      {mode === 'order' ? (
        <Box component="section" aria-label="Saved calculations" sx={{ mt: 1.5, minWidth: 0 }}>
          <Typography component="h3" sx={{ fontSize: tokens.size.body, fontWeight: 700, m: 0 }}>Saved</Typography>
          {history && history.items.length === 0 ? <Typography sx={{ mt: 0.5, fontSize: tokens.size.body }}>No saved calculation yet.</Typography> : null}
          <Box component="ul" sx={{ listStyle: 'none', p: 0, m: 0 }}>
            {history?.items.map((item) => (
              <Box component="li" key={item.sequence} sx={{ mt: 0.5 }}>
                <Button size="small" disabled={acceptanceLocked && item.sequence !== saved?.sequence} onClick={() => void openSaved(item.sequence)}>
                  {`${item.isCurrent ? 'Current' : 'Earlier'} calculation ${item.sequence}${item.previousType ? `, previous order type ${item.orderTypeName}` : ''}`}
                </Button>
              </Box>
            ))}
          </Box>
          {acceptanceLocked ? <Typography role="status" sx={{ mt: 0.75, fontSize: tokens.size.body }}>{acceptanceLockedMessage}</Typography> : null}
          {saved ? (
            <Box sx={{ mt: 1 }} aria-label={`Saved calculation ${saved.sequence}`}>
              <Typography sx={{ fontSize: tokens.size.body, fontWeight: 700 }}>
                {`Saved calculation ${saved.sequence}${saved.previousType ? ` for previous order type ${saved.orderTypeName}` : ''}`}
              </Typography>
              <ResultList fields={saved.fields} />
              {priceAcceptance ? <AcceptSavedPrice key={saved.resultId} saved={saved} acceptance={priceAcceptance} onUnresolved={setAcceptanceUnresolved} /> : null}
            </Box>
          ) : null}
        </Box>
      ) : null}
      {chooser && canChooseRates ? (
        <RateChoiceDialog
          field={chooser}
          client={client}
          onClose={() => setChooser(null)}
          onChoose={(versionId) => chooseRate(chooser, versionId)}
        />
      ) : null}
    </Box>
  );
}

function ResultList({ fields }: { fields: CalculationState[] }) {
  if (fields.length === 0) {
    return null;
  }
  return (
    <Box component="ul" sx={{ listStyle: 'none', p: 0, m: 0 }}>
      {fields.map((field) => (
        <Box component="li" key={field.fieldId} sx={{ mt: 0.5, minWidth: 0 }}>
          <Typography sx={{ fontSize: tokens.size.body, overflowWrap: 'anywhere' }}>{describeState(field)}</Typography>
        </Box>
      ))}
    </Box>
  );
}

function describeState(field: CalculationState) {
  if (field.state === 'value' && field.value !== null) {
    return `${field.label}: ${field.value}${field.unit ? ` ${field.unit}` : ''}`;
  }
  if (field.state === 'awaiting_price') {
    return `${field.label}: Awaiting price selection.`;
  }
  if (field.state === 'missing') {
    return `${field.label}: ${field.message ?? 'A required value is missing.'}`;
  }
  if (field.state === 'unavailable') {
    return `${field.label}: ${field.message ?? 'This result is not available.'}`;
  }
  return `${field.label}: ${field.message ?? 'This result could not be calculated.'}`;
}

function rateButton(source: string | null) {
  if (source === 'internal_rate') {
    return 'Choose internal rate';
  }
  if (source === 'purchase') {
    return 'Choose purchase price';
  }
  return 'Choose supplier quotation';
}

function describeRate(rate: RateFact) {
  const name = rate.supplierName ?? rate.rateName ?? 'Selected rate';
  const item = rate.itemName ? `, ${rate.itemName}` : '';
  const inactive = rate.supplierActive === false ? ', inactive supplier' : '';
  const batch = rate.quotedBatchQuantity ? `, batch ${rate.quotedBatchQuantity}` : '';
  const range = rate.quantityFrom || rate.quantityTo
    ? `, range ${rate.quantityFrom ?? 'not recorded'} to ${rate.quantityTo ?? 'not recorded'}`
    : '';
  const tax = rate.taxTreatment ? `, tax ${rate.taxTreatment}` : '';
  const reused = rate.reused ? ', previously authorized' : '';
  if (rate.sourceKind === 'purchase') {
    const unit = rate.quantityUnit ? `, quantity unit ${rate.quantityUnit}` : '';
    return `${name}${inactive}, version ${rate.sequence}, ${rate.amount} ${rate.currency}, ${rate.priceBasis}${unit}${batch}${range}${tax}. A purchase date is not a validity period.${reused}`;
  }
  const from = rate.validFrom ? `recorded from ${rate.validFrom}` : 'no recorded start';
  const to = rate.validTo ? `recorded to ${rate.validTo}` : 'no recorded end';
  return `${name}${item}${inactive}, ${rate.amount} ${rate.currency}, ${rate.priceBasis}${batch}${range}${tax}, ${from}, ${to}${reused}`;
}

function RateChoiceDialog({
  field,
  client,
  onClose,
  onChoose,
}: {
  field: CalculatorField;
  client: OrderCalculatorClient;
  onClose: () => void;
  onChoose: (versionId: string) => void;
}) {
  const [search, setSearch] = useState('');
  const [page, setPage] = useState(1);
  const [quotations, setQuotations] = useState<QuotationOption[]>([]);
  const [rates, setRates] = useState<InternalRateOption[]>([]);
  const [purchases, setPurchases] = useState<PurchasePriceOption[]>([]);
  const [total, setTotal] = useState(0);
  const [error, setError] = useState<string | null>(null);
  const internal = field.rateSourceKind === 'internal_rate';
  const purchase = field.rateSourceKind === 'purchase';

  useEffect(() => {
    let cancelled = false;
    const timer = window.setTimeout(() => {
      const request = purchase
        ? client.purchasePrices(search, page)
        : internal
          ? client.internalRates(search, page)
          : client.quotations(search, page);
      void request.then(
        (result) => {
          if (cancelled) {
            return;
          }
          setTotal(result.total);
          setError(null);
          if (purchase) {
            setPurchases(result.items as PurchasePriceOption[]);
          } else if (internal) {
            setRates(result.items as InternalRateOption[]);
          } else {
            setQuotations(result.items as QuotationOption[]);
          }
        },
        (loadError) => {
          if (!cancelled) {
            setError(failureMessage(loadError));
          }
        },
      );
    }, draftPauseMs);
    return () => {
      cancelled = true;
      window.clearTimeout(timer);
    };
  }, [client, internal, page, purchase, search]);

  return (
    <Dialog open onClose={onClose} fullWidth maxWidth="sm">
      <DialogTitle>{purchase ? 'Purchase prices' : internal ? 'Internal rates' : 'Supplier quotations'}</DialogTitle>
      <DialogContent sx={{ minWidth: 0 }}>
        <TextField
          label="Search"
          value={search}
          size="small"
          fullWidth
          sx={{ mt: 0.5 }}
          onChange={(event) => {
            setSearch(event.target.value);
            setPage(1);
          }}
        />
        {error ? <Typography role="alert" sx={{ mt: 1, fontSize: tokens.size.body }}>{error}</Typography> : null}
        {purchase ? (
          <Typography sx={{ mt: 1, fontSize: tokens.size.body }}>
            A recorded purchase date is not a validity period. The calculation uses the version you select.
          </Typography>
        ) : null}
        <Box component="ul" sx={{ listStyle: 'none', p: 0, m: 0 }}>
          {purchase ? purchases.map((price) => (
            <Box component="li" key={price.versionId} sx={{ mt: 1 }}>
              <Button fullWidth sx={{ justifyContent: 'flex-start', textAlign: 'left', overflowWrap: 'anywhere' }} onClick={() => onChoose(price.versionId)}>
                {describePurchase(price)}
              </Button>
            </Box>
          )) : internal ? rates.map((rate) => (
            <Box component="li" key={rate.versionId} sx={{ mt: 1 }}>
              <Button fullWidth sx={{ justifyContent: 'flex-start', textAlign: 'left', overflowWrap: 'anywhere' }} onClick={() => onChoose(rate.versionId)}>
                {describeInternal(rate)}
              </Button>
            </Box>
          )) : quotations.map((quotation) => (
            <Box component="li" key={quotation.versionId} sx={{ mt: 1 }}>
              <Button fullWidth sx={{ justifyContent: 'flex-start', textAlign: 'left', overflowWrap: 'anywhere' }} onClick={() => onChoose(quotation.versionId)}>
                {describeQuotation(quotation)}
              </Button>
            </Box>
          ))}
        </Box>
        {total > 50 ? (
          <Box sx={{ display: 'flex', gap: 1, mt: 1 }}>
            <Button disabled={page <= 1} onClick={() => setPage((current) => current - 1)}>Previous</Button>
            <Button disabled={page * 50 >= total} onClick={() => setPage((current) => current + 1)}>Next</Button>
          </Box>
        ) : null}
      </DialogContent>
    </Dialog>
  );
}

function describeQuotation(quotation: QuotationOption) {
  const item = quotation.itemName ?? 'No catalog item';
  const active = quotation.supplierActive ? '' : ', inactive supplier';
  const current = quotation.isCurrent ? '' : ', earlier version';
  const batch = quotation.quotedBatchQuantity ? `, batch ${quotation.quotedBatchQuantity}` : '';
  const range = quotation.quantityFrom || quotation.quantityTo
    ? `, range ${quotation.quantityFrom ?? 'not recorded'} to ${quotation.quantityTo ?? 'not recorded'}`
    : '';
  const from = quotation.validFrom ? `recorded from ${quotation.validFrom}` : 'no recorded start';
  const to = quotation.validTo ? `recorded to ${quotation.validTo}` : 'no recorded end';
  return `${quotation.supplierName}, ${item}${active}${current}, ${quotation.amount} ${quotation.currency}, ${quotation.priceBasis}${batch}${range}, tax ${quotation.taxTreatment}, ${from}, ${to}`;
}

function describePurchase(price: PurchasePriceOption) {
  const active = price.supplierActive ? '' : ', inactive supplier';
  const current = price.isCurrent ? '' : ', earlier version';
  const batch = price.quotedBatchQuantity ? `, batch ${price.quotedBatchQuantity}` : '';
  const range = price.quantityFrom || price.quantityTo
    ? `, range ${price.quantityFrom ?? 'not recorded'} to ${price.quantityTo ?? 'not recorded'}`
    : '';
  const source = price.purchasedOn ? ` Purchased ${price.purchasedOn}. That date is not a validity period.` : '';
  const specification = price.sourceSpecifications ? ` ${price.sourceSpecifications}.` : '';
  return `${price.supplierName}${active}${current}, version ${price.sequence}, ${price.amount} ${price.currency}, ${price.priceBasis}, quantity unit ${price.quantityUnit}${batch}${range}, tax ${price.taxTreatment}.${specification}${source}`;
}

function describeInternal(rate: InternalRateOption) {
  const current = rate.isCurrent ? '' : ', earlier version';
  const from = rate.validFrom ? `recorded from ${rate.validFrom}` : 'no recorded start';
  const to = rate.validTo ? `recorded to ${rate.validTo}` : 'no recorded end';
  return `${rate.name}${current}, ${rate.amount} ${rate.currency}, ${rate.priceBasis}, ${from}, ${to}`;
}
