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
  onDirtyChange,
}: {
  client: PurchasingClient;
  canManage: boolean;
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
                  render: (row) => (
                    <Box sx={{ display: 'flex', flexDirection: 'column', alignItems: 'flex-start', gap: 0.5 }}>
                      <Button variant="text" onClick={() => { setSelectedId(row.id); setRevising(false); }} sx={{ p: 0, minWidth: 0, textTransform: 'none', fontWeight: 600 }}>
                        {`${row.supplierActive ? row.supplierName : `${row.supplierName} (inactive)`}, line ${row.sourceLineSortOrder}`}
                      </Button>
                      <Typography sx={{ fontSize: tokens.size.body }}>
                        {`Source: Purchase. Purchased ${row.purchasedOn}. ${row.sourceSpecifications ?? 'Specification not recorded'}. ${rangeLabel(row.quantityFrom, row.quantityTo)}.`}
                      </Typography>
                    </Box>
                  ),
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
              <Typography sx={{ fontSize: tokens.size.body }}>{`Source: Purchase. ${detail.supplierActive ? detail.supplierName : `${detail.supplierName} (inactive)`}. Purchased ${detail.current.purchasedOn}. Line ${detail.current.sourceLineSortOrder}.`}</Typography>
              <Typography sx={{ fontSize: tokens.size.body }}>{priceSummary(presentPrice(detail.current.amount, detail.current.currency, detail.current.priceBasis, detail.current.quotedBatchQuantity))}</Typography>
              <Typography sx={{ fontSize: tokens.size.body }}>{`Quantity unit: ${detail.current.quantityUnit}. Tax: ${taxLabel(detail.current.taxTreatment)}.`}</Typography>
              <Typography sx={{ fontSize: tokens.size.body }}>{`Original line quantity ${detail.current.sourceQuantity}${detail.current.sourceQuantityUnit ? ` ${detail.current.sourceQuantityUnit}` : ''}. Original unit price ${detail.current.sourceUnitPrice} ${detail.current.currency}. Original line total ${detail.current.sourceLineTotal} ${detail.current.currency}.`}</Typography>
              {detail.current.purchaseHadCorrection ? (
                <Typography sx={{ fontSize: tokens.size.body }}>This version was submitted while the purchase already had a correction. The amount is the submitted amount, not a corrected line price.</Typography>
              ) : null}
              <Typography sx={{ fontSize: tokens.size.body, fontWeight: 700 }}>History</Typography>
              {versions.map((version) => (
                <Typography key={version.id} sx={{ fontSize: tokens.size.body }}>
                  {`${version.isCurrent ? 'Current version' : 'Earlier version'} ${version.sequence}. ${priceSummary(presentPrice(version.amount, version.currency, version.priceBasis, version.quotedBatchQuantity))} Tax: ${taxLabel(version.taxTreatment)}. Quantity unit: ${version.quantityUnit}. Source: Purchase.`}
                </Typography>
              ))}
              {canManage && !revising ? (
                <Button size="small" variant="contained" onClick={() => setRevising(true)}>Revise supplier price</Button>
              ) : null}
              {canManage && revising ? (
                <PurchasePriceEditor
                  source={{
                    supplierName: detail.supplierName,
                    purchasedOn: detail.current.purchasedOn,
                    currency: detail.current.currency,
                    purchaseId: detail.purchaseId,
                    corrected: detail.current.purchaseHadCorrection,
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

function lineFrom(detail: PurchasePriceDetail): PurchaseLine {
  return {
    id: detail.purchaseLineId,
    sortOrder: detail.current.sourceLineSortOrder,
    specifications: detail.current.sourceSpecifications,
    quantityUnit: detail.current.sourceQuantityUnit,
    priceBasis: detail.current.sourcePriceBasis,
    quantity: detail.current.sourceQuantity,
    unitPrice: detail.current.sourceUnitPrice,
    referenceAmount: detail.current.sourceLineTotal,
    lineTotal: detail.current.sourceLineTotal,
    discrepancyReason: null,
  };
}
