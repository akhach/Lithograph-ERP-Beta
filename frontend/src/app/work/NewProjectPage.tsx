import { useEffect, useRef, useState } from 'react';
import { Link, useNavigate } from 'react-router';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Dialog from '@mui/material/Dialog';
import DialogActions from '@mui/material/DialogActions';
import DialogContent from '@mui/material/DialogContent';
import DialogTitle from '@mui/material/DialogTitle';
import Typography from '@mui/material/Typography';
import { failureMessage, type CurrentUser } from '../api/client';
import { UrgentFlame } from '../../shared/urgency/UrgentFlame';
import { tokens } from '../../theme/tokens';
import { ClientSelect } from '../partners/ClientSelect';
import { NewClientDialog } from '../partners/NewClientDialog';
import type { QuickClientApi } from '../partners/partnersClient';
import { ContactPerson } from './ContactPerson';
import { DeadlineField, ProjectColumns } from './ProjectColumns';
import { projectFieldSx } from './projectFieldSx';
import {
  classifyCreateFailure,
  projectLookupFailure,
  recoveredProjectEditMessage,
  reusedForbiddenProjectMessage,
  reusedResolvedProjectMessage,
  reusedUncheckedProjectMessage,
  reusedUnresolvedProjectMessage,
  uncertainProjectMessage,
  writeProjectNotice,
} from './projectCreateRecovery';
import { blankProjectDraft, projectContent, sameProjectDraft, writeProjectHold } from './projectDraft';
import { teamPeople } from './orderPeople';
import { useLeaveGuard } from './useLeaveGuard';
import {
  createWorkPermission,
  uploadFilesPermission,
  workClient,
  type AssignmentCandidate,
  type CreationClock,
  type ProjectClient,
  type ProjectWriteBody,
} from './workClient';
import type { NewOrderCustomer } from './newOrderState';

const storageKey = 'project-create-draft';

type CreateState = {
  customer: NewOrderCustomer | null;
  draft: ReturnType<typeof blankProjectDraft>;
};

type NewProjectPageProps = {
  user: CurrentUser;
  client?: ProjectClient;
  partners?: QuickClientApi;
};

function readCreate(): CreateState {
  try {
    const parsed = JSON.parse(sessionStorage.getItem(storageKey) ?? '') as CreateState;
    if (parsed?.draft && typeof parsed.draft === 'object') {
      return {
        customer: parsed.customer ?? null,
        draft: { ...blankProjectDraft(), ...parsed.draft, checklist: [], quantity: '1', orderTypeId: '', workState: 'open' },
      };
    }
  } catch {
    // A damaged draft starts blank.
  }
  return { customer: null, draft: blankProjectDraft() };
}

function clearCreate() {
  sessionStorage.removeItem(storageKey);
}

export function NewProjectPage({ user, client = workClient, partners }: NewProjectPageProps) {
  const navigate = useNavigate();
  const canCreate = user.permissions.includes(createWorkPermission);
  const idempotencyKey = useRef(crypto.randomUUID());
  const savingRef = useRef(false);
  const pendingRef = useRef<ProjectWriteBody | null>(null);
  const [state, setState] = useState<CreateState>(readCreate);
  const [clock, setClock] = useState<CreationClock | null>(null);
  const [candidates, setCandidates] = useState<AssignmentCandidate[]>([]);
  const [busy, setBusy] = useState(false);
  const [awaitingRetry, setAwaitingRetry] = useState(false);
  const [resolution, setResolution] = useState<'open' | 'check' | 'blocked'>('open');
  const [saveError, setSaveError] = useState<string | null>(null);
  const [clientOpen, setClientOpen] = useState(false);
  const [newClientOpen, setNewClientOpen] = useState(false);
  const [cancelOpen, setCancelOpen] = useState(false);
  const stateRef = useRef(state);
  const clockRef = useRef(clock);
  const resolutionRef = useRef(resolution);
  const dirty = Boolean(state.customer) || !sameProjectDraft(state.draft, blankProjectDraft());
  const guard = useLeaveGuard(dirty && resolution !== 'blocked');

  useEffect(() => {
    stateRef.current = state;
    clockRef.current = clock;
    resolutionRef.current = resolution;
  });

  useEffect(() => {
    if (dirty) {
      sessionStorage.setItem(storageKey, JSON.stringify(state));
    }
  }, [dirty, state]);

  useEffect(() => {
    if (!canCreate) {
      return undefined;
    }
    let ignore = false;
    void client.readClock().then(
      (loaded) => {
        if (!ignore) {
          setClock(loaded);
        }
      },
      (error: unknown) => {
        if (!ignore) {
          setSaveError(failureMessage(error));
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
  }, [canCreate, client]);

  function selectClient(party: { kind: string; id: string; name: string }, representative?: { id: string; name: string } | null) {
    setState((current) => ({
      customer: { kind: party.kind === 'contact' ? 'contact' : 'company', id: party.id, name: party.name },
      draft: representative
        ? {
            ...current.draft,
            representativeId: representative.id,
            representativeName: representative.name,
            representativeCompanyId: party.id,
            representativeHistorical: false,
            representativeActive: true,
          }
        : current.draft,
    }));
    setClientOpen(false);
    setNewClientOpen(false);
  }

  function changeDate(value: string) {
    if (!value) {
      setState((current) => ({ ...current, draft: { ...current.draft, deadlineDate: '', deadlineTime: '' } }));
      return;
    }
    setState((current) => ({
      ...current,
      draft: {
        ...current.draft,
        deadlineDate: value,
        deadlineTime: current.draft.deadlineTime || (clock?.defaultDeadlineTime.slice(0, 5) ?? ''),
      },
    }));
  }

  function buildBody(current: CreateState, currentClock: CreationClock): ProjectWriteBody {
    return {
      ...projectContent(current.draft, currentClock.timeZone, currentClock.defaultDeadlineTime),
      customerKind: current.customer?.kind,
      customerId: current.customer?.id,
    };
  }

  function openSaved(projectId: string, version: number, referenceNumber: string, submitted: ProjectWriteBody) {
    const currentClock = clockRef.current;
    const current = stateRef.current;
    if (currentClock && current.customer) {
      const latest = buildBody(current, currentClock);
      if (JSON.stringify(latest) !== JSON.stringify(submitted)) {
        writeProjectHold(projectId, version, current.draft);
        writeProjectNotice(projectId, recoveredProjectEditMessage);
      }
    }
    pendingRef.current = null;
    clearCreate();
    navigate(`/projects/${projectId}`, { state: { referenceNumber } });
  }

  async function lookupCommitted() {
    setAwaitingRetry(false);
    try {
      const match = await client.resolveProjectCreation(idempotencyKey.current);
      const current = stateRef.current;
      writeProjectHold(match.id, match.version, current.draft);
      writeProjectNotice(match.id, reusedResolvedProjectMessage(match.referenceNumber));
      pendingRef.current = null;
      clearCreate();
      navigate(`/projects/${match.id}`);
    } catch (error) {
      const kind = projectLookupFailure(error);
      if (kind === 'unchecked') {
        setResolution('check');
        setSaveError(reusedUncheckedProjectMessage);
        return;
      }
      setResolution('blocked');
      setSaveError(kind === 'forbidden' ? reusedForbiddenProjectMessage : reusedUnresolvedProjectMessage);
    }
  }

  async function send(body: ProjectWriteBody) {
    try {
      return { kind: 'saved' as const, project: await client.createProject(body, idempotencyKey.current) };
    } catch (error) {
      const kind = classifyCreateFailure(error);
      return {
        kind,
        message: kind === 'uncertain' ? uncertainProjectMessage : failureMessage(error),
      };
    }
  }

  async function create() {
    if (savingRef.current || !clockRef.current || resolutionRef.current === 'blocked') {
      return;
    }
    if (resolutionRef.current === 'check') {
      savingRef.current = true;
      setBusy(true);
      try {
        await lookupCommitted();
      } finally {
        savingRef.current = false;
        setBusy(false);
      }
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
          openSaved(replay.project.id, replay.project.version, replay.project.referenceNumber, pending);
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
      if (!current.customer) {
        setSaveError('Choose a client.');
        return;
      }
      const desired = buildBody(current, clockRef.current);
      const result = await send(desired);
      if (result.kind === 'saved') {
        openSaved(result.project.id, result.project.version, result.project.referenceNumber, desired);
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

  function discard() {
    clearCreate();
    setCancelOpen(false);
    navigate('/projects');
  }

  if (!canCreate) {
    return <Typography sx={{ p: 2 }}>You do not have permission to create projects.</Typography>;
  }

  const draft = state.draft;
  const defaultTime = clock?.defaultDeadlineTime.slice(0, 5) ?? '';

  return (
    <Box sx={{ height: 'calc(100vh - 52px)', minWidth: 0, display: 'flex', flexDirection: 'column', overflow: 'hidden' }}>
      <Box component="header" data-header="project" sx={{ flex: '0 0 auto', px: 1, py: 0.75, borderBottom: 1, borderColor: 'divider', bgcolor: 'background.paper', minWidth: 0 }}>
        <Box sx={{ display: 'flex', flexWrap: 'wrap', gap: 1, alignItems: 'center', minWidth: 0 }}>
          <Button component={Link} to="/projects">Projects</Button>
          <Typography component="h1" sx={{ fontSize: 20, fontWeight: 700, m: 0, overflowWrap: 'anywhere' }}>
            {state.customer?.name ?? 'New project'}
          </Typography>
          <Button variant="outlined" onClick={() => setClientOpen(true)}>{state.customer ? 'Change client' : 'Choose a client'}</Button>
          <Button variant="outlined" onClick={() => setNewClientOpen(true)}>New client</Button>
          <Box
            component="input"
            aria-label="Project title"
            value={draft.title}
            onChange={(event) => setState((current) => ({ ...current, draft: { ...current.draft, title: event.target.value } }))}
            sx={{ ...projectFieldSx, flex: '1 1 180px', fontSize: 16 }}
          />
          <Box sx={{ flex: '1 1 8px' }} />
          <Button variant="contained" disabled={busy || !clock || resolution === 'blocked'} aria-busy={busy} onClick={() => void create()}>
            {busy ? 'Creating project…' : resolution === 'check' ? 'Check the saved project' : awaitingRetry ? 'Retry the original save' : 'Create project'}
          </Button>
          <Button variant="outlined" disabled={busy} onClick={() => (dirty ? setCancelOpen(true) : discard())}>Cancel</Button>
        </Box>
        <Box sx={{ display: 'flex', flexWrap: 'wrap', gap: 1, alignItems: 'center', mt: 0.75, minWidth: 0 }}>
          <ContactPerson
            customer={state.customer}
            contactId={draft.representativeId}
            contactName={draft.representativeName}
            readOnly={false}
            search={client.searchCompanyContacts}
            onSelect={(contact) => setState((current) => ({
              ...current,
              draft: {
                ...current.draft,
                representativeId: contact.id,
                representativeName: contact.name,
                representativeCompanyId: current.customer?.id ?? '',
                representativeHistorical: false,
                representativeActive: true,
              },
            }))}
            onClear={() => setState((current) => ({
              ...current,
              draft: { ...current.draft, representativeId: '', representativeName: '', representativeCompanyId: '', representativeHistorical: false, representativeActive: true },
            }))}
          />
          <Box sx={{ display: 'flex', alignItems: 'center', gap: 0.5, marginLeft: 'auto' }}>
            <DeadlineField label="Deadline date" type="date" value={draft.deadlineDate} onChange={changeDate} />
            <DeadlineField label="Deadline time" type="time" value={draft.deadlineTime || defaultTime} onChange={(value) => setState((current) => ({ ...current, draft: { ...current.draft, deadlineTime: value } }))} />
            <UrgentFlame pressed={draft.isUrgent} onPressedChange={(pressed) => setState((current) => ({ ...current, draft: { ...current.draft, isUrgent: pressed } }))} />
          </Box>
        </Box>
        {saveError ? <Typography role="alert" sx={{ mt: 0.75, fontSize: tokens.size.body }}>{saveError}</Typography> : null}
      </Box>
      <ProjectColumns
        draft={draft}
        people={teamPeople(candidates, [])}
        readOnly={false}
        canUpload={user.permissions.includes(uploadFilesPermission)}
        upload={client.uploadImage}
        onChange={(next) => setState((current) => ({ ...current, draft: next }))}
        orders={(
          <Typography sx={{ fontSize: tokens.size.body }}>
            Orders are added after the project is created.
          </Typography>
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
      <Dialog open={cancelOpen} onClose={() => setCancelOpen(false)}>
        <DialogTitle>Cancel this new project</DialogTitle>
        <DialogContent>
          <Typography sx={{ fontSize: tokens.size.body }}>
            The draft will be discarded. A client you already created stays. Uploaded images that were not saved stay temporary until the usual cleanup.
          </Typography>
        </DialogContent>
        <DialogActions>
          <Button variant="outlined" onClick={() => setCancelOpen(false)}>Keep editing</Button>
          <Button variant="contained" onClick={discard}>Discard draft</Button>
        </DialogActions>
      </Dialog>
      <Dialog open={guard.pendingTo !== null} onClose={guard.stay}>
        <DialogTitle>You have unsaved changes</DialogTitle>
        <DialogContent>
          <Typography sx={{ fontSize: tokens.size.body }}>
            Leave this new project? The draft stays in this browser until you create the project or cancel it.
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
