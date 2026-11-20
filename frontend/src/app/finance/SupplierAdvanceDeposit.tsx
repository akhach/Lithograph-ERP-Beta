import { useEffect, useImperativeHandle, useRef, useState, type Ref } from 'react';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Dialog from '@mui/material/Dialog';
import DialogActions from '@mui/material/DialogActions';
import DialogContent from '@mui/material/DialogContent';
import DialogTitle from '@mui/material/DialogTitle';
import Typography from '@mui/material/Typography';
import { ApiRequestError, failureMessage } from '../api/client';
import { formatStoredDecimal } from '../../shared/money/formatStoredDecimal';
import { DetailsActionPanel } from '../../shared/panel/DetailsActionPanel';
import { tokens } from '../../theme/tokens';
import { isWholeAmd } from '../purchasing/decimalText';
import { supplierPaymentCorrectionDeclaration } from '../purchasing/supplierPaymentCorrectionRecovery';
import { useLeaveGuard } from '../work/useLeaveGuard';
import type { Account } from './accountClient';
import {
  type SupplierAdvanceClient,
  type SupplierAdvanceDetail,
  type SupplierAdvanceListItem,
  type SupplierAdvanceSupplier,
} from './supplierAdvanceClient';
import {
  checkSupplierAdvanceCorrectionLabel,
  checkSupplierDepositLabel,
  classifySupplierAdvanceFailure,
  postSupplierAdvanceCorrectionLabel,
  recordSupplierDepositLabel,
  refreshSupplierDepositLabel,
  reusedSupplierAdvanceCorrectionMessage,
  reusedSupplierDepositMessage,
  supplierAdvanceCorrectionLockedMessage,
  supplierAdvanceCorrectionMeaning,
  supplierAdvanceCorrectionNotSavedMessage,
  supplierAdvanceCorrectionRefreshMessage,
  supplierDepositLockedMessage,
  supplierDepositMeaning,
  supplierDepositNotRecordedMessage,
  supplierDepositRefreshMessage,
  uncertainSupplierAdvanceCorrectionMessage,
  uncertainSupplierDepositMessage,
} from './supplierAdvanceRecovery';

export type DepositClose = { requestClose: () => void };

type HeldDeposit = {
  key: string;
  supplierId: string;
  accountId: string;
  amount: string;
  businessOn: string;
  recorded: boolean;
  recordedId: string | null;
};

type Action = 'void' | 'replace';

export function SupplierDepositList({
  client,
  version,
  onOpen,
}: {
  client: SupplierAdvanceClient;
  version: number;
  onOpen: (advanceId: string) => void;
}) {
  const [search, setSearch] = useState('');
  const [page, setPage] = useState(1);
  const [items, setItems] = useState<SupplierAdvanceListItem[]>([]);
  const [total, setTotal] = useState(0);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    let cancelled = false;
    void client.list({ search, page, availableOnly: false }).then(
      (result) => {
        if (!cancelled) {
          setItems(result.items);
          setTotal(result.total);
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
  }, [client, page, search, version]);

  return (
    <Box sx={{ display: 'flex', flexDirection: 'column', gap: 1 }}>
      <Typography sx={{ fontSize: tokens.size.body, fontWeight: 700 }}>Supplier deposits</Typography>
      <Typography sx={{ fontSize: tokens.size.body }}>
        A deposit stays in this list after the supplier becomes inactive or is no longer a supplier. A new deposit is blocked for that supplier.
      </Typography>
      <Box sx={{ display: 'flex', gap: 1, flexWrap: 'wrap' }}>
        <Box
          component="input"
          aria-label="Search supplier deposits"
          value={search}
          onChange={(event) => {
            setSearch(event.target.value);
            setPage(1);
          }}
          sx={fieldSx}
        />
      </Box>
      {error ? <Typography role="alert" sx={{ fontSize: tokens.size.body }}>{error}</Typography> : null}
      {items.length === 0 && !error ? <Typography sx={{ fontSize: tokens.size.body }}>No supplier deposits yet.</Typography> : null}
      {items.map((item) => (
        <Box key={item.id} sx={{ display: 'flex', gap: 1, alignItems: 'center', flexWrap: 'wrap' }}>
          <Typography sx={{ fontSize: tokens.size.body }}>
            {`${item.supplierActive ? item.supplierName : `${item.supplierName} (inactive)`} · ${item.businessOn} · ${money(item.amount)} · available ${money(item.available)} · still applied ${money(item.applied)}${item.accountName ? ` · ${item.accountName}` : ''}`}
          </Typography>
          <Button size="small" variant="outlined" onClick={() => onOpen(item.id)}>Open deposit</Button>
        </Box>
      ))}
      {total > 50 ? (
        <Box sx={{ display: 'flex', gap: 1 }}>
          <Button size="small" variant="outlined" disabled={page <= 1} onClick={() => setPage((current) => current - 1)}>Previous deposits</Button>
          <Button size="small" variant="outlined" disabled={page * 50 >= total} onClick={() => setPage((current) => current + 1)}>Next deposits</Button>
        </Box>
      ) : null}
    </Box>
  );
}

export function SupplierDepositForm({
  client,
  accounts,
  closeRef,
  onClose,
  onStay,
  onRecorded,
}: {
  client: SupplierAdvanceClient;
  accounts: Account[];
  closeRef?: Ref<DepositClose | null>;
  onClose: () => void;
  onStay: () => void;
  onRecorded: (detail: SupplierAdvanceDetail) => void;
}) {
  const [search, setSearch] = useState('');
  const [suppliers, setSuppliers] = useState<SupplierAdvanceSupplier[]>([]);
  const [supplierPage, setSupplierPage] = useState(1);
  const [supplierTotal, setSupplierTotal] = useState(0);
  const [supplierId, setSupplierId] = useState('');
  const [accountId, setAccountId] = useState('');
  const [amount, setAmount] = useState('');
  const [businessOn, setBusinessOn] = useState('');
  const [held, setHeld] = useState<HeldDeposit | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [submitting, setSubmitting] = useState(false);
  const [cancelAsked, setCancelAsked] = useState(false);
  const inflight = useRef(false);
  const funding = accounts.filter((account) => account.currency === 'AMD');
  const dirty = supplierId !== '' || accountId !== '' || amount.trim() !== '' || businessOn !== '' || search.trim() !== '';
  const guard = useLeaveGuard(dirty || held !== null);
  const blocked = held !== null;

  useImperativeHandle(closeRef, () => ({
    requestClose() {
      if (blocked || dirty) {
        setCancelAsked(true);
        return;
      }
      onClose();
    },
  }), [blocked, dirty, onClose]);

  async function loadSuppliers(page: number, term = search) {
    const result = await client.listSuppliers(term, page);
    setSuppliers(result.items);
    setSupplierTotal(result.total);
    setSupplierPage(result.page);
  }

  async function accept(body: HeldDeposit, advanceId: string) {
    try {
      const detail = await client.read(advanceId);
      setHeld(null);
      onRecorded(detail);
    } catch {
      setHeld({ ...body, recorded: true, recordedId: advanceId });
      setError(supplierDepositRefreshMessage);
    }
  }

  async function submit() {
    if (inflight.current) {
      return;
    }
    if (held?.recorded) {
      return;
    }
    const body: HeldDeposit = held ?? {
      key: crypto.randomUUID(),
      supplierId,
      accountId,
      amount: amount.trim(),
      businessOn,
      recorded: false,
      recordedId: null,
    };
    if (!body.supplierId || !body.accountId || !isWholeAmd(body.amount, false) || !/^\d{4}-\d{2}-\d{2}$/.test(body.businessOn)) {
      setError('Choose the supplier and funding account, then enter a whole AMD amount and the business date.');
      return;
    }
    inflight.current = true;
    setSubmitting(true);
    setError(null);
    setHeld(body);
    try {
      const created = await client.record({
        supplierId: body.supplierId,
        accountId: body.accountId,
        amount: body.amount,
        businessOn: body.businessOn,
      }, body.key);
      await accept(body, created.id);
    } catch (caught) {
      const kind = classifySupplierAdvanceFailure(caught);
      if (kind === 'rejected') {
        setHeld(null);
        setError(firstError(caught));
        return;
      }
      setHeld({ ...body, recorded: false, recordedId: null });
      setError(kind === 'reused'
        ? reusedSupplierDepositMessage
        : kind === 'recoverable' && caught instanceof ApiRequestError && caught.status === 404
          ? supplierDepositNotRecordedMessage
          : uncertainSupplierDepositMessage);
    } finally {
      inflight.current = false;
      setSubmitting(false);
    }
  }

  async function check() {
    if (inflight.current || !held || held.recorded) {
      return;
    }
    inflight.current = true;
    setSubmitting(true);
    setError(null);
    try {
      const created = await client.resolve(held.key);
      await accept(held, created.id);
    } catch (caught) {
      setHeld({ ...held, recorded: false, recordedId: null });
      setError(caught instanceof ApiRequestError && caught.status === 404
        ? supplierDepositNotRecordedMessage
        : uncertainSupplierDepositMessage);
    } finally {
      inflight.current = false;
      setSubmitting(false);
    }
  }

  async function refresh() {
    if (inflight.current || !held?.recorded || !held.recordedId) {
      return;
    }
    inflight.current = true;
    setSubmitting(true);
    try {
      await accept(held, held.recordedId);
    } finally {
      inflight.current = false;
      setSubmitting(false);
    }
  }

  function stay() {
    setCancelAsked(false);
    guard.stay();
    onStay();
  }

  function leave() {
    setCancelAsked(false);
    if (guard.pendingTo) {
      guard.leave();
      return;
    }
    onClose();
  }

  const chosenSupplier = held?.supplierId ?? supplierId;
  const chosenAccount = held?.accountId ?? accountId;

  return (
    <DetailsActionPanel
      title="Record supplier deposit"
      actions={<Button variant="outlined" onClick={() => { if (blocked || dirty) { setCancelAsked(true); } else { onClose(); } }}>Cancel</Button>}
    >
      <Box sx={{ display: 'flex', flexDirection: 'column', gap: 1 }}>
        <Typography sx={{ fontSize: tokens.size.body }}>{supplierDepositMeaning}</Typography>
        <Box sx={{ display: 'flex', gap: 1, flexWrap: 'wrap', alignItems: 'end' }}>
          <Box component="label" sx={{ display: 'flex', flexDirection: 'column', gap: 0.5, fontSize: tokens.size.body, flex: '1 1 160px' }}>
            Find a supplier
            <Box component="input" aria-label="Find a supplier" value={search} disabled={blocked} onChange={(event) => setSearch(event.target.value)} sx={fieldSx} />
          </Box>
          <Button variant="outlined" disabled={blocked} onClick={() => void loadSuppliers(1).catch((caught: unknown) => setError(failureMessage(caught)))}>Search</Button>
        </Box>
        <Box component="label" sx={{ display: 'flex', flexDirection: 'column', gap: 0.5, fontSize: tokens.size.body }}>
          Supplier
          <Box component="select" aria-label="Supplier" value={chosenSupplier} disabled={blocked} onChange={(event) => setSupplierId(event.target.value)} sx={fieldSx}>
            <option value="">Choose a supplier</option>
            {suppliers.map((supplier) => <option key={supplier.id} value={supplier.id}>{supplier.name}</option>)}
          </Box>
        </Box>
        {supplierTotal > 50 ? (
          <Box sx={{ display: 'flex', gap: 1 }}>
            <Button size="small" variant="outlined" disabled={blocked || supplierPage <= 1} onClick={() => void loadSuppliers(supplierPage - 1)}>Previous suppliers</Button>
            <Button size="small" variant="outlined" disabled={blocked || supplierPage * 50 >= supplierTotal} onClick={() => void loadSuppliers(supplierPage + 1)}>Next suppliers</Button>
          </Box>
        ) : null}
        <Box component="label" sx={{ display: 'flex', flexDirection: 'column', gap: 0.5, fontSize: tokens.size.body }}>
          Funding account
          <Box component="select" aria-label="Funding account" value={chosenAccount} disabled={blocked || funding.length === 0} onChange={(event) => setAccountId(event.target.value)} sx={fieldSx}>
            <option value="">Choose an account</option>
            {funding.map((account) => <option key={account.id} value={account.id}>{`${account.name} (${account.kind})`}</option>)}
          </Box>
        </Box>
        <Box component="label" sx={{ display: 'flex', flexDirection: 'column', gap: 0.5, fontSize: tokens.size.body }}>
          Amount
          <Box component="input" aria-label="Deposit amount" inputMode="numeric" value={held?.amount ?? amount} disabled={blocked} onChange={(event) => setAmount(event.target.value)} sx={fieldSx} />
        </Box>
        <Box component="label" sx={{ display: 'flex', flexDirection: 'column', gap: 0.5, fontSize: tokens.size.body }}>
          Business date
          <Box component="input" aria-label="Business date" type="date" value={held?.businessOn ?? businessOn} disabled={blocked} onChange={(event) => setBusinessOn(event.target.value)} sx={fieldSx} />
        </Box>
        <Typography sx={{ fontSize: tokens.size.body }}>Enter the business date. It is not filled in for you.</Typography>
        {error ? <Typography role="alert" sx={{ fontSize: tokens.size.body }}>{error}</Typography> : null}
        <Box sx={{ display: 'flex', gap: 1, flexWrap: 'wrap' }}>
          <Button variant="contained" disabled={submitting || held !== null} onClick={() => void submit()}>{recordSupplierDepositLabel}</Button>
          {held && !held.recorded ? <Button variant="outlined" disabled={submitting} onClick={() => void check()}>{checkSupplierDepositLabel}</Button> : null}
          {held?.recorded ? <Button variant="outlined" disabled={submitting} onClick={() => void refresh()}>{refreshSupplierDepositLabel}</Button> : null}
        </Box>
      </Box>
      <Dialog open={blocked && (cancelAsked || guard.pendingTo !== null)} onClose={stay} transitionDuration={0}>
        <DialogTitle>Stay with this supplier deposit</DialogTitle>
        <DialogContent>
          <Typography sx={{ fontSize: tokens.size.body }}>{held?.recorded ? supplierDepositRefreshMessage : supplierDepositLockedMessage}</Typography>
        </DialogContent>
        <DialogActions>
          <Button variant="outlined" onClick={stay}>Stay</Button>
        </DialogActions>
      </Dialog>
      <Dialog open={!blocked && (cancelAsked || guard.pendingTo !== null)} onClose={stay} transitionDuration={0}>
        <DialogTitle>You have unsaved changes</DialogTitle>
        <DialogContent>
          <Typography sx={{ fontSize: tokens.size.body }}>Leave this draft? Unsaved edits will be discarded.</Typography>
        </DialogContent>
        <DialogActions>
          <Button variant="outlined" onClick={stay}>Stay</Button>
          <Button onClick={leave}>Leave</Button>
        </DialogActions>
      </Dialog>
    </DetailsActionPanel>
  );
}

export function SupplierDepositDetail({
  client,
  advanceId,
  accounts,
  canCorrect,
  closeRef,
  onClose,
  onStay,
  onChanged,
}: {
  client: SupplierAdvanceClient;
  advanceId: string;
  accounts: Account[];
  canCorrect: boolean;
  closeRef?: Ref<DepositClose | null>;
  onClose: () => void;
  onStay: () => void;
  onChanged: () => void;
}) {
  const [detail, setDetail] = useState<SupplierAdvanceDetail | null>(null);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [reload, setReload] = useState(0);
  const [dirty, setDirty] = useState(false);
  const [hold, setHold] = useState<string | null>(null);
  const [cancelAsked, setCancelAsked] = useState(false);
  const guard = useLeaveGuard(dirty || hold !== null);

  useEffect(() => {
    let cancelled = false;
    void client.read(advanceId).then(
      (result) => {
        if (!cancelled) {
          setDetail(result);
          setLoadError(null);
        }
      },
      (caught: unknown) => {
        if (!cancelled) {
          setLoadError(failureMessage(caught));
        }
      },
    );
    return () => {
      cancelled = true;
    };
  }, [advanceId, client, reload]);

  useImperativeHandle(closeRef, () => ({
    requestClose() {
      if (dirty || hold) {
        setCancelAsked(true);
        return;
      }
      onClose();
    },
  }), [dirty, hold, onClose]);

  function stay() {
    setCancelAsked(false);
    guard.stay();
    onStay();
  }

  function leave() {
    setCancelAsked(false);
    if (guard.pendingTo) {
      guard.leave();
      return;
    }
    onClose();
  }

  return (
    <DetailsActionPanel
      title="Supplier deposit"
      actions={<Button variant="outlined" onClick={() => { if (dirty || hold) { setCancelAsked(true); } else { onClose(); } }}>Close</Button>}
    >
      {loadError ? <Typography role="alert" sx={{ fontSize: tokens.size.body }}>{loadError}</Typography> : null}
      {!detail && !loadError ? <Typography sx={{ fontSize: tokens.size.body }}>Loading the supplier deposit</Typography> : null}
      {detail ? (
        <Box sx={{ display: 'flex', flexDirection: 'column', gap: 1 }}>
          <Typography sx={{ fontSize: tokens.size.body }}>{`Supplier: ${detail.supplierActive ? detail.supplierName : `${detail.supplierName} (inactive)`}`}</Typography>
          <Typography sx={{ fontSize: tokens.size.body }}>{`Business date: ${detail.businessOn}`}</Typography>
          <Typography sx={{ fontSize: tokens.size.body }}>{`Deposit amount: ${money(detail.amount)}`}</Typography>
          <Typography sx={{ fontSize: tokens.size.body }}>{`Advance available: ${money(detail.available)}`}</Typography>
          <Typography sx={{ fontSize: tokens.size.body }}>{`Amount still applied: ${money(detail.applied)}`}</Typography>
          {detail.accountName ? <Typography sx={{ fontSize: tokens.size.body }}>{`Funding account: ${detail.accountName}`}</Typography> : null}
          {!detail.supplierActive ? (
            <Typography sx={{ fontSize: tokens.size.body }}>
              This supplier is inactive or is no longer a supplier. The recorded deposit stays here. A new deposit or application is blocked.
            </Typography>
          ) : null}
          {detail.voided ? <Typography sx={{ fontSize: tokens.size.body }}>This deposit is void. It stays in the history.</Typography> : null}
          <Typography sx={{ fontSize: tokens.size.body, fontWeight: 700 }}>Applications</Typography>
          {detail.applications.length === 0 ? <Typography sx={{ fontSize: tokens.size.body }}>No application is recorded.</Typography> : null}
          {detail.applications.map((application) => (
            <Typography key={application.id} sx={{ fontSize: tokens.size.body }}>
              {`${application.purchasedOn} · advance application · ${money(application.amount)} · released ${money(application.released)} · still releasable ${money(application.releasable)}`}
            </Typography>
          ))}
          {detail.corrections.length > 0 ? <Typography sx={{ fontSize: tokens.size.body, fontWeight: 700 }}>Corrections</Typography> : null}
          {detail.corrections.map((correction) => (
            <Typography key={correction.id} sx={{ fontSize: tokens.size.body }}>
              {correction.action === 'void'
                ? `Voided. ${correction.reason}`
                : `Replaced with ${correction.businessOn} · ${money(correction.amount ?? '0')}${correction.accountName ? ` · ${correction.accountName}` : ''}. ${correction.reason}`}
            </Typography>
          ))}
          {canCorrect && !detail.voided ? (
            <SupplierDepositCorrection
              client={client}
              detail={detail}
              accounts={accounts}
              onDirtyChange={setDirty}
              onHoldChange={setHold}
              onCorrected={() => {
                setReload((value) => value + 1);
                onChanged();
              }}
            />
          ) : null}
        </Box>
      ) : null}
      <Dialog open={hold !== null && (cancelAsked || guard.pendingTo !== null)} onClose={stay} transitionDuration={0}>
        <DialogTitle>Stay with this supplier deposit</DialogTitle>
        <DialogContent>
          <Typography sx={{ fontSize: tokens.size.body }}>{hold}</Typography>
        </DialogContent>
        <DialogActions>
          <Button variant="outlined" onClick={stay}>Stay</Button>
        </DialogActions>
      </Dialog>
      <Dialog open={hold === null && (cancelAsked || guard.pendingTo !== null)} onClose={stay} transitionDuration={0}>
        <DialogTitle>You have unsaved changes</DialogTitle>
        <DialogContent>
          <Typography sx={{ fontSize: tokens.size.body }}>Leave this draft? Unsaved edits will be discarded.</Typography>
        </DialogContent>
        <DialogActions>
          <Button variant="outlined" onClick={stay}>Stay</Button>
          <Button onClick={leave}>Leave</Button>
        </DialogActions>
      </Dialog>
    </DetailsActionPanel>
  );
}

function SupplierDepositCorrection({
  client,
  detail,
  accounts,
  onDirtyChange,
  onHoldChange,
  onCorrected,
}: {
  client: SupplierAdvanceClient;
  detail: SupplierAdvanceDetail;
  accounts: Account[];
  onDirtyChange: (dirty: boolean) => void;
  onHoldChange: (message: string | null) => void;
  onCorrected: () => void;
}) {
  const keyRef = useRef(crypto.randomUUID());
  const inflight = useRef(false);
  const [action, setAction] = useState<Action | ''>('');
  const [accountId, setAccountId] = useState('');
  const [amount, setAmount] = useState('');
  const [businessOn, setBusinessOn] = useState('');
  const [reason, setReason] = useState('');
  const [confirmed, setConfirmed] = useState(false);
  const [submitting, setSubmitting] = useState(false);
  const [uncertain, setUncertain] = useState(false);
  const [refreshOnly, setRefreshOnly] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const funding = accounts.filter((account) => account.currency === 'AMD');
  const locked = submitting || uncertain || refreshOnly;
  const dirty = action !== '' || accountId !== '' || amount.trim() !== '' || businessOn !== '' || reason.trim() !== '' || confirmed;
  const holdMessage = refreshOnly
    ? supplierAdvanceCorrectionRefreshMessage
    : locked
      ? supplierAdvanceCorrectionLockedMessage
      : null;

  useEffect(() => {
    onDirtyChange(!locked && dirty);
  }, [dirty, locked, onDirtyChange]);

  useEffect(() => {
    onHoldChange(holdMessage);
    return () => onHoldChange(null);
  }, [holdMessage, onHoldChange]);

  async function refresh() {
    try {
      await client.read(detail.id);
      setUncertain(false);
      setRefreshOnly(false);
      setError(null);
      keyRef.current = crypto.randomUUID();
      onCorrected();
    } catch {
      setRefreshOnly(true);
      setUncertain(false);
      setError(supplierAdvanceCorrectionRefreshMessage);
    }
  }

  async function save() {
    if (inflight.current) {
      return;
    }
    if (refreshOnly) {
      await refresh();
      return;
    }
    if (uncertain) {
      await check();
      return;
    }
    if (action !== 'void' && action !== 'replace') {
      setError('Choose void or replace.');
      return;
    }
    if (reason.trim().length < 1 || reason.trim().length > 500) {
      setError('Enter the reason for this correction.');
      return;
    }
    if (!confirmed) {
      setError('Confirm that this corrects a recording mistake and does not mean the money moved again.');
      return;
    }
    if (action === 'replace' && (accountId === '' || !isWholeAmd(amount, false) || !/^\d{4}-\d{2}-\d{2}$/.test(businessOn))) {
      setError('Enter the replacement account, a whole AMD amount, and the business date.');
      return;
    }
    inflight.current = true;
    setSubmitting(true);
    setError(null);
    try {
      await client.correct({
        targetAdvanceId: detail.targetAdvanceId,
        targetCorrectionId: detail.targetCorrectionId,
        action,
        accountId: action === 'replace' ? accountId : null,
        amount: action === 'replace' ? amount.trim() : null,
        businessOn: action === 'replace' ? businessOn : null,
        reason: reason.trim(),
        correctionDeclared: true,
      }, keyRef.current);
      await refresh();
    } catch (caught) {
      const kind = classifySupplierAdvanceFailure(caught);
      if (kind === 'rejected') {
        setError(firstError(caught));
        return;
      }
      setUncertain(true);
      setError(kind === 'reused' ? reusedSupplierAdvanceCorrectionMessage : uncertainSupplierAdvanceCorrectionMessage);
    } finally {
      inflight.current = false;
      setSubmitting(false);
    }
  }

  async function check() {
    if (inflight.current) {
      return;
    }
    inflight.current = true;
    setSubmitting(true);
    setError(null);
    try {
      await client.resolveCorrection(keyRef.current);
      await refresh();
    } catch (caught) {
      if (caught instanceof ApiRequestError && caught.status === 404) {
        setUncertain(false);
        setError(supplierAdvanceCorrectionNotSavedMessage);
        return;
      }
      setUncertain(true);
      setError(uncertainSupplierAdvanceCorrectionMessage);
    } finally {
      inflight.current = false;
      setSubmitting(false);
    }
  }

  return (
    <Box sx={{ display: 'flex', flexDirection: 'column', gap: 1 }}>
      <Typography sx={{ fontSize: tokens.size.body, fontWeight: 700 }}>Void or replace this deposit</Typography>
      <Typography sx={{ fontSize: tokens.size.body }}>{supplierAdvanceCorrectionMeaning}</Typography>
      <Typography sx={{ fontSize: tokens.size.body }}>
        {`Amount still applied: ${money(detail.applied)}. A void, or a replacement below that amount, waits until releases bring it down.`}
      </Typography>
      <Box component="label" sx={{ fontSize: tokens.size.body }}>
        <input type="radio" name={`advance-correction-${detail.id}`} checked={action === 'void'} disabled={locked} onChange={() => setAction('void')} />
        {' '}Void this incorrect record
      </Box>
      <Box component="label" sx={{ fontSize: tokens.size.body }}>
        <input type="radio" name={`advance-correction-${detail.id}`} checked={action === 'replace'} disabled={locked} onChange={() => setAction('replace')} />
        {' '}Replace the account, amount, and date
      </Box>
      {action === 'replace' ? (
        <>
          <Box component="label" sx={{ display: 'flex', flexDirection: 'column', gap: 0.5, fontSize: tokens.size.body }}>
            Replacement account
            <Box component="select" aria-label="Replacement account" value={accountId} disabled={locked} onChange={(event) => setAccountId(event.target.value)} sx={fieldSx}>
              <option value="">Choose an account</option>
              {funding.map((account) => <option key={account.id} value={account.id}>{`${account.name} (${account.kind})`}</option>)}
            </Box>
          </Box>
          <Field label="Replacement amount" value={amount} disabled={locked} onChange={setAmount} />
          <Box component="label" sx={{ display: 'flex', flexDirection: 'column', gap: 0.5, fontSize: tokens.size.body }}>
            Replacement date
            <Box component="input" type="date" aria-label="Replacement date" value={businessOn} disabled={locked} onChange={(event) => setBusinessOn(event.target.value)} sx={fieldSx} />
          </Box>
        </>
      ) : null}
      <Field label="Supplier advance correction reason" value={reason} disabled={locked} onChange={setReason} />
      <Box component="label" sx={{ fontSize: tokens.size.body }}>
        <input type="checkbox" aria-label={supplierPaymentCorrectionDeclaration} checked={confirmed} disabled={locked} onChange={(event) => setConfirmed(event.target.checked)} />
        {` ${supplierPaymentCorrectionDeclaration}`}
      </Box>
      {error ? <Typography role="alert" sx={{ fontSize: tokens.size.body }}>{error}</Typography> : null}
      <Button variant="contained" disabled={submitting} onClick={() => void save()}>
        {refreshOnly ? refreshSupplierDepositLabel : uncertain ? checkSupplierAdvanceCorrectionLabel : postSupplierAdvanceCorrectionLabel}
      </Button>
    </Box>
  );
}

function Field({ label, value, disabled, onChange }: { label: string; value: string; disabled: boolean; onChange: (value: string) => void }) {
  return (
    <Box component="label" sx={{ display: 'flex', flexDirection: 'column', gap: 0.5, fontSize: tokens.size.body }}>
      {label}
      <Box component="input" aria-label={label} value={value} disabled={disabled} onChange={(event) => onChange(event.target.value)} sx={fieldSx} />
    </Box>
  );
}

function money(value: string): string {
  return `${formatStoredDecimal(value)} AMD`;
}

function firstError(error: unknown): string {
  if (error instanceof ApiRequestError && error.errors) {
    const message = Object.values(error.errors).flat().find((item) => item);
    if (message) {
      return message;
    }
  }
  return failureMessage(error);
}

const fieldSx = {
  boxSizing: 'border-box',
  width: '100%',
  minHeight: tokens.size.control,
  font: 'inherit',
  fontSize: tokens.size.body,
  px: 0.75,
  border: 1,
  borderColor: 'divider',
  borderRadius: 1,
  bgcolor: 'background.paper',
  color: 'text.primary',
} as const;
