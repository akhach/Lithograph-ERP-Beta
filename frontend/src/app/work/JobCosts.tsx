import { useEffect, useRef, useState } from 'react';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Dialog from '@mui/material/Dialog';
import DialogContent from '@mui/material/DialogContent';
import Typography from '@mui/material/Typography';
import { failureMessage, type CurrentUser } from '../api/client';
import { formatStoredDecimal } from '../../shared/money/formatStoredDecimal';
import { tokens } from '../../theme/tokens';
import { type Account, accountsClient, viewAccountsPermission } from '../finance/accountClient';
import { canApplySupplierAdvance, canReleaseSupplierAdvance, supplierAdvanceClient } from '../finance/supplierAdvanceClient';
import { canCorrectSupplierPayment } from '../purchasing/supplierPaymentCorrectionRecovery';
import { PurchaseDetails, PurchaseDraftPanel } from '../purchasing/PurchasesPage';
import {
  allocatePurchaseCostsPermission,
  purchaseClient,
  purchasePriceClient,
  recordPurchasesPermission,
  recordSupplierPaymentsPermission,
  viewActualCostPermission,
  type PurchaseClient,
  type PurchaseDetail,
  type PurchasePriceClient,
} from '../purchasing/purchaseClient';
import { manageSupplierPricesPermission } from '../purchasing/purchasingClient';
import { viewWorkPermission } from './workClient';
import {
  jobCostClient,
  viewEstimatedCostPermission,
  type JobCostClient,
  type JobCostLine,
  type OrderEstimate,
  type OrderActualCost,
  type ProjectActualCost,
  type WorkSupplierSettlement,
} from './jobCostClient';

const sectionSx = { mb: 1, p: 1, border: 1, borderColor: 'divider', borderRadius: 1 } as const;

export function OrderCostSections({
  user,
  orderId,
  costs = jobCostClient,
  purchases = purchaseClient,
  prices = purchasePriceClient,
}: {
  user: CurrentUser;
  orderId: string;
  costs?: JobCostClient;
  purchases?: PurchaseClient;
  prices?: PurchasePriceClient;
}) {
  return (
    <CostSections
      user={user}
      kind="order"
      subjectId={orderId}
      costs={costs}
      purchases={purchases}
      prices={prices}
      contextNote="Recording this purchase does not allocate its cost to this order. Allocation stays a separate step."
    />
  );
}

export function ProjectCostSections({
  user,
  projectId,
  costs = jobCostClient,
  purchases = purchaseClient,
  prices = purchasePriceClient,
}: {
  user: CurrentUser;
  projectId: string;
  costs?: JobCostClient;
  purchases?: PurchaseClient;
  prices?: PurchasePriceClient;
}) {
  return (
    <CostSections
      user={user}
      kind="project"
      subjectId={projectId}
      costs={costs}
      purchases={purchases}
      prices={prices}
      contextNote="Recording this purchase does not allocate its cost to this project. Allocation stays a separate step."
    />
  );
}

function CostSections({
  user,
  kind,
  subjectId,
  costs,
  purchases,
  prices,
  contextNote,
}: {
  user: CurrentUser;
  kind: 'order' | 'project';
  subjectId: string;
  costs: JobCostClient;
  purchases: PurchaseClient;
  prices: PurchasePriceClient;
  contextNote: string;
}) {
  const canEstimate = user.permissions.includes(viewEstimatedCostPermission);
  const canActual = user.permissions.includes(viewActualCostPermission);
  const canRecord = user.permissions.includes(recordPurchasesPermission);
  const canSettle = user.permissions.includes(viewWorkPermission) && (canActual || canRecord);
  const canPay = user.permissions.includes(recordSupplierPaymentsPermission)
    && user.permissions.includes(viewAccountsPermission)
    && (user.permissions.includes(viewActualCostPermission) || canRecord);
  const canCorrectPayment = canCorrectSupplierPayment(user);
  const canApplyAdvance = canApplySupplierAdvance(user);
  const canReleaseAdvance = canReleaseSupplierAdvance(user);
  const [funding, setFunding] = useState<Account[]>([]);
  const [estimateText, setEstimateText] = useState<string | null>(canEstimate ? null : 'You do not have permission to view estimated costs.');
  const [estimateError, setEstimateError] = useState<string | null>(null);
  const [page, setPage] = useState(1);
  const [actual, setActual] = useState<OrderActualCost | ProjectActualCost | null>(null);
  const [actualError, setActualError] = useState<string | null>(null);
  const [settlement, setSettlement] = useState<WorkSupplierSettlement | null>(null);
  const [settlementError, setSettlementError] = useState<string | null>(null);
  const [reload, setReload] = useState(0);
  const [adding, setAdding] = useState(false);
  const [opened, setOpened] = useState<PurchaseDetail | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const draftClose = useRef<{ requestClose: () => void } | null>(null);
  const detailsClose = useRef<{ requestClose: () => void } | null>(null);

  useEffect(() => {
    if (!canPay && !canCorrectPayment) {
      return undefined;
    }
    let cancelled = false;
    void accountsClient.list('', 100).then(
      (list) => {
        if (!cancelled) {
          setFunding(list.accounts);
        }
      },
      () => {
        if (!cancelled) {
          setFunding([]);
        }
      },
    );
    return () => {
      cancelled = true;
    };
  }, [canCorrectPayment, canPay]);

  useEffect(() => {
    if (!canEstimate) {
      return undefined;
    }
    let cancelled = false;
    const apply = (text: string) => {
      if (!cancelled) {
        setEstimateText(text);
        setEstimateError(null);
      }
    };
    const fail = (caught: unknown) => {
      if (!cancelled) {
        setEstimateError(failureMessage(caught));
      }
    };
    if (kind === 'order') {
      void costs.orderEstimate(subjectId).then((value) => apply(orderEstimateText(value)), fail);
    } else {
      void costs.projectEstimate(subjectId).then(() => apply(projectEstimateText()), fail);
    }
    return () => {
      cancelled = true;
    };
  }, [canEstimate, costs, kind, subjectId]);

  useEffect(() => {
    if (!canActual) {
      return undefined;
    }
    let cancelled = false;
    const request = kind === 'order' ? costs.orderActual(subjectId, page) : costs.projectActual(subjectId, page);
    void request.then(
      (value) => {
        if (!cancelled) {
          setActual(value);
          setActualError(null);
        }
      },
      (caught: unknown) => {
        if (!cancelled) {
          setActualError(failureMessage(caught));
        }
      },
    );
    return () => {
      cancelled = true;
    };
  }, [canActual, costs, kind, page, reload, subjectId]);

  useEffect(() => {
    if (!canSettle) {
      return undefined;
    }
    let cancelled = false;
    const request = kind === 'order' ? costs.orderSettlement(subjectId) : costs.projectSettlement(subjectId);
    void request.then(
      (value) => {
        if (!cancelled) {
          setSettlement(value);
          setSettlementError(null);
        }
      },
      (caught: unknown) => {
        if (!cancelled) {
          setSettlementError(failureMessage(caught));
        }
      },
    );
    return () => {
      cancelled = true;
    };
  }, [canSettle, costs, kind, reload, subjectId]);

  const lines = actual?.lines ?? [];
  const allocatedLabel = kind === 'order' ? 'Cost allocated to this order' : 'Cost allocated to this project';
  const notAssigned = kind === 'order'
    ? 'This remainder belongs to the whole purchase. It is not assigned to this order.'
    : 'This remainder belongs to the whole purchase. It is not assigned to this project.';

  return (
    <>
      <Box component="section" aria-label="Estimated cost" sx={sectionSx}>
        <Typography component="h2" sx={{ fontSize: tokens.size.body, fontWeight: 700, m: 0 }}>Estimated cost</Typography>
        {estimateError ? <Typography role="alert" sx={{ mt: 1, fontSize: tokens.size.body }}>{estimateError}</Typography> : null}
        {estimateText ? <Typography sx={{ mt: 1, fontSize: tokens.size.body }}>{estimateText}</Typography> : null}
        {!estimateText && !estimateError ? <Typography sx={{ mt: 1, fontSize: tokens.size.body }}>Loading the estimate</Typography> : null}
      </Box>
      <Box component="section" aria-label="Actual costs" sx={sectionSx}>
        <Typography component="h2" sx={{ fontSize: tokens.size.body, fontWeight: 700, m: 0 }}>Actual costs</Typography>
        {canActual ? (
          <>
            <Typography sx={{ mt: 1, fontSize: tokens.size.body }}>
              These amounts are allocations. Paying a purchase does not change them, and a purchase total is not copied onto the job.
            </Typography>
            {actualError ? <Typography role="alert" sx={{ mt: 1, fontSize: tokens.size.body }}>{actualError}</Typography> : null}
            {actual ? summaryLines(kind, actual).map((line) => (
              <Typography key={line} sx={{ mt: 0.5, fontSize: tokens.size.body }}>{line}</Typography>
            )) : null}
            {!actual && !actualError ? <Typography sx={{ mt: 1, fontSize: tokens.size.body }}>Loading actual costs</Typography> : null}
            {lines.map((line) => (
              <Box key={line.allocationId} sx={{ mt: 1 }}>
                <Typography sx={{ fontSize: tokens.size.body }}>{lineText(line)}</Typography>
                <Button size="small" onClick={() => void openPurchase(line.purchaseId)}>{`Open purchase for ${line.supplierName}`}</Button>
              </Box>
            ))}
            {actual && actual.totalCount > actual.pageSize ? (
              <Box sx={{ display: 'flex', gap: 1, mt: 1 }}>
                <Button size="small" disabled={page <= 1} onClick={() => setPage((current) => current - 1)}>Previous allocations</Button>
                <Button size="small" disabled={page * actual.pageSize >= actual.totalCount} onClick={() => setPage((current) => current + 1)}>Next allocations</Button>
              </Box>
            ) : null}
          </>
        ) : (
          <Typography sx={{ mt: 1, fontSize: tokens.size.body }}>You do not have permission to view actual costs.</Typography>
        )}
        {notice ? <Typography role="status" sx={{ mt: 1, fontSize: tokens.size.body }}>{notice}</Typography> : null}
        {canRecord ? <Button sx={{ mt: 1 }} variant="contained" onClick={() => setAdding(true)}>Add purchase</Button> : null}
        <Dialog open={adding} onClose={() => draftClose.current?.requestClose()} fullWidth maxWidth="sm" transitionDuration={0}>
          <DialogContent>
            {adding ? (
              <PurchaseDraftPanel
                client={purchases}
                canConfirm={user.roles.includes('Director')}
                canPay={canPay}
                accounts={funding}
                contextNote={contextNote}
                closeRef={draftClose}
                onDirtyChange={() => undefined}
                onClose={() => setAdding(false)}
                onPosted={() => {
                  setAdding(false);
                  setNotice('The purchase was recorded. Its cost is not allocated to this job.');
                  setReload((value) => value + 1);
                }}
              />
            ) : null}
          </DialogContent>
        </Dialog>
        <Dialog open={opened !== null} onClose={() => detailsClose.current?.requestClose()} fullWidth maxWidth="sm" transitionDuration={0}>
          <DialogContent>
            {opened ? (
              <PurchaseDetails
                key={opened.id}
                client={purchases}
                priceClient={prices}
                detail={opened}
                canAllocate={user.permissions.includes(allocatePurchaseCostsPermission) && user.permissions.includes(viewWorkPermission)}
                canCorrect={user.roles.includes('Director')}
                canCorrectPayment={canCorrectPayment}
                canPay={canPay}
                canApplyAdvance={canApplyAdvance}
                canReleaseAdvance={canReleaseAdvance}
                advances={supplierAdvanceClient}
                accounts={funding}
                canSavePrice={user.permissions.includes(manageSupplierPricesPermission)}
                closeRef={detailsClose}
                onDirtyChange={() => undefined}
                onClose={() => setOpened(null)}
                onAllocated={(detail) => {
                  setOpened((current) => (current?.id === detail.id ? detail : current));
                  setReload((value) => value + 1);
                }}
              />
            ) : null}
          </DialogContent>
        </Dialog>
      </Box>
      {canSettle ? (
        <Box component="section" aria-label="Supplier settlement" sx={sectionSx}>
          <Typography component="h2" sx={{ fontSize: tokens.size.body, fontWeight: 700, m: 0 }}>Supplier settlement</Typography>
          {settlementError ? <Typography role="alert" sx={{ mt: 1, fontSize: tokens.size.body }}>{settlementError}</Typography> : null}
          {settlement && settlement.purchases.length === 0 ? (
            <Typography sx={{ mt: 1, fontSize: tokens.size.body }}>No purchase is allocated to this work.</Typography>
          ) : null}
          {settlement?.purchases.map((purchase) => (
            <Box key={purchase.purchaseId} sx={{ mt: 1 }}>
              <Typography sx={{ fontSize: tokens.size.body }}>{`${purchase.supplierName}. Purchased ${purchase.purchasedOn}.`}</Typography>
              {purchase.allocatedToThisWork ? (
                <Typography sx={{ fontSize: tokens.size.body }}>{`${allocatedLabel}: ${money(purchase.allocatedToThisWork)}.`}</Typography>
              ) : null}
              <Typography sx={{ fontSize: tokens.size.body }}>{`Supplier payable: ${money(purchase.payable)}.`}</Typography>
              <Typography sx={{ fontSize: tokens.size.body }}>{`Direct payments still in effect: ${money(purchase.directPayments)}.`}</Typography>
              <Typography sx={{ fontSize: tokens.size.body }}>{`Advance still applied: ${money(purchase.advanceApplied)}.`}</Typography>
              <Typography sx={{ fontSize: tokens.size.body }}>{`Remaining on the whole purchase: ${money(purchase.remaining)}.`}</Typography>
              <Typography sx={{ fontSize: tokens.size.body }}>{notAssigned}</Typography>
            </Box>
          ))}
          {!settlement && !settlementError ? <Typography sx={{ mt: 1, fontSize: tokens.size.body }}>Loading supplier settlement</Typography> : null}
        </Box>
      ) : null}
    </>
  );

  async function openPurchase(id: string) {
    try {
      setOpened(await purchases.get(id));
      setActualError(null);
    } catch (caught) {
      setActualError(failureMessage(caught));
    }
  }
}

function orderEstimateText(estimate: OrderEstimate): string {
  if (estimate.status === 'missing') {
    return 'No saved calculation. An estimate is not zero.';
  }
  if (estimate.status === 'previous_order_type') {
    return `Saved calculation ${estimate.resultSequence} belongs to the previous order type ${estimate.orderTypeName}. The current estimate is not taken from that calculation.`;
  }
  if (estimate.status === 'unavailable') {
    return `Saved calculation ${estimate.resultSequence} has a designated estimated cost, but that output is missing or has an error. This is not zero.`;
  }
  if (estimate.status === 'saved' && estimate.amount) {
    const unit = estimate.unit ? ` ${estimate.unit}` : '';
    return `Saved calculation ${estimate.resultSequence}. Estimated cost: ${formatStoredDecimal(estimate.amount)}${unit}.`;
  }
  return `Saved calculation ${estimate.resultSequence} has no designated estimated-cost output. This is not zero.`;
}

function projectEstimateText(): string {
  return 'A project estimate is not taken from its child orders. No project estimated-cost output is designated. This is not zero.';
}

function summaryLines(kind: 'order' | 'project', cost: OrderActualCost | ProjectActualCost): string[] {
  if (kind === 'project' && 'directTotal' in cost) {
    return [
      `Direct costs: ${money(cost.directTotal)}.`,
      `Child-order costs: ${money(cost.childTotal)}.`,
      `Actual cost: ${money(cost.total)}.`,
    ];
  }
  return [`Allocated cost: ${money(cost.total)}.`];
}

function lineText(line: JobCostLine): string {
  const source = line.scope === 'direct'
    ? 'Direct'
    : line.scope === 'child'
      ? `Child order ${line.orderReference ?? ''} ${line.orderTitle ?? ''}`.trim()
      : 'This order';
  return `${source}. ${line.supplierName}. Purchased ${line.purchasedOn}. Allocated ${money(line.amount)}.`;
}

function money(value: string): string {
  return `${formatStoredDecimal(value)} AMD`;
}
