import { useEffect, useRef, useState } from 'react';
import { SyntheticNotice } from './financeProfile';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Checkbox from '@mui/material/Checkbox';
import FormControlLabel from '@mui/material/FormControlLabel';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import { ApiRequestError, fieldError } from '../api/client';
import { isWholeAmd } from '../purchasing/decimalText';
import { formatStoredDecimal } from '../../shared/money/formatStoredDecimal';
import { tokens } from '../../theme/tokens';
import type { AccountsClient } from './accountClient';
import {
  classifyCustomerRefundCorrectionFailure,
  customerRefundCorrectionDeclaration as declaration,
} from './customerRefundCorrectionRecovery';
import type { ReimbursementPage, ReimbursementPayoutClient } from './reimbursementPayoutClient';
import {
  reimbursementCorrectionClient,
  type ReimbursementCorrectionClient,
  type ReimbursementCorrectionList,
  type ReimbursementCorrectionReceipt,
  type ReimbursementCorrectionRequest,
  type ReimbursementPayoutEntry,
} from './reimbursementPayoutCorrectionClient';

const title = 'Correct a recorded reimbursement payout';
const checkLabel = 'Check whether the correction was recorded';
const refreshLabel = 'Refresh correction figures';
const staleMessage = 'The selected payout record changed. Review the current entry and start a new draft.';
const uncertainMessage = 'The correction could not yet be confirmed. Check the original request before starting another correction.';
const notFoundMessage = 'No receipt was found yet. Check again or retry the same correction.';
const refreshMessage = 'Correction recorded; current reimbursement figures, account balances, or history could not be refreshed.';

type HeldCorrection = {
  request: ReimbursementCorrectionRequest;
  reimbursementId: string;
  payoutId: string;
  originalAccountId: string | null;
};

type Submission =
  | { state: 'unresolved'; held: HeldCorrection; canRetry: boolean }
  | { state: 'recorded'; held: HeldCorrection; receipt: ReimbursementCorrectionReceipt };

type Draft = { action: string; accountId: string; amount: string; businessOn: string; reason: string; confirmed: boolean };
const emptyDraft: Draft = { action: '', accountId: '', amount: '', businessOn: '', reason: '', confirmed: false };

export function ReimbursementPayoutCorrection({
  payouts,
  client = reimbursementCorrectionClient,
  accounts,
  onCorrected,
  onDirtyChange,
  onHoldChange,
}: {
  payouts: ReimbursementPayoutClient;
  client?: ReimbursementCorrectionClient;
  accounts: AccountsClient;
  onCorrected: (accountIds: string[], figures: ReimbursementCorrectionList) => Promise<void>;
  onDirtyChange: (dirty: boolean) => void;
  onHoldChange: (message: string | null) => void;
}) {
  const [open, setOpen] = useState(false);
  const [search, setSearch] = useState('');
  const [page, setPage] = useState(1);
  const [choices, setChoices] = useState<ReimbursementPage | null>(null);
  const [reimbursementId, setReimbursementId] = useState('');
  const [list, setList] = useState<ReimbursementCorrectionList | null>(null);
  const [payoutId, setPayoutId] = useState('');
  const [draft, setDraft] = useState<Draft>(emptyDraft);
  const [funding, setFunding] = useState<{ id: string; name: string }[]>([]);
  const [accountSearch, setAccountSearch] = useState('');
  const [lookupError, setLookupError] = useState<string | null>(null);
  const [accountError, setAccountError] = useState(false);
  const [detailError, setDetailError] = useState(false);
  const [lookupRetry, setLookupRetry] = useState(0);
  const [detailRetry, setDetailRetry] = useState(0);
  const [fundingRetry, setFundingRetry] = useState(0);
  const [error, setError] = useState<string | null>(null);
  const [submission, setSubmission] = useState<Submission | null>(null);
  const [receipt, setReceipt] = useState<ReimbursementCorrectionReceipt | null>(null);
  const [busy, setBusy] = useState(false);
  const inflight = useRef(false);

  const dirty = draft.action !== '' || draft.reason.trim() !== '' || draft.confirmed;
  const locked = busy || submission !== null;
  const holdMessage = submission?.state === 'recorded' ? refreshMessage
    : locked ? 'This reimbursement payout correction is unresolved. Stay here until it is confirmed.' : null;
  const replacing = draft.action === 'replace';
  const selected = list?.entries.find((entry) => entry.payoutId === payoutId);

  function searchApprovals() {
    return payouts.list({ search: search.trim(), page, outstandingOnly: false });
  }

  useEffect(() => {
    if (!open) return;
    let live = true;
    void payouts.list({ search: search.trim(), page, outstandingOnly: false }).then(
      (result) => { if (live) setChoices(result); },
      () => { if (live) setLookupError('Reimbursements could not be loaded.'); },
    );
    return () => { live = false; };
  }, [lookupRetry, open, page, payouts, search]);

  useEffect(() => {
    if (!reimbursementId) return;
    let live = true;
    void client.read(reimbursementId).then(
      (result) => { if (live) setList(result); },
      () => { if (live) setDetailError(true); },
    );
    return () => { live = false; };
  }, [client, detailRetry, reimbursementId]);

  useEffect(() => {
    if (!replacing) return;
    let live = true;
    void accounts.list(accountSearch, 100).then(
      (result) => {
        if (live) {
          setFunding(result.accounts.filter((item) => item.currency === 'AMD' && (item.kind === 'cash' || item.kind === 'bank')));
          setAccountError(false);
        }
      },
      () => { if (live) setAccountError(true); },
    );
    return () => { live = false; };
  }, [accountSearch, accounts, fundingRetry, replacing]);

  useEffect(() => { onDirtyChange(dirty && !locked); }, [dirty, locked, onDirtyChange]);
  useEffect(() => { onHoldChange(holdMessage); }, [holdMessage, onHoldChange]);

  function resetDraft() {
    setDraft(emptyDraft);
    setFunding([]);
    setAccountSearch('');
    setAccountError(false);
  }

  function chooseReimbursement(id: string) {
    setReimbursementId(id);
    setList(null);
    setPayoutId('');
    setDetailError(false);
    setError(null);
  }

  function changeSearch(term: string, nextPage: number) {
    chooseReimbursement('');
    setChoices(null);
    setLookupError(null);
    setSearch(term);
    setPage(nextPage);
  }

  function edit(values: Partial<Draft>) {
    setDraft((previous) => ({ ...previous, confirmed: false, ...values }));
  }

  async function run(operation: () => Promise<void>) {
    if (inflight.current) return;
    inflight.current = true;
    setBusy(true);
    setError(null);
    try {
      await operation();
    } finally {
      inflight.current = false;
      setBusy(false);
    }
  }

  function showChanged(current: ReimbursementCorrectionList | null) {
    setList(current);
    setDetailError(current === null);
    setPayoutId('');
    resetDraft();
    setError(staleMessage);
  }

  async function refreshRecorded(recorded: Extract<Submission, { state: 'recorded' }>) {
    const { held, receipt: saved } = recorded;
    const accountIds = [held.originalAccountId, saved.accountId].filter((id): id is string => id !== null);
    try {
      const [current, pageResult] = await Promise.all([client.read(held.reimbursementId), searchApprovals()]);
      await onCorrected([...new Set(accountIds)], current);
      setList(current);
      setChoices(pageResult);
      setSubmission(null);
    } catch {
      setError(refreshMessage);
    }
  }

  async function accept(found: ReimbursementCorrectionReceipt, held: HeldCorrection) {
    if (!matchesHeld(found, held)) {
      setError(uncertainMessage);
      return;
    }
    const recorded = { state: 'recorded', held, receipt: found } as const;
    setSubmission(recorded);
    setReceipt(found);
    setList(null);
    setPayoutId('');
    resetDraft();
    await refreshRecorded(recorded);
  }

  async function submit() {
    if (locked || !selected || selected.voided) return;
    const { action, accountId, businessOn } = draft;
    const amount = draft.amount.trim();
    const reason = draft.reason.trim();
    if (action !== 'void' && action !== 'replace') {
      setError('Choose void or replace.');
      return;
    }
    if (action === 'replace' && (!funding.some((account) => account.id === accountId)
      || !isWholeAmd(amount, false) || !/^\d{4}-\d{2}-\d{2}$/.test(businessOn))) {
      setError('Choose an AMD account and enter a positive whole AMD amount and an explicit business date.');
      return;
    }
    if (reason.length < 1 || reason.length > 500 || !draft.confirmed) {
      setError('Enter a reason of 1 to 500 characters and confirm the recording mistake.');
      return;
    }
    const target = selected.targetPayoutId && !selected.targetCorrectionId ? { targetPayoutId: selected.targetPayoutId }
      : selected.targetCorrectionId && !selected.targetPayoutId ? { targetCorrectionId: selected.targetCorrectionId } : null;
    if (!target) return;

    await run(async () => {
      let latest: ReimbursementCorrectionList;
      try {
        latest = await client.read(reimbursementId);
      } catch {
        setError('The current payout could not be checked. No correction was sent.');
        return;
      }
      const current = latest.entries.find((entry) => entry.payoutId === selected.payoutId);
      if (!current || current.voided || current.targetPayoutId !== selected.targetPayoutId
        || current.targetCorrectionId !== selected.targetCorrectionId) {
        showChanged(latest);
        return;
      }
      const held: HeldCorrection = {
        reimbursementId, payoutId: selected.payoutId, originalAccountId: current.accountId,
        request: {
          ...target, idempotencyKey: crypto.randomUUID(), reason, correctionDeclared: true,
          ...(action === 'void' ? { action } : { action, accountId, amount, businessOn }),
        },
      };
      setReceipt(null);
      await send(held);
    });
  }

  async function send(held: HeldCorrection) {
    setSubmission({ state: 'unresolved', held, canRetry: false });
    let result: ReimbursementCorrectionReceipt;
    try {
      result = await client.correct(held.request);
    } catch (caught) {
      if (classifyCustomerRefundCorrectionFailure(caught) !== 'rejected'
        || (caught instanceof ApiRequestError && caught.status === 401)) {
        setError(uncertainMessage);
        return;
      }
      setSubmission(null);
      if (fieldError(caught, 'targetPayoutId') || fieldError(caught, 'targetCorrectionId')) {
        showChanged(await client.read(held.reimbursementId).catch(() => null));
      } else {
        setError(['accountId', 'amount', 'businessOn', 'reason', 'action', 'correctionDeclared']
          .map((field) => fieldError(caught, field)).find(Boolean) ?? 'This correction could not be recorded.');
      }
      return;
    }
    await accept(result, held);
  }

  async function check(held: HeldCorrection) {
    await run(async () => {
      setSubmission({ state: 'unresolved', held, canRetry: false });
      let found: ReimbursementCorrectionReceipt;
      try {
        found = await client.resolve(held.request.idempotencyKey);
      } catch (caught) {
        if (caught instanceof ApiRequestError && caught.status === 404) {
          setSubmission({ state: 'unresolved', held, canRetry: true });
          setError(notFoundMessage);
        } else {
          setError(uncertainMessage);
        }
        return;
      }
      await accept(found, held);
    });
  }

  return (
    <Box component="section" aria-label={title} sx={{ display: 'grid', gridTemplateColumns: 'minmax(0, 1fr)', gap: 1, p: 1, border: 1, borderColor: 'divider', borderRadius: 1 }}>
      {!open ? (
        <Box><Button variant="outlined" onClick={() => setOpen(true)}>{title}</Button></Box>
      ) : (
        <>
          <Typography component="h2" sx={{ fontSize: tokens.size.body, fontWeight: 700 }}>{title}</Typography>
          <Typography variant="body2">
            <SyntheticNotice />Correct what was recorded for a payout already made. This does not pay the employee again
            or record money the employee actually returned.
          </Typography>
          <TextField label="Find employee for correction" size="small" value={search} disabled={locked || dirty}
            onChange={(event) => changeSearch(event.target.value, 1)} />
          {choices ? (
            <>
              <Select label="Reimbursement to correct" value={reimbursementId} disabled={locked || dirty}
                placeholder="Choose an approved reimbursement" onChange={chooseReimbursement}>
                {choices.items.map((item) => (
                  <option key={item.reimbursementId} value={item.reimbursementId}>
                    {item.employeeName} · approved {item.approvedAt.slice(0, 10)} · {money(item.approved)} · Ref: {item.reimbursementId}
                  </option>
                ))}
              </Select>
              {choices.total === 0 ? <Typography variant="body2">No matching reimbursement approvals.</Typography> : null}
              {choices.total > choices.pageSize ? (
                <Box>
                  <Button disabled={locked || dirty || page === 1} onClick={() => changeSearch(search, page - 1)}>Previous reimbursements</Button>
                  <Button disabled={locked || dirty || page * choices.pageSize >= choices.total}
                    onClick={() => changeSearch(search, page + 1)}>Next reimbursements</Button>
                </Box>
              ) : null}
            </>
          ) : !lookupError ? <Typography role="status">Loading reimbursements…</Typography> : null}
          {list && submission?.state !== 'recorded' ? (
            <>
              <Figures figures={list} />
              {list.entries.some((entry) => entry.voided) ? <Typography variant="body2">Voided entries cannot be corrected again.</Typography> : null}
              {list.entries.some((entry) => !entry.voided) ? (
                <Select label="Current payout entry" value={payoutId} disabled={locked || dirty}
                  placeholder="Choose a recorded payout" onChange={(id) => { setPayoutId(id); setError(null); }}>
                  {list.entries.filter((entry) => !entry.voided).map((entry) => (
                    <option key={entry.payoutId} value={entry.payoutId}>{entryLabel(entry)}</option>
                  ))}
                </Select>
              ) : <Typography variant="body2">No current payout to correct.</Typography>}
            </>
          ) : reimbursementId && !detailError && submission?.state !== 'recorded' ? <Typography role="status">Loading recorded payouts…</Typography> : null}
          {selected && !selected.voided ? (
            <>
              <Select label="Correction action" value={draft.action} disabled={locked}
                placeholder="Choose void or replace" onChange={(action) => edit({ action, accountId: '', amount: '', businessOn: '' })}>
                <option value="void">Void — no payout should have been recorded</option>
                <option value="replace">Replace — record what was actually paid</option>
              </Select>
              {replacing ? (
                <>
                  <TextField label="Find replacement account" size="small" value={accountSearch} disabled={locked}
                    onChange={(event) => { setFunding([]); setAccountSearch(event.target.value); edit({ accountId: '' }); }} />
                  <Select label="Replacement account" value={draft.accountId} disabled={locked}
                    placeholder="Choose an AMD account" onChange={(accountId) => edit({ accountId })}>
                    {funding.map((account) => <option key={account.id} value={account.id}>{account.name}</option>)}
                  </Select>
                  <TextField label="Replacement amount (AMD)" size="small" value={draft.amount} disabled={locked}
                    onChange={(event) => edit({ amount: event.target.value })} />
                  <TextField label="Replacement business date" type="date" size="small" value={draft.businessOn} disabled={locked}
                    slotProps={{ inputLabel: { shrink: true } }} onChange={(event) => edit({ businessOn: event.target.value })} />
                </>
              ) : null}
              {draft.action ? (
                <>
                  <TextField label="Correction reason" size="small" multiline value={draft.reason} disabled={locked}
                    slotProps={{ htmlInput: { maxLength: 500 } }} onChange={(event) => edit({ reason: event.target.value })} />
                  <FormControlLabel label={declaration} control={<Checkbox checked={draft.confirmed} disabled={locked}
                    onChange={(_, confirmed) => edit({ confirmed })} />} />
                  <Box sx={{ display: 'flex', gap: 1, flexWrap: 'wrap' }}>
                    <Button variant="contained" disabled={locked || !draft.confirmed}
                      onClick={() => void submit()}>Record correction</Button>
                    <Button disabled={locked} onClick={() => { resetDraft(); setError(null); }}>Discard correction draft</Button>
                  </Box>
                </>
              ) : null}
            </>
          ) : null}
          {lookupError && <ReadError message={lookupError} disabled={locked}
            retry={() => { setLookupError(null); setLookupRetry((version) => version + 1); }} />}
          {detailError && <ReadError message="Recorded payouts could not be loaded." disabled={locked}
            retry={() => { setDetailError(false); setDetailRetry((version) => version + 1); }} />}
          {replacing && accountError && <ReadError message="Replacement accounts could not be loaded." disabled={locked}
            retry={() => { setAccountError(false); setFundingRetry((version) => version + 1); }} />}
          {receipt ? (
            <Box role="region" aria-label="Recorded correction receipt" sx={{ p: 1, border: 1, borderColor: 'divider', borderRadius: 1 }}>
              <Typography sx={{ fontWeight: 700 }}>{receipt.action === 'void' ? 'Payout voided' : 'Payout replaced'}</Typography>
              {receipt.amount && <Typography variant="body2">Replacement: {money(receipt.amount)} on {receipt.businessOn}</Typography>}
              <Typography variant="body2">Figures on confirmation:</Typography>
              <Figures figures={receipt} />
              <Typography variant="body2">Correction reference: {receipt.id}</Typography>
            </Box>
          ) : null}
          {error ? <Typography role="alert" variant="body2">{error}</Typography> : null}
          {submission?.state === 'unresolved' ? (
            <Box sx={{ display: 'flex', gap: 1, flexWrap: 'wrap' }}>
              <Button variant="outlined" disabled={busy} onClick={() => void check(submission.held)}>
                {submission.canRetry ? 'Check again' : checkLabel}
              </Button>
              {submission.canRetry && (
                <Button variant="outlined" disabled={busy} onClick={() => void run(() => send(submission.held))}>
                  Retry same correction
                </Button>
              )}
            </Box>
          ) : submission?.state === 'recorded' ? (
            <Box><Button variant="outlined" disabled={busy} onClick={() => void run(() => refreshRecorded(submission))}>{refreshLabel}</Button></Box>
          ) : null}
        </>
      )}
    </Box>
  );
}

function matchesHeld(found: ReimbursementCorrectionReceipt, held: HeldCorrection): boolean {
  const { request } = held;
  return found.reimbursementId === held.reimbursementId && found.payoutId === held.payoutId
    && found.targetPayoutId === ('targetPayoutId' in request ? request.targetPayoutId : null)
    && found.targetCorrectionId === ('targetCorrectionId' in request ? request.targetCorrectionId : null)
    && found.action === request.action && found.reason === request.reason && found.declaration === declaration
    && (request.action === 'replace'
      ? found.accountId === request.accountId && found.amount === request.amount && found.businessOn === request.businessOn
      : found.accountId === null && found.amount === null && found.businessOn === null);
}

function money(amount: string) {
  return `${formatStoredDecimal(amount)} AMD`;
}

function entryLabel(entry: ReimbursementPayoutEntry) {
  return `${entry.accountName ?? 'Account'} · ${entry.amount === null ? 'No amount' : money(entry.amount)} · ${entry.businessOn ?? 'No date'} · Ref: ${entry.payoutId}`;
}

function ReadError({ message, disabled, retry }: { message: string; disabled: boolean; retry: () => void }) {
  return (
    <Box>
      <Typography role="alert" variant="body2">{message}</Typography>
      <Button disabled={disabled} onClick={retry}>Retry loading choices</Button>
    </Box>
  );
}

function Figures({ figures }: { figures: Pick<ReimbursementCorrectionList, 'approvedAmount' | 'paidAmount' | 'remainingAmount'> }) {
  return (
    <Box>
      <Typography variant="body2">Approved reimbursement: {money(figures.approvedAmount)}</Typography>
      <Typography variant="body2">Recorded paid: {money(figures.paidAmount)}</Typography>
      <Typography variant="body2">Remaining due: {money(figures.remainingAmount)}</Typography>
    </Box>
  );
}

function Select({ label, placeholder, value, onChange, disabled, children }: {
  label: string;
  placeholder: string;
  value: string;
  onChange: (value: string) => void;
  disabled: boolean;
  children: React.ReactNode;
}) {
  return (
    <TextField select label={label} size="small" value={value} disabled={disabled}
      slotProps={{ select: { native: true }, inputLabel: { shrink: true }, htmlInput: { 'aria-label': label } }}
      onChange={(event) => onChange(event.target.value)}>
      <option value="">{placeholder}</option>
      {children}
    </TextField>
  );
}
