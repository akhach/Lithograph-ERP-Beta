import { useEffect, useRef, useState, type ReactNode } from 'react';
import { Link, useParams, useSearchParams } from 'react-router';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Dialog from '@mui/material/Dialog';
import DialogActions from '@mui/material/DialogActions';
import DialogContent from '@mui/material/DialogContent';
import DialogTitle from '@mui/material/DialogTitle';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import { ApiRequestError, failureMessage, type CurrentUser } from '../api/client';
import { OrderCalculator } from '../calculation/OrderCalculator';
import { orderCalculatorClient, useCalculatorPermission, type OrderCalculatorClient } from '../calculation/orderCalculatorClient';
import { viewSupplierPricesPermission } from '../purchasing/purchasingClient';
import { ConflictBanner } from '../../shared/conflict/ConflictBanner';
import { StatusChip } from '../../shared/status/StatusChip';
import { ErrorState, LoadingState } from '../../shared/states/AsyncStates';
import { UrgentFlame, UrgentIndicator } from '../../shared/urgency/UrgentFlame';
import { tokens } from '../../theme/tokens';
import { AgreedPriceCard } from './AgreedPriceCard';
import { CancellationDecisionPanel } from './CancellationDecisionPanel';
import { canUseCancellationDecision, type CancellationDecisionClient } from './cancellationDecisionClient';
import { decisionLockedMessage } from './cancellationDecisionRecovery';
import { CustomerRefundPanel } from './CustomerRefundPanel';
import { accountsClient as defaultAccountsClient, type AccountsClient } from '../finance/accountClient';
import { canRecordCustomerRefund, customerRefundClient, type CustomerRefundClient } from '../finance/customerRefundClient';
import { customerRefundLockedMessage } from '../finance/customerRefundRecovery';
import { canCorrectCustomerRefund, customerRefundCorrectionClient, type CustomerRefundCorrectionClient } from '../finance/customerRefundCorrectionClient';
import { customerRefundCorrectionLockedMessage } from '../finance/customerRefundCorrectionRecovery';
import { CustomerRefundCorrectionPanel } from './CustomerRefundCorrectionPanel';
import { canRecordWorkReceipt } from './workReceiptAccess';
import { WorkReceiptPanel } from './WorkReceiptPanel';
import { ContactPerson } from './ContactPerson';
import { OrderColumns } from './OrderColumns';
import { OrderCostSections } from './JobCosts';
import { takeCreateNotice } from './orderCreateRecovery';
import { clearHeldDraft, draftFromOrder, heldDraftFor, readHeldDraft, sameDraft, writeHeldDraft, type OrderDraft } from './orderDraft';
import { representativeBlocksSave, representativeNote } from './representativeChoice';
import { orderContent } from './orderPayload';
import { checklistPeople, teamPeople } from './orderPeople';
import { formatWall } from './orderDeadline';
import { SettlementLine } from './orderCards';
import { orderStatusId } from './orderStatus';
import { safeHistoryReturn } from '../partners/historyReturn';
import { safeProjectReturn } from './projectReturn';
import { ordersReturnPath } from './ordersReturn';
import { useLeaveGuard } from './useLeaveGuard';
import {
  cancelWorkPermission,
  editWorkPermission,
  finishWorkPermission,
  reopenWorkPermission,
  uploadFilesPermission,
  workClient,
  type AssignmentCandidate,
  type OrderDetail,
  type OrderDetailsClient,
  type OrderTypeOption,
  type AcceptCalculationPriceInput,
  type AgreedPriceInput,
  type OrderUpdate,
} from './workClient';

const activeStates = [
  ['needs_clarification', 'Needs clarification'],
  ['pricing', 'Pricing'],
  ['in_production', 'In production'],
  ['on_hold', 'On hold'],
] as const;

type OrderDetailsPageProps = {
  user: CurrentUser;
  client?: OrderDetailsClient;
  calculatorClient?: OrderCalculatorClient;
  decisionClient?: CancellationDecisionClient;
  refundClient?: CustomerRefundClient;
  correctionClient?: CustomerRefundCorrectionClient;
  accountsClient?: AccountsClient;
};

export function OrderDetailsPage({ user, client = workClient, calculatorClient = orderCalculatorClient, decisionClient, refundClient = customerRefundClient, correctionClient = customerRefundCorrectionClient, accountsClient: accountApi = defaultAccountsClient }: OrderDetailsPageProps) {
  const orderId = useParams().orderId ?? '';
  const [searchParams] = useSearchParams();
  const projectReturn = safeProjectReturn(searchParams.get('projectReturn'));
  const historyReturn = safeHistoryReturn(searchParams.get('historyReturn'));
  const [order, setOrder] = useState<OrderDetail | null>(null);
  const [draft, setDraft] = useState<OrderDraft | null>(null);
  const [baseVersion, setBaseVersion] = useState(0);
  const [candidates, setCandidates] = useState<AssignmentCandidate[]>([]);
  const [orderTypes, setOrderTypes] = useState<OrderTypeOption[]>([]);
  const [loadError, setLoadError] = useState<string | null>(orderId ? null : 'This order was not found.');
  const [saveError, setSaveError] = useState<string | null>(null);
  const [conflict, setConflict] = useState(false);
  const [saveUnconfirmed, setSaveUnconfirmed] = useState(false);
  const [loading, setLoading] = useState(orderId.length > 0);
  const [busy, setBusy] = useState(false);
  const [reloadToken, setReloadToken] = useState(0);
  const [reasonAction, setReasonAction] = useState<'reopen' | 'cancel' | null>(null);
  const [reason, setReason] = useState('');
  const [recoveryNote, setRecoveryNote] = useState<string | null>(null);
  const [receiptActivity, setReceiptActivity] = useState({ dirty: false, locked: false });
  const [priceUnresolved, setPriceUnresolved] = useState(false);
  const [decisionUnresolved, setDecisionUnresolved] = useState(false);
  const [payoutDirty, setPayoutDirty] = useState(false);
  const [payoutUnresolved, setPayoutUnresolved] = useState(false);
  const [correctionDirty, setCorrectionDirty] = useState(false);
  const [correctionUnresolved, setCorrectionUnresolved] = useState(false);
  const [payoutSummaryVersion, setPayoutSummaryVersion] = useState(0);
  const [authorizationVersion, setAuthorizationVersion] = useState(0);
  const orderRef = useRef(order);
  const draftRef = useRef(draft);
  useEffect(() => {
    orderRef.current = order;
    draftRef.current = draft;
  }, [order, draft]);
  const clean = order ? draftFromOrder(order) : null;
  const dirty = Boolean(order && draft && clean && (!sameDraft(draft, clean) || baseVersion !== order.version));
  const priceChangesPending = dirty || conflict || saveUnconfirmed;
  const guard = useLeaveGuard(dirty || receiptActivity.dirty || receiptActivity.locked || priceUnresolved || decisionUnresolved || payoutDirty || payoutUnresolved || correctionDirty || correctionUnresolved);
  const stayForRecovery = decisionUnresolved || payoutUnresolved || correctionUnresolved;
  const canEdit = user.permissions.includes(editWorkPermission);
  const open = Boolean(order && !order.workFinishedAt && !order.cancelledAt);
  const editable = canEdit && open;

  async function approvePrice(input: AgreedPriceInput, idempotencyKey: string) {
    const current = orderRef.current;
    if (!current || !client.agreePrice) {
      throw new Error('This price cannot be approved.');
    }
    applyAcceptedOrder(await client.agreePrice(current.id, input, idempotencyKey));
  }

  function previewPrice(input: AgreedPriceInput) {
    const current = orderRef.current;
    if (!current || !client.previewOrderCredit) {
      throw new Error('This price cannot be previewed.');
    }
    return client.previewOrderCredit(current.id, input);
  }

  function applyAcceptedOrder(saved: OrderDetail) {
    const previous = orderRef.current;
    const currentDraft = draftRef.current;
    setOrder(saved);
    if (!previous || !currentDraft) {
      return;
    }
    if (!sameDraft(currentDraft, draftFromOrder(previous))) {
      if (saved.version !== previous.version) {
        setConflict(true);
      }
      return;
    }
    if (saved.version !== previous.version) {
      setDraft(draftFromOrder(saved));
      setBaseVersion(saved.version);
      setConflict(false);
    }
  }

  async function acceptCalculation(input: AcceptCalculationPriceInput, idempotencyKey: string) {
    const current = orderRef.current;
    if (!current || !client.acceptCalculationPrice) {
      throw new Error('This price cannot be accepted.');
    }
    applyAcceptedOrder(await client.acceptCalculationPrice(current.id, input, idempotencyKey));
  }

  async function resolveAcceptance(idempotencyKey: string) {
    const current = orderRef.current;
    if (!current || !client.resolvePriceApproval) {
      return false;
    }
    try {
      const found = await client.resolvePriceApproval(idempotencyKey);
      if (found.orderId !== current.id) {
        return false;
      }
      const saved = await client.getOrder(current.id);
      if (saved.id !== current.id) {
        return false;
      }
      applyAcceptedOrder(saved);
      return true;
    } catch (error) {
      if (error instanceof ApiRequestError && error.status === 404) {
        return false;
      }
      throw error;
    }
  }

  useEffect(() => {
    if (!orderId) {
      return undefined;
    }
    let cancelled = false;
    void client.getOrder(orderId).then(
      (loaded) => {
        if (cancelled) {
          return;
        }
        const next = draftFromOrder(loaded);
        const held = readHeldDraft(orderId);
        const restored = held ? heldDraftFor(loaded, held.draft) : next;
        setOrder(loaded);
        setSaveUnconfirmed(false);
        if (held && !sameDraft(restored, next)) {
          setDraft(restored);
          setBaseVersion(held.version);
          setConflict(held.version !== loaded.version);
        } else {
          setDraft(next);
          setBaseVersion(loaded.version);
          setConflict(false);
          clearHeldDraft(orderId);
        }
        setRecoveryNote(takeCreateNotice(orderId));
        setLoadError(null);
        setLoading(false);
      },
      (error: unknown) => {
        if (!cancelled) {
          setLoadError(failureMessage(error));
          setLoading(false);
        }
      },
    );
    return () => {
      cancelled = true;
    };
  }, [client, orderId, reloadToken]);

  useEffect(() => {
    if (!order || !draft) {
      return;
    }
    if (sameDraft(draft, draftFromOrder(order)) && baseVersion === order.version) {
      clearHeldDraft(order.id);
      return;
    }
    writeHeldDraft(order.id, baseVersion, draft);
  }, [order, draft, baseVersion]);

  useEffect(() => {
    if (!editable) {
      return undefined;
    }
    let cancelled = false;
    void client.listAssignmentCandidates().then(
      (rows) => {
        if (!cancelled) {
          setCandidates(rows);
        }
      },
      () => {
        if (!cancelled) {
          setCandidates([]);
        }
      },
    );
    void client.listOrderTypes().then(
      (rows) => {
        if (!cancelled) {
          setOrderTypes(rows);
        }
      },
      () => {
        if (!cancelled) {
          setOrderTypes([]);
        }
      },
    );
    return () => {
      cancelled = true;
    };
  }, [client, editable]);

  async function save() {
    if (!order || !draft) {
      return;
    }
    const quantity = Number(draft.quantity);
    if (!Number.isInteger(quantity) || quantity < 1 || quantity > 1_000_000) {
      setSaveError('Enter a quantity from 1 to 1000000.');
      return;
    }
    if (draft.checklist.some((item) => item.text.trim().length === 0)) {
      setSaveError('Enter the checklist item.');
      return;
    }
    if (representativeBlocksSave(order.customer, draft)) {
      setSaveError(representativeNote(order.customer, draft));
      return;
    }
    const body: OrderUpdate = {
      ...orderContent(draft, order.timeZone, order.defaultDeadlineTime),
      version: baseVersion,
    };
    setBusy(true);
    setSaveError(null);
    try {
      applySaved(await client.updateOrder(order.id, body));
    } catch (error) {
      setSaveUnconfirmed(true);
      noteFailure(error);
    } finally {
      setBusy(false);
    }
  }

  function discard() {
    if (conflict || saveUnconfirmed) {
      clearHeldDraft(orderId);
      setLoading(true);
      setReloadToken((value) => value + 1);
      return;
    }
    if (!order) {
      return;
    }
    setDraft(draftFromOrder(order));
    setBaseVersion(order.version);
    setSaveError(null);
    clearHeldDraft(order.id);
  }

  async function finish() {
    if (!order || dirty) {
      return;
    }
    setBusy(true);
    setSaveError(null);
    try {
      applySaved(await client.finishOrder(order.id, order.version));
    } catch (error) {
      noteFailure(error);
    } finally {
      setBusy(false);
    }
  }

  async function submitReason() {
    if (!order || !reasonAction || dirty) {
      return;
    }
    const text = reason.trim();
    if (!text) {
      return;
    }
    setBusy(true);
    setSaveError(null);
    try {
      const saved = reasonAction === 'reopen'
        ? await client.reopenOrder(order.id, order.version, text)
        : await client.cancelOrder(order.id, order.version, text);
      applySaved(saved);
      setReasonAction(null);
      setReason('');
    } catch (error) {
      noteFailure(error);
    } finally {
      setBusy(false);
    }
  }

  function applySaved(saved: OrderDetail) {
    setOrder(saved);
    setDraft(draftFromOrder(saved));
    setBaseVersion(saved.version);
    setConflict(false);
    setSaveUnconfirmed(false);
    setSaveError(null);
    clearHeldDraft(saved.id);
  }

  function noteFailure(error: unknown) {
    if (error instanceof ApiRequestError && error.status === 409) {
      setConflict(true);
      return;
    }
    setSaveError(failureMessage(error));
  }

  if (loading) {
    return <LoadingState label="Loading order" />;
  }
  if (!order || !draft || loadError) {
    return <ErrorState title="Order could not be loaded." detail={loadError ?? 'This order was not found.'} />;
  }

  const relationship = order.kind === 'project' ? `Project ${order.projectReferenceNumber ?? ''}`.trim() : 'Standalone';
  const statusId = orderStatusId(order.derivedStatus);
  const canFinish = user.permissions.includes(finishWorkPermission) && open;
  const canReopen = user.permissions.includes(reopenWorkPermission) && Boolean(order.workFinishedAt) && !order.cancelledAt;
  const canCancel = user.permissions.includes(cancelWorkPermission) && !order.cancelledAt;
  const blocked = dirty || busy || receiptActivity.dirty || receiptActivity.locked;

  function changeDate(value: string) {
    if (!value) {
      setDraft({ ...draft!, deadlineDate: '', deadlineTime: '' });
      return;
    }
    setDraft({
      ...draft!,
      deadlineDate: value,
      deadlineTime: draft!.deadlineTime || order!.defaultDeadlineTime.slice(0, 5),
    });
  }

  return (
    <Box sx={{ height: 'calc(100vh - 52px)', minWidth: 0, display: 'flex', flexDirection: 'column', overflow: 'hidden' }}>
      <Box
        component="header"
        data-header="order"
        sx={{ flex: '0 0 auto', px: 1, py: 0.75, borderBottom: 1, borderColor: 'divider', bgcolor: 'background.paper', minWidth: 0 }}
      >
        <Box sx={{ display: 'flex', flexWrap: 'wrap', gap: 1, alignItems: 'center', minWidth: 0 }}>
          <Button component={Link} to={projectReturn ?? historyReturn ?? ordersReturnPath()}>{projectReturn ? 'Project' : historyReturn ? 'History' : 'Orders'}</Button>
          <Typography component="h1" sx={{ fontSize: 20, fontWeight: 700, m: 0, overflowWrap: 'anywhere' }}>{order.customer.name}</Typography>
          <ContactPerson
            customer={order.customer}
            contactId={draft.representativeId}
            contactName={draft.representativeName}
            readOnly={!editable}
            search={client.searchCompanyContacts}
            onSelect={(contact) => setDraft({
              ...draft,
              representativeId: contact.id,
              representativeName: contact.name,
              representativeCompanyId: order.customer.kind === 'company' ? order.customer.id : '',
              representativeHistorical: false,
              representativeActive: true,
            })}
            onClear={() => setDraft({
              ...draft,
              representativeId: '',
              representativeName: '',
              representativeCompanyId: '',
              representativeHistorical: false,
              representativeActive: true,
            })}
          />
          {editable ? (
            <Box
              component="input"
              aria-label="Order title"
              value={draft.title}
              onChange={(event) => setDraft({ ...draft, title: event.target.value })}
              sx={{ ...fieldSx, flex: '1 1 180px', fontSize: 16 }}
            />
          ) : (
            <Typography sx={{ fontSize: 16, fontWeight: 700, overflowWrap: 'anywhere' }}>{order.title}</Typography>
          )}
          <Typography sx={{ fontSize: tokens.size.body }}>{relationship}</Typography>
          <Typography sx={{ fontSize: 12, color: 'text.secondary' }}>{order.referenceNumber}</Typography>
          <Box sx={{ flex: '1 1 8px' }} />
          {editable ? <Button variant="contained" disabled={!dirty || busy} onClick={() => void save()}>Save</Button> : null}
          {dirty || saveUnconfirmed ? <Button variant="outlined" disabled={busy} onClick={discard}>Discard</Button> : null}
          {canFinish ? <Button variant="outlined" disabled={blocked} onClick={() => void finish()}>Finish work</Button> : null}
          {canReopen ? <Button variant="outlined" disabled={blocked} onClick={() => setReasonAction('reopen')}>Reopen work</Button> : null}
          {canCancel ? <Button variant="outlined" color="error" disabled={blocked} onClick={() => setReasonAction('cancel')}>Cancel order</Button> : null}
        </Box>
        <Box sx={{ display: 'flex', flexWrap: 'wrap', gap: 1, alignItems: 'center', mt: 0.75, minWidth: 0 }}>
          {editable ? (
            <LabeledSelect label="Order type" value={draft.orderTypeId} onChange={(value) => setDraft({ ...draft, orderTypeId: value })}>
              {typeChoices(order, orderTypes).map((type) => <option key={type.id} value={type.id}>{type.name}</option>)}
            </LabeledSelect>
          ) : <Typography sx={{ fontSize: tokens.size.body }}>{order.orderTypeName}</Typography>}
          {editable ? (
            <LabeledSelect label="Work status" value={draft.workState} onChange={(value) => setDraft({ ...draft, workState: value })}>
              {activeStates.map(([id, label]) => <option key={id} value={id}>{label}</option>)}
            </LabeledSelect>
          ) : statusId ? <StatusChip status={statusId} /> : <Typography sx={{ fontSize: tokens.size.body }}>{order.derivedStatus}</Typography>}
          <SettlementLine state={order.settlementState} />
          {editable ? (
            <Box sx={{ display: 'flex', flexDirection: 'column', gap: 0.25 }}>
              <Box component="label" htmlFor="order-quantity" sx={{ fontSize: 12 }}>Quantity</Box>
              <Box
                component="input"
                id="order-quantity"
                inputMode="numeric"
                value={draft.quantity}
                onChange={(event) => setDraft({ ...draft, quantity: event.target.value })}
                sx={{ ...fieldSx, width: 88 }}
              />
            </Box>
          ) : <Typography sx={{ fontSize: tokens.size.body }}>{`Quantity ${order.quantity}`}</Typography>}
          <Box sx={{ display: 'flex', alignItems: 'center', gap: 0.5, marginLeft: 'auto' }}>
            {editable ? (
              <>
                <DeadlineField label="Deadline date" type="date" value={draft.deadlineDate} onChange={changeDate} />
                <DeadlineField label="Deadline time" type="time" value={draft.deadlineTime} onChange={(value) => setDraft({ ...draft, deadlineTime: value })} />
                <UrgentFlame pressed={draft.isUrgent} onPressedChange={(pressed) => setDraft({ ...draft, isUrgent: pressed })} />
              </>
            ) : (
              <>
                <Typography sx={{ fontSize: tokens.size.body }}>
                  {order.deadline ? formatWall(order.deadline, order.timeZone) : 'No deadline'}
                </Typography>
                {order.isUrgent ? <UrgentIndicator /> : <Typography component="span" aria-label="Not urgent" sx={{ fontSize: 12, color: 'text.secondary' }}>Not urgent</Typography>}
              </>
            )}
          </Box>
        </Box>
        {dirty ? (
          <Typography role="status" sx={{ mt: 0.75, fontSize: tokens.size.body }}>
            Save or discard changes before finishing, reopening, or cancelling this order.
          </Typography>
        ) : null}
        {representativeNote(order.customer, draft) ? (
          <Typography role="status" sx={{ mt: 0.75, fontSize: tokens.size.body }}>{representativeNote(order.customer, draft)}</Typography>
        ) : null}
        {recoveryNote ? <Typography role="status" sx={{ mt: 0.75, fontSize: tokens.size.body }}>{recoveryNote}</Typography> : null}
        {saveError ? <Typography role="alert" sx={{ mt: 0.75, fontSize: tokens.size.body }}>{saveError}</Typography> : null}
        {conflict ? <Box sx={{ mt: 0.75 }}><ConflictBanner reloadLabel="Discard and reload" onReload={discard} /></Box> : null}
      </Box>
      <OrderColumns
        draft={draft}
        people={teamPeople(candidates, order.team)}
        assignees={checklistPeople(draft, candidates)}
        readOnly={!editable}
        canUpload={user.permissions.includes(uploadFilesPermission)}
        upload={client.uploadImage}
        onChange={setDraft}
        projectOrder={order.kind === 'project'}
        settlementState={order.settlementState}
        pricing={order.kind === 'standalone' && (order.agreedPrice || order.canApprovePrice || canRecordWorkReceipt(user, order.customer, order.receivable) || (order.cancelledAt && (canRecordCustomerRefund(user) || canCorrectCustomerRefund(user)))) ? (
          <>
            {order.agreedPrice || order.canApprovePrice ? (
              <AgreedPriceCard
                subject={order}
                busy={busy}
                changesPending={priceChangesPending}
                onApprove={approvePrice}
                onResolve={resolveAcceptance}
                onPreview={client.previewOrderCredit ? previewPrice : undefined}
                onUnresolved={setPriceUnresolved}
              />
            ) : null}
            {order.cancelledAt && order.receivable && (order.receivable.cancellationTreatment === 'pending' || order.receivable.cancellationTreatment === 'resolved') && canUseCancellationDecision(user) ? (
              <CancellationDecisionPanel
                key={order.id}
                ownerKind="order"
                ownerId={order.id}
                client={decisionClient}
                summaryVersion={payoutSummaryVersion}
                onUnresolved={setDecisionUnresolved}
                onDecided={() => {
                  setAuthorizationVersion((version) => version + 1);
                  setOrder((current) => current?.receivable ? {
                    ...current,
                    agreedPrice: current.agreedPrice ? { ...current.agreedPrice, cancellationTreatmentPending: false } : current.agreedPrice,
                    receivable: { ...current.receivable, cancellationTreatment: 'resolved' },
                  } : current);
                }}
              />
            ) : null}
            {order.cancelledAt ? (
              <CustomerRefundPanel
                key={order.id}
                user={user}
                ownerKind="order"
                ownerId={order.id}
                client={refundClient}
                accounts={accountApi}
                onDirtyChange={setPayoutDirty}
                onUnresolved={setPayoutUnresolved}
                authorizationVersion={authorizationVersion}
                onRecorded={() => setPayoutSummaryVersion((version) => version + 1)}
              />
            ) : null}
            {order.cancelledAt ? (
              <CustomerRefundCorrectionPanel
                key={`correction-${order.id}`}
                user={user}
                ownerKind="order"
                ownerId={order.id}
                client={correctionClient}
                accounts={accountApi}
                onDirtyChange={setCorrectionDirty}
                onUnresolved={setCorrectionUnresolved}
                onCorrected={() => {
                  setPayoutSummaryVersion((version) => version + 1);
                  const current = orderRef.current;
                  if (current) {
                    void client.getOrder(current.id).then((saved) => {
                      setOrder((existing) => existing && existing.id === saved.id
                        ? { ...existing, settlementState: saved.settlementState, derivedStatus: saved.derivedStatus }
                        : existing);
                    }, () => undefined);
                  }
                }}
              />
            ) : null}
            <WorkReceiptPanel
              user={user}
              customer={order.customer}
              receivable={order.receivable}
              suspended={busy || receiptActivity.locked}
              onActivity={setReceiptActivity}
              onRecorded={() => {
                const current = orderRef.current;
                if (current) {
                  void client.getOrder(current.id).then(applyAcceptedOrder, () => undefined);
                }
              }}
            />
          </>
        ) : null}
        calculator={user.permissions.includes(useCalculatorPermission) ? (
          <OrderCalculator
            mode="order"
            orderId={order.id}
            orderTypeId={order.orderTypeId}
            orderVersion={order.version}
            orderDirty={dirty}
            savedTypeDiffers={draft.orderTypeId !== order.orderTypeId}
            hasAgreedPrice={Boolean(order.agreedPrice)}
            canChooseRates={user.permissions.includes(viewSupplierPricesPermission)}
            client={calculatorClient}
            priceAcceptance={order.kind === 'standalone' && order.canApprovePrice && client.acceptCalculationPrice ? {
              enabled: true,
              blocked: priceChangesPending,
              priceSequence: order.agreedPrice?.sequence ?? 0,
              orderVersion: order.version,
              accept: acceptCalculation,
              resolve: resolveAcceptance,
              preview: client.previewCalculationCredit
                ? (input) => client.previewCalculationCredit!(order.id, input)
                : undefined,
            } : undefined}
            onStale={() => setReloadToken((value) => value + 1)}
          />
        ) : undefined}
        costs={<OrderCostSections user={user} orderId={order.id} />}
        activity={(
          <Box component="section" aria-label="Activity">
            <Typography component="h2" sx={{ fontSize: tokens.size.body, fontWeight: 700, m: 0, mb: 1 }}>Activity</Typography>
            <Box component="ol" sx={{ listStyle: 'none', p: 0, m: 0, display: 'flex', flexDirection: 'column', gap: 1 }}>
              {order.activity.map((entry) => (
                <Box component="li" key={entry.id}>
                  <Typography sx={{ fontSize: 12, color: 'text.secondary' }}>{`${formatWall(entry.at, order.timeZone)} · ${entry.actorName}`}</Typography>
                  <Typography sx={{ fontSize: tokens.size.body, overflowWrap: 'anywhere' }}>{entry.summary}</Typography>
                </Box>
              ))}
            </Box>
          </Box>
        )}
      />
      <Dialog open={reasonAction !== null} onClose={() => setReasonAction(null)} fullWidth maxWidth="xs">
        <DialogTitle>{reasonAction === 'reopen' ? 'Reopen work' : 'Cancel order'}</DialogTitle>
        <DialogContent>
          <TextField
            autoFocus
            fullWidth
            multiline
            minRows={2}
            label="Reason"
            value={reason}
            onChange={(event) => setReason(event.target.value)}
            sx={{ mt: 1 }}
          />
        </DialogContent>
        <DialogActions>
          <Button onClick={() => setReasonAction(null)}>Close</Button>
          <Button variant="contained" disabled={busy || reason.trim().length === 0} onClick={() => void submitReason()}>
            {reasonAction === 'reopen' ? 'Reopen work' : 'Cancel order'}
          </Button>
        </DialogActions>
      </Dialog>
      <Dialog open={guard.pendingTo !== null} onClose={guard.stay}>
        <DialogTitle>{stayForRecovery ? 'Stay on this order' : 'You have unsaved changes'}</DialogTitle>
        <DialogContent>
          <Typography sx={{ fontSize: tokens.size.body }}>
            {correctionUnresolved
              ? customerRefundCorrectionLockedMessage
              : payoutUnresolved
                ? customerRefundLockedMessage
                : decisionUnresolved
                  ? decisionLockedMessage
                  : 'Leave this order? Unsaved changes stay in this browser until you save or discard them.'}
          </Typography>
        </DialogContent>
        <DialogActions>
          <Button onClick={guard.stay}>Stay</Button>
          {stayForRecovery ? null : <Button onClick={guard.leave}>Leave</Button>}
        </DialogActions>
      </Dialog>
    </Box>
  );
}

function LabeledSelect({
  label,
  value,
  onChange,
  children,
}: {
  label: string;
  value: string;
  onChange: (value: string) => void;
  children: ReactNode;
}) {
  return (
    <Box sx={{ display: 'flex', flexDirection: 'column', gap: 0.25, minWidth: 0, flex: '1 1 140px', maxWidth: 220 }}>
      <Box component="label" sx={{ fontSize: 12 }}>
        {label}
        <Box component="select" aria-label={label} value={value} onChange={(event) => onChange(event.target.value)} sx={{ ...fieldSx, display: 'block', width: '100%', mt: 0.25 }}>
          {children}
        </Box>
      </Box>
    </Box>
  );
}

function DeadlineField({ label, type, value, onChange }: { label: string; type: 'date' | 'time'; value: string; onChange: (value: string) => void }) {
  return (
    <Box sx={{ display: 'flex', flexDirection: 'column', gap: 0.25 }}>
      <Box component="label" sx={{ fontSize: 12 }}>
        {label}
        <Box component="input" type={type} aria-label={label} value={value} onChange={(event) => onChange(event.target.value)} sx={{ ...fieldSx, display: 'block', mt: 0.25 }} />
      </Box>
    </Box>
  );
}

function typeChoices(order: OrderDetail, types: readonly OrderTypeOption[]): OrderTypeOption[] {
  const active = types.filter((type) => type.isActive);
  if (active.some((type) => type.id === order.orderTypeId)) {
    return active;
  }
  return [{ id: order.orderTypeId, name: order.orderTypeName, isActive: false, version: 0 }, ...active];
}

const fieldSx = {
  boxSizing: 'border-box',
  minHeight: tokens.size.control,
  maxWidth: '100%',
  font: 'inherit',
  fontSize: tokens.size.body,
  px: 0.75,
  border: 1,
  borderColor: 'divider',
  borderRadius: 1,
  bgcolor: 'background.paper',
  color: 'text.primary',
} as const;
