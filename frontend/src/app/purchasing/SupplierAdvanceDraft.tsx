import { useEffect, useRef, useState } from 'react';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Typography from '@mui/material/Typography';
import { ApiRequestError, failureMessage } from '../api/client';
import { formatStoredDecimal } from '../../shared/money/formatStoredDecimal';
import { tokens } from '../../theme/tokens';
import {
  type SupplierAdvanceClient,
  type SupplierAdvanceSelection,
} from '../finance/supplierAdvanceClient';
import {
  applySupplierAdvanceLabel,
  applySupplierAdvanceMeaning,
  checkSupplierAdvanceApplicationLabel,
  checkSupplierAdvanceReleaseLabel,
  classifySupplierAdvanceFailure,
  postSupplierAdvanceReleaseLabel,
  releaseSupplierAdvanceMeaning,
  reusedSupplierAdvanceApplicationMessage,
  reusedSupplierAdvanceReleaseMessage,
  supplierAdvanceApplicationLockedMessage,
  supplierAdvanceApplicationNotRecordedMessage,
  supplierAdvanceApplicationRefreshMessage,
  supplierAdvanceReleaseLockedMessage,
  supplierAdvanceReleaseNotRecordedMessage,
  supplierAdvanceReleaseRefreshMessage,
  uncertainSupplierAdvanceApplicationMessage,
  uncertainSupplierAdvanceReleaseMessage,
} from '../finance/supplierAdvanceRecovery';
import { isWholeAmd } from './decimalText';
import type { PurchaseAdvanceApplication, PurchaseClient, PurchaseDetail } from './purchaseClient';
import { supplierPaymentCorrectionDeclaration } from './supplierPaymentCorrectionRecovery';
import { refreshPurchaseDetailsLabel } from './supplierPaymentRecovery';

type HeldApplication = {
  key: string;
  purchaseId: string;
  advanceId: string;
  amount: string;
  recorded: boolean;
};

type HeldRelease = {
  key: string;
  applicationId: string;
  amount: string;
  reason: string;
  recorded: boolean;
};

export function SupplierAdvanceSection({
  client,
  purchases,
  detail,
  canApply,
  canRelease,
  onDirtyChange,
  onHoldChange,
  onChanged,
}: {
  client: SupplierAdvanceClient;
  purchases: PurchaseClient;
  detail: PurchaseDetail;
  canApply: boolean;
  canRelease: boolean;
  onDirtyChange: (dirty: boolean) => void;
  onHoldChange: (message: string | null) => void;
  onChanged: (detail: PurchaseDetail) => void;
}) {
  const applications = detail.advanceApplications ?? [];
  const [selection, setSelection] = useState<SupplierAdvanceSelection | null>(null);
  const [selectionError, setSelectionError] = useState<string | null>(null);
  const [loading, setLoading] = useState(canApply && detail.supplierActive);
  const [page, setPage] = useState(1);
  const [advanceId, setAdvanceId] = useState('');
  const [advanceTouched, setAdvanceTouched] = useState(false);
  const [amount, setAmount] = useState('');
  const [applyHeld, setApplyHeld] = useState<HeldApplication | null>(null);
  const [applyError, setApplyError] = useState<string | null>(null);
  const [releaseFor, setReleaseFor] = useState<string | null>(null);
  const [releaseAmount, setReleaseAmount] = useState('');
  const [reason, setReason] = useState('');
  const [confirmed, setConfirmed] = useState(false);
  const [releaseHeld, setReleaseHeld] = useState<HeldRelease | null>(null);
  const [releaseError, setReleaseError] = useState<string | null>(null);
  const [submitting, setSubmitting] = useState(false);
  const inflight = useRef(false);
  const locked = submitting || applyHeld !== null || releaseHeld !== null;
  const applyDirty = advanceTouched || amount.trim() !== '';
  const releaseDirty = releaseFor !== null && (releaseAmount.trim() !== '' || reason.trim() !== '' || confirmed);
  const holdMessage = applyHeld?.recorded
    ? supplierAdvanceApplicationRefreshMessage
    : applyHeld
      ? supplierAdvanceApplicationLockedMessage
      : releaseHeld?.recorded
        ? supplierAdvanceReleaseRefreshMessage
        : releaseHeld
          ? supplierAdvanceReleaseLockedMessage
          : null;

  useEffect(() => {
    onDirtyChange(holdMessage === null && (applyDirty || releaseDirty));
  }, [applyDirty, holdMessage, onDirtyChange, releaseDirty]);

  useEffect(() => {
    onHoldChange(holdMessage);
  }, [holdMessage, onHoldChange]);

  useEffect(() => {
    if (!canApply || !detail.supplierActive) {
      return undefined;
    }
    let cancelled = false;
    void client.list({ supplierId: detail.supplierId, purchaseId: detail.id, availableOnly: true, page }).then(
      (result) => {
        if (cancelled) {
          return;
        }
        setSelection(result);
        setSelectionError(null);
        setLoading(false);
        setAdvanceId((current) => {
          if (result.items.some((item) => item.id === current)) {
            return current;
          }
          return result.items.length === 1 ? result.items[0].id : '';
        });
      },
      (caught: unknown) => {
        if (!cancelled) {
          setSelectionError(failureMessage(caught));
          setLoading(false);
        }
      },
    );
    return () => {
      cancelled = true;
    };
  }, [canApply, client, detail.appliedAmount, detail.id, detail.supplierActive, detail.supplierId, page]);

  const selected = selection?.items.find((item) => item.id === (applyHeld?.advanceId ?? advanceId)) ?? null;

  async function refreshPurchase(recorded: boolean, application: boolean) {
    try {
      const next = await purchases.get(detail.id);
      if (next.id !== detail.id) {
        if (application) {
          setApplyHeld((current) => (current ? { ...current, recorded: true } : current));
          setApplyError(supplierAdvanceApplicationRefreshMessage);
        } else {
          setReleaseHeld((current) => (current ? { ...current, recorded: true } : current));
          setReleaseError(supplierAdvanceReleaseRefreshMessage);
        }
        return;
      }
      if (application) {
        setApplyHeld(null);
        setAdvanceId('');
        setAmount('');
        setApplyError(null);
      } else {
        setReleaseHeld(null);
        setReleaseFor(null);
        setReleaseAmount('');
        setReason('');
        setConfirmed(false);
        setReleaseError(null);
      }
      onChanged(next);
    } catch {
      if (application) {
        setApplyHeld((current) => (current ? { ...current, recorded: true } : current));
        setApplyError(supplierAdvanceApplicationRefreshMessage);
      } else if (recorded) {
        setReleaseHeld((current) => (current ? { ...current, recorded: true } : current));
        setReleaseError(supplierAdvanceReleaseRefreshMessage);
      }
    }
  }

  async function submitApplication() {
    if (inflight.current || (locked && !applyHeld?.recorded)) {
      return;
    }
    if (applyHeld?.recorded) {
      setSubmitting(true);
      await refreshPurchase(true, true);
      setSubmitting(false);
      return;
    }
    const body: HeldApplication = applyHeld ?? {
      key: crypto.randomUUID(),
      purchaseId: detail.id,
      advanceId,
      amount: amount.trim(),
      recorded: false,
    };
    if (!body.advanceId || !isWholeAmd(body.amount, false)) {
      setApplyError('Choose an advance and enter a whole AMD amount.');
      return;
    }
    inflight.current = true;
    setSubmitting(true);
    setApplyError(null);
    setApplyHeld(body);
    try {
      const result = await client.apply(
        { advanceId: body.advanceId, purchaseId: body.purchaseId, amount: body.amount },
        body.key,
      );
      if (result.purchaseId !== detail.id) {
        setApplyHeld({ ...body, recorded: false });
        setApplyError(uncertainSupplierAdvanceApplicationMessage);
        return;
      }
      await refreshPurchase(true, true);
    } catch (caught) {
      const kind = classifySupplierAdvanceFailure(caught);
      if (kind === 'rejected') {
        setApplyHeld(null);
        setApplyError(firstError(caught));
        return;
      }
      setApplyHeld({ ...body, recorded: false });
      setApplyError(kind === 'reused' ? reusedSupplierAdvanceApplicationMessage : uncertainSupplierAdvanceApplicationMessage);
    } finally {
      inflight.current = false;
      setSubmitting(false);
    }
  }

  async function checkApplication() {
    if (inflight.current || !applyHeld || applyHeld.recorded || submitting) {
      return;
    }
    setSubmitting(true);
    setApplyError(null);
    try {
      const result = await client.resolveApplication(applyHeld.key);
      if (result.purchaseId !== detail.id) {
        setApplyError(uncertainSupplierAdvanceApplicationMessage);
        return;
      }
      await refreshPurchase(true, true);
    } catch (caught) {
      setApplyHeld({ ...applyHeld, recorded: false });
      setApplyError(caught instanceof ApiRequestError && caught.status === 404
        ? supplierAdvanceApplicationNotRecordedMessage
        : uncertainSupplierAdvanceApplicationMessage);
    } finally {
      setSubmitting(false);
    }
  }

  async function submitRelease(application: PurchaseAdvanceApplication) {
    if (inflight.current || (locked && releaseHeld?.applicationId !== application.id)) {
      return;
    }
    if (releaseHeld?.recorded) {
      setSubmitting(true);
      await refreshPurchase(true, false);
      setSubmitting(false);
      return;
    }
    const body: HeldRelease = releaseHeld ?? {
      key: crypto.randomUUID(),
      applicationId: application.id,
      amount: releaseAmount.trim(),
      reason: reason.trim(),
      recorded: false,
    };
    if (!isWholeAmd(body.amount, false)) {
      setReleaseError('Enter a whole AMD amount to release.');
      return;
    }
    if (body.reason.length < 1 || body.reason.length > 500) {
      setReleaseError('Enter the reason for this release.');
      return;
    }
    if (!confirmed && !releaseHeld) {
      setReleaseError('Confirm that this corrects a recording mistake and does not mean the money moved again.');
      return;
    }
    inflight.current = true;
    setSubmitting(true);
    setReleaseError(null);
    setReleaseHeld(body);
    try {
      const result = await client.release({
        applicationId: body.applicationId,
        amount: body.amount,
        reason: body.reason,
        correctionDeclared: true,
      }, body.key);
      if (result.purchaseId !== detail.id) {
        setReleaseHeld({ ...body, recorded: false });
        setReleaseError(uncertainSupplierAdvanceReleaseMessage);
        return;
      }
      await refreshPurchase(true, false);
    } catch (caught) {
      const kind = classifySupplierAdvanceFailure(caught);
      if (kind === 'rejected') {
        setReleaseHeld(null);
        setReleaseError(firstError(caught));
        return;
      }
      setReleaseHeld({ ...body, recorded: false });
      setReleaseError(kind === 'reused' ? reusedSupplierAdvanceReleaseMessage : uncertainSupplierAdvanceReleaseMessage);
    } finally {
      inflight.current = false;
      setSubmitting(false);
    }
  }

  async function checkRelease() {
    if (inflight.current || !releaseHeld || releaseHeld.recorded || submitting) {
      return;
    }
    setSubmitting(true);
    setReleaseError(null);
    try {
      await client.resolveRelease(releaseHeld.key);
      await refreshPurchase(true, false);
    } catch (caught) {
      setReleaseHeld({ ...releaseHeld, recorded: false });
      setReleaseError(caught instanceof ApiRequestError && caught.status === 404
        ? supplierAdvanceReleaseNotRecordedMessage
        : uncertainSupplierAdvanceReleaseMessage);
    } finally {
      setSubmitting(false);
    }
  }

  return (
    <Box sx={{ display: 'flex', flexDirection: 'column', gap: 1 }}>
      <Typography sx={{ fontSize: tokens.size.body, fontWeight: 700 }}>Advance applications</Typography>
      <Typography sx={{ fontSize: tokens.size.body }}>An advance application does not move cash. A direct payment does.</Typography>
      {applications.length === 0 ? <Typography sx={{ fontSize: tokens.size.body }}>No advance application is recorded.</Typography> : null}
      {applications.map((application) => (
        <Box key={application.id} sx={{ display: 'flex', flexDirection: 'column', gap: 0.5 }}>
          <Typography sx={{ fontSize: tokens.size.body }}>
            {`Advance application · ${money(application.amount)} · released ${money(application.released)} · still releasable ${money(application.releasable)}`}
          </Typography>
          {canRelease && application.releasable !== '0' && releaseFor !== application.id ? (
            <Button
              size="small"
              variant="outlined"
              disabled={locked}
              onClick={() => {
                setReleaseFor(application.id);
                setReleaseAmount('');
                setReason('');
                setConfirmed(false);
                setReleaseError(null);
              }}
            >
              Release part of this application
            </Button>
          ) : null}
          {canRelease && application.releasable === '0' ? (
            <Typography sx={{ fontSize: tokens.size.body }}>Nothing remains to release on this application.</Typography>
          ) : null}
          {canRelease && releaseFor === application.id ? (
            <Box sx={{ display: 'flex', flexDirection: 'column', gap: 1 }}>
              <Typography sx={{ fontSize: tokens.size.body }}>{releaseSupplierAdvanceMeaning}</Typography>
              <Typography sx={{ fontSize: tokens.size.body }}>{`Amount still releasable: ${money(application.releasable)}`}</Typography>
              <Field label="Amount to release" value={releaseHeld?.amount ?? releaseAmount} disabled={locked} onChange={setReleaseAmount} />
              <Field label="Release reason" value={releaseHeld?.reason ?? reason} disabled={locked} onChange={setReason} />
              <Box component="label" sx={{ fontSize: tokens.size.body }}>
                <input
                  type="checkbox"
                  aria-label={supplierPaymentCorrectionDeclaration}
                  checked={confirmed || releaseHeld !== null}
                  disabled={locked}
                  onChange={(event) => setConfirmed(event.target.checked)}
                />
                {` ${supplierPaymentCorrectionDeclaration}`}
              </Box>
              {releaseError ? <Typography role="alert" sx={{ fontSize: tokens.size.body }}>{releaseError}</Typography> : null}
              <Box sx={{ display: 'flex', gap: 1, flexWrap: 'wrap' }}>
                <Button variant="contained" disabled={submitting || (locked && releaseHeld?.applicationId !== application.id)} onClick={() => void submitRelease(application)}>
                  {releaseHeld?.recorded ? refreshPurchaseDetailsLabel : postSupplierAdvanceReleaseLabel}
                </Button>
                {releaseHeld && !releaseHeld.recorded ? (
                  <Button variant="outlined" disabled={submitting} onClick={() => void checkRelease()}>{checkSupplierAdvanceReleaseLabel}</Button>
                ) : null}
                <Button
                  variant="outlined"
                  disabled={locked}
                  onClick={() => {
                    setReleaseFor(null);
                    setReleaseAmount('');
                    setReason('');
                    setConfirmed(false);
                    setReleaseError(null);
                  }}
                >
                  Cancel release
                </Button>
              </Box>
            </Box>
          ) : null}
        </Box>
      ))}
      {canApply && detail.supplierActive ? (
        <Box sx={{ display: 'flex', flexDirection: 'column', gap: 1 }}>
          <Typography sx={{ fontSize: tokens.size.body, fontWeight: 700 }}>Apply supplier advance</Typography>
          <Typography sx={{ fontSize: tokens.size.body }}>{applySupplierAdvanceMeaning}</Typography>
          {loading ? <Typography sx={{ fontSize: tokens.size.body }}>Loading available advances</Typography> : null}
          {selectionError ? <Typography role="alert" sx={{ fontSize: tokens.size.body }}>{selectionError}</Typography> : null}
          {selection && selection.items.length === 0 ? <Typography sx={{ fontSize: tokens.size.body }}>No available supplier advance for this supplier.</Typography> : null}
          {selection && selection.items.length > 0 ? (
            <Box component="label" sx={{ display: 'flex', flexDirection: 'column', gap: 0.5, fontSize: tokens.size.body }}>
              Supplier advance
              <Box
                component="select"
                aria-label="Supplier advance"
                value={applyHeld?.advanceId ?? advanceId}
                disabled={locked}
                onChange={(event) => { setAdvanceTouched(true); setAdvanceId(event.target.value); }}
                sx={fieldSx}
              >
                <option value="">Choose an advance</option>
                {selection.items.map((item) => (
                  <option key={item.id} value={item.id}>
                    {`${item.businessOn} · ${money(item.amount)} · available ${money(item.available)}`}
                  </option>
                ))}
              </Box>
            </Box>
          ) : null}
          {selected && selection?.purchaseApplied != null && selection.purchaseRemaining != null ? (
            <>
              <Typography sx={{ fontSize: tokens.size.body }}>{`Advance available: ${money(selected.available)}`}</Typography>
              <Typography sx={{ fontSize: tokens.size.body }}>{`Purchase remainder: ${money(selection.purchaseRemaining)}`}</Typography>
              <Typography sx={{ fontSize: tokens.size.body }}>{`Net amount applied: ${money(selection.purchaseApplied)}`}</Typography>
            </>
          ) : null}
          {selection && selection.total > selection.pageSize ? (
            <Box sx={{ display: 'flex', gap: 1 }}>
              <Button size="small" variant="outlined" disabled={page <= 1 || locked} onClick={() => { setLoading(true); setPage((current) => current - 1); }}>Previous advances</Button>
              <Button size="small" variant="outlined" disabled={page * selection.pageSize >= selection.total || locked} onClick={() => { setLoading(true); setPage((current) => current + 1); }}>Next advances</Button>
            </Box>
          ) : null}
          {selection && selection.items.length > 0 ? (
            <Field label="Amount to apply" value={applyHeld?.amount ?? amount} disabled={locked} onChange={setAmount} />
          ) : null}
          {applyError ? <Typography role="alert" sx={{ fontSize: tokens.size.body }}>{applyError}</Typography> : null}
          {selection && selection.items.length > 0 ? (
            <Box sx={{ display: 'flex', gap: 1, flexWrap: 'wrap' }}>
              <Button variant="contained" disabled={submitting || (locked && !applyHeld?.recorded)} onClick={() => void submitApplication()}>
                {applyHeld?.recorded ? refreshPurchaseDetailsLabel : applySupplierAdvanceLabel}
              </Button>
              {applyHeld && !applyHeld.recorded ? (
                <Button variant="outlined" disabled={submitting} onClick={() => void checkApplication()}>{checkSupplierAdvanceApplicationLabel}</Button>
              ) : null}
            </Box>
          ) : null}
        </Box>
      ) : null}
      {canApply && !detail.supplierActive ? (
        <Typography sx={{ fontSize: tokens.size.body }}>
          New applications are blocked because this supplier is inactive or is no longer a supplier. Recorded applications stay visible.
        </Typography>
      ) : null}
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
