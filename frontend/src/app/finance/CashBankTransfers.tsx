import { useEffect, useRef, useState } from 'react';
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

type CashBankTransfersProps = {
  canTransfer: boolean;
  accountClient?: AccountsClient;
  transferClient?: TransfersClient;
  onRecorded?: () => void;
};

export function CashBankTransfers({
  canTransfer,
  accountClient = accountsClient,
  transferClient = transfersClient,
  onRecorded,
}: CashBankTransfersProps) {
  const [page, setPage] = useState(1);
  const [transfers, setTransfers] = useState<AccountTransfer[]>([]);
  const [totalCount, setTotalCount] = useState(0);
  const [loading, setLoading] = useState(true);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [selected, setSelected] = useState<AccountTransfer | null>(null);
  const [recording, setRecording] = useState(false);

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
  }, [transferClient]);

  return (
    <Box sx={{ flex: '1 1 auto', minHeight: 0, display: 'grid', gap: 2, gridTemplateColumns: { md: 'minmax(0, 1fr) 400px' }, gridTemplateRows: 'minmax(0, 1fr)', alignItems: 'stretch' }}>
      <Box data-testid="transfer-list" sx={{ display: 'grid', gap: 1.5, minWidth: 0, minHeight: 0, overflow: 'auto', alignContent: 'start' }}>
        <Box sx={{ display: 'flex', gap: 1, flexWrap: 'wrap', alignItems: 'center' }}>
          {canTransfer ? <Button variant="contained" onClick={() => { setSelected(null); setRecording(true); }}>Record transfer</Button> : null}
          {page > 1 ? <Button variant="outlined" onClick={() => void load(page - 1)}>Previous</Button> : null}
          {page * 50 < totalCount ? <Button variant="outlined" onClick={() => void load(page + 1)}>Next</Button> : null}
        </Box>
        <Typography sx={{ fontSize: tokens.size.body, color: 'text.secondary' }}>
          Each page is its own snapshot. A transfer saved between page requests can move rows between pages.
        </Typography>
        {loading ? <LoadingState label="Loading transfers" /> : null}
        {loadError ? <ErrorState title="Transfers could not be loaded" detail={loadError} onRetry={() => void load(page)} /> : null}
        {!loading && !loadError && transfers.length === 0 ? (
          <EmptyState title="No transfers yet." detail="A transfer records money that has already moved. It is not revenue or an expense." />
        ) : null}
        {!loading && !loadError && transfers.length > 0 ? (
          <DataTable
            rows={transfers}
            getRowKey={(transfer) => transfer.id}
            emptyTitle="No transfers yet."
            columns={[
              { id: 'date', header: 'Date', render: (transfer) => transfer.businessOn },
              { id: 'source', header: 'From', render: (transfer) => transfer.sourceAccountName },
              { id: 'destination', header: 'To', render: (transfer) => transfer.destinationAccountName },
              { id: 'amount', header: 'Amount', render: (transfer) => `${formatStoredDecimal(transfer.amount)} ${transfer.currency}` },
              { id: 'open', header: 'Details', render: (transfer) => <Button size="small" onClick={() => { setRecording(false); setSelected(transfer); }}>Open</Button> },
            ]}
          />
        ) : null}
      </Box>
      <Box data-testid="transfer-panel" sx={{ minWidth: 0, minHeight: 0, overflow: 'auto' }}>
        {recording && canTransfer ? (
          <TransferDraftPanel
            accountClient={accountClient}
            transferClient={transferClient}
            onClose={() => setRecording(false)}
            onRecorded={(transfer) => {
              setRecording(false);
              setSelected(transfer);
              onRecorded?.();
              void load(1);
            }}
          />
        ) : null}
        {selected && !recording ? <TransferDetails transfer={selected} onClose={() => setSelected(null)} /> : null}
      </Box>
    </Box>
  );
}

function TransferDetails({ transfer, onClose }: { transfer: AccountTransfer; onClose: () => void }) {
  return (
    <DetailsActionPanel title="Transfer" actions={<Button variant="outlined" onClick={onClose}>Close</Button>}>
      <Box sx={{ display: 'grid', gap: 1 }}>
        <Typography sx={{ fontSize: tokens.size.body }}>{transfer.businessOn}</Typography>
        <Typography sx={{ fontSize: tokens.size.body }}>From {transfer.sourceAccountName}</Typography>
        <Typography sx={{ fontSize: tokens.size.body }}>To {transfer.destinationAccountName}</Typography>
        <Typography sx={{ fontSize: tokens.size.body }}>{formatStoredDecimal(transfer.amount)} {transfer.currency}</Typography>
        <Typography sx={{ fontSize: tokens.size.body }}>Note {transfer.note ?? 'None'}</Typography>
        <Typography sx={{ fontSize: tokens.size.body }}>Source sequence {transfer.sourcePostingSequence}</Typography>
        <Typography sx={{ fontSize: tokens.size.body }}>Destination sequence {transfer.destinationPostingSequence}</Typography>
        <Typography sx={{ fontSize: tokens.size.body }}>{transfer.declaration}</Typography>
        <Typography sx={{ fontSize: tokens.size.body, color: 'text.secondary' }}>
          This is the user's declaration that the money had already moved, with no fee. It is not a bank confirmation, revenue, or an expense.
        </Typography>
      </Box>
    </DetailsActionPanel>
  );
}

function TransferDraftPanel({
  accountClient,
  transferClient,
  onClose,
  onRecorded,
}: {
  accountClient: AccountsClient;
  transferClient: TransfersClient;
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
