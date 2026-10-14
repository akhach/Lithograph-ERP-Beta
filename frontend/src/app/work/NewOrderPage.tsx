import { useEffect, useRef, useState, type ReactNode } from 'react';
import { Link, useNavigate, useSearchParams } from 'react-router';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Dialog from '@mui/material/Dialog';
import DialogActions from '@mui/material/DialogActions';
import DialogContent from '@mui/material/DialogContent';
import DialogTitle from '@mui/material/DialogTitle';
import ToggleButton from '@mui/material/ToggleButton';
import ToggleButtonGroup from '@mui/material/ToggleButtonGroup';
import Typography from '@mui/material/Typography';
import { ApiRequestError, failureMessage, type CurrentUser } from '../api/client';
import { OrderCalculator } from '../calculation/OrderCalculator';
import { orderCalculatorClient, useCalculatorPermission, type OrderCalculatorClient } from '../calculation/orderCalculatorClient';
import { calculatorHasEntries, writeCalculatorDraft, type CalculatorDraft } from '../calculation/orderCalculatorDraft';
import { viewSupplierPricesPermission } from '../purchasing/purchasingClient';
import { ClientSelect } from '../partners/ClientSelect';
import { NewClientDialog } from '../partners/NewClientDialog';
import { type ClientSelectionItem, type QuickClientApi } from '../partners/partnersClient';
import { UrgentFlame } from '../../shared/urgency/UrgentFlame';
import { tokens } from '../../theme/tokens';
import {
  activeTeam,
  blankNewOrder,
  clearNewOrder,
  hasTeam,
  readNewOrder,
  sameNewOrder,
  writeNewOrder,
  type NewOrderCustomer,
  type NewOrderState,
} from './newOrderState';
import { ContactPerson } from './ContactPerson';
import { OrderColumns } from './OrderColumns';
import { classifyCreateFailure, recoveredClientMessage, recoveredEditMessage, reusedForbiddenMessage, reusedResolvedMessage, reusedUncheckedMessage, reusedUnresolvedMessage, uncertainCreateMessage, writeCreateNotice } from './orderCreateRecovery';
import { orderContent } from './orderPayload';
import { writeHeldDraft } from './orderDraft';
import { representativeBlocksSave, representativeNote } from './representativeChoice';
import { checklistPeople, teamPeople } from './orderPeople';
import { withProjectReturn } from './projectReturn';
import { ordersReturnPath } from './ordersReturn';
import { useLeaveGuard } from './useLeaveGuard';
import {
  createWorkPermission,
  manageOrderTypesPermission,
  uploadFilesPermission,
  workClient,
  type AssignmentCandidate,
  type CreationClock,
  type EligibleProject,
  type NewOrderClient,
  type ProjectDetail,
  type OrderCreate,
  type OrderDetail,
  type OrderTypeOption,
} from './workClient';

const activeStates = [
  ['needs_clarification', 'Needs clarification'],
  ['pricing', 'Pricing'],
  ['in_production', 'In production'],
  ['on_hold', 'On hold'],
] as const;

type Replacement =
  | { kind: 'project'; project: EligibleProject }
  | { kind: 'standalone' };

type NewOrderPageProps = {
  user: CurrentUser;
  client?: NewOrderClient;
  partners?: QuickClientApi;
  projectPageSize?: number;
  calculatorClient?: OrderCalculatorClient;
};

function eligibleFrom(project: ProjectDetail): EligibleProject {
  return {
    id: project.id,
    referenceNumber: project.referenceNumber,
    title: project.title,
    customer: {
      kind: project.customer.kind === 'contact' ? 'contact' : 'company',
      id: project.customer.id,
      name: project.customer.name,
    },
    workFinished: project.workFinishedAt !== null,
    team: project.team,
  };
}

export function NewOrderPage({ user, client = workClient, partners, projectPageSize = 20, calculatorClient = orderCalculatorClient }: NewOrderPageProps) {
  const navigate = useNavigate();
  const [searchParams] = useSearchParams();
  const canCreate = user.permissions.includes(createWorkPermission);
  const idempotencyKey = useRef(crypto.randomUUID());
  const savingRef = useRef(false);
  const pendingRef = useRef<OrderCreate | null>(null);
  const calculatorDraft = useRef<CalculatorDraft | null>(null);
  const [pendingType, setPendingType] = useState<string | null>(null);
  const [state, setState] = useState<NewOrderState>(() => readNewOrder() ?? blankNewOrder());
  const [clock, setClock] = useState<CreationClock | null>(null);
  const stateRef = useRef(state);
  const clockRef = useRef(clock);
  const [awaitingRetry, setAwaitingRetry] = useState(false);
  const [resolution, setResolution] = useState<'open' | 'blocked' | 'check'>('open');
  const resolutionRef = useRef(resolution);
  const [candidates, setCandidates] = useState<AssignmentCandidate[]>([]);
  const [orderTypes, setOrderTypes] = useState<OrderTypeOption[] | null>(null);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [saveError, setSaveError] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [clientOpen, setClientOpen] = useState(false);
  const [newClientOpen, setNewClientOpen] = useState(false);
  const [projectOpen, setProjectOpen] = useState(false);
  const [cancelOpen, setCancelOpen] = useState(false);
  const [replacement, setReplacement] = useState<Replacement | null>(null);
  const requestedProject = searchParams.get('project');
  const dirty = !sameNewOrder(state, blankNewOrder());
  const guard = useLeaveGuard(dirty && !busy);
  const activeTypes = (orderTypes ?? []).filter((type) => type.isActive);

  useEffect(() => {
    stateRef.current = state;
    clockRef.current = clock;
    resolutionRef.current = resolution;
  });

  useEffect(() => {
    if (!canCreate) {
      return undefined;
    }
    let cancelled = false;
    void Promise.all([client.readClock(), client.listOrderTypes(), client.listAssignmentCandidates()]).then(
      ([nextClock, types, people]) => {
        if (cancelled) {
          return;
        }
        setClock(nextClock);
        setOrderTypes(types);
        setCandidates(people);
        setLoadError(null);
      },
      (error: unknown) => {
        if (!cancelled) {
          setLoadError(failureMessage(error));
        }
      },
    );
    return () => {
      cancelled = true;
    };
  }, [canCreate, client]);

  useEffect(() => {
    if (sameNewOrder(state, blankNewOrder())) {
      clearNewOrder();
      return;
    }
    writeNewOrder(state);
  }, [state]);

  function applyProject(project: EligibleProject) {
    setSaveError(null);
    const team = activeTeam(project.team);
    setState((current) => ({
      kind: 'project',
      customer: party(project.customer.kind, project.customer.id, project.customer.name),
      project,
      draft: { ...current.draft, ...team.copied },
    }));
    setNotice(team.skippedInactive > 0
      ? 'Inactive people on the project team were not copied.'
      : null);
    setProjectOpen(false);
    setReplacement(null);
  }

  function requestProject(project: EligibleProject) {
    if (stateRef.current.project?.id === project.id) {
      return;
    }
    if (state.customer || hasTeam(state.draft) || state.project) {
      setReplacement({ kind: 'project', project });
      return;
    }
    applyProject(project);
  }

  const requestProjectRef = useRef(requestProject);
  useEffect(() => {
    requestProjectRef.current = requestProject;
  });

  useEffect(() => {
    if (!requestedProject || !canCreate) {
      return undefined;
    }
    let ignore = false;
    void client.getProject(requestedProject).then(
      (loaded) => {
        if (ignore) {
          return;
        }
        if (loaded.cancelledAt) {
          setSaveError('Choose an open project.');
          return;
        }
        requestProjectRef.current(eligibleFrom(loaded));
      },
      (error: unknown) => {
        if (!ignore) {
          setSaveError(failureMessage(error));
        }
      },
    );
    return () => {
      ignore = true;
    };
  }, [canCreate, client, requestedProject]);

  if (!canCreate) {
    return (
      <Box sx={{ p: 2 }}>
        <Typography component="h1" sx={{ fontSize: 20, fontWeight: 700 }}>New order</Typography>
        <Typography sx={{ mt: 1, fontSize: tokens.size.body }}>You do not have permission to create orders.</Typography>
      </Box>
    );
  }

  function requestStandalone() {
    if (state.kind !== 'project' || !state.project) {
      setState((current) => ({ ...current, kind: 'standalone' }));
      return;
    }
    setReplacement({ kind: 'standalone' });
  }

  function confirmReplacement() {
    if (!replacement) {
      return;
    }
    if (replacement.kind === 'project') {
      applyProject(replacement.project);
      return;
    }
    setState((current) => ({ ...current, kind: 'standalone', customer: null, project: null }));
    setReplacement(null);
    setNotice(null);
  }

  function selectClient(party: ClientSelectionItem, representative?: { id: string; name: string; isActive: boolean } | null) {
    setSaveError(null);
    setState((current) => ({
      ...current,
      kind: 'standalone',
      customer: { kind: party.kind, id: party.id, name: party.name },
      project: null,
      draft: party.kind === 'company' && representative
        ? {
            ...current.draft,
            representativeId: representative.id,
            representativeName: representative.name,
            representativeCompanyId: party.id,
            representativeHistorical: false,
            representativeActive: representative.isActive,
          }
        : current.draft,
    }));
    setClientOpen(false);
    setNewClientOpen(false);
  }

  function chooseContact(contact: { id: string; name: string }) {
    const companyId = customerFor(stateRef.current)?.id ?? '';
    setState((current) => ({
      ...current,
      draft: {
        ...current.draft,
        representativeId: contact.id,
        representativeName: contact.name,
        representativeCompanyId: companyId,
        representativeHistorical: false,
        representativeActive: true,
      },
    }));
  }

  function clearContact() {
    setState((current) => ({
      ...current,
      draft: {
        ...current.draft,
        representativeId: '',
        representativeName: '',
        representativeCompanyId: '',
        representativeHistorical: false,
        representativeActive: true,
      },
    }));
  }

  async function create() {
    if (savingRef.current || !clockRef.current || resolutionRef.current !== 'open') {
      return;
    }
    savingRef.current = true;
    setBusy(true);
    setSaveError(null);
    try {
      const pending = pendingRef.current;
      if (pending) {
        const replay = await send(pending);
        if (replay.kind === 'saved') {
          openSaved(replay.order, pending);
          return;
        }
        if (replay.kind === 'reused') {
          await lookupCommitted();
          return;
        }
        if (replay.kind !== 'rejected') {
          setAwaitingRetry(true);
          setSaveError(replay.message);
          return;
        }
        pendingRef.current = null;
        setAwaitingRetry(false);
      }

      const current = stateRef.current;
      const problem = draftProblem(current);
      if (problem) {
        setSaveError(problem);
        return;
      }
      const desired = buildBody(current, clockRef.current);
      const result = await send(desired);
      if (result.kind === 'saved') {
        openSaved(result.order, desired);
        return;
      }
      if (result.kind === 'reused') {
        await lookupCommitted();
        return;
      }
      if (result.kind === 'uncertain') {
        pendingRef.current = desired;
        setAwaitingRetry(true);
        setSaveError(result.message);
        return;
      }
      setAwaitingRetry(false);
      setSaveError(result.message);
    } finally {
      savingRef.current = false;
      setBusy(false);
    }
  }

  async function lookupCommitted() {
    setAwaitingRetry(false);
    try {
      const match = await client.resolveOrderCreation(idempotencyKey.current);
      const current = stateRef.current;
      writeHeldDraft(match.id, match.version, current.draft);
      const pending = pendingRef.current;
      const clientChanged = pending !== null && clockRef.current !== null && clientChangedFrom(pending, buildBody(current, clockRef.current));
      writeCreateNotice(match.id, reusedResolvedMessage(match.referenceNumber) + (clientChanged ? recoveredClientMessage : ''));
      pendingRef.current = null;
      clearNewOrder();
      navigate(withProjectReturn(match.id, searchParams.toString()));
    } catch (error) {
      pendingRef.current = null;
      if (!(error instanceof ApiRequestError) || error.status === 0 || error.status === 408 || error.status >= 500) {
        setResolution('check');
        setSaveError(reusedUncheckedMessage);
        return;
      }
      setResolution('blocked');
      setSaveError(error.status === 403 ? reusedForbiddenMessage : reusedUnresolvedMessage);
    }
  }

  async function checkSavedOrder() {
    if (savingRef.current || resolutionRef.current !== 'check') {
      return;
    }
    savingRef.current = true;
    setBusy(true);
    try {
      await lookupCommitted();
    } finally {
      savingRef.current = false;
      setBusy(false);
    }
  }

  async function send(body: OrderCreate): Promise<{ kind: 'saved'; order: OrderDetail } | { kind: 'rejected' | 'uncertain' | 'reused'; message: string }> {
    try {
      return { kind: 'saved', order: await client.createOrder(body, idempotencyKey.current) };
    } catch (error) {
      const kind = classifyCreateFailure(error);
      const message = kind === 'uncertain'
        ? uncertainCreateMessage
        : failureMessage(error);
      return { kind, message };
    }
  }

  function openSaved(order: OrderDetail, submitted: OrderCreate) {
    const currentClock = clockRef.current;
    const current = stateRef.current;
    if (currentClock) {
      const latest = buildBody(current, currentClock);
      const clientChanged = clientChangedFrom(submitted, latest);
      if (JSON.stringify(latest) !== JSON.stringify(submitted) || clientChanged) {
        writeHeldDraft(order.id, order.version, current.draft);
        writeCreateNotice(order.id, recoveredEditMessage + (clientChanged ? recoveredClientMessage : ''));
      }
    }
    const calculation = calculatorDraft.current;
    if (calculation && calculation.orderTypeId === order.orderTypeId && calculatorHasEntries(calculation)) {
      writeCalculatorDraft(order.id, calculation);
    }
    pendingRef.current = null;
    setAwaitingRetry(false);
    clearNewOrder();
    navigate(withProjectReturn(order.id, searchParams.toString()));
  }

  function discardDraft() {
    clearNewOrder();
    setCancelOpen(false);
    navigate(ordersReturnPath());
  }

  const members = state.project?.team ?? [];
  const defaultTime = clock?.defaultDeadlineTime.slice(0, 5) ?? '';

  return (
    <Box sx={{ height: 'calc(100vh - 52px)', minWidth: 0, display: 'flex', flexDirection: 'column', overflow: 'hidden' }}>
      <Box component="header" data-header="order" sx={{ flex: '0 0 auto', px: 1, py: 0.75, borderBottom: 1, borderColor: 'divider', bgcolor: 'background.paper' }}>
        <Box sx={{ display: 'flex', flexWrap: 'wrap', gap: 1, alignItems: 'center' }}>
          <Button component={Link} to={ordersReturnPath()}>Orders</Button>
          <Typography component="h1" sx={{ fontSize: 20, fontWeight: 700, m: 0 }}>New order</Typography>
          <ToggleButtonGroup
            exclusive
            size="small"
            value={state.kind}
            aria-label="Order kind"
            onChange={(_, next: 'standalone' | 'project' | null) => {
              if (next === 'project') {
                setState((current) => ({ ...current, kind: 'project' }));
              }
              if (next === 'standalone') {
                requestStandalone();
              }
            }}
          >
            <ToggleButton value="standalone">Standalone</ToggleButton>
            <ToggleButton value="project">Project order</ToggleButton>
          </ToggleButtonGroup>
          <Box
            component="input"
            aria-label="Order title"
            value={state.draft.title}
            onChange={(event) => setState((current) => ({ ...current, draft: { ...current.draft, title: event.target.value } }))}
            sx={{ ...fieldSx, flex: '1 1 180px', fontSize: 16 }}
          />
          <Box sx={{ flex: '1 1 8px' }} />
          <Button variant="contained" disabled={busy || !clock || resolution === 'blocked'} aria-busy={busy} onClick={() => void (resolution === 'check' ? checkSavedOrder() : create())}>
            {busy ? (resolution === 'check' ? 'Checking the saved order…' : 'Creating order…') : resolution === 'check' ? 'Check the saved order' : awaitingRetry ? 'Retry the original save' : 'Create order'}
          </Button>
          <Button variant="outlined" disabled={busy} onClick={() => (dirty ? setCancelOpen(true) : discardDraft())}>Cancel</Button>
        </Box>
        <Box sx={{ display: 'flex', flexWrap: 'wrap', gap: 1, alignItems: 'center', mt: 0.75 }}>
          {state.kind === 'project' ? (
            <ProjectChoice project={state.project} onChoose={() => setProjectOpen(true)} />
          ) : (
            <ClientChoice customer={state.customer} onChoose={() => setClientOpen(true)} onCreate={() => setNewClientOpen(true)} />
          )}
          <ContactPerson
            customer={customerFor(state)}
            contactId={state.draft.representativeId}
            contactName={state.draft.representativeName}
            readOnly={false}
            search={client.searchCompanyContacts}
            onSelect={chooseContact}
            onClear={clearContact}
          />
          {orderTypes && activeTypes.length === 0 ? (
            <Typography sx={{ fontSize: tokens.size.body }}>
              An order type must be configured before an order can be created.
              {user.permissions.includes(manageOrderTypesPermission) ? (
                <> <Link to="/settings/order-types">Order types</Link></>
              ) : null}
            </Typography>
          ) : (
            <LabeledSelect
              label="Order type"
              value={state.draft.orderTypeId}
              onChange={(orderTypeId) => {
                if (orderTypeId === state.draft.orderTypeId) {
                  return;
                }
                if (calculatorHasEntries(calculatorDraft.current)) {
                  setPendingType(orderTypeId);
                  return;
                }
                setState((current) => ({ ...current, draft: { ...current.draft, orderTypeId } }));
              }}
            >
              <option value="">Choose an order type</option>
              {activeTypes.map((type) => <option key={type.id} value={type.id}>{type.name}</option>)}
            </LabeledSelect>
          )}
          <LabeledSelect
            label="Work status"
            value={state.draft.workState}
            onChange={(workState) => setState((current) => ({ ...current, draft: { ...current.draft, workState } }))}
          >
            {activeStates.map(([id, label]) => <option key={id} value={id}>{label}</option>)}
          </LabeledSelect>
          <Box sx={{ display: 'flex', flexDirection: 'column', gap: 0.25 }}>
            <Box component="label" htmlFor="new-order-quantity" sx={{ fontSize: 12 }}>Quantity</Box>
            <Box
              component="input"
              id="new-order-quantity"
              inputMode="numeric"
              aria-label="Quantity"
              value={state.draft.quantity}
              onChange={(event) => setState((current) => ({ ...current, draft: { ...current.draft, quantity: event.target.value } }))}
              sx={{ ...fieldSx, width: 88 }}
            />
          </Box>
          <Box sx={{ display: 'flex', alignItems: 'center', gap: 0.5, marginLeft: 'auto' }}>
            <DeadlineField
              label="Deadline date"
              type="date"
              value={state.draft.deadlineDate}
              onChange={(value) => setState((current) => ({
                ...current,
                draft: {
                  ...current.draft,
                  deadlineDate: value,
                  deadlineTime: value ? (current.draft.deadlineTime || defaultTime) : '',
                },
              }))}
            />
            <DeadlineField
              label="Deadline time"
              type="time"
              value={state.draft.deadlineTime}
              onChange={(deadlineTime) => setState((current) => ({ ...current, draft: { ...current.draft, deadlineTime } }))}
            />
            <UrgentFlame
              pressed={state.draft.isUrgent}
              onPressedChange={(isUrgent) => setState((current) => ({ ...current, draft: { ...current.draft, isUrgent } }))}
            />
          </Box>
        </Box>
        {dirty ? (
          <Typography role="status" sx={{ mt: 0.75, fontSize: tokens.size.body }}>
            Create the order or cancel it before leaving. This draft is not saved yet.
          </Typography>
        ) : null}
        {loadError ? <Typography role="alert" sx={{ mt: 0.75, fontSize: tokens.size.body }}>{loadError}</Typography> : null}
        {saveError ? <Typography role="alert" sx={{ mt: 0.75, fontSize: tokens.size.body }}>{saveError}</Typography> : null}
        {notice ? <Typography role="status" sx={{ mt: 0.75, fontSize: tokens.size.body }}>{notice}</Typography> : null}
        {representativeNote(customerFor(state), state.draft) ? (
          <Typography role="status" sx={{ mt: 0.75, fontSize: tokens.size.body }}>{representativeNote(customerFor(state), state.draft)}</Typography>
        ) : null}
        {state.project?.workFinished ? (
          <Typography sx={{ mt: 0.75, fontSize: tokens.size.body }}>This project is finished. Creating the order returns it to production.</Typography>
        ) : null}
      </Box>
      <OrderColumns
        draft={state.draft}
        people={teamPeople(candidates, members)}
        assignees={checklistPeople(state.draft, candidates)}
        readOnly={false}
        canUpload={user.permissions.includes(uploadFilesPermission)}
        upload={client.uploadImage}
        onChange={(draft) => setState((current) => ({ ...current, draft }))}
        projectOrder={state.kind === 'project'}
        calculator={user.permissions.includes(useCalculatorPermission) && state.draft.orderTypeId ? (
          <OrderCalculator
            mode="new"
            orderTypeId={state.draft.orderTypeId}
            canChooseRates={user.permissions.includes(viewSupplierPricesPermission)}
            client={calculatorClient}
            onDraftChange={(draft) => {
              calculatorDraft.current = draft;
            }}
          />
        ) : undefined}
        activity={(
          <Box component="section" aria-label="Activity">
            <Typography component="h2" sx={{ fontSize: tokens.size.body, fontWeight: 700, m: 0, mb: 1 }}>Activity</Typography>
            <Typography sx={{ fontSize: tokens.size.body }}>Activity starts when the order is created.</Typography>
          </Box>
        )}
      />
      <Dialog open={clientOpen} onClose={() => setClientOpen(false)} fullWidth maxWidth="sm">
        <DialogTitle>Choose a client</DialogTitle>
        <DialogContent>
          <ClientSelect
            selected={state.customer ? { ...state.customer, isActive: true } : null}
            onSelect={selectClient}
            api={partners}
          />
          <Button sx={{ mt: 1 }} onClick={() => setNewClientOpen(true)}>New client</Button>
        </DialogContent>
        <DialogActions>
          <Button variant="outlined" onClick={() => setClientOpen(false)}>Close</Button>
        </DialogActions>
      </Dialog>
      <NewClientDialog open={newClientOpen} onClose={() => setNewClientOpen(false)} onSelect={selectClient} api={partners} />
      <ProjectDialog
        key={projectOpen ? 'open' : 'closed'}
        open={projectOpen}
        pageSize={projectPageSize}
        client={client}
        onClose={() => setProjectOpen(false)}
        onSelect={requestProject}
      />
      <Dialog open={replacement !== null} onClose={() => setReplacement(null)}>
        <DialogTitle>Replace client and team</DialogTitle>
        <DialogContent>
          <Typography sx={{ fontSize: tokens.size.body }}>
            {replacement?.kind === 'project'
              ? `Use ${replacement.project.title}? The client becomes ${replacement.project.customer.name}. The team is replaced with this project's active people. Title, images, checklist, folders, description, deadline, quantity, type, and status stay. A contact person stays too, and must be cleared or replaced when that person is not linked to the new client.`
              : 'Leave this project? The project client will be cleared. The team, contact person, and the other fields stay, and you will need to choose a client.'}
          </Typography>
        </DialogContent>
        <DialogActions>
          <Button variant="outlined" onClick={() => setReplacement(null)}>Keep current choices</Button>
          <Button variant="contained" onClick={confirmReplacement}>Replace</Button>
        </DialogActions>
      </Dialog>
      <Dialog open={cancelOpen} onClose={() => setCancelOpen(false)}>
        <DialogTitle>Cancel this new order</DialogTitle>
        <DialogContent>
          <Typography sx={{ fontSize: tokens.size.body }}>
            The draft will be discarded. A client you already created stays. Uploaded images that were not saved follow the usual temporary-file cleanup.
          </Typography>
        </DialogContent>
        <DialogActions>
          <Button variant="outlined" onClick={() => setCancelOpen(false)}>Keep editing</Button>
          <Button variant="contained" onClick={discardDraft}>Discard draft</Button>
        </DialogActions>
      </Dialog>
      <Dialog open={pendingType !== null} onClose={() => setPendingType(null)}>
        <DialogTitle>Change order type</DialogTitle>
        <DialogContent>
          <Typography sx={{ fontSize: tokens.size.body }}>
            Calculator entries that do not belong to the new order type will not be copied.
          </Typography>
        </DialogContent>
        <DialogActions>
          <Button variant="outlined" onClick={() => setPendingType(null)}>Keep current choices</Button>
          <Button
            variant="contained"
            onClick={() => {
              const next = pendingType;
              setPendingType(null);
              if (next) {
                setState((current) => ({ ...current, draft: { ...current.draft, orderTypeId: next } }));
              }
            }}
          >
            Change type
          </Button>
        </DialogActions>
      </Dialog>
      <Dialog open={guard.pendingTo !== null} onClose={guard.stay}>
        <DialogTitle>You have unsaved changes</DialogTitle>
        <DialogContent>
          <Typography sx={{ fontSize: tokens.size.body }}>
            Leave this new order? The draft stays in this browser until you create the order or cancel it.
          </Typography>
        </DialogContent>
        <DialogActions>
          <Button variant="outlined" onClick={guard.stay}>Stay</Button>
          <Button onClick={guard.leave}>Leave</Button>
        </DialogActions>
      </Dialog>
    </Box>
  );
}

function customerFor(current: NewOrderState) {
  return current.kind === 'project' ? current.project?.customer ?? null : current.customer;
}

function draftProblem(current: NewOrderState): string | null {
  if (current.kind === 'standalone' && !current.customer) {
    return 'Choose a client.';
  }
  if (current.kind === 'project' && !current.project) {
    return 'Choose a project.';
  }
  if (!current.draft.orderTypeId) {
    return 'Choose an order type.';
  }
  const quantity = Number(current.draft.quantity);
  if (!Number.isInteger(quantity) || quantity < 1 || quantity > 1_000_000) {
    return 'Enter a quantity from 1 to 1000000.';
  }
  if (current.draft.checklist.some((item) => item.text.trim().length === 0)) {
    return 'Enter the checklist item.';
  }
  const customer = customerFor(current);
  if (representativeBlocksSave(customer, current.draft)) {
    return representativeNote(customer, current.draft);
  }
  return null;
}

function clientChangedFrom(submitted: OrderCreate, latest: OrderCreate) {
  return latest.kind !== submitted.kind
    || latest.customerId !== submitted.customerId
    || latest.projectId !== submitted.projectId;
}

function buildBody(current: NewOrderState, currentClock: CreationClock): OrderCreate {
  return {
    kind: current.kind,
    projectId: current.kind === 'project' ? current.project!.id : null,
    customerKind: current.kind === 'standalone' ? current.customer!.kind ?? null : null,
    customerId: current.kind === 'standalone' ? current.customer!.id : null,
    ...orderContent(current.draft, currentClock.timeZone, currentClock.defaultDeadlineTime),
  };
}

function party(kind: string, id: string, name: string): NewOrderCustomer {
  return { kind: kind === 'contact' ? 'contact' : 'company', id, name };
}

function ClientChoice({ customer, onChoose, onCreate }: { customer: NewOrderCustomer | null; onChoose: () => void; onCreate: () => void }) {
  return (
    <Box sx={{ display: 'flex', alignItems: 'center', gap: 1, minWidth: 0 }}>
      <Typography sx={{ fontSize: tokens.size.body, overflowWrap: 'anywhere' }}>
        {customer ? `Client ${customer.name}` : 'No client selected'}
      </Typography>
      <Button variant="outlined" onClick={onChoose}>Choose client</Button>
      <Button variant="outlined" onClick={onCreate}>New client</Button>
    </Box>
  );
}

function ProjectChoice({ project, onChoose }: { project: EligibleProject | null; onChoose: () => void }) {
  return (
    <Box sx={{ display: 'flex', alignItems: 'center', gap: 1, minWidth: 0 }}>
      <Typography sx={{ fontSize: tokens.size.body, overflowWrap: 'anywhere' }}>
        {project ? `${project.referenceNumber} ${project.title}. Client ${project.customer.name}` : 'No project selected'}
      </Typography>
      <Button variant="outlined" onClick={onChoose}>{project ? 'Change project' : 'Choose project'}</Button>
    </Box>
  );
}

function ProjectDialog({
  open,
  pageSize,
  client,
  onClose,
  onSelect,
}: {
  open: boolean;
  pageSize: number;
  client: NewOrderClient;
  onClose: () => void;
  onSelect: (project: EligibleProject) => void;
}) {
  const [search, setSearch] = useState('');
  const [page, setPage] = useState(1);
  const [items, setItems] = useState<EligibleProject[]>([]);
  const [total, setTotal] = useState(0);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    if (!open) {
      return undefined;
    }
    let cancelled = false;
    void client.searchProjects(search, page, pageSize).then(
      (result) => {
        if (cancelled) {
          return;
        }
        setItems(result.items);
        setTotal(result.total);
        setError(null);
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
  }, [client, open, page, pageSize, search]);

  const lastPage = Math.max(1, Math.ceil(total / pageSize));
  return (
    <Dialog open={open} onClose={onClose} fullWidth maxWidth="sm">
      <DialogTitle>Choose a project</DialogTitle>
      <DialogContent>
        <Box
          component="input"
          aria-label="Find a project"
          value={search}
          onChange={(event) => {
            setSearch(event.target.value);
            setPage(1);
          }}
          sx={{ ...fieldSx, width: '100%', mb: 1 }}
        />
        {error ? <Typography role="alert" sx={{ fontSize: tokens.size.body }}>{error}</Typography> : null}
        <Box component="ul" aria-label="Open projects" sx={{ listStyle: 'none', m: 0, p: 0, display: 'grid', gap: 0.75 }}>
          {items.map((project) => (
            <li key={project.id}>
              <Button variant="outlined" onClick={() => onSelect(project)}>
                {`${project.referenceNumber} ${project.title}`}
              </Button>
              <Typography sx={{ fontSize: 12, color: 'text.secondary' }}>
                {`${project.customer.name}${project.workFinished ? ' · Finished' : ''}`}
              </Typography>
            </li>
          ))}
        </Box>
        {items.length === 0 && !error ? (
          <Typography sx={{ fontSize: tokens.size.body }}>No open project matches that search.</Typography>
        ) : null}
        <Box sx={{ display: 'flex', gap: 1, mt: 1 }}>
          <Button variant="text" disabled={page <= 1} onClick={() => setPage((current) => current - 1)}>Previous page</Button>
          <Button variant="text" disabled={page >= lastPage} onClick={() => setPage((current) => current + 1)}>Next page</Button>
        </Box>
      </DialogContent>
      <DialogActions>
        <Button variant="outlined" onClick={onClose}>Close</Button>
      </DialogActions>
    </Dialog>
  );
}

function LabeledSelect({ label, value, onChange, children }: { label: string; value: string; onChange: (value: string) => void; children: ReactNode }) {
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
