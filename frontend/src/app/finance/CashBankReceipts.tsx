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
import { type Account, type AccountsClient } from './accountClient';
import {
  receiptCorrectionDeclaration,
  receiptDeclaration,
  type CustomerReceipt,
  type ReceiptCorrectionDraft,
  type EligibleObligation,
  type ReceiptCustomer,
  type ReceiptDraft,
  type ReceiptsClient,
} from './receiptClient';
import {
  checkReceiptCorrectionLabel,
  checkReceiptLabel,
  classifyReceiptFailure,
  receiptNotRecordedMessage,
  reusedReceiptMissingMessage,
  reusedReceiptUncheckedMessage,
  savingReceiptCorrectionLabel,
  savingReceiptLabel,
  uncertainReceiptCorrectionMessage,
  uncertainReceiptMessage,
  uncertainReceiptUncheckedMessage,
} from './receiptRecovery';

const maximumMovement = 999_999_999_999n;
const amountMessage = 'Enter a whole AMD amount from 1 through 999,999,999,999. Fractions are not rounded.';

type DraftActivity = { dirty: boolean; locked: boolean };

export function ReceiptList({
  canRecord,
  canSeeCustomer,
  canAllocate = false,
  canSeeAccount = true,
  locked,
  client,
  version,
  onRecord,
  onOpen,
}: {
  canRecord: boolean;
  canSeeCustomer: boolean;
  canAllocate?: boolean;
  canSeeAccount?: boolean;
  locked: boolean;
  client: ReceiptsClient;
  version: number;
  onRecord: () => void;
  onOpen: (receipt: CustomerReceipt) => void;
}) {
  const [page, setPage] = useState(1);
  const [search, setSearch] = useState('');
  const [receipts, setReceipts] = useState<CustomerReceipt[]>([]);
  const [totalCount, setTotalCount] = useState(0);
  const [loading, setLoading] = useState(true);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [reload, setReload] = useState(0);

  useEffect(() => {
    let cancelled = false;
    void client.list(page, search).then(
      (result) => {
        if (!cancelled) {
          setReceipts(result.receipts);
          setTotalCount(result.totalCount);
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
  }, [client, page, search, reload, version]);

  return (
    <Box data-testid="receipt-list" sx={{ display: 'grid', gap: 1.5, minWidth: 0 }}>
      <Box sx={{ display: 'flex', gap: 1, flexWrap: 'wrap', alignItems: 'center' }}>
        {canRecord ? <Button variant="contained" disabled={locked} onClick={onRecord}>Record receipt</Button> : null}
        <TextField
          label="Search receipts"
          value={search}
          size="small"
          onChange={(event) => {
            setPage(1);
            setSearch(event.target.value);
          }}
          sx={{ minWidth: 220 }}
        />
        {page > 1 ? <Button variant="outlined" onClick={() => setPage((current) => current - 1)}>Previous receipts</Button> : null}
        {page * 50 < totalCount ? <Button variant="outlined" onClick={() => setPage((current) => current + 1)}>Next receipts</Button> : null}
      </Box>
      <Typography sx={{ fontSize: tokens.size.body, color: 'text.secondary' }}>
        {canAllocate
          ? 'A receipt records money already received. Allocate it to that customer’s obligations, or leave it unapplied. Allocation does not move the account balance or mark work paid.'
          : 'A receipt records money already received. Allocating it to an obligation is not available with these permissions.'}
      </Typography>
      {loading ? <LoadingState label="Loading receipts" /> : null}
      {loadError ? <ErrorState title="Receipts could not be loaded" detail={loadError} onRetry={() => setReload((current) => current + 1)} /> : null}
      {!loading && !loadError && receipts.length === 0 ? <EmptyState title="No receipts yet." /> : null}
      {!loading && !loadError && receipts.length > 0 ? (
        <DataTable
          rows={receipts}
          getRowKey={(receipt) => receipt.id}
          emptyTitle="No receipts yet."
          columns={[
            { id: 'date', header: 'Date', render: (receipt) => receipt.businessOn ?? '' },
            { id: 'who', header: 'Receipt', render: (receipt) => (canSeeCustomer && receipt.customerName ? receipt.customerName : 'Customer receipt') },
            ...(canSeeAccount ? [{ id: 'account', header: 'Account', render: (receipt: CustomerReceipt) => receipt.accountName ?? '' }] : []),
            { id: 'amount', header: 'Amount', render: (receipt) => (receipt.amount ? `${formatStoredDecimal(receipt.amount)} AMD` : '') },
            { id: 'effect', header: 'Effect', render: (receipt) => receipt.effect ?? '' },
            { id: 'open', header: 'Details', render: (receipt) => <Button size="small" disabled={locked} onClick={() => onOpen(receipt)}>Open</Button> },
          ]}
        />
      ) : null}
    </Box>
  );
}

export function ReceiptDraftPanel({
  accountClient,
  receiptClient,
  canAllocate = false,
  onActivity,
  onClose,
  onRecorded,
}: {
  accountClient: AccountsClient;
  receiptClient: ReceiptsClient;
  canAllocate?: boolean;
  onActivity: (activity: DraftActivity) => void;
  onClose: () => void;
  onRecorded: (receipt: CustomerReceipt) => void;
}) {
  const keyRef = useRef(crypto.randomUUID());
  const pending = useRef<ReceiptDraft | null>(null);
  const inflight = useRef(false);
  const [accounts, setAccounts] = useState<Account[]>([]);
  const [accountId, setAccountId] = useState('');
  const [customerQuery, setCustomerQuery] = useState('');
  const [customers, setCustomers] = useState<ReceiptCustomer[]>([]);
  const [customer, setCustomer] = useState<ReceiptCustomer | null>(null);
  const [amount, setAmount] = useState('');
  const [businessOn, setBusinessOn] = useState('');
  const [note, setNote] = useState('');
  const [confirmed, setConfirmed] = useState(false);
  const [obligations, setObligations] = useState<EligibleObligation[]>([]);
  const [obligationId, setObligationId] = useState('');
  const [allocationAmount, setAllocationAmount] = useState('');
  const [fields, setFields] = useState<Record<string, string>>({});
  const [error, setError] = useState<string | null>(null);
  const [submitting, setSubmitting] = useState(false);
  const [uncertain, setUncertain] = useState(false);
  const [reused, setReused] = useState(false);
  const [checking, setChecking] = useState(false);
  const [cancelAsked, setCancelAsked] = useState(false);
  const dirty = accountId !== '' || customer !== null || customerQuery.trim() !== '' || amount.trim() !== '' || businessOn !== '' || note.trim() !== '' || confirmed || allocationAmount.trim() !== '';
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

  useEffect(() => {
    let cancelled = false;
    void receiptClient.searchCustomers(customerQuery).then(
      (result) => {
        if (!cancelled) {
          setCustomers(result.customers);
        }
      },
      () => {
        if (!cancelled) {
          setCustomers([]);
        }
      },
    );
    return () => {
      cancelled = true;
    };
  }, [customerQuery, receiptClient]);

  useEffect(() => {
    if (!canAllocate || !customer) {
      return undefined;
    }
    let cancelled = false;
    void receiptClient.customerObligations(customer.kind, customer.id).then(
      (result) => {
        if (!cancelled) {
          setObligations(result);
        }
      },
      () => {
        if (!cancelled) {
          setObligations([]);
        }
      },
    );
    return () => {
      cancelled = true;
    };
  }, [canAllocate, customer, receiptClient]);

  function discard() {
    pending.current = null;
    onClose();
  }

  function build(): ReceiptDraft | null {
    const next: Record<string, string> = {};
    if (accountId === '') {
      next.accountId = 'Choose an existing account.';
    }
    if (!customer) {
      next.customerId = 'Choose the company or the personal client.';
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
      next.receiptDeclared = 'Confirm that the money was received into this account on this date.';
    }
    const allocation = allocationAmount.trim();
    if (allocation !== '' && (!obligationId || !movementInRange(allocation))) {
      next.allocations = 'Choose an obligation and enter a whole AMD allocation.';
    }
    setFields(next);
    if (Object.keys(next).length > 0 || !customer) {
      return null;
    }
    return {
      accountId,
      customerKind: customer.kind,
      customerId: customer.id,
      amount: amount.trim(),
      currency: 'AMD',
      businessOn,
      note: note.trim() === '' ? null : note.trim(),
      receiptDeclared: true,
      allocations: allocation === '' ? undefined : [{ obligationId, amount: allocation }],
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
      const recorded = await receiptClient.create(draft, keyRef.current);
      pending.current = null;
      onRecorded(recorded);
    } catch (caught) {
      const failure = classifyReceiptFailure(caught);
      if (failure === 'uncertain') {
        setUncertain(true);
        setError(uncertainReceiptMessage);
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
      const recorded = await receiptClient.resolve(keyRef.current);
      pending.current = null;
      onRecorded(recorded);
    } catch (caught) {
      const failure = classifyReceiptFailure(caught);
      if (failure === 'reused' || (caught instanceof ApiRequestError && caught.status === 404)) {
        setError(fromReused ? reusedReceiptMissingMessage : receiptNotRecordedMessage);
        return;
      }
      setError(fromReused ? reusedReceiptUncheckedMessage : uncertainReceiptUncheckedMessage);
    } finally {
      setChecking(false);
    }
  }

  return (
    <DetailsActionPanel
      title="Record receipt"
      actions={<Button variant="outlined" disabled={locked} onClick={() => { if (dirty) { setCancelAsked(true); } else { discard(); } }}>Cancel</Button>}
    >
      <Box sx={{ display: 'grid', gap: 1.5 }}>
        <Typography sx={{ fontSize: tokens.size.body, color: 'text.secondary' }}>
          This records money already received. An initial allocation is optional. It does not change an agreed price or mark work paid.
        </Typography>
        <TextField select label="Account" value={accountId} disabled={locked} error={Boolean(fields.accountId)} helperText={fields.accountId} onChange={(event) => setAccountId(event.target.value)}>
          <MenuItem value="">Choose</MenuItem>
          {accounts.map((account) => <MenuItem key={account.id} value={account.id}>{account.name}</MenuItem>)}
        </TextField>
        <TextField
          label="Customer"
          value={customerQuery}
          disabled={locked}
          error={Boolean(fields.customerId)}
          helperText={fields.customerId || 'Search for the company or the personal client. A representative is not a personal customer unless that contact is also a client.'}
          onChange={(event) => setCustomerQuery(event.target.value)}
        />
        <Box role="listbox" aria-label="Customers" sx={{ display: 'grid', gap: 0.5, maxHeight: 160, overflow: 'auto' }}>
          {customers.map((item) => (
            <Button
              key={`${item.kind}-${item.id}`}
              variant={customer?.id === item.id ? 'contained' : 'outlined'}
              disabled={locked}
              onClick={() => {
                if (customer?.id === item.id && customer.kind === item.kind) return;
                setObligations([]);
                setObligationId('');
                setAllocationAmount('');
                setCustomer(item);
              }}
              sx={{ justifyContent: 'flex-start' }}
            >
              {item.name}{item.isActive ? '' : ' (inactive)'}
            </Button>
          ))}
        </Box>
        {customer ? <Typography sx={{ fontSize: tokens.size.body }}>Selected customer {customer.name}{customer.isActive ? '' : ' (inactive)'}</Typography> : null}
        {canAllocate && customer ? (
          <Box sx={{ display: 'grid', gap: 1 }}>
            <Typography sx={{ fontSize: tokens.size.body }}>Initial allocation is optional. Leave it blank to keep the receipt unapplied.</Typography>
            <ObligationChoices items={obligations} selected={obligationId} choose={setObligationId} locked={locked} initial />
            <TextField label="Initial allocation" value={allocationAmount} disabled={locked} error={Boolean(fields.allocations)} helperText={fields.allocations || 'Optional whole AMD amount for the selected obligation.'} onChange={(event) => setAllocationAmount(event.target.value)} slotProps={{ htmlInput: { inputMode: 'numeric' } }} />
          </Box>
        ) : null}
        <TextField label="Amount" value={amount} disabled={locked} error={Boolean(fields.amount)} helperText={fields.amount || amountMessage} onChange={(event) => setAmount(event.target.value)} slotProps={{ htmlInput: { inputMode: 'numeric' } }} />
        <TextField label="Business date" type="date" value={businessOn} disabled={locked} error={Boolean(fields.businessOn)} helperText={fields.businessOn || 'Enter the date the money was received. It is not filled in for you.'} onChange={(event) => setBusinessOn(event.target.value)} slotProps={{ inputLabel: { shrink: true } }} />
        <TextField label="Note" value={note} disabled={locked} error={Boolean(fields.note)} helperText={fields.note || 'Optional. Up to 500 characters.'} onChange={(event) => setNote(event.target.value)} />
        <FormControlLabel control={<Checkbox checked={confirmed} disabled={locked} onChange={(event) => setConfirmed(event.target.checked)} />} label={receiptDeclaration} />
        {fields.receiptDeclared ? <Typography role="alert" sx={{ fontSize: tokens.size.body }}>{fields.receiptDeclared}</Typography> : null}
        {error ? <Typography role="alert" sx={{ fontSize: tokens.size.body }}>{error}</Typography> : null}
        <Box sx={{ display: 'flex', gap: 1, flexWrap: 'wrap' }}>
          <Button variant="contained" disabled={checking || reused || (submitting && !uncertain)} onClick={() => void save()}>
            {submitting ? savingReceiptLabel : uncertain ? 'Retry the original receipt' : 'Record receipt'}
          </Button>
          {uncertain || reused ? <Button variant="outlined" disabled={checking} onClick={() => void lookup(reused)}>{checkReceiptLabel}</Button> : null}
        </Box>
      </Box>
      <Dialog open={cancelAsked || guard.pendingTo !== null} onClose={() => { setCancelAsked(false); guard.stay(); }}>
        <DialogContent><Typography>Leave this draft? Unsaved edits will be discarded.</Typography></DialogContent>
        <DialogActions>
          <Button variant="outlined" onClick={() => { setCancelAsked(false); guard.stay(); }}>Stay</Button>
          <Button variant="contained" onClick={() => { setCancelAsked(false); if (guard.pendingTo) { guard.leave(); } else { discard(); } }}>Leave</Button>
        </DialogActions>
      </Dialog>
    </DetailsActionPanel>
  );
}

export function ReceiptDetails({
  receipt,
  canCorrect,
  canAllocate = false,
  accountClient,
  receiptClient,
  onActivity,
  onClose,
  onChanged,
}: {
  receipt: CustomerReceipt;
  canCorrect: boolean;
  canAllocate?: boolean;
  accountClient: AccountsClient;
  receiptClient: ReceiptsClient;
  onActivity: (activity: DraftActivity) => void;
  onClose: () => void;
  onChanged: (receipt: CustomerReceipt) => void;
}) {
  const [mode, setMode] = useState<'void' | 'replace' | null>(null);
  const [dirty, setDirty] = useState(false);
  const [locked, setLocked] = useState(false);
  const [pendingClose, setPendingClose] = useState(false);
  const guard = useLeaveGuard(dirty || locked);
  const current = receipt.isCurrent === true;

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
    <DetailsActionPanel title="Receipt" actions={<Button variant="outlined" disabled={locked} onClick={requestClose}>Close</Button>}>
      <Box sx={{ display: 'grid', gap: 1 }}>
        <Typography sx={{ fontSize: tokens.size.body }}>
          {receipt.businessOn} · {receipt.amount ? `${formatStoredDecimal(receipt.amount)} AMD` : ''}{receipt.accountName ? ` · ${receipt.accountName}` : ''}
        </Typography>
        {receipt.customerName ? <Typography sx={{ fontSize: tokens.size.body }}>Customer {receipt.customerName}{receipt.customerIsActive === false ? ' (inactive)' : ''}</Typography> : <Typography sx={{ fontSize: tokens.size.body }}>Customer receipt</Typography>}
        {receipt.note ? <Typography sx={{ fontSize: tokens.size.body }}>Note {receipt.note}</Typography> : null}
        {receipt.allocatedAmount != null ? <Typography sx={{ fontSize: tokens.size.body }}>Allocated {formatStoredDecimal(receipt.allocatedAmount)} AMD</Typography> : null}
        {receipt.unappliedAmount != null ? <Typography sx={{ fontSize: tokens.size.body }}>Unapplied {formatStoredDecimal(receipt.unappliedAmount)} AMD</Typography> : receipt.customerName || receipt.effect !== 'Customer receipt' ? <Typography sx={{ fontSize: tokens.size.body }}>{receipt.effect}</Typography> : null}
        {canAllocate && current && mode === null ? (
          <ReceiptAllocationForm receipt={receipt} client={receiptClient} onDirty={setDirty} onLocked={setLocked} onChanged={onChanged} />
        ) : null}
        {receipt.declaration ? <Typography sx={{ fontSize: tokens.size.body }}>{receipt.declaration}</Typography> : null}
        {receipt.state === 'current' ? <Typography sx={{ fontSize: tokens.size.body }}>This record is current.</Typography> : null}
        {receipt.state === 'superseded' ? <Typography sx={{ fontSize: tokens.size.body }}>This original is superseded. Earlier records in the chain are not restored.</Typography> : null}
        {receipt.state === 'voided' ? <Typography sx={{ fontSize: tokens.size.body }}>This record is voided. Earlier records in the chain are not restored.</Typography> : null}
        {receipt.chain?.map((entry) => (
          <Typography key={entry.receiptId} sx={{ fontSize: tokens.size.body }}>
            {entry.state === 'current' ? 'Current' : entry.state === 'voided' ? 'Void' : 'Superseded'}
            {entry.businessOn ? ` · ${entry.businessOn}` : ''}
            {entry.amount ? ` · ${formatStoredDecimal(entry.amount)} AMD` : ''}
            {entry.accountName ? ` · ${entry.accountName}` : ''}
          </Typography>
        ))}
        {canCorrect && current && mode === null ? (
          <Box sx={{ display: 'flex', gap: 1, flexWrap: 'wrap' }}>
            <Button variant="outlined" disabled={dirty || locked} onClick={() => setMode('void')}>Void this incorrect receipt</Button>
            <Button variant="outlined" disabled={dirty || locked} onClick={() => setMode('replace')}>Replace with corrected facts</Button>
          </Box>
        ) : null}
        {canCorrect && current && mode !== null ? (
          <ReceiptCorrectionForm
            mode={mode}
            receipt={receipt}
            accountClient={accountClient}
            receiptClient={receiptClient}
            onDirty={setDirty}
            onLocked={setLocked}
            onCancel={() => setMode(null)}
            onChanged={(next) => {
              setMode(null);
              setDirty(false);
              setLocked(false);
              onChanged(next);
            }}
          />
        ) : null}
      </Box>
      <Dialog open={pendingClose || guard.pendingTo !== null} onClose={() => { setPendingClose(false); guard.stay(); }}>
        <DialogContent><Typography>Leave this draft? Unsaved edits will be discarded.</Typography></DialogContent>
        <DialogActions>
          <Button variant="outlined" onClick={() => { setPendingClose(false); guard.stay(); }}>Stay</Button>
          <Button variant="contained" onClick={() => { setPendingClose(false); if (guard.pendingTo) { guard.leave(); } else { onClose(); } }}>Leave</Button>
        </DialogActions>
      </Dialog>
    </DetailsActionPanel>
  );
}

const documentKinds = { order: 'Standalone order', project: 'Project', customerDebt: 'Independent opening debt' };

function ObligationChoices({ items, selected, choose, locked, initial = false }: {
  items: EligibleObligation[];
  selected: string;
  choose: (id: string) => void;
  locked: boolean;
  initial?: boolean;
}) {
  return items.filter(item => !initial || item.canAllocate).map(item => {
    const doc = item.document;
    if (!doc?.reference || !documentKinds[doc.kind]) {
      return <Typography key={item.obligationId} variant="body2">Document reference unavailable. Cannot select this obligation.</Typography>;
    }
    return <Button key={item.obligationId} variant={selected === item.obligationId ? 'contained' : 'outlined'}
      aria-pressed={selected === item.obligationId} disabled={locked} onClick={() => choose(item.obligationId)}
      sx={{ justifyContent: 'flex-start', textAlign: 'left', overflowWrap: 'anywhere' }}>
      {documentKinds[doc.kind]} · {doc.reference}{doc.title && ` · ${doc.title}`} · Remaining {formatStoredDecimal(item.remainingAmount)} AMD
      {!initial && ` · Here ${formatStoredDecimal(item.allocatedHere)} AMD${item.canAllocate ? '' : ' · not open for a new allocation'}`}
    </Button>;
  });
}

function ReceiptAllocationForm({
  receipt,
  client,
  onDirty,
  onLocked,
  onChanged,
}: {
  receipt: CustomerReceipt;
  client: ReceiptsClient;
  onDirty: (dirty: boolean) => void;
  onLocked: (locked: boolean) => void;
  onChanged: (receipt: CustomerReceipt) => void;
}) {
  const keyRef = useRef(crypto.randomUUID());
  const [obligations, setObligations] = useState<EligibleObligation[]>([]);
  const [obligationId, setObligationId] = useState('');
  const [amount, setAmount] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [uncertain, setUncertain] = useState(false);
  const dirty = amount.trim() !== '';
  const locked = busy || uncertain;

  useEffect(() => {
    onDirty(dirty);
    onLocked(locked);
  }, [dirty, locked, onDirty, onLocked]);

  useEffect(() => {
    let cancelled = false;
    void client.obligations(receipt.id).then(
      (result) => {
        if (!cancelled) {
          setObligations(result);
        }
      },
      (caught: unknown) => {
        if (!cancelled) {
          setObligations([]);
          setError(failureMessage(caught));
        }
      },
    );
    return () => {
      cancelled = true;
    };
  }, [client, receipt.id, receipt.allocationVersion]);

  async function submit(action: 'allocate' | 'release') {
    if (!obligations.some(item => item.obligationId === obligationId && item.document?.reference)) {
      setError('Choose an identified obligation.');
      return;
    }
    if (locked || !movementInRange(amount)) {
      setError(amountMessage);
      return;
    }
    setBusy(true);
    setError(null);
    try {
      const next = await client.allocate(receipt.id, action, obligationId, amount.trim(), keyRef.current);
      keyRef.current = crypto.randomUUID();
      setAmount('');
      setUncertain(false);
      onChanged(next);
    } catch (caught) {
      const failure = classifyReceiptFailure(caught);
      if (failure === 'uncertain' || failure === 'reused') {
        setUncertain(true);
        setError(uncertainReceiptMessage);
        return;
      }
      keyRef.current = crypto.randomUUID();
      const details = fieldErrors(caught);
      setError(Object.values(details)[0] || failureMessage(caught));
    } finally {
      setBusy(false);
    }
  }

  async function lookup() {
    setBusy(true);
    setError(null);
    try {
      const next = await client.resolveAllocation(keyRef.current);
      keyRef.current = crypto.randomUUID();
      setAmount('');
      setUncertain(false);
      onChanged(next);
    } catch {
      setError(uncertainReceiptUncheckedMessage);
    } finally {
      setBusy(false);
    }
  }

  return (
    <Box sx={{ display: 'grid', gap: 1 }}>
      <Typography sx={{ fontSize: tokens.size.body, color: 'text.secondary' }}>
        Allocation applies this receipt to an obligation. Release makes that amount unapplied again. Neither one moves account money.
      </Typography>
      <ObligationChoices items={obligations} selected={obligationId} choose={setObligationId} locked={locked} />
      <TextField label="Allocation amount" value={amount} disabled={locked} onChange={(event) => setAmount(event.target.value)} helperText={amountMessage} slotProps={{ htmlInput: { inputMode: 'numeric' } }} />
      <Box sx={{ display: 'flex', gap: 1, flexWrap: 'wrap' }}>
        <Button variant="contained" disabled={locked} onClick={() => void submit('allocate')}>Allocate</Button>
        <Button variant="outlined" disabled={locked} onClick={() => void submit('release')}>Release</Button>
        {uncertain ? <Button variant="outlined" disabled={busy} onClick={() => void lookup()}>{checkReceiptLabel}</Button> : null}
      </Box>
      {error ? <Typography role="alert" sx={{ fontSize: tokens.size.body }}>{error}</Typography> : null}
    </Box>
  );
}

function ReceiptCorrectionForm({
  mode,
  receipt,
  accountClient,
  receiptClient,
  onDirty,
  onLocked,
  onCancel,
  onChanged,
}: {
  mode: 'void' | 'replace';
  receipt: CustomerReceipt;
  accountClient: AccountsClient;
  receiptClient: ReceiptsClient;
  onDirty: (dirty: boolean) => void;
  onLocked: (locked: boolean) => void;
  onCancel: () => void;
  onChanged: (receipt: CustomerReceipt) => void;
}) {
  const keyRef = useRef(crypto.randomUUID());
  const pending = useRef<ReceiptCorrectionDraft | null>(null);
  const inflight = useRef(false);
  const [accounts, setAccounts] = useState<Account[]>([]);
  const [accountId, setAccountId] = useState('');
  const [customerQuery, setCustomerQuery] = useState('');
  const [customers, setCustomers] = useState<ReceiptCustomer[]>([]);
  const [customer, setCustomer] = useState<ReceiptCustomer | null>(null);
  const [amount, setAmount] = useState('');
  const [businessOn, setBusinessOn] = useState('');
  const [note, setNote] = useState('');
  const [reason, setReason] = useState('');
  const [confirmed, setConfirmed] = useState(false);
  const [outstandingConfirmed, setOutstandingConfirmed] = useState(false);
  const [fields, setFields] = useState<Record<string, string>>({});
  const [error, setError] = useState<string | null>(null);
  const [submitting, setSubmitting] = useState(false);
  const [uncertain, setUncertain] = useState(false);
  const [reused, setReused] = useState(false);
  const [checking, setChecking] = useState(false);
  const dirty = reason.trim() !== '' || confirmed || outstandingConfirmed || (mode === 'replace' && (accountId !== '' || customer !== null || amount.trim() !== '' || businessOn !== '' || note.trim() !== ''));
  const locked = submitting || uncertain || reused || checking;

  function forgetOutstandingConfirmation() {
    setOutstandingConfirmed(false);
    setFields((current) => {
      if (!current.outstandingConfirmed) {
        return current;
      }
      const next = { ...current };
      delete next.outstandingConfirmed;
      return next;
    });
  }

  useEffect(() => {
    onDirty(dirty);
    onLocked(locked);
  }, [dirty, locked, onDirty, onLocked]);

  useEffect(() => {
    let cancelled = false;
    void accountClient.list('', 100).then(
      (result) => {
        if (!cancelled) {
          setAccounts(result.accounts);
        }
      },
      () => undefined,
    );
    return () => {
      cancelled = true;
    };
  }, [accountClient]);

  useEffect(() => {
    if (mode !== 'replace') {
      return undefined;
    }
    let cancelled = false;
    void receiptClient.searchCustomers(customerQuery).then(
      (result) => {
        if (!cancelled) {
          setCustomers(result.customers);
        }
      },
      () => undefined,
    );
    return () => {
      cancelled = true;
    };
  }, [customerQuery, mode, receiptClient]);

  function build(): ReceiptCorrectionDraft | null {
    const next: Record<string, string> = {};
    if (reason.trim().length < 1 || reason.trim().length > 500) {
      next.reason = 'Enter a reason up to 500 characters.';
    }
    if (!confirmed) {
      next.correctionDeclared = 'Confirm that this corrects a recording mistake and does not mean the money moved again.';
    }
    if (mode === 'replace') {
      if (accountId === '') {
        next.accountId = 'Choose an existing account.';
      }
      if (!customer) {
        next.customerId = 'Choose the company or the personal client.';
      }
      if (!movementInRange(amount)) {
        next.amount = amountMessage;
      }
      if (!/^\d{4}-\d{2}-\d{2}$/.test(businessOn)) {
        next.businessOn = 'Enter the business date.';
      }
    }
    setFields(next);
    if (Object.keys(next).length > 0) {
      return null;
    }
    return {
      targetReceiptId: receipt.id,
      action: mode,
      accountId: mode === 'replace' ? accountId : null,
      customerKind: mode === 'replace' && customer ? customer.kind : null,
      customerId: mode === 'replace' && customer ? customer.id : null,
      amount: mode === 'replace' ? amount.trim() : null,
      businessOn: mode === 'replace' ? businessOn : null,
      note: mode === 'replace' && note.trim() !== '' ? note.trim() : null,
      reason: reason.trim(),
      correctionDeclared: true,
      outstandingConfirmed,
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
      const correction = await receiptClient.correct(draft, keyRef.current);
      const nextId = correction.replacementReceiptId ?? receipt.id;
      const next = await receiptClient.read(nextId);
      pending.current = null;
      onChanged(next);
    } catch (caught) {
      const failure = classifyReceiptFailure(caught);
      if (failure === 'uncertain') {
        setUncertain(true);
        setError(uncertainReceiptCorrectionMessage);
        return;
      }
      if (failure === 'reused') {
        setReused(true);
        await lookup();
        return;
      }
      pending.current = null;
      const nextFields = fieldErrors(caught);
      if (!nextFields.outstandingConfirmed) {
        setOutstandingConfirmed(false);
      }
      setFields(nextFields);
      setError(failureMessage(caught));
    } finally {
      inflight.current = false;
      setSubmitting(false);
    }
  }

  async function lookup() {
    setChecking(true);
    setError(null);
    try {
      const correction = await receiptClient.resolveCorrection(keyRef.current);
      const nextId = correction.replacementReceiptId ?? receipt.id;
      onChanged(await receiptClient.read(nextId));
    } catch {
      setError(uncertainReceiptUncheckedMessage);
    } finally {
      setChecking(false);
    }
  }

  return (
    <Box sx={{ display: 'grid', gap: 1.5 }}>
      <Typography sx={{ fontSize: tokens.size.body, color: 'text.secondary' }}>
        This corrects a recording mistake. It does not refund the money and it does not record a second payment.
      </Typography>
      {mode === 'replace' ? (
        <>
          <TextField select label="Replacement account" value={accountId} disabled={locked} error={Boolean(fields.accountId)} helperText={fields.accountId} onChange={(event) => { setAccountId(event.target.value); forgetOutstandingConfirmation(); }}>
            <MenuItem value="">Choose</MenuItem>
            {accounts.map((account) => <MenuItem key={account.id} value={account.id}>{account.name}</MenuItem>)}
          </TextField>
          <TextField label="Replacement customer" value={customerQuery} disabled={locked} error={Boolean(fields.customerId)} helperText={fields.customerId} onChange={(event) => { setCustomerQuery(event.target.value); forgetOutstandingConfirmation(); }} />
          <Box sx={{ display: 'grid', gap: 0.5, maxHeight: 160, overflow: 'auto' }}>
            {customers.map((item) => (
              <Button key={`${item.kind}-${item.id}`} variant={customer?.id === item.id ? 'contained' : 'outlined'} disabled={locked} onClick={() => { setCustomer(item); forgetOutstandingConfirmation(); }} sx={{ justifyContent: 'flex-start' }}>
                {item.name}{item.isActive ? '' : ' (inactive)'}
              </Button>
            ))}
          </Box>
          <TextField label="Replacement amount" value={amount} disabled={locked} error={Boolean(fields.amount)} helperText={fields.amount || amountMessage} onChange={(event) => { setAmount(event.target.value); forgetOutstandingConfirmation(); }} slotProps={{ htmlInput: { inputMode: 'numeric' } }} />
          <TextField label="Replacement business date" type="date" value={businessOn} disabled={locked} error={Boolean(fields.businessOn)} helperText={fields.businessOn || 'Enter the replacement business date. It is not filled in for you.'} onChange={(event) => { setBusinessOn(event.target.value); forgetOutstandingConfirmation(); }} slotProps={{ inputLabel: { shrink: true } }} />
          <TextField label="Replacement note" value={note} disabled={locked} onChange={(event) => { setNote(event.target.value); forgetOutstandingConfirmation(); }} />
        </>
      ) : null}
      <TextField label="Reason" value={reason} disabled={locked} error={Boolean(fields.reason)} helperText={fields.reason} onChange={(event) => { setReason(event.target.value); forgetOutstandingConfirmation(); }} />
      <FormControlLabel control={<Checkbox checked={confirmed} disabled={locked} onChange={(event) => setConfirmed(event.target.checked)} />} label={receiptCorrectionDeclaration} />
      {fields.outstandingConfirmed ? (
        <FormControlLabel control={<Checkbox checked={outstandingConfirmed} disabled={locked} onChange={(event) => setOutstandingConfirmed(event.target.checked)} />} label="Confirm that finished work would be left outstanding. This does not mark the work unpaid or reopen production." />
      ) : null}
      {fields.correctionDeclared ? <Typography role="alert" sx={{ fontSize: tokens.size.body }}>{fields.correctionDeclared}</Typography> : null}
      {fields.keptAllocations ? <Typography role="alert" sx={{ fontSize: tokens.size.body }}>{fields.keptAllocations}</Typography> : null}
      {error ? <Typography role="alert" sx={{ fontSize: tokens.size.body }}>{error}</Typography> : null}
      <Box sx={{ display: 'flex', gap: 1, flexWrap: 'wrap' }}>
        <Button variant="contained" disabled={checking || reused || (submitting && !uncertain)} onClick={() => void save()}>
          {submitting ? savingReceiptCorrectionLabel : uncertain ? 'Retry the original correction' : mode === 'void' ? 'Void this incorrect receipt' : 'Replace this incorrect receipt'}
        </Button>
        {uncertain || reused ? <Button variant="outlined" disabled={checking} onClick={() => void lookup()}>{checkReceiptCorrectionLabel}</Button> : null}
        <Button variant="outlined" disabled={locked} onClick={onCancel}>Cancel</Button>
      </Box>
    </Box>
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
  return Object.fromEntries(Object.entries(error.errors).map(([field, messages]) => [field, messages[0] ?? '']));
}
