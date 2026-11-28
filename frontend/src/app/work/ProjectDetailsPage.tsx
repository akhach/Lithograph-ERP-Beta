import { useEffect, useRef, useState } from 'react';
import { Link, useLocation, useParams, useSearchParams } from 'react-router';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Dialog from '@mui/material/Dialog';
import DialogActions from '@mui/material/DialogActions';
import DialogContent from '@mui/material/DialogContent';
import DialogTitle from '@mui/material/DialogTitle';
import TextField from '@mui/material/TextField';
import Tooltip from '@mui/material/Tooltip';
import ToggleButton from '@mui/material/ToggleButton';
import ToggleButtonGroup from '@mui/material/ToggleButtonGroup';
import Typography from '@mui/material/Typography';
import { ApiRequestError, failureMessage, type CurrentUser } from '../api/client';
import { InitialsAvatar } from '../../shared/avatar/InitialsAvatar';
import { ConflictBanner } from '../../shared/conflict/ConflictBanner';
import { ErrorState, LoadingState } from '../../shared/states/AsyncStates';
import { UrgentFlame, UrgentIndicator } from '../../shared/urgency/UrgentFlame';
import { tokens } from '../../theme/tokens';
import { safeHistoryReturn } from '../partners/historyReturn';
import { avatarColor } from '../people/avatarColors';
import { ContactPerson } from './ContactPerson';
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
import { ProjectCostSections } from './JobCosts';
import { DeadlineField, ProjectColumns } from './ProjectColumns';
import { projectFieldSx } from './projectFieldSx';
import { takeProjectNotice } from './projectCreateRecovery';
import {
  clearProjectHold,
  draftFromProject,
  heldProjectDraft,
  projectContent,
  readProjectHold,
  sameProjectDraft,
  writeProjectHold,
} from './projectDraft';
import { formatWall } from './orderDeadline';
import { OrderStatus } from './orderCards';
import { teamPeople } from './orderPeople';
import { settlementLabel } from './settlementLabel';
import { useLeaveGuard } from './useLeaveGuard';
import { workProgress } from './workProgress';
import {
  cancelWorkPermission,
  createWorkPermission,
  editWorkPermission,
  finishWorkPermission,
  reopenWorkPermission,
  uploadFilesPermission,
  viewWorkPermission,
  workClient,
  type AssignmentCandidate,
  type ProjectClient,
  type AgreedPriceInput,
  type ProjectDetail,
  type ProjectOrderPage,
} from './workClient';

const childPageSize = 20;
const finishOpenChildren = 'Finish the open orders in this project before finishing the project.';
const finishCancelledChildren = 'This project has cancelled orders. Finishing it waits until cancelled-order completion is decided.';
const projectActionGuidance = 'Cancelling this project does not cancel its orders. Finishing it does not finish them.';

function finishBlockerSummary(unfinished: number, cancelled: number): string | null {
  if (unfinished > 0 && cancelled > 0) {
    return 'Cannot finish: this project has unfinished and cancelled orders.';
  }
  if (unfinished > 0) {
    return 'Cannot finish: this project has unfinished orders.';
  }
  if (cancelled > 0) {
    return 'Cannot finish: this project has cancelled orders.';
  }
  return null;
}

type ProjectDetailsPageProps = {
  user: CurrentUser;
  client?: ProjectClient;
  decisionClient?: CancellationDecisionClient;
  refundClient?: CustomerRefundClient;
  correctionClient?: CustomerRefundCorrectionClient;
  accountsClient?: AccountsClient;
};

export function ProjectDetailsPage({ user, client = workClient, decisionClient, refundClient = customerRefundClient, correctionClient = customerRefundCorrectionClient, accountsClient: accountApi = defaultAccountsClient }: ProjectDetailsPageProps) {
  const projectId = useParams().projectId ?? '';
  const location = useLocation();
  const [searchParams, setSearchParams] = useSearchParams();
  const historyReturn = safeHistoryReturn(searchParams.get('historyReturn'));
  const view = searchParams.get('view') === 'list' ? 'list' : 'gallery';
  const childSearch = searchParams.get('q') ?? '';
  const childPage = Math.max(1, Number(searchParams.get('page') ?? '1') || 1);
  const [project, setProject] = useState<ProjectDetail | null>(null);
  const [draft, setDraft] = useState<ReturnType<typeof draftFromProject> | null>(null);
  const [baseVersion, setBaseVersion] = useState(0);
  const [candidates, setCandidates] = useState<AssignmentCandidate[]>([]);
  const [orders, setOrders] = useState<ProjectOrderPage | null>(null);
  const [loadError, setLoadError] = useState<string | null>(projectId ? null : 'This project was not found.');
  const [orderError, setOrderError] = useState<string | null>(null);
  const [saveError, setSaveError] = useState<string | null>(null);
  const [conflict, setConflict] = useState(false);
  const [saveUnconfirmed, setSaveUnconfirmed] = useState(false);
  const [loading, setLoading] = useState(projectId.length > 0);
  const [busy, setBusy] = useState(false);
  const [reloadToken, setReloadToken] = useState(0);
  const [reasonAction, setReasonAction] = useState<'reopen' | 'cancel' | null>(null);
  const [reason, setReason] = useState('');
  const [actionDetailsFor, setActionDetailsFor] = useState<string | null>(null);
  const actionDetailsOpen = actionDetailsFor === projectId;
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
  const projectRef = useRef(project);
  const draftRef = useRef(draft);
  useEffect(() => {
    projectRef.current = project;
    draftRef.current = draft;
  }, [project, draft]);
  const clean = project && draft ? draftFromProject(project) : null;
  const dirty = Boolean(project && draft && clean && (!sameProjectDraft(draft, clean) || baseVersion !== project.version));
  const priceChangesPending = dirty || conflict || saveUnconfirmed;
  const guard = useLeaveGuard(dirty || receiptActivity.dirty || receiptActivity.locked || priceUnresolved || decisionUnresolved || payoutDirty || payoutUnresolved || correctionDirty || correctionUnresolved);
  const stayForRecovery = decisionUnresolved || payoutUnresolved || correctionUnresolved;
  const canView = user.permissions.includes(viewWorkPermission);
  const canEdit = user.permissions.includes(editWorkPermission);
  const open = Boolean(project && !project.workFinishedAt && !project.cancelledAt);
  const editable = canEdit && open;

  function applySavedProject(saved: ProjectDetail) {
    const previous = projectRef.current;
    const currentDraft = draftRef.current;
    setProject(saved);
    if (!previous || !currentDraft) {
      return;
    }
    if (!sameProjectDraft(currentDraft, draftFromProject(previous))) {
      if (saved.version !== previous.version) {
        setConflict(true);
      }
      return;
    }
    if (saved.version !== previous.version) {
      setDraft(draftFromProject(saved));
      setBaseVersion(saved.version);
      setConflict(false);
    }
  }

  async function approvePrice(input: AgreedPriceInput, idempotencyKey: string) {
    const current = projectRef.current;
    if (!current || !client.agreeProjectPrice) {
      throw new Error('This price cannot be approved.');
    }
    applySavedProject(await client.agreeProjectPrice(current.id, {
      expectedSequence: input.expectedSequence,
      expectedProjectVersion: input.expectedOrderVersion,
      amount: input.amount,
      currency: input.currency,
      taxTreatment: input.taxTreatment,
      reason: input.reason,
      creditConfirmation: input.creditConfirmation,
    }, idempotencyKey));
  }

  async function resolveProjectPrice(idempotencyKey: string) {
    const current = projectRef.current;
    if (!current || !client.resolvePriceApproval) {
      return false;
    }
    try {
      const found = await client.resolvePriceApproval(idempotencyKey);
      if (found.projectId !== current.id) {
        return false;
      }
      const saved = await client.getProject(current.id);
      if (saved.id !== current.id) {
        return false;
      }
      applySavedProject(saved);
      return true;
    } catch (error) {
      if (error instanceof ApiRequestError && error.status === 404) {
        return false;
      }
      throw error;
    }
  }

  function previewProjectPrice(input: AgreedPriceInput) {
    const current = projectRef.current;
    if (!current || !client.previewProjectCredit) {
      throw new Error('This price cannot be previewed.');
    }
    return client.previewProjectCredit(current.id, {
      expectedSequence: input.expectedSequence,
      expectedProjectVersion: input.expectedOrderVersion,
      amount: input.amount,
      currency: input.currency,
      taxTreatment: input.taxTreatment,
      reason: input.reason,
    });
  }

  useEffect(() => {
    if (!projectId || !canView) {
      return undefined;
    }
    let ignore = false;
    void client.getProject(projectId).then(
      (loaded) => {
        if (ignore) {
          return;
        }
        const next = draftFromProject(loaded);
        const held = readProjectHold(projectId);
        const restored = held ? heldProjectDraft(loaded, held.draft) : next;
        setProject(loaded);
        setSaveUnconfirmed(false);
        if (held && !sameProjectDraft(restored, next)) {
          setDraft(restored);
          setBaseVersion(held.version);
          setConflict(held.version !== loaded.version);
        } else {
          setDraft(next);
          setBaseVersion(loaded.version);
          setConflict(false);
          clearProjectHold(projectId);
        }
        setRecoveryNote(takeProjectNotice(projectId));
        setLoadError(null);
        setLoading(false);
      },
      (error: unknown) => {
        if (!ignore) {
          setLoadError(failureMessage(error));
          setLoading(false);
        }
      },
    );
    void client.listAssignmentCandidates().then(
      (loaded) => {
        if (!ignore) {
          setCandidates(loaded);
        }
      },
      () => undefined,
    );
    return () => {
      ignore = true;
    };
  }, [canView, client, projectId, reloadToken]);

  useEffect(() => {
    if (!project || !draft) {
      return;
    }
    if (sameProjectDraft(draft, draftFromProject(project)) && baseVersion === project.version) {
      clearProjectHold(project.id);
      return;
    }
    writeProjectHold(project.id, baseVersion, draft);
  }, [baseVersion, draft, project]);

  useEffect(() => {
    if (!projectId || !canView) {
      return undefined;
    }
    let ignore = false;
    void client.listProjectOrders(projectId, childSearch, childPage, childPageSize).then(
      (loaded) => {
        if (!ignore) {
          setOrders(loaded);
          setOrderError(null);
        }
      },
      (error: unknown) => {
        if (!ignore) {
          setOrderError(failureMessage(error));
        }
      },
    );
    return () => {
      ignore = true;
    };
  }, [canView, childPage, childSearch, client, projectId, reloadToken]);

  function replaceChildQuery(next: { q?: string; page?: number; view?: 'gallery' | 'list' }) {
    const paramsNext = new URLSearchParams(searchParams);
    const query = next.q ?? childSearch;
    const nextPage = next.page ?? childPage;
    const nextView = next.view ?? view;
    if (query.trim()) {
      paramsNext.set('q', query);
    } else {
      paramsNext.delete('q');
    }
    if (nextPage > 1) {
      paramsNext.set('page', String(nextPage));
    } else {
      paramsNext.delete('page');
    }
    if (nextView === 'list') {
      paramsNext.set('view', 'list');
    } else {
      paramsNext.delete('view');
    }
    setSearchParams(paramsNext, { replace: true });
  }

  async function save() {
    if (!project || !draft || busy) {
      return;
    }
    setBusy(true);
    setSaveError(null);
    try {
      const saved = await client.updateProject(project.id, {
        ...projectContent(draft, project.timeZone, project.defaultDeadlineTime),
        version: baseVersion,
      });
      setProject(saved);
      setDraft(draftFromProject(saved));
      setBaseVersion(saved.version);
      setConflict(false);
      setSaveUnconfirmed(false);
      clearProjectHold(saved.id);
    } catch (error) {
      setSaveUnconfirmed(true);
      if (error instanceof ApiRequestError && error.status === 409) {
        setConflict(true);
        return;
      }
      setSaveError(failureMessage(error));
    } finally {
      setBusy(false);
    }
  }

  async function finish() {
    if (!project || busy || dirty) {
      return;
    }
    setBusy(true);
    setSaveError(null);
    try {
      const saved = await client.finishProject(project.id, project.version);
      setProject(saved);
      setDraft(draftFromProject(saved));
      setBaseVersion(saved.version);
    } catch (error) {
      setSaveError(failureMessage(error));
    } finally {
      setBusy(false);
    }
  }

  async function submitReason() {
    if (!project || !reasonAction || busy) {
      return;
    }
    setBusy(true);
    setSaveError(null);
    try {
      const saved = reasonAction === 'reopen'
        ? await client.reopenProject(project.id, project.version, reason.trim())
        : await client.cancelProject(project.id, project.version, reason.trim());
      setProject(saved);
      setDraft(draftFromProject(saved));
      setBaseVersion(saved.version);
      setReasonAction(null);
      setReason('');
    } catch (error) {
      setSaveError(failureMessage(error));
    } finally {
      setBusy(false);
    }
  }

  function discard() {
    if (conflict || saveUnconfirmed) {
      clearProjectHold(projectId);
      setLoading(true);
      setReloadToken((value) => value + 1);
      return;
    }
    if (!project) {
      return;
    }
    setDraft(draftFromProject(project));
    setBaseVersion(project.version);
    setSaveError(null);
    clearProjectHold(project.id);
  }

  function changeDate(value: string) {
    if (!draft || !project) {
      return;
    }
    if (!value) {
      setDraft({ ...draft, deadlineDate: '', deadlineTime: '' });
      return;
    }
    setDraft({
      ...draft,
      deadlineDate: value,
      deadlineTime: draft.deadlineTime || project.defaultDeadlineTime.slice(0, 5),
    });
  }

  if (!canView) {
    return <Typography sx={{ p: 2 }}>You do not have permission to view projects.</Typography>;
  }
  if (loading) {
    return <LoadingState label="Loading project" />;
  }
  if (!project || !draft) {
    return <ErrorState title="Project could not be loaded." detail={loadError ?? 'This project was not found.'} />;
  }

  const progress = workProgress(
    orders?.finishedCount ?? project.finishedChildCount,
    orders?.unfinishedCount ?? project.unfinishedChildCount,
    orders?.cancelledCount ?? project.cancelledChildCount,
  );
  const unfinished = orders?.unfinishedCount ?? project.unfinishedChildCount;
  const cancelledChildren = orders?.cancelledCount ?? project.cancelledChildCount;
  const returnTo = `/projects/${project.id}${location.search}`;
  const childReturn = encodeURIComponent(returnTo);
  const payment = settlementLabel(project.settlementState);
  const canFinish = user.permissions.includes(finishWorkPermission) && open;
  const canReopen = user.permissions.includes(reopenWorkPermission) && Boolean(project.workFinishedAt) && !project.cancelledAt;
  const canCancel = user.permissions.includes(cancelWorkPermission) && !project.cancelledAt;
  const canCreate = user.permissions.includes(createWorkPermission) && !project.cancelledAt;
  const lastPage = orders ? Math.max(1, Math.ceil(orders.total / orders.pageSize)) : 1;
  const blocked = busy || dirty || receiptActivity.dirty || receiptActivity.locked;

  return (
    <Box sx={{ height: 'calc(100vh - 52px)', minWidth: 0, display: 'flex', flexDirection: 'column', overflow: 'hidden' }}>
      <Box component="header" data-header="project" sx={{ flex: '0 0 auto', px: 1, py: 0.75, borderBottom: 1, borderColor: 'divider', bgcolor: 'background.paper', minWidth: 0 }}>
        <Box sx={{ display: 'flex', flexWrap: 'wrap', gap: 1, alignItems: 'center', minWidth: 0 }}>
          <Button component={Link} to={historyReturn ?? '/projects'}>{historyReturn ? 'History' : 'Projects'}</Button>
          <Typography component="h1" sx={{ fontSize: 20, fontWeight: 700, m: 0, overflowWrap: 'anywhere' }}>{project.customer.name}</Typography>
          {editable ? (
            <Box
              component="input"
              aria-label="Project title"
              value={draft.title}
              onChange={(event) => setDraft({ ...draft, title: event.target.value })}
              sx={{ ...projectFieldSx, flex: '1 1 180px', fontSize: 16 }}
            />
          ) : (
            <Typography sx={{ fontSize: 16, overflowWrap: 'anywhere' }}>{project.title}</Typography>
          )}
          <Typography sx={{ fontSize: 12, color: 'text.secondary' }}>{project.referenceNumber}</Typography>
          <Box sx={{ flex: '1 1 8px' }} />
          {editable ? <Button variant="contained" disabled={!dirty || busy} onClick={() => void save()}>Save</Button> : null}
          {dirty || saveUnconfirmed ? <Button variant="outlined" disabled={busy} onClick={discard}>Discard</Button> : null}
          {canFinish ? <Button variant="outlined" disabled={blocked} onClick={() => void finish()}>Finish work</Button> : null}
          {canReopen ? <Button variant="outlined" disabled={blocked} onClick={() => setReasonAction('reopen')}>Reopen work</Button> : null}
          {canCancel ? <Button variant="outlined" color="error" disabled={blocked} onClick={() => setReasonAction('cancel')}>Cancel project</Button> : null}
        </Box>
        <Box sx={{ display: 'flex', flexWrap: 'wrap', gap: 1, alignItems: 'center', mt: 0.75, minWidth: 0 }}>
          <ContactPerson
            customer={project.customer}
            contactId={draft.representativeId}
            contactName={draft.representativeName}
            readOnly={!editable}
            search={client.searchCompanyContacts}
            onSelect={(contact) => setDraft({
              ...draft,
              representativeId: contact.id,
              representativeName: contact.name,
              representativeCompanyId: project.customer.kind === 'company' ? project.customer.id : '',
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
          {payment ? <Typography sx={{ fontSize: 12, color: 'text.secondary' }}>{payment}</Typography> : null}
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
                  {project.deadline ? formatWall(project.deadline, project.timeZone) : 'No deadline'}
                </Typography>
                {project.isUrgent ? <UrgentIndicator /> : <Typography component="span" aria-label="Not urgent" sx={{ fontSize: 12, color: 'text.secondary' }}>Not urgent</Typography>}
              </>
            )}
          </Box>
        </Box>
        {dirty ? (
          <Typography role="status" sx={{ mt: 0.75, fontSize: tokens.size.body }}>
            Save or discard changes before finishing, reopening, cancelling, or opening another page.
          </Typography>
        ) : null}
        <ProjectActionDetails
          unfinished={unfinished}
          cancelled={cancelledChildren}
          open={actionDetailsOpen}
          onToggle={() => setActionDetailsFor((current) => current === projectId ? null : projectId)}
        />
        {recoveryNote ? <Typography role="status" sx={{ mt: 0.75, fontSize: tokens.size.body }}>{recoveryNote}</Typography> : null}
        {saveError ? <Typography role="alert" sx={{ mt: 0.75, fontSize: tokens.size.body }}>{saveError}</Typography> : null}
        {conflict ? <Box sx={{ mt: 0.75 }}><ConflictBanner reloadLabel="Discard and reload" onReload={discard} /></Box> : null}
      </Box>
      <ProjectColumns
        draft={draft}
        people={teamPeople(candidates, project.team)}
        readOnly={!editable}
        canUpload={user.permissions.includes(uploadFilesPermission)}
        upload={client.uploadImage}
        onChange={setDraft}
        settlementState={project.settlementState}
        pricing={project.agreedPrice || project.canApprovePrice || canRecordWorkReceipt(user, project.customer, project.receivable) || (project.cancelledAt && (canRecordCustomerRefund(user) || canCorrectCustomerRefund(user))) ? (
          <>
            {project.agreedPrice || project.canApprovePrice ? (
              <AgreedPriceCard
                subject={project}
                busy={busy}
                changesPending={priceChangesPending}
                changesSentence="Save or discard project changes before approving a price."
                onApprove={approvePrice}
                onResolve={resolveProjectPrice}
                onPreview={client.previewProjectCredit ? previewProjectPrice : undefined}
                onUnresolved={setPriceUnresolved}
              />
            ) : null}
            {project.cancelledAt && project.receivable && (project.receivable.cancellationTreatment === 'pending' || project.receivable.cancellationTreatment === 'resolved') && canUseCancellationDecision(user) ? (
              <CancellationDecisionPanel
                key={project.id}
                ownerKind="project"
                ownerId={project.id}
                client={decisionClient}
                summaryVersion={payoutSummaryVersion}
                onUnresolved={setDecisionUnresolved}
                onDecided={() => {
                  setAuthorizationVersion((version) => version + 1);
                  setProject((current) => current?.receivable ? {
                    ...current,
                    agreedPrice: current.agreedPrice ? { ...current.agreedPrice, cancellationTreatmentPending: false } : current.agreedPrice,
                    receivable: { ...current.receivable, cancellationTreatment: 'resolved' },
                  } : current);
                }}
              />
            ) : null}
            {project.cancelledAt ? (
              <CustomerRefundPanel
                key={project.id}
                user={user}
                ownerKind="project"
                ownerId={project.id}
                client={refundClient}
                accounts={accountApi}
                onDirtyChange={setPayoutDirty}
                onUnresolved={setPayoutUnresolved}
                authorizationVersion={authorizationVersion}
                onRecorded={() => setPayoutSummaryVersion((version) => version + 1)}
              />
            ) : null}
            {project.cancelledAt ? (
              <CustomerRefundCorrectionPanel
                key={`correction-${project.id}`}
                user={user}
                ownerKind="project"
                ownerId={project.id}
                client={correctionClient}
                accounts={accountApi}
                onDirtyChange={setCorrectionDirty}
                onUnresolved={setCorrectionUnresolved}
                onCorrected={() => {
                  setPayoutSummaryVersion((version) => version + 1);
                  const current = projectRef.current;
                  if (current) {
                    void client.getProject(current.id).then((saved) => {
                      setProject((existing) => existing && existing.id === saved.id
                        ? { ...existing, settlementState: saved.settlementState, derivedStatus: saved.derivedStatus }
                        : existing);
                    }, () => undefined);
                  }
                }}
              />
            ) : null}
            <WorkReceiptPanel
              user={user}
              customer={project.customer}
              receivable={project.receivable}
              suspended={busy}
              onActivity={setReceiptActivity}
              onRecorded={() => {
                if (project) {
                  void client.getProject(project.id).then((loaded) => {
                    setProject(loaded);
                  }, () => undefined);
                }
              }}
            />
          </>
        ) : undefined}
        orders={(
          <Box sx={{ minWidth: 0 }}>
            <Typography component="h2" sx={{ fontSize: tokens.size.body, fontWeight: 700, m: 0 }}>Work progress</Typography>
            <Typography sx={{ fontSize: tokens.size.body }}>{progress.counts}</Typography>
            {progress.percentage ? <Typography sx={{ fontSize: tokens.size.body }}>{progress.percentage}</Typography> : (
              <Typography sx={{ fontSize: tokens.size.body }}>No percentage is shown because there are no non-cancelled orders.</Typography>
            )}
            <Typography sx={{ mb: 1, fontSize: 12, color: 'text.secondary' }}>Work progress is not payment or full completion.</Typography>
            <Box sx={{ display: 'flex', flexWrap: 'wrap', gap: 1, alignItems: 'center', mb: 1 }}>
              <ToggleButtonGroup
                exclusive
                size="small"
                value={view}
                aria-label="Order view"
                onChange={(_, next: 'gallery' | 'list' | null) => {
                  if (next) {
                    replaceChildQuery({ view: next });
                  }
                }}
              >
                <ToggleButton value="gallery">Gallery</ToggleButton>
                <ToggleButton value="list">List</ToggleButton>
              </ToggleButtonGroup>
              <Box
                component="input"
                aria-label="Search project orders"
                placeholder="Search project orders…"
                value={childSearch}
                onChange={(event) => replaceChildQuery({ q: event.target.value, page: 1 })}
                sx={{ ...projectFieldSx, flex: '1 1 140px' }}
              />
              {canCreate ? (
                <Button component={Link} to={`/orders/new?project=${project.id}&projectReturn=${childReturn}`} variant="contained">New order</Button>
              ) : null}
            </Box>
            {orderError ? <Typography role="alert">{orderError}</Typography> : null}
            {orders && orders.total === 0 ? (
              <Typography>{childSearch.trim() ? 'No orders match this search.' : 'No orders in this project yet.'}</Typography>
            ) : null}
            {view === 'gallery' ? (
              <Box sx={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fill, minmax(160px, 1fr))', gap: 1 }}>
                {orders?.items.map((child) => <ChildCard key={child.id} child={child} returnTo={childReturn} showImage showAssigneeName={false} />)}
              </Box>
            ) : (
              <Box sx={{ display: 'flex', flexDirection: 'column', gap: 0.5 }}>
                {orders?.items.map((child) => <ChildCard key={child.id} child={child} returnTo={childReturn} showImage={false} showAssigneeName />)}
              </Box>
            )}
            {orders && orders.total > orders.pageSize ? (
              <Box sx={{ display: 'flex', gap: 1, alignItems: 'center', mt: 1 }}>
                <Button variant="outlined" disabled={childPage <= 1} onClick={() => replaceChildQuery({ page: childPage - 1 })}>Previous page</Button>
                <Typography sx={{ fontSize: tokens.size.body }}>{`Page ${childPage} of ${lastPage}`}</Typography>
                <Button variant="outlined" disabled={childPage >= lastPage} onClick={() => replaceChildQuery({ page: childPage + 1 })}>Next page</Button>
              </Box>
            ) : null}
          </Box>
        )}
        costs={<ProjectCostSections user={user} projectId={project.id} />}
      />
      <Dialog open={reasonAction !== null} onClose={() => setReasonAction(null)} fullWidth maxWidth="xs">
        <DialogTitle>{reasonAction === 'reopen' ? 'Reopen work' : 'Cancel project'}</DialogTitle>
        <DialogContent>
          <Typography sx={{ fontSize: tokens.size.body, mb: 1 }}>
            {reasonAction === 'cancel'
              ? 'This cancels the project only. Its orders stay as they are. No refund is recorded here.'
              : 'This reopens the project only. Its orders stay as they are.'}
          </Typography>
          <TextField autoFocus fullWidth multiline minRows={2} label="Reason" value={reason} onChange={(event) => setReason(event.target.value)} />
        </DialogContent>
        <DialogActions>
          <Button onClick={() => setReasonAction(null)}>Close</Button>
          <Button variant="contained" disabled={busy || reason.trim().length === 0} onClick={() => void submitReason()}>
            {reasonAction === 'reopen' ? 'Reopen work' : 'Cancel project'}
          </Button>
        </DialogActions>
      </Dialog>
      <Dialog open={guard.pendingTo !== null} onClose={guard.stay}>
        <DialogTitle>{stayForRecovery ? 'Stay on this project' : 'You have unsaved changes'}</DialogTitle>
        <DialogContent>
          <Typography sx={{ fontSize: tokens.size.body }}>
            {correctionUnresolved
              ? customerRefundCorrectionLockedMessage
              : payoutUnresolved
                ? customerRefundLockedMessage
                : decisionUnresolved
                  ? decisionLockedMessage
                  : 'Leave this project? Unsaved changes stay in this browser until you save or discard them.'}
          </Typography>
        </DialogContent>
        <DialogActions>
          <Button variant="outlined" onClick={guard.stay}>Stay</Button>
          {stayForRecovery ? null : <Button onClick={guard.leave}>Leave</Button>}
        </DialogActions>
      </Dialog>
    </Box>
  );
}

function ProjectActionDetails({
  unfinished,
  cancelled,
  open,
  onToggle,
}: {
  unfinished: number;
  cancelled: number;
  open: boolean;
  onToggle: () => void;
}) {
  const summary = finishBlockerSummary(unfinished, cancelled);
  return (
    <Box sx={{ mt: 0.75, minWidth: 0 }}>
      <Box sx={{ display: 'flex', flexWrap: 'wrap', alignItems: 'center', gap: 0.5 }}>
        {summary ? <Typography sx={{ fontSize: tokens.size.body }}>{summary}</Typography> : null}
        <Button
          size="small"
          variant="text"
          aria-expanded={open}
          aria-controls="project-action-details"
          onClick={onToggle}
          sx={{ minWidth: 0, px: 0.75 }}
        >
          Details
        </Button>
      </Box>
      {open ? (
        <Box id="project-action-details" role="region" aria-label="Project action details" sx={{ mt: 0.5 }}>
          {unfinished > 0 ? <Typography sx={{ fontSize: tokens.size.body }}>{finishOpenChildren}</Typography> : null}
          {cancelled > 0 ? <Typography sx={{ fontSize: tokens.size.body }}>{finishCancelledChildren}</Typography> : null}
          <Typography sx={{ fontSize: 12, color: 'text.secondary' }}>{projectActionGuidance}</Typography>
        </Box>
      ) : null}
    </Box>
  );
}

function ChildCard({
  child,
  returnTo,
  showImage,
  showAssigneeName,
}: {
  child: ProjectOrderPage['items'][number];
  returnTo: string;
  showImage: boolean;
  showAssigneeName: boolean;
}) {
  return (
    <Box component="article" aria-label={child.title} sx={{ minWidth: 0, p: 1, border: 1, borderColor: 'divider', borderRadius: 1 }}>
      {showImage ? <ChildPreview fileId={child.previewFileId} /> : null}
      <Box component={Link} to={`/orders/${child.id}?projectReturn=${returnTo}`} sx={{ fontWeight: 700, color: 'inherit', overflowWrap: 'anywhere' }}>
        {child.title}
      </Box>
      <Box sx={{ mt: 0.5 }}><OrderStatus status={child.derivedStatus} /></Box>
      <ChildAssignee child={child} showName={showAssigneeName} />
      <Typography sx={{ fontSize: 12, color: 'text.secondary', overflowWrap: 'anywhere' }}>{child.referenceNumber}</Typography>
    </Box>
  );
}

function ChildAssignee({
  child,
  showName,
}: {
  child: ProjectOrderPage['items'][number];
  showName: boolean;
}) {
  if (!child.assigneeInitials) {
    return <Typography sx={{ mt: 0.5, fontSize: tokens.size.body, color: 'text.secondary' }}>No assignee</Typography>;
  }
  const name = child.assigneeName ?? child.assigneeInitials;
  const avatar = (
    <InitialsAvatar
      initials={child.assigneeInitials}
      color={avatarColor(child.assigneeColor ?? '')}
      label={name}
      decorative={!showName}
    />
  );
  if (showName) {
    return (
      <Box sx={{ display: 'flex', alignItems: 'center', gap: 0.5, mt: 0.5, minWidth: 0 }}>
        {avatar}
        <Typography sx={{ fontSize: tokens.size.body, overflowWrap: 'anywhere' }}>{name}</Typography>
      </Box>
    );
  }
  return (
    <Tooltip title={name}>
      <Box
        component="span"
        tabIndex={0}
        role="img"
        aria-label={name}
        sx={{
          mt: 0.5,
          display: 'inline-flex',
          borderRadius: '50%',
          '&:focus-visible': { outline: tokens.focus, outlineOffset: 2 },
        }}
      >
        {avatar}
      </Box>
    </Tooltip>
  );
}

function ChildPreview({ fileId }: { fileId: string | null }) {
  const [failed, setFailed] = useState(false);
  return (
    <Box sx={{ height: 72, mb: 0.5, display: 'flex', alignItems: 'center', justifyContent: 'center', bgcolor: 'background.default', color: 'text.secondary' }}>
      {fileId && !failed ? (
        <Box component="img" alt="First saved preview" src={`/api/files/${fileId}/content`} onError={() => setFailed(true)} sx={{ maxWidth: '100%', maxHeight: '100%', objectFit: 'contain' }} />
      ) : (
        <Typography sx={{ fontSize: tokens.size.body }}>{fileId && failed ? 'Image unavailable' : 'No image yet'}</Typography>
      )}
    </Box>
  );
}
