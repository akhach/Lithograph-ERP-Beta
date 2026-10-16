import { useCallback, useEffect, useRef, useState } from 'react';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Checkbox from '@mui/material/Checkbox';
import Dialog from '@mui/material/Dialog';
import DialogActions from '@mui/material/DialogActions';
import DialogContent from '@mui/material/DialogContent';
import FormControlLabel from '@mui/material/FormControlLabel';
import MenuItem from '@mui/material/MenuItem';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import { ApiRequestError, failureMessage } from '../api/client';
import { DetailsActionPanel } from '../../shared/panel/DetailsActionPanel';
import { formatStoredDecimal } from '../../shared/money/formatStoredDecimal';
import { EmptyState, ErrorState, LoadingState } from '../../shared/states/AsyncStates';
import { DataTable } from '../../shared/table/DataTable';
import { tokens } from '../../theme/tokens';
import { useLeaveGuard } from '../work/useLeaveGuard';
import { isWholeAmd } from '../purchasing/decimalText';
import { accountsClient, type Account, type AccountsClient } from './accountClient';
import {
  transferDeclaration,
  transfersClient,
  type AccountTransfer,
  type TransferDraft,
  type TransfersClient,
} from './transferClient';
import {
  correctionDeclaration,
  correctionsClient,
  type CorrectionDraft,
  type CorrectionsClient,
} from './correctionClient';
import {
  checkCorrectionLabel,
  classifyCorrectionFailure,
  correctionNotRecordedMessage,
  reusedMissingMessage as correctionReusedMissingMessage,
  reusedUncheckedMessage as correctionReusedUncheckedMessage,
  savingCorrectionLabel,
  uncertainCorrectionMessage,
  uncertainUncheckedMessage as correctionUncertainUncheckedMessage,
} from './correctionRecovery';
import { ReceiptDetails, ReceiptDraftPanel, ReceiptList } from './CashBankReceipts';
import {
  type CustomerReceipt,
  type ReceiptsClient,
  receiptsClient,
} from './receiptClient';
import {
  checkTransferLabel,
  classifyTransferFailure,
  reusedMissingMessage,
  reusedUncheckedMessage,
  savingTransferLabel,
  transferNotRecordedMessage,
  uncertainTransferMessage,
  uncertainUncheckedMessage,
} from './transferRecovery';

const maximumMovement = 999_999_999_999n;
const amountMessage = 'Enter a whole AMD amount from 1 through 999,999,999,999. Fractions are not rounded.';

type DraftActivity = { dirty: boolean; locked: boolean };

type DraftNavigation =
  | { kind: 'open'; transfer: AccountTransfer }
  | { kind: 'record' }
  | { kind: 'open-receipt'; receipt: CustomerReceipt }
  | { kind: 'record-receipt' };

type CashBankTransfersProps = {
  canTransfer: boolean;
  canCorrect: boolean;
  canRecordReceipt?: boolean;
  canCorrectReceipt?: boolean;
  canSeeCustomerMoney?: boolean;
  canAllocateReceipt?: boolean;
  canViewAccounts?: boolean;
  accountClient?: AccountsClient;
  transferClient?: TransfersClient;
  correctionClient?: CorrectionsClient;
  receiptClient?: ReceiptsClient;
  onRecorded?: () => void;
};

export function CashBankTransfers({
  canTransfer,
  canCorrect,
  canRecordReceipt = false,
  canCorrectReceipt = false,
  canSeeCustomerMoney = false,
  canAllocateReceipt = false,
  canViewAccounts = true,
  accountClient = accountsClient,
  transferClient = transfersClient,
  correctionClient = correctionsClient,
  receiptClient = receiptsClient,
  onRecorded,
}: CashBankTransfersProps) {
  const [page, setPage] = useState(1);
  const [transfers, setTransfers] = useState<AccountTransfer[]>([]);
  const [totalCount, setTotalCount] = useState(0);
  const [loading, setLoading] = useState(canViewAccounts);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [selected, setSelected] = useState<AccountTransfer | null>(null);
  const [recording, setRecording] = useState(false);
  const [selectedReceipt, setSelectedReceipt] = useState<CustomerReceipt | null>(null);
  const [recordingReceipt, setRecordingReceipt] = useState(false);
  const [receiptVersion, setReceiptVersion] = useState(0);
  const [draft, setDraft] = useState<DraftActivity>({ dirty: false, locked: false });
  const [pendingNavigation, setPendingNavigation] = useState<DraftNavigation | null>(null);
  const reportActivity = useCallback((next: DraftActivity) => {
    setDraft((current) => (current.dirty === next.dirty && current.locked === next.locked ? current : next));
  }, []);

  function applyNavigation(next: DraftNavigation) {
    setPendingNavigation(null);
    if (next.kind === 'record') {
      setSelected(null);
      setSelectedReceipt(null);
      setRecordingReceipt(false);
      setRecording(true);
      return;
    }
    if (next.kind === 'record-receipt') {
      setSelected(null);
      setRecording(false);
      setSelectedReceipt(null);
      setRecordingReceipt(true);
      return;
    }
    if (next.kind === 'open-receipt') {
      setSelected(null);
      setRecording(false);
      setRecordingReceipt(false);
      setSelectedReceipt(next.receipt);
      return;
    }
    setRecording(false);
    setRecordingReceipt(false);
    setSelectedReceipt(null);
    setSelected(next.transfer);
  }

  function requestNavigation(next: DraftNavigation) {
    if (draft.locked) {
      return;
    }
    if (next.kind === 'record' && recording) {
      return;
    }
    if (next.kind === 'record-receipt' && recordingReceipt) {
      return;
    }
    if (next.kind === 'open' && !recording && !recordingReceipt && selected?.id === next.transfer.id) {
      return;
    }
    if (next.kind === 'open-receipt' && !recordingReceipt && selectedReceipt?.id === next.receipt.id) {
      return;
    }
    if (draft.dirty) {
      setPendingNavigation(next);
      return;
    }
    applyNavigation(next);
  }

  async function load(nextPage = page) {
    setLoading(true);
    setLoadError(null);
    try {
      const result = await transferClient.list(nextPage);
      setTransfers(result.transfers);
      setTotalCount(result.totalCount);
      setPage(result.page);
    } catch (error) {
      setLoadError(failureMessage(error));
    } finally {
      setLoading(false);
    }
  }

  useEffect(() => {
    if (!canViewAccounts) {
      return undefined;
    }
    let cancelled = false;
    void transferClient.list(1).then(
      (result) => {
        if (!cancelled) {
          setTransfers(result.transfers);
          setTotalCount(result.totalCount);
          setPage(result.page);
          setLoadError(null);
          setLoading(false);
        }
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
  }, [canViewAccounts, transferClient]);

  return (
    <Box sx={{ flex: '1 1 auto', minHeight: 0, display: 'grid', gap: 2, gridTemplateColumns: { md: 'minmax(0, 1fr) 400px' }, gridTemplateRows: 'minmax(0, 1fr)', alignItems: 'stretch' }}>
      <Box data-testid="transfer-list" sx={{ display: 'grid', gap: 1.5, minWidth: 0, minHeight: 0, overflow: 'auto', alignContent: 'start' }}>
        <Box sx={{ display: 'flex', gap: 1, flexWrap: 'wrap', alignItems: 'center' }}>
          {canViewAccounts && canTransfer ? <Button variant="contained" disabled={draft.locked} onClick={() => requestNavigation({ kind: 'record' })}>Record transfer</Button> : null}
          {page > 1 ? <Button variant="outlined" onClick={() => void load(page - 1)}>Previous</Button> : null}
          {page * 50 < totalCount ? <Button variant="outlined" onClick={() => void load(page + 1)}>Next</Button> : null}
        </Box>
        {canViewAccounts ? (
          <Typography sx={{ fontSize: tokens.size.body, color: 'text.secondary' }}>
            Each page is its own snapshot. A transfer saved between page requests can move rows between pages. A correction is not a separate row.
          </Typography>
        ) : null}
        {canViewAccounts && loading ? <LoadingState label="Loading transfers" /> : null}
        {canViewAccounts && loadError ? <ErrorState title="Transfers could not be loaded" detail={loadError} onRetry={() => void load(page)} /> : null}
        {canViewAccounts && !loading && !loadError && transfers.length === 0 ? (
          <EmptyState title="No transfers yet." detail="A transfer records money that has already moved. It is not revenue or an expense." />
        ) : null}
        {canViewAccounts && !loading && !loadError && transfers.length > 0 ? (
          <DataTable
            rows={transfers}
            getRowKey={(transfer) => transfer.id}
            emptyTitle="No transfers yet."
            columns={[
              { id: 'date', header: 'Date', render: (transfer) => transfer.businessOn },
              { id: 'source', header: 'From', render: (transfer) => transfer.sourceAccountName },
              { id: 'destination', header: 'To', render: (transfer) => transfer.destinationAccountName },
              { id: 'amount', header: 'Amount', render: (transfer) => `${formatStoredDecimal(transfer.amount)} ${transfer.currency}` },
              { id: 'open', header: 'Details', render: (transfer) => <Button size="small" disabled={draft.locked} onClick={() => requestNavigation({ kind: 'open', transfer })}>Open</Button> },
            ]}
          />
        ) : null}
        <ReceiptList
          canRecord={canRecordReceipt}
          canSeeCustomer={canSeeCustomerMoney}
          canAllocate={canAllocateReceipt}
          canSeeAccount={canViewAccounts}
          locked={draft.locked}
          client={receiptClient}
          version={receiptVersion}
          onRecord={() => requestNavigation({ kind: 'record-receipt' })}
          onOpen={(receipt) => requestNavigation({ kind: 'open-receipt', receipt })}
        />
      </Box>
      <Box data-testid="transfer-panel" sx={{ minWidth: 0, minHeight: 0, overflow: 'auto' }}>
        {recording && canTransfer ? (
          <TransferDraftPanel
            accountClient={accountClient}
            transferClient={transferClient}
            onActivity={reportActivity}
            onClose={() => setRecording(false)}
            onRecorded={(transfer) => {
              setRecording(false);
              setSelected(transfer);
              onRecorded?.();
              void load(1);
            }}
          />
        ) : null}
        {selected && !recording && !recordingReceipt ? (
          <TransferDetails
            key={selected.id}
            transfer={selected}
            canCorrect={canCorrect}
            accountClient={accountClient}
            transferClient={transferClient}
            correctionClient={correctionClient}
            onActivity={reportActivity}
            onClose={() => setSelected(null)}
            onChanged={(transfer) => {
              setSelected(transfer);
              onRecorded?.();
              void load(1);
            }}
          />
        ) : null}
        {recordingReceipt && canRecordReceipt ? (
          <ReceiptDraftPanel
            accountClient={accountClient}
            receiptClient={receiptClient}
            canAllocate={canAllocateReceipt}
            onActivity={reportActivity}
            onClose={() => setRecordingReceipt(false)}
            onRecorded={(receipt) => {
              setRecordingReceipt(false);
              setSelectedReceipt(receipt);
              setReceiptVersion((current) => current + 1);
              onRecorded?.();
              void load(1);
            }}
          />
        ) : null}
        {selectedReceipt && !recordingReceipt && !recording ? (
          <ReceiptDetails
            key={selectedReceipt.id}
            receipt={selectedReceipt}
            canCorrect={canCorrectReceipt}
            canAllocate={canAllocateReceipt}
            accountClient={accountClient}
            receiptClient={receiptClient}
            onActivity={reportActivity}
            onClose={() => setSelectedReceipt(null)}
            onChanged={(receipt) => {
              setSelectedReceipt(receipt);
              setReceiptVersion((current) => current + 1);
              onRecorded?.();
            }}
          />
        ) : null}
      </Box>
      <Dialog open={pendingNavigation !== null} onClose={() => setPendingNavigation(null)}>
        <DialogContent>
          <Typography>Leave this draft? Unsaved edits will be discarded.</Typography>
        </DialogContent>
        <DialogActions>
          <Button variant="outlined" onClick={() => setPendingNavigation(null)}>Stay</Button>
          <Button variant="contained" onClick={() => { if (pendingNavigation) { applyNavigation(pendingNavigation); } }}>Leave</Button>
        </DialogActions>
      </Dialog>
    </Box>
  );
}

function TransferDetails({
  transfer,
  canCorrect,
  accountClient,
  transferClient,
  correctionClient,
  onActivity,
  onClose,
  onChanged,
}: {
  transfer: AccountTransfer;
  canCorrect: boolean;
  accountClient: AccountsClient;
  transferClient: TransfersClient;
  correctionClient: CorrectionsClient;
  onActivity: (activity: DraftActivity) => void;
  onClose: () => void;
  onChanged: (transfer: AccountTransfer) => void;
}) {
  const [mode, setMode] = useState<'void' | 'replace' | null>(null);
  const [dirty, setDirty] = useState(false);
  const [locked, setLocked] = useState(false);
  const [pendingClose, setPendingClose] = useState(false);
  const current = transfer.effect !== 'voided' && transfer.correctionTargetId !== null && transfer.correctionTargetKind !== null;
  const canAct = canCorrect && current;

  useEffect(() => {
    onActivity({ dirty, locked });
    return () => onActivity({ dirty: false, locked: false });
  }, [dirty, locked, onActivity]);

  function requestClose() {
    if (locked) {
      return;
    }
    if (dirty) {
      setPendingClose(true);
      return;
    }
    onClose();
  }

  return (
    <DetailsActionPanel title="Transfer" actions={<Button variant="outlined" disabled={locked} onClick={requestClose}>Close</Button>}>
      <Box sx={{ display: 'grid', gap: 1 }}>
        <Typography sx={{ fontSize: tokens.size.body }}>
          Original record {transfer.businessOn} · {formatStoredDecimal(transfer.amount)} {transfer.currency} · from {transfer.sourceAccountName} to {transfer.destinationAccountName}
        </Typography>
        <Typography sx={{ fontSize: tokens.size.body }}>Note {transfer.note ?? 'None'}</Typography>
        <Typography sx={{ fontSize: tokens.size.body }}>Source sequence {transfer.sourcePostingSequence}</Typography>
        <Typography sx={{ fontSize: tokens.size.body }}>Destination sequence {transfer.destinationPostingSequence}</Typography>
        <Typography sx={{ fontSize: tokens.size.body }}>{transfer.declaration}</Typography>
        <Typography sx={{ fontSize: tokens.size.body, color: 'text.secondary' }}>
          This is the user's declaration that the money had already moved, with no fee. It is not a bank confirmation, revenue, or an expense.
        </Typography>
        {transfer.effect === 'recorded' ? <Typography sx={{ fontSize: tokens.size.body }}>This record is current.</Typography> : null}
        {transfer.effect === 'replaced' ? (
          <Typography sx={{ fontSize: tokens.size.body }}>
            This original is superseded. The actions below correct the current replacement, not these original facts.
          </Typography>
        ) : null}
        {transfer.effect === 'voided' ? (
          <Typography sx={{ fontSize: tokens.size.body }}>
            This record is voided. Earlier records in the chain are not restored.
          </Typography>
        ) : null}
        {transfer.chain.map((link) => (
          <Typography key={link.id} sx={{ fontSize: tokens.size.body }}>
            {link.action === 'void' ? 'Void' : 'Replacement'} {link.current ? 'current' : 'superseded'}
            {link.businessOn ? ` · ${link.businessOn}` : ''}
            {link.amount ? ` · ${formatStoredDecimal(link.amount)} AMD` : ''}
            {link.sourceAccountName ? ` · from ${link.sourceAccountName}` : ''}
            {link.destinationAccountName ? ` to ${link.destinationAccountName}` : ''}
            {` · ${link.reason}`}
          </Typography>
        ))}
        {canAct && mode === null ? (
          <Box sx={{ display: 'flex', gap: 1, flexWrap: 'wrap' }}>
            <Button variant="outlined" onClick={() => setMode('void')}>Void this incorrect record</Button>
            <Button variant="outlined" onClick={() => setMode('replace')}>Replace with corrected facts</Button>
          </Box>
        ) : null}
        {canAct && mode !== null ? (
          <CorrectionForm
            mode={mode}
            transfer={transfer}
            accountClient={accountClient}
            transferClient={transferClient}
            correctionClient={correctionClient}
            onDirty={setDirty}
            onLocked={setLocked}
            onCancel={() => {
              setDirty(false);
              setMode(null);
            }}
            onChanged={onChanged}
          />
        ) : null}
      </Box>
      <Dialog open={pendingClose} onClose={() => setPendingClose(false)}>
        <DialogContent>
          <Typography>Leave this draft? Unsaved edits will be discarded.</Typography>
        </DialogContent>
        <DialogActions>
          <Button variant="outlined" onClick={() => setPendingClose(false)}>Stay</Button>
          <Button variant="contained" onClick={() => { setPendingClose(false); onClose(); }}>Leave</Button>
        </DialogActions>
      </Dialog>
    </DetailsActionPanel>
  );
}

function CorrectionForm({
  mode,
  transfer,
  accountClient,
  transferClient,
  correctionClient,
  onDirty,
  onLocked,
  onCancel,
  onChanged,
}: {
  mode: 'void' | 'replace';
  transfer: AccountTransfer;
  accountClient: AccountsClient;
  transferClient: TransfersClient;
  correctionClient: CorrectionsClient;
  onDirty: (dirty: boolean) => void;
  onLocked: (locked: boolean) => void;
  onCancel: () => void;
  onChanged: (transfer: AccountTransfer) => void;
}) {
  const keyRef = useRef(crypto.randomUUID());
  const pending = useRef<CorrectionDraft | null>(null);
  const inflight = useRef(false);
  const [accounts, setAccounts] = useState<Account[]>([]);
  const [accountTotal, setAccountTotal] = useState(0);
  const [sourceId, setSourceId] = useState('');
  const [destinationId, setDestinationId] = useState('');
  const [amount, setAmount] = useState('');
  const [businessOn, setBusinessOn] = useState('');
  const [reason, setReason] = useState('');
  const [confirmed, setConfirmed] = useState(false);
  const [fields, setFields] = useState<Record<string, string>>({});
  const [error, setError] = useState<string | null>(null);
  const [submitting, setSubmitting] = useState(false);
  const [uncertain, setUncertain] = useState(false);
  const [reused, setReused] = useState(false);
  const [checking, setChecking] = useState(false);
  const [cancelAsked, setCancelAsked] = useState(false);
  const dirty = reason.trim() !== '' || confirmed || (mode === 'replace' && (sourceId !== '' || destinationId !== '' || amount.trim() !== '' || businessOn !== ''));
  const locked = submitting || uncertain || reused || checking;
  const guard = useLeaveGuard(dirty && !locked);
  const affected = affectedAccountNames(transfer, accounts, mode, sourceId, destinationId);
  const sourceName = accounts.find((account) => account.id === sourceId)?.name;
  const destinationName = accounts.find((account) => account.id === destinationId)?.name;

  useEffect(() => {
    onDirty(dirty);
    return () => onDirty(false);
  }, [dirty, onDirty]);

  useEffect(() => {
    onLocked(locked);
    return () => onLocked(false);
  }, [locked, onLocked]);

  useEffect(() => {
    if (mode !== 'replace') {
      return undefined;
    }
    let cancelled = false;
    void accountClient.list('', 100).then(
      (result) => {
        if (!cancelled) {
          setAccounts(result.accounts);
          setAccountTotal(result.totalCount);
        }
      },
      () => {
        if (!cancelled) {
          setAccounts([]);
        }
      },
    );
    return () => {
      cancelled = true;
    };
  }, [accountClient, mode]);

  function discard() {
    pending.current = null;
    onDirty(false);
    onCancel();
  }

  function build(): CorrectionDraft | null {
    const next: Record<string, string> = {};
    if (mode === 'replace') {
      if (sourceId === '') {
        next.sourceAccountId = 'Choose an existing account.';
      }
      if (destinationId === '') {
        next.destinationAccountId = 'Choose an existing account.';
      } else if (sourceId !== '' && sourceId === destinationId) {
        next.destinationAccountId = 'Choose two different accounts.';
      }
      if (!movementInRange(amount)) {
        next.amount = amountMessage;
      }
      if (!/^\d{4}-\d{2}-\d{2}$/.test(businessOn)) {
        next.businessOn = 'Enter the business date.';
      }
    }
    if (reason.trim().length < 1 || reason.trim().length > 500 || [...reason].some((character) => character.charCodeAt(0) < 32 || character.charCodeAt(0) === 127)) {
      next.reason = 'Enter a reason up to 500 characters.';
    }
    if (!confirmed) {
      next.correctionDeclared = 'Confirm that this corrects a recording mistake and does not mean the money moved again.';
    }
    setFields(next);
    if (Object.keys(next).length > 0) {
      return null;
    }
    return {
      action: mode,
      targetTransferId: transfer.correctionTargetKind === 'transfer' ? transfer.correctionTargetId : null,
      targetCorrectionId: transfer.correctionTargetKind === 'correction' ? transfer.correctionTargetId : null,
      sourceAccountId: mode === 'replace' ? sourceId : null,
      destinationAccountId: mode === 'replace' ? destinationId : null,
      amount: mode === 'replace' ? amount.trim() : null,
      businessOn: mode === 'replace' ? businessOn : null,
      reason: reason.trim(),
      correctionDeclared: true,
    };
  }

  async function save() {
    if (inflight.current || checking || reused) {
      return;
    }
    const draft = pending.current ?? build();
    if (!draft) {
      return;
    }
    inflight.current = true;
    pending.current = draft;
    setSubmitting(true);
    setError(null);
    try {
      await correctionClient.create(draft, keyRef.current);
      const recorded = await transferClient.read(transfer.id);
      pending.current = null;
      onChanged(recorded);
    } catch (caught) {
      const failure = classifyCorrectionFailure(caught);
      if (failure === 'uncertain') {
        setUncertain(true);
        setError(uncertainCorrectionMessage);
        return;
      }
      if (failure === 'reused') {
        setReused(true);
        setUncertain(false);
        await lookup(true);
        return;
      }
      pending.current = null;
      setUncertain(false);
      setFields(fieldErrors(caught));
      setError(failureMessage(caught));
    } finally {
      inflight.current = false;
      setSubmitting(false);
    }
  }

  async function lookup(fromReused: boolean) {
    setChecking(true);
    setError(null);
    try {
      await correctionClient.resolve(keyRef.current);
      const recorded = await transferClient.read(transfer.id);
      pending.current = null;
      onChanged(recorded);
    } catch (caught) {
      const failure = classifyCorrectionFailure(caught);
      if (failure === 'reused' || (caught instanceof ApiRequestError && caught.status === 404)) {
        setError(fromReused ? correctionReusedMissingMessage : correctionNotRecordedMessage);
        return;
      }
      setError(fromReused ? correctionReusedUncheckedMessage : correctionUncertainUncheckedMessage);
    } finally {
      setChecking(false);
    }
  }

  return (
    <Box sx={{ display: 'grid', gap: 1.5, pt: 1 }}>
      <Typography sx={{ fontSize: tokens.size.body, color: 'text.secondary' }}>
        This corrects a recording mistake. It does not mean the money moved again. Money that actually moved back is recorded with Record transfer on the date it moved.
      </Typography>
      {mode === 'void' ? (
        <Typography sx={{ fontSize: tokens.size.body }}>Effective business date {transfer.businessOn}. Removing the record uses that date.</Typography>
      ) : (
        <Typography sx={{ fontSize: tokens.size.body }}>Enter the replacement business date. It is not filled in for you.</Typography>
      )}
      <Typography sx={{ fontSize: tokens.size.body }}>Affected accounts: {affected.join(', ')}.</Typography>
      {mode === 'replace' && sourceName && destinationName && amount.trim() !== '' && businessOn !== '' ? (
        <Typography sx={{ fontSize: tokens.size.body }}>
          Proposed replacement: {amount.trim()} AMD from {sourceName} to {destinationName} on {businessOn}.
        </Typography>
      ) : null}
      {mode === 'replace' && accountTotal > 100 ? <Typography sx={{ fontSize: tokens.size.body }}>Only the first 100 accounts are listed.</Typography> : null}
      {mode === 'replace' ? (
        <>
          <TextField select label="Replacement source" value={sourceId} disabled={locked} error={Boolean(fields.sourceAccountId)} helperText={fields.sourceAccountId} onChange={(event) => setSourceId(event.target.value)}>
            <MenuItem value="">Choose</MenuItem>
            {accounts.map((account) => <MenuItem key={account.id} value={account.id}>{account.name}</MenuItem>)}
          </TextField>
          <TextField select label="Replacement destination" value={destinationId} disabled={locked} error={Boolean(fields.destinationAccountId)} helperText={fields.destinationAccountId} onChange={(event) => setDestinationId(event.target.value)}>
            <MenuItem value="">Choose</MenuItem>
            {accounts.map((account) => <MenuItem key={account.id} value={account.id}>{account.name}</MenuItem>)}
          </TextField>
          <TextField
            label="Replacement amount"
            value={amount}
            disabled={locked}
            error={Boolean(fields.amount)}
            helperText={fields.amount || amountMessage}
            onChange={(event) => setAmount(event.target.value)}
            slotProps={{ htmlInput: { inputMode: 'numeric' } }}
          />
          <TextField
            label="Replacement business date"
            type="date"
            value={businessOn}
            disabled={locked}
            error={Boolean(fields.businessOn)}
            helperText={fields.businessOn || 'Enter the replacement business date. It is not filled in for you.'}
            onChange={(event) => setBusinessOn(event.target.value)}
            slotProps={{ inputLabel: { shrink: true } }}
          />
        </>
      ) : null}
      <TextField
        label="Reason"
        value={reason}
        disabled={locked}
        error={Boolean(fields.reason)}
        helperText={fields.reason || 'Required. Up to 500 characters.'}
        onChange={(event) => setReason(event.target.value)}
      />
      <FormControlLabel
        control={<Checkbox checked={confirmed} disabled={locked} onChange={(event) => setConfirmed(event.target.checked)} />}
        label={correctionDeclaration}
      />
      {fields.correctionDeclared ? <Typography role="alert" sx={{ fontSize: tokens.size.body }}>{fields.correctionDeclared}</Typography> : null}
      {error ? <Typography role="alert" sx={{ fontSize: tokens.size.body }}>{error}</Typography> : null}
      <Box sx={{ display: 'flex', gap: 1, flexWrap: 'wrap' }}>
        <Button variant="contained" disabled={checking || reused || (submitting && !uncertain)} onClick={() => void save()}>
          {submitting ? savingCorrectionLabel : uncertain ? 'Retry the original correction' : mode === 'void' ? 'Void this incorrect record' : 'Replace with corrected facts'}
        </Button>
        {uncertain || reused ? <Button variant="outlined" disabled={checking} onClick={() => void lookup(reused)}>{checkCorrectionLabel}</Button> : null}
        <Button variant="outlined" disabled={locked} onClick={() => { if (dirty) { setCancelAsked(true); } else { discard(); } }}>Cancel</Button>
      </Box>
      <Dialog open={cancelAsked || guard.pendingTo !== null} onClose={() => { setCancelAsked(false); guard.stay(); }}>
        <DialogContent>
          <Typography>Leave this draft? Unsaved edits will be discarded.</Typography>
        </DialogContent>
        <DialogActions>
          <Button variant="outlined" onClick={() => { setCancelAsked(false); guard.stay(); }}>Stay</Button>
          <Button variant="contained" onClick={() => { setCancelAsked(false); if (guard.pendingTo) { guard.leave(); } else { discard(); } }}>Leave</Button>
        </DialogActions>
      </Dialog>
    </Box>
  );
}

function affectedAccountNames(
  transfer: AccountTransfer,
  accounts: Account[],
  mode: 'void' | 'replace',
  sourceId: string,
  destinationId: string,
): string[] {
  const names = [transfer.sourceAccountName, transfer.destinationAccountName];
  if (mode === 'replace') {
    const source = accounts.find((account) => account.id === sourceId)?.name;
    const destination = accounts.find((account) => account.id === destinationId)?.name;
    if (source) {
      names.push(source);
    }
    if (destination) {
      names.push(destination);
    }
  }
  return [...new Set(names)];
}

function TransferDraftPanel({
  accountClient,
  transferClient,
  onActivity,
  onClose,
  onRecorded,
}: {
  accountClient: AccountsClient;
  transferClient: TransfersClient;
  onActivity: (activity: DraftActivity) => void;
  onClose: () => void;
  onRecorded: (transfer: AccountTransfer) => void;
}) {
  const keyRef = useRef(crypto.randomUUID());
  const pending = useRef<TransferDraft | null>(null);
  const inflight = useRef(false);
  const [accounts, setAccounts] = useState<Account[]>([]);
  const [accountTotal, setAccountTotal] = useState(0);
  const [sourceId, setSourceId] = useState('');
  const [destinationId, setDestinationId] = useState('');
  const [amount, setAmount] = useState('');
  const [businessOn, setBusinessOn] = useState('');
  const [note, setNote] = useState('');
  const [confirmed, setConfirmed] = useState(false);
  const [fields, setFields] = useState<Record<string, string>>({});
  const [error, setError] = useState<string | null>(null);
  const [submitting, setSubmitting] = useState(false);
  const [uncertain, setUncertain] = useState(false);
  const [reused, setReused] = useState(false);
  const [checking, setChecking] = useState(false);
  const [cancelAsked, setCancelAsked] = useState(false);
  const dirty = sourceId !== '' || destinationId !== '' || amount.trim() !== '' || businessOn !== '' || note.trim() !== '' || confirmed;
  const guard = useLeaveGuard(dirty && !submitting && !uncertain && !reused);
  const locked = submitting || uncertain || reused || checking;

  useEffect(() => {
    onActivity({ dirty, locked });
    return () => onActivity({ dirty: false, locked: false });
  }, [dirty, locked, onActivity]);

  useEffect(() => {
    let cancelled = false;
    void accountClient.list('', 100).then(
      (result) => {
        if (!cancelled) {
          setAccounts(result.accounts);
          setAccountTotal(result.totalCount);
        }
      },
      () => {
        if (!cancelled) {
          setAccounts([]);
        }
      },
    );
    return () => {
      cancelled = true;
    };
  }, [accountClient]);

  function discard() {
    pending.current = null;
    onClose();
  }

  function build(): TransferDraft | null {
    const next: Record<string, string> = {};
    if (sourceId === '') {
      next.sourceAccountId = 'Choose an existing account.';
    }
    if (destinationId === '') {
      next.destinationAccountId = 'Choose an existing account.';
    } else if (sourceId !== '' && sourceId === destinationId) {
      next.destinationAccountId = 'Choose two different accounts.';
    }
    if (!movementInRange(amount)) {
      next.amount = amountMessage;
    }
    if (!/^\d{4}-\d{2}-\d{2}$/.test(businessOn)) {
      next.businessOn = 'Enter the business date.';
    }
    if (note.trim().length > 500) {
      next.note = 'Enter a note up to 500 characters.';
    }
    if (!confirmed) {
      next.completionDeclared = 'Confirm that the money left the source account and arrived in the destination account on this date, with no fee.';
    }
    setFields(next);
    if (Object.keys(next).length > 0) {
      return null;
    }
    return {
      sourceAccountId: sourceId,
      destinationAccountId: destinationId,
      amount: amount.trim(),
      currency: 'AMD',
      businessOn,
      note: note.trim() === '' ? null : note.trim(),
      completionDeclared: true,
    };
  }

  async function save() {
    if (inflight.current || checking || reused) {
      return;
    }
    const draft = pending.current ?? build();
    if (!draft) {
      return;
    }
    inflight.current = true;
    pending.current = draft;
    setSubmitting(true);
    setError(null);
    try {
      const recorded = await transferClient.create(draft, keyRef.current);
      pending.current = null;
      onRecorded(recorded);
    } catch (caught) {
      const failure = classifyTransferFailure(caught);
      if (failure === 'uncertain') {
        setUncertain(true);
        setError(uncertainTransferMessage);
        return;
      }
      if (failure === 'reused') {
        setReused(true);
        setUncertain(false);
        await lookup(true);
        return;
      }
      pending.current = null;
      setUncertain(false);
      setFields(fieldErrors(caught));
      setError(failureMessage(caught));
    } finally {
      inflight.current = false;
      setSubmitting(false);
    }
  }

  async function lookup(fromReused: boolean) {
    setChecking(true);
    setError(null);
    try {
      const recorded = await transferClient.resolve(keyRef.current);
      pending.current = null;
      onRecorded(recorded);
    } catch (caught) {
      const failure = classifyTransferFailure(caught);
      if (failure === 'reused' || (caught instanceof ApiRequestError && caught.status === 404)) {
        setError(fromReused ? reusedMissingMessage : transferNotRecordedMessage);
        return;
      }
      setError(fromReused ? reusedUncheckedMessage : uncertainUncheckedMessage);
    } finally {
      setChecking(false);
    }
  }

  return (
    <DetailsActionPanel
      title="Record transfer"
      actions={<Button variant="outlined" disabled={locked} onClick={() => { if (dirty) { setCancelAsked(true); } else { discard(); } }}>Cancel</Button>}
    >
      <Box sx={{ display: 'grid', gap: 1.5 }}>
        <Typography sx={{ fontSize: tokens.size.body, color: 'text.secondary' }}>
          This records money that has already moved. It does not start a bank transfer and does not record a fee.
        </Typography>
        {accountTotal > 100 ? <Typography sx={{ fontSize: tokens.size.body }}>Only the first 100 accounts are listed.</Typography> : null}
        <TextField select label="Source account" value={sourceId} disabled={locked} error={Boolean(fields.sourceAccountId)} helperText={fields.sourceAccountId} onChange={(event) => setSourceId(event.target.value)}>
          <MenuItem value="">Choose</MenuItem>
          {accounts.map((account) => <MenuItem key={account.id} value={account.id}>{account.name}</MenuItem>)}
        </TextField>
        <TextField select label="Destination account" value={destinationId} disabled={locked} error={Boolean(fields.destinationAccountId)} helperText={fields.destinationAccountId} onChange={(event) => setDestinationId(event.target.value)}>
          <MenuItem value="">Choose</MenuItem>
          {accounts.map((account) => <MenuItem key={account.id} value={account.id}>{account.name}</MenuItem>)}
        </TextField>
        <TextField
          label="Amount"
          value={amount}
          disabled={locked}
          error={Boolean(fields.amount)}
          helperText={fields.amount || amountMessage}
          onChange={(event) => setAmount(event.target.value)}
          slotProps={{ htmlInput: { inputMode: 'numeric' } }}
        />
        <TextField
          label="Business date"
          type="date"
          value={businessOn}
          disabled={locked}
          error={Boolean(fields.businessOn)}
          helperText={fields.businessOn || 'Enter the date the money left and arrived. It is not filled in for you.'}
          onChange={(event) => setBusinessOn(event.target.value)}
          slotProps={{ inputLabel: { shrink: true } }}
        />
        <TextField
          label="Note"
          value={note}
          disabled={locked}
          error={Boolean(fields.note)}
          helperText={fields.note || 'Optional. Up to 500 characters.'}
          onChange={(event) => setNote(event.target.value)}
        />
        <FormControlLabel
          control={<Checkbox checked={confirmed} disabled={locked} onChange={(event) => setConfirmed(event.target.checked)} />}
          label={transferDeclaration}
        />
        {fields.completionDeclared ? <Typography role="alert" sx={{ fontSize: tokens.size.body }}>{fields.completionDeclared}</Typography> : null}
        {error ? <Typography role="alert" sx={{ fontSize: tokens.size.body }}>{error}</Typography> : null}
        <Box sx={{ display: 'flex', gap: 1, flexWrap: 'wrap' }}>
          <Button variant="contained" disabled={checking || reused || (submitting && !uncertain)} onClick={() => void save()}>
            {submitting ? savingTransferLabel : uncertain ? 'Retry the original transfer' : 'Record transfer'}
          </Button>
          {uncertain || reused ? <Button variant="outlined" disabled={checking} onClick={() => void lookup(reused)}>{checkTransferLabel}</Button> : null}
        </Box>
      </Box>
      <Dialog open={cancelAsked || guard.pendingTo !== null} onClose={() => { setCancelAsked(false); guard.stay(); }}>
        <DialogContent>
          <Typography>Leave this draft? Unsaved edits will be discarded.</Typography>
        </DialogContent>
        <DialogActions>
          <Button variant="outlined" onClick={() => { setCancelAsked(false); guard.stay(); }}>Stay</Button>
          <Button variant="contained" onClick={() => { setCancelAsked(false); if (guard.pendingTo) { guard.leave(); } else { discard(); } }}>Leave</Button>
        </DialogActions>
      </Dialog>
    </DetailsActionPanel>
  );
}

function movementInRange(value: string): boolean {
  const text = value.trim();
  if (!isWholeAmd(text, false)) {
    return false;
  }
  return BigInt(text) <= maximumMovement;
}

function fieldErrors(error: unknown): Record<string, string> {
  if (!(error instanceof ApiRequestError) || !error.errors) {
    return {};
  }
  return Object.fromEntries(Object.entries(error.errors).map(([key, messages]) => [key, messages[0] ?? '']));
}
