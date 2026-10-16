import { useEffect, useState } from 'react';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Typography from '@mui/material/Typography';
import { failureMessage } from '../api/client';
import { DataTable } from '../../shared/table/DataTable';
import { ErrorState, LoadingState } from '../../shared/states/AsyncStates';
import { tokens } from '../../theme/tokens';
import { PurchasePriceEditor } from './PurchasePriceDraft';
import type { PurchaseLine, PurchasePriceDetail, PurchasePriceSummary, PurchasePriceVersion } from './purchaseClient';
import { presentPrice, priceSummary, rangeLabel, taxLabel, type PurchasingClient, type PurchasingPage } from './purchasingClient';

export function PurchasePricesSection({
  client,
  canManage,
  canOpenPurchase,
  onOpenPurchase,
  onDirtyChange,
}: {
  client: PurchasingClient;
  canManage: boolean;
  canOpenPurchase: boolean;
  onOpenPurchase?: (purchaseId: string) => void;
  onDirtyChange: (dirty: boolean) => void;
}) {
  const [search, setSearch] = useState('');
  const [page, setPage] = useState(1);
  const [rows, setRows] = useState<PurchasingPage<PurchasePriceSummary> | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [reload, setReload] = useState(0);
  const [selectedId, setSelectedId] = useState<string | null>(null);
  const [detail, setDetail] = useState<PurchasePriceDetail | null>(null);
  const [versions, setVersions] = useState<PurchasePriceVersion[] | null>(null);
  const [revising, setRevising] = useState(false);

  useEffect(() => {
    let cancelled = false;
    void client.listPurchasePrices({ search, page, pageSize: 50 }).then(
      (result) => {
        if (!cancelled) {
          setRows(result);
          setError(null);
        }
      },
      (caught: unknown) => {
        if (!cancelled) {
          setError(failureMessage(caught));
        }
      },
    );
    return () => {
      cancelled = true;
    };
  }, [client, page, reload, search]);

  useEffect(() => {
    if (!selectedId) {
      return undefined;
    }
    let cancelled = false;
    void Promise.all([client.getPurchasePrice(selectedId), client.listPurchasePriceVersions(selectedId, 1)]).then(
      ([next, history]) => {
        if (!cancelled) {
          setDetail(next);
          setVersions(history.items);
        }
      },
      (caught: unknown) => {
        if (!cancelled) {
          setError(failureMessage(caught));
        }
      },
    );
    return () => {
      cancelled = true;
    };
  }, [client, reload, selectedId]);

  return (
    <Box sx={{ display: 'flex', flexDirection: 'column', gap: 1 }}>
      <Typography sx={{ color: 'text.secondary', fontSize: tokens.size.body }}>
        A purchase-sourced price records the amount and basis you submit. It is not a supplier quotation and not an internal machine or labor rate. A later purchase correction does not change a recorded version.
      </Typography>
      <Box
        component="input"
        aria-label="Search purchase prices"
        value={search}
        onChange={(event) => {
          setSearch(event.target.value);
          setPage(1);
        }}
        sx={{ maxWidth: 280, minHeight: tokens.size.control, font: 'inherit', fontSize: tokens.size.body, px: 0.75, border: 1, borderColor: 'divider', borderRadius: 1 }}
      />
      {error ? <ErrorState title="Purchase prices could not be loaded." detail={error} onRetry={() => setReload((value) => value + 1)} /> : null}
      <Box sx={{ display: 'grid', gridTemplateColumns: { xs: '1fr', md: 'minmax(0, 1.2fr) minmax(300px, 0.8fr)' }, gap: 2, alignItems: 'start' }}>
        <Box>
          {rows === null && !error ? <LoadingState label="Loading purchase prices" /> : null}
          {rows ? (
            <DataTable
              columns={[
                {
                  id: 'source',
                  header: 'Purchase price',
                  render: (row) => {
                    const known = purchaseKnown(canOpenPurchase, row.purchaseId);
                    const supplier = row.supplierActive ? row.supplierName : `${row.supplierName} (inactive)`;
                    return (
                    <Box sx={{ display: 'flex', flexDirection: 'column', alignItems: 'flex-start', gap: 0.5 }}>
                      <Button variant="text" onClick={() => { setSelectedId(row.id); setRevising(false); }} sx={{ p: 0, minWidth: 0, textTransform: 'none', fontWeight: 600 }}>
                        {known && row.sourceLineSortOrder != null ? `${supplier}, line ${row.sourceLineSortOrder}` : supplier}
                      </Button>
                      <Typography sx={{ fontSize: tokens.size.body }}>
                        {known
                          ? `Source: Purchase. Purchased ${row.purchasedOn}. ${row.sourceSpecifications ?? 'Specification not recorded'}. ${rangeLabel(row.quantityFrom, row.quantityTo)}.`
                          : `Source: Purchase. ${rangeLabel(row.quantityFrom, row.quantityTo)}.`}
                      </Typography>
                      {known && row.purchaseId && onOpenPurchase ? (
                        <Button size="small" onClick={() => onOpenPurchase(row.purchaseId!)}>Open purchase</Button>
                      ) : null}
                    </Box>
                    );
                  },
                },
                {
                  id: 'amount',
                  header: 'Amount',
                  render: (row) => {
                    const presentation = presentPrice(row.amount, row.currency, row.priceBasis, row.quotedBatchQuantity);
                    return (
                      <Box>
                        <Typography sx={{ fontSize: tokens.size.body }}>{presentation.amountText}</Typography>
                        {presentation.quantityText ? <Typography sx={{ fontSize: tokens.size.body }}>{presentation.quantityText}</Typography> : null}
                        {presentation.basisText ? <Typography sx={{ fontSize: tokens.size.body }}>{presentation.basisText}</Typography> : null}
                        <Typography sx={{ fontSize: tokens.size.body }}>{`Quantity unit: ${row.quantityUnit}`}</Typography>
                      </Box>
                    );
                  },
                },
                { id: 'tax', header: 'Tax treatment', render: (row) => taxLabel(row.taxTreatment) },
              ]}
              rows={rows.items}
              getRowKey={(row) => row.id}
              emptyTitle="No purchase-sourced supplier prices yet."
            />
          ) : null}
        </Box>
        <Box sx={{ border: 1, borderColor: 'divider', borderRadius: 1, p: 1 }}>
          {detail && versions ? (
            <Box sx={{ display: 'flex', flexDirection: 'column', gap: 1 }}>
              <Typography component="h2" sx={{ fontSize: 16, fontWeight: 700 }}>Purchase price</Typography>
              <Typography sx={{ fontSize: tokens.size.body }}>{sourceHeading(detail, canOpenPurchase)}</Typography>
              <Typography sx={{ fontSize: tokens.size.body }}>{priceSummary(presentPrice(detail.current.amount, detail.current.currency, detail.current.priceBasis, detail.current.quotedBatchQuantity))}</Typography>
              <Typography sx={{ fontSize: tokens.size.body }}>{`Quantity unit: ${detail.current.quantityUnit}. Tax: ${taxLabel(detail.current.taxTreatment)}.`}</Typography>
              {purchaseKnown(canOpenPurchase, detail.purchaseId) && detail.current.sourceQuantity != null && detail.current.sourceUnitPrice != null && detail.current.sourceLineTotal != null ? (
                <Typography sx={{ fontSize: tokens.size.body }}>{`Original line quantity ${detail.current.sourceQuantity}${detail.current.sourceQuantityUnit ? ` ${detail.current.sourceQuantityUnit}` : ''}. Original unit price ${detail.current.sourceUnitPrice} ${detail.current.currency}. Original line total ${detail.current.sourceLineTotal} ${detail.current.currency}.`}</Typography>
              ) : null}
              {purchaseKnown(canOpenPurchase, detail.purchaseId) && detail.current.purchaseHadCorrection ? (
                <Typography sx={{ fontSize: tokens.size.body }}>This version was submitted while the purchase already had a correction. The amount is the submitted amount, not a corrected line price.</Typography>
              ) : null}
              {purchaseKnown(canOpenPurchase, detail.purchaseId) && detail.purchaseId && onOpenPurchase ? (
                <Button size="small" onClick={() => onOpenPurchase(detail.purchaseId!)}>Open purchase</Button>
              ) : null}
              <Typography sx={{ fontSize: tokens.size.body, fontWeight: 700 }}>History</Typography>
              {versions.map((version) => (
                <Typography key={version.id} sx={{ fontSize: tokens.size.body }}>
                  {`${version.isCurrent ? 'Current version' : 'Earlier version'} ${version.sequence}. ${priceSummary(presentPrice(version.amount, version.currency, version.priceBasis, version.quotedBatchQuantity))} Tax: ${taxLabel(version.taxTreatment)}. Quantity unit: ${version.quantityUnit}. Source: Purchase.`}
                </Typography>
              ))}
              {canManage && sourceReady(detail, canOpenPurchase) && !revising ? (
                <Button size="small" variant="contained" onClick={() => setRevising(true)}>Revise supplier price</Button>
              ) : null}
              {canManage && sourceReady(detail, canOpenPurchase) && revising ? (
                <PurchasePriceEditor
                  source={{
                    supplierName: detail.supplierName,
                    purchasedOn: detail.current.purchasedOn ?? '',
                    currency: detail.current.currency,
                    purchaseId: detail.purchaseId ?? '',
                    corrected: detail.current.purchaseHadCorrection ?? false,
                    line: lineFrom(detail),
                  }}
                  existing={detail}
                  client={{
                    getByLine: client.getPurchasePriceByLine,
                    save: client.savePurchasePrice,
                    resolve: client.resolvePurchasePrice,
                  }}
                  onDirtyChange={onDirtyChange}
                  onClose={() => setRevising(false)}
                  onSaved={() => {
                    setRevising(false);
                    setReload((value) => value + 1);
                  }}
                />
              ) : null}
            </Box>
          ) : (
            <Typography sx={{ fontSize: tokens.size.body, color: 'text.secondary' }}>Select a purchase-sourced price.</Typography>
          )}
        </Box>
      </Box>
    </Box>
  );
}

function purchaseKnown(canOpenPurchase: boolean, purchaseId: string | undefined): boolean {
  return canOpenPurchase && purchaseId != null;
}

function sourceHeading(detail: PurchasePriceDetail, canOpenPurchase: boolean): string {
  const supplier = detail.supplierActive ? detail.supplierName : `${detail.supplierName} (inactive)`;
  if (!purchaseKnown(canOpenPurchase, detail.purchaseId) || detail.current.purchasedOn == null || detail.current.sourceLineSortOrder == null) {
    return `Source: Purchase. ${supplier}.`;
  }
  return `Source: Purchase. ${supplier}. Purchased ${detail.current.purchasedOn}. Line ${detail.current.sourceLineSortOrder}.`;
}

function sourceReady(detail: PurchasePriceDetail, canOpenPurchase: boolean): boolean {
  return purchaseKnown(canOpenPurchase, detail.purchaseId)
    && detail.purchaseLineId != null
    && detail.current.purchasedOn != null
    && detail.current.purchaseHadCorrection != null
    && detail.current.sourceLineSortOrder != null
    && detail.current.sourceQuantity != null
    && detail.current.sourceUnitPrice != null
    && detail.current.sourceLineTotal != null;
}

function lineFrom(detail: PurchasePriceDetail): PurchaseLine {
  return {
    id: detail.purchaseLineId ?? '',
    sortOrder: detail.current.sourceLineSortOrder ?? 0,
    specifications: detail.current.sourceSpecifications ?? null,
    quantityUnit: detail.current.sourceQuantityUnit ?? null,
    priceBasis: detail.current.sourcePriceBasis ?? null,
    quantity: detail.current.sourceQuantity ?? '',
    unitPrice: detail.current.sourceUnitPrice ?? '',
    referenceAmount: detail.current.sourceLineTotal ?? '',
    lineTotal: detail.current.sourceLineTotal ?? '',
    discrepancyReason: null,
  };
}
