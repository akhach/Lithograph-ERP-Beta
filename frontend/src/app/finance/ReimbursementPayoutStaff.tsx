import { useCallback, useEffect, useImperativeHandle, useRef, useState, type Ref } from 'react';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Typography from '@mui/material/Typography';
import { ApiRequestError, failureMessage, fieldError, type CurrentUser } from '../api/client';
import { formatStoredDecimal } from '../../shared/money/formatStoredDecimal';
import { SyntheticNotice } from './financeProfile';
import { tokens } from '../../theme/tokens';
import { isWholeAmd } from '../purchasing/decimalText';
import type { Account } from './accountClient';
import {
  canRecordReimbursementPayout,
  reimbursementPayoutClient,
  type ReimbursementOption,
  type ReimbursementPayoutClient,
  type ReimbursementReceipt,
} from './reimbursementPayoutClient';
import type { ReimbursementCorrectionList } from './reimbursementPayoutCorrectionClient';
import {
  checkReimbursementPayoutLabel,
  classifyReimbursementPayoutFailure,
  recordReimbursementPayoutLabel,
  refreshReimbursementPayoutFiguresLabel,
  reimbursementPayoutDraftMessage,
  reimbursementPayoutFiguresUnreadableMessage,
  reimbursementPayoutForbiddenMessage,
  reimbursementPayoutLockedMessage,
  reimbursementPayoutMeaning,
  reimbursementPayoutNotice,
  reimbursementPayoutNotRecordedMessage,
  retryReimbursementPayoutLabel,
  reusedReimbursementPayoutMessage,
  uncertainReimbursementPayoutMessage,
} from './reimbursementPayoutRecovery';

type HeldPayout = {
  key: string;
  reimbursementId: string;
  accountId: string;
  amount: string;
  businessOn: string;
  recorded: boolean;
  receipt?: ReimbursementReceipt;
};

export type PayoutFiguresRefresh = {
  refresh: (figures: ReimbursementCorrectionList) => Promise<void>;
};

export function ReimbursementPayoutForm({
  accounts,
  client = reimbursementPayoutClient,
  canRecord,
  user,
  onRecorded,
  onDirtyChange,
  onHoldChange,
  refreshRef,
}: {
  accounts: Account[];
  client?: ReimbursementPayoutClient;
  canRecord?: boolean;
  user?: CurrentUser;
  onRecorded?: (receipt: ReimbursementReceipt) => void | Promise<void>;
  onDirtyChange?: (dirty: boolean) => void;
  onHoldChange?: (message: string | null) => void;
  refreshRef?: Ref<PayoutFiguresRefresh | null>;
}) {
  const allowed = canRecord ?? (user ? canRecordReimbursementPayout(user) : false);

  const [reimbursements, setReimbursements] = useState<ReimbursementOption[]>([]);
  const [loading, setLoading] = useState(false);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [page, setPage] = useState(1);
  const [total, setTotal] = useState(0);
  const [search, setSearch] = useState('');
  const [selectedId, setSelectedId] = useState('');
  const [chosenItem, setChosenItem] = useState<ReimbursementOption | null>(null);
  const [accountId, setAccountId] = useState('');
  const [amount, setAmount] = useState('');
  const [businessOn, setBusinessOn] = useState('');
  const [held, setHeld] = useState<HeldPayout | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [submitting, setSubmitting] = useState(false);
  const [figuresStale, setFiguresStale] = useState(false);
  const [unconfirmed, setUnconfirmed] = useState(false);
  const [confirmedReceipt, setConfirmedReceipt] = useState<ReimbursementReceipt | null>(null);
  const inflight = useRef(false);

  const fundingAccounts = accounts.filter((account) => account.currency === 'AMD');
  const dirty = selectedId !== '' || accountId !== '' || amount.trim() !== '' || businessOn !== '' || search.trim() !== '';
  const holdMessage = held?.recorded || figuresStale
    ? reimbursementPayoutFiguresUnreadableMessage
    : held
      ? reimbursementPayoutLockedMessage
      : null;
  const locked = submitting || held !== null || figuresStale;

  const loadList = useCallback(async (searchTerm: string, pageNum: number) => {
    const result = await client.list({
      search: searchTerm.trim() || undefined,
      page: pageNum,
      outstandingOnly: true,
    });
    setReimbursements(result.items);
    setTotal(result.total);
    setLoadError(null);
    return result;
  }, [client]);

  useImperativeHandle(refreshRef, () => ({
    async refresh(figures) {
      const result = await loadList(search, page);
      const clear = figures.remainingAmount === '0' && !held;
      if (clear) setSelectedId((id) => id === figures.reimbursementId ? '' : id);
      setChosenItem((current) => {
        if (current?.reimbursementId !== figures.reimbursementId) return current;
        if (clear) return null;
        return result.items.find((item) => item.reimbursementId === figures.reimbursementId) ?? {
          ...current,
          approved: figures.approvedAmount,
          paid: figures.paidAmount,
          remaining: figures.remainingAmount,
        };
      });
    },
  }), [held, loadList, page, search]);

  useEffect(() => {
    onDirtyChange?.(holdMessage === null && dirty);
  }, [dirty, holdMessage, onDirtyChange]);

  useEffect(() => {
    onHoldChange?.(holdMessage);
  }, [holdMessage, onHoldChange]);

  useEffect(() => {
    if (!allowed) {
      return undefined;
    }
    let cancelled = false;
    void client.list({
      search: search.trim() || undefined,
      page,
      outstandingOnly: true,
    }).then(
      (result) => {
        if (!cancelled) {
          setReimbursements(result.items);
          setTotal(result.total);
          setLoadError(null);
          setLoading(false);
        }
      },
      (caught: unknown) => {
        if (!cancelled) {
          setLoadError(failureMessage(caught));
          setLoading(false);
        }
      },
    );
    return () => {
      cancelled = true;
    };
  }, [allowed, client, page, search]);

  if (!allowed) {
    return null;
  }

  const options = chosenItem && !reimbursements.some((item) => item.reimbursementId === chosenItem.reimbursementId)
    ? [chosenItem, ...reimbursements]
    : reimbursements;
  const selectedItem = chosenItem ?? options.find((item) => item.reimbursementId === (held?.reimbursementId ?? selectedId)) ?? null;

  async function refreshFigures() {
    setSubmitting(true);
    try {
      await loadList(search, page);
      const receipt = confirmedReceipt ?? held?.receipt;
      if (receipt) {
        await onRecorded?.(receipt);
      }
      setHeld(null);
      setFiguresStale(false);
      setError(null);
      setSelectedId('');
      setChosenItem(null);
      setAccountId('');
      setAmount('');
      setBusinessOn('');
      setUnconfirmed(false);
    } catch {
      setFiguresStale(true);
      setError(reimbursementPayoutFiguresUnreadableMessage);
    } finally {
      setSubmitting(false);
    }
  }

  async function submit() {
    if (inflight.current || held?.recorded || figuresStale || (locked && !unconfirmed)) {
      return;
    }
    const body: HeldPayout = held ?? {
      key: crypto.randomUUID(),
      reimbursementId: selectedId,
      accountId,
      amount: amount.trim(),
      businessOn,
      recorded: false,
    };
    if (!body.reimbursementId || !body.accountId || !isWholeAmd(body.amount, false) || !/^\d{4}-\d{2}-\d{2}$/.test(body.businessOn)) {
      setError(reimbursementPayoutDraftMessage);
      return;
    }
    inflight.current = true;
    setSubmitting(true);
    setError(null);
    setHeld(body);
    try {
      const receipt = await client.record({
        reimbursementId: body.reimbursementId,
        accountId: body.accountId,
        amount: body.amount,
        businessOn: body.businessOn,
      }, body.key);

      const saved: HeldPayout = { ...body, recorded: true, receipt };
      setHeld(saved);
      setConfirmedReceipt(receipt);

      try {
        await loadList(search, page);
        await onRecorded?.(receipt);
        setHeld(null);
        setFiguresStale(false);
        setError(null);
        setSelectedId('');
        setChosenItem(null);
        setAccountId('');
        setAmount('');
        setBusinessOn('');
        setUnconfirmed(false);
      } catch {
        setFiguresStale(true);
        setError(reimbursementPayoutFiguresUnreadableMessage);
      }
    } catch (caught) {
      const kind = classifyReimbursementPayoutFailure(caught);
      if (kind === 'rejected') {
        setHeld(null);
        setUnconfirmed(false);
        setError(fieldError(caught, 'amount')
          ?? fieldError(caught, 'accountId')
          ?? fieldError(caught, 'businessOn')
          ?? fieldError(caught, 'reimbursementId')
          ?? failureMessage(caught));
        return;
      }
      if (kind === 'forbidden') {
        setHeld({ ...body, recorded: false });
        setUnconfirmed(false);
        setError(reimbursementPayoutForbiddenMessage);
        return;
      }
      setHeld({ ...body, recorded: false });
      setUnconfirmed(false);
      setError(kind === 'reused' ? reusedReimbursementPayoutMessage : uncertainReimbursementPayoutMessage);
    } finally {
      inflight.current = false;
      setSubmitting(false);
    }
  }

  async function check() {
    if (inflight.current || !held || held.recorded || submitting) {
      return;
    }
    inflight.current = true;
    setSubmitting(true);
    setError(null);
    try {
      const receipt = await client.resolve(held.key);
      const saved: HeldPayout = { ...held, recorded: true, receipt };
      setHeld(saved);
      setConfirmedReceipt(receipt);

      try {
        await loadList(search, page);
        await onRecorded?.(receipt);
        setHeld(null);
        setFiguresStale(false);
        setError(null);
        setSelectedId('');
        setChosenItem(null);
        setAccountId('');
        setAmount('');
        setBusinessOn('');
        setUnconfirmed(false);
      } catch {
        setFiguresStale(true);
        setError(reimbursementPayoutFiguresUnreadableMessage);
      }
    } catch (caught) {
      if (caught instanceof ApiRequestError && caught.status === 404) {
        setHeld({ ...held, recorded: false });
        setUnconfirmed(true);
        setError(reimbursementPayoutNotRecordedMessage);
      } else if (caught instanceof ApiRequestError && caught.status === 403) {
        setHeld({ ...held, recorded: false });
        setUnconfirmed(false);
        setError(reimbursementPayoutForbiddenMessage);
      } else {
        setHeld({ ...held, recorded: false });
        setUnconfirmed(false);
        setError(uncertainReimbursementPayoutMessage);
      }
    } finally {
      inflight.current = false;
      setSubmitting(false);
    }
  }

  return (
    <Box component="section" aria-label={recordReimbursementPayoutLabel} sx={{ display: 'flex', flexDirection: 'column', gap: 1 }}>
      <Typography component="h2" sx={{ fontSize: tokens.size.body, fontWeight: 700, m: 0 }}>
        {recordReimbursementPayoutLabel}
      </Typography>
      <Typography sx={{ fontSize: tokens.size.body }}>{reimbursementPayoutMeaning}</Typography>
      <Typography sx={{ fontSize: tokens.size.body }}><SyntheticNotice />{reimbursementPayoutNotice}</Typography>
      {loadError ? <Typography role="alert" sx={{ fontSize: tokens.size.body }}>{loadError}</Typography> : null}

      <Field
        label="Find employee"
        value={search}
        disabled={locked}
        onChange={(val) => {
          setLoading(true);
          setSearch(val);
          setPage(1);
        }}
      />

      {loading ? <Typography sx={{ fontSize: tokens.size.body }}>Loading reimbursements...</Typography> : null}

      {options.length === 0 && !loading ? (
        <Typography sx={{ fontSize: tokens.size.body }}>
          {search.trim() ? `No approved reimbursement found matching "${search}".` : 'No approved reimbursement is awaiting payment.'}
        </Typography>
      ) : null}

      {options.length > 0 ? (
        <Select
          label="Approved reimbursement"
          value={held?.reimbursementId ?? selectedId}
          disabled={locked}
          placeholder="Choose an approved reimbursement"
          onChange={(id) => {
            setSelectedId(id);
            const found = options.find((item) => item.reimbursementId === id) ?? null;
            setChosenItem(found);
          }}
          options={options.map((item) => ({
            value: item.reimbursementId,
            label: `${item.employeeName} · approved ${item.approvedAt.slice(0, 10)} · remaining ${money(item.remaining)} (approved ${money(item.approved)}, paid ${money(item.paid)}) · Ref: ${item.reimbursementId}`,
          }))}
        />
      ) : null}

      {total > 50 ? (
        <Box sx={{ display: 'flex', gap: 1 }}>
          <Button
            size="small"
            variant="outlined"
            disabled={page <= 1 || locked}
            onClick={() => {
              setLoading(true);
              setPage((current) => current - 1);
            }}
          >
            Previous reimbursements
          </Button>
          <Button
            size="small"
            variant="outlined"
            disabled={page * 50 >= total || locked}
            onClick={() => {
              setLoading(true);
              setPage((current) => current + 1);
            }}
          >
            Next reimbursements
          </Button>
        </Box>
      ) : null}

      {selectedItem ? (
        <Box sx={{ display: 'flex', flexDirection: 'column', gap: 0.25, p: 1, border: 1, borderColor: 'divider', borderRadius: 1 }}>
          <Typography sx={{ fontSize: tokens.size.body }}>Employee: {selectedItem.employeeName}</Typography>
          <Typography sx={{ fontSize: tokens.size.body }}>Approved: {money(selectedItem.approved)} on {selectedItem.approvedAt.slice(0, 10)}</Typography>
          <Typography sx={{ fontSize: tokens.size.body }}>Already paid: {money(selectedItem.paid)}</Typography>
          <Typography sx={{ fontSize: tokens.size.body }}>Remaining due on this reimbursement: {money(selectedItem.remaining)}</Typography>
          <Typography sx={{ fontSize: tokens.size.body }}>Reference: {selectedItem.reimbursementId}</Typography>
        </Box>
      ) : null}

      <Select
        label="Paying account"
        value={held?.accountId ?? accountId}
        disabled={locked}
        placeholder="Choose an account"
        onChange={setAccountId}
        options={fundingAccounts.map((account) => ({
          value: account.id,
          label: `${account.name} (${account.kind})`,
        }))}
      />

      <Field
        label="Amount paid"
        value={held?.amount ?? amount}
        disabled={locked}
        onChange={setAmount}
      />

      <Field
        label="Business date"
        type="date"
        value={held?.businessOn ?? businessOn}
        disabled={locked}
        onChange={setBusinessOn}
      />

      {error ? <Typography role="alert" sx={{ fontSize: tokens.size.body }}>{error}</Typography> : null}
      {held && !held.recorded ? (
        <Typography role="status" sx={{ fontSize: tokens.size.body }}>{reimbursementPayoutLockedMessage}</Typography>
      ) : null}

      <Box sx={{ display: 'flex', gap: 1, flexWrap: 'wrap' }}>
        {held?.recorded || figuresStale ? (
          <Button variant="outlined" disabled={submitting} onClick={() => void refreshFigures()}>
            {refreshReimbursementPayoutFiguresLabel}
          </Button>
        ) : unconfirmed && held && !held.recorded ? (
          <>
            <Button
              variant="contained"
              disabled={submitting}
              onClick={() => void submit()}
            >
              {retryReimbursementPayoutLabel}
            </Button>
            <Button
              variant="outlined"
              disabled={submitting}
              onClick={() => void check()}
            >
              {checkReimbursementPayoutLabel}
            </Button>
          </>
        ) : (
          <>
            <Button
              variant="contained"
              disabled={submitting || (held !== null && !held.recorded) || options.length === 0}
              onClick={() => void submit()}
            >
              {recordReimbursementPayoutLabel}
            </Button>
            {held && !held.recorded ? (
              <Button
                variant="outlined"
                disabled={submitting}
                onClick={() => void check()}
              >
                {checkReimbursementPayoutLabel}
              </Button>
            ) : null}
          </>
        )}
      </Box>

      {confirmedReceipt ? (
        <Box role="region" aria-label="Recorded payout receipt" sx={{ display: 'flex', flexDirection: 'column', gap: 0.5, p: 1, border: 1, borderColor: 'divider', borderRadius: 1, bgcolor: 'background.paper', mt: 1 }}>
          <Typography sx={{ fontSize: tokens.size.body, fontWeight: 700 }}>Payout recorded</Typography>
          <Typography sx={{ fontSize: tokens.size.body }}>Amount paid: {money(confirmedReceipt.amount)}</Typography>
          <Typography sx={{ fontSize: tokens.size.body }}>Business date: {confirmedReceipt.businessOn}</Typography>
          <Typography sx={{ fontSize: tokens.size.body }}>Employee: {confirmedReceipt.reimbursement.employeeName}</Typography>
          <Typography sx={{ fontSize: tokens.size.body }}>Approved amount: {money(confirmedReceipt.reimbursement.approved)}</Typography>
          <Typography sx={{ fontSize: tokens.size.body }}>Total paid: {money(confirmedReceipt.reimbursement.paid)}</Typography>
          <Typography sx={{ fontSize: tokens.size.body }}>Remaining due on this reimbursement: {money(confirmedReceipt.reimbursement.remaining)}</Typography>
          <Typography sx={{ fontSize: tokens.size.body }}>Reference: {confirmedReceipt.reimbursement.reimbursementId}</Typography>
        </Box>
      ) : null}
    </Box>
  );
}

function Select({
  label,
  value,
  disabled,
  onChange,
  placeholder,
  options,
}: {
  label: string;
  value: string;
  disabled: boolean;
  onChange: (value: string) => void;
  placeholder: string;
  options: { value: string; label: string }[];
}) {
  return (
    <Box component="label" sx={{ display: 'flex', flexDirection: 'column', gap: 0.5, fontSize: tokens.size.body }}>
      {label}
      <Box component="select" aria-label={label} value={value} disabled={disabled} onChange={(event) => onChange(event.target.value)} sx={fieldSx}>
        <option value="">{placeholder}</option>
        {options.map((option) => (
          <option key={option.value} value={option.value}>{option.label}</option>
        ))}
      </Box>
    </Box>
  );
}

function Field({
  label,
  value,
  disabled,
  onChange,
  type = 'text',
}: {
  label: string;
  value: string;
  disabled: boolean;
  onChange: (value: string) => void;
  type?: string;
}) {
  return (
    <Box component="label" sx={{ display: 'flex', flexDirection: 'column', gap: 0.5, fontSize: tokens.size.body }}>
      {label}
      <Box component="input" type={type} aria-label={label} value={value} disabled={disabled} onChange={(event) => onChange(event.target.value)} sx={fieldSx} />
    </Box>
  );
}

function money(value: string): string {
  return `${formatStoredDecimal(value)} AMD`;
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
