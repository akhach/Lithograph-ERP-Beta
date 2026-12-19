import { useEffect, useRef, useState } from 'react';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Dialog from '@mui/material/Dialog';
import DialogActions from '@mui/material/DialogActions';
import DialogContent from '@mui/material/DialogContent';
import DialogTitle from '@mui/material/DialogTitle';
import MenuItem from '@mui/material/MenuItem';
import Tab from '@mui/material/Tab';
import Tabs from '@mui/material/Tabs';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import { ApiRequestError, failureMessage, type CurrentUser } from '../api/client';
import { employeesClient, viewEmployeesPermission, type Employee } from '../people/employeesClient';
import { DetailsActionPanel } from '../../shared/panel/DetailsActionPanel';
import { formatStoredDecimal } from '../../shared/money/formatStoredDecimal';
import { EmptyState, ErrorState, LoadingState } from '../../shared/states/AsyncStates';
import { DataTable } from '../../shared/table/DataTable';
import { tokens } from '../../theme/tokens';
import { useLeaveGuard } from '../work/useLeaveGuard';
import { viewWorkPermission } from '../work/workClient';
import { isWholeAmd } from '../purchasing/decimalText';
import {
  accountsClient,
  manageAccountsPermission,
  viewAccountsPermission,
  type Account,
  type AccountDraft,
  type AccountHistory,
  type AccountsClient,
} from './accountClient';
import { CashBankTransfers } from './CashBankTransfers';
import { allocateCustomerReceiptsPermission, receiptsClient, recordCustomerReceiptsPermission, viewCustomerMoneyPermission, type ReceiptsClient } from './receiptClient';
import { correctionsClient, type CorrectionsClient } from './correctionClient';
import { transferBetweenAccountsPermission, transfersClient, type TransfersClient } from './transferClient';
import {
  canCorrectSupplierAdvance,
  canCorrectSupplierRefund,
  canRecordSupplierAdvance,
  canRecordSupplierRefund,
  supplierAdvanceClient,
  supplierRefundClient,
  type SupplierAdvanceClient,
  type SupplierRefundClient,
} from './supplierAdvanceClient';
import { SupplierDepositDetail, SupplierDepositForm, SupplierDepositList, type DepositClose } from './SupplierAdvanceDeposit';
import { ExpenseAdvanceEmployees, type ExpenseAdvanceClose } from './ExpenseAdvanceStaff';
import { canRecordExpenseAdvance, expenseAdvanceClient, viewEmployeeMoneyPermission, type ExpenseAdvanceClient } from './expenseAdvanceClient';
import {
  canRecordReimbursementPayout,
  reimbursementPayoutClient,
  type ReimbursementPayoutClient,
} from './reimbursementPayoutClient';
import { canCorrectReimbursementPayout, type ReimbursementCorrectionClient } from './reimbursementPayoutCorrectionClient';
import {
  accountNotRecordedMessage,
  checkAccountLabel,
  classifyAccountFailure,
  reusedMissingMessage,
  reusedUncheckedMessage,
  savingAccountLabel,
  uncertainAccountMessage,
  uncertainUncheckedMessage,
} from './accountRecovery';
import { BalanceChecksDialog } from './BalanceChecksDialog';
import {
  restrictBalanceCheckHolds, saveBalanceChecksPermission, viewBalanceChecksPermission, type BalanceCheckHold,
} from './balanceCheckClient';
import { LoanEventDialog } from './LoanEventDialog';
import { SupplierDebtDialog } from './SupplierDebtDialog';
import { syntheticOpening } from '../settings/openingAccess';
import { canRecordSupplierPayment } from '../purchasing/supplierPaymentRecovery';
import { canCorrectSupplierPayment } from '../purchasing/supplierPaymentCorrectionRecovery';
import { recordLoanEventPermission, viewLoanDetailsPermission } from './loanEventClient';

const maximumOpening = 999_999_999_999n;
const openingMessage = 'Enter a whole AMD opening amount from 0 through 999,999,999,999. Fractions are not rounded.';

type CashBankPageProps = {
  user: CurrentUser;
  client?: AccountsClient;
  transferClient?: TransfersClient;
  correctionClient?: CorrectionsClient;
  receiptClient?: ReceiptsClient;
  advances?: SupplierAdvanceClient;
  refunds?: SupplierRefundClient;
  expenseAdvances?: ExpenseAdvanceClient;
  reimbursementPayouts?: ReimbursementPayoutClient;
  reimbursementCorrections?: ReimbursementCorrectionClient;
  loadEmployees?: () => Promise<Employee[]>;
};

function loadAllEmployees() {
  return employeesClient.list({ search: '', status: 'all' });
}

export function CashBankPage(props: CashBankPageProps) {
  return <CashBankWorkspace key={props.user.id} {...props} />;
}

function CashBankWorkspace({
  user,
  client = accountsClient,
  transferClient = transfersClient,
  correctionClient = correctionsClient,
  receiptClient = receiptsClient,
  advances = supplierAdvanceClient,
  refunds = supplierRefundClient,
  expenseAdvances = expenseAdvanceClient,
  reimbursementPayouts = reimbursementPayoutClient,
  reimbursementCorrections,
  loadEmployees = loadAllEmployees,
}: CashBankPageProps) {
  const canView = user.permissions.includes(viewAccountsPermission);
  const canReadChecks = canView && user.permissions.includes(viewBalanceChecksPermission);
  const canSaveChecks = canReadChecks && user.permissions.includes(saveBalanceChecksPermission);
  const canReadLoan = user.permissions.includes(viewLoanDetailsPermission);
  const canRecordLoan = canView && canReadLoan && user.permissions.includes(recordLoanEventPermission);
  const canPayDebt = canRecordSupplierPayment(user);
  const canCorrectDebt = canCorrectSupplierPayment(user);
  const showDebts = import.meta.env.DEV && syntheticOpening() && (canPayDebt || canCorrectDebt);
  const [debtOpen, setDebtOpen] = useState(false);
  const canSeeCustomerMoney = user.permissions.includes(viewCustomerMoneyPermission);
  const canManage = canView && user.permissions.includes(manageAccountsPermission);
  const canTransfer = canView && user.permissions.includes(transferBetweenAccountsPermission);
  const canRecordReceipt = canView && canSeeCustomerMoney && user.permissions.includes(recordCustomerReceiptsPermission);
  const canAllocateReceipt = canSeeCustomerMoney && user.permissions.includes(allocateCustomerReceiptsPermission);
  const canCorrect = canView && user.roles.includes('Director');
  const canCorrectReceipt = canCorrect && canSeeCustomerMoney;
  const canNameEmployee = user.permissions.includes(viewEmployeesPermission);
  const canRecordAdvance = canRecordSupplierAdvance(user);
  const canCorrectAdvance = canCorrectSupplierAdvance(user);
  const canRecordRefund = canRecordSupplierRefund(user);
  const canCorrectRefund = canCorrectSupplierRefund(user);
  const canOpenAdvance = canRecordAdvance || canCorrectAdvance || canRecordRefund;
  const canSeeEmployeeMoney = user.permissions.includes(viewEmployeeMoneyPermission);
  const canRecordExpense = canRecordExpenseAdvance(user);
  const canRecordPayout = canRecordReimbursementPayout(user);
  const [section, setSection] = useState<'accounts' | 'transactions' | 'employees'>(user.permissions.includes(viewAccountsPermission) ? 'accounts' : 'transactions');
  const employeeClose = useRef<ExpenseAdvanceClose | null>(null);
  const pendingSection = useRef<'accounts' | 'transactions' | 'employees' | null>(null);
  const [historyVersion, setHistoryVersion] = useState(0);
  const [accounts, setAccounts] = useState<Account[]>([]);
  const [total, setTotal] = useState('0');
  const [search, setSearch] = useState('');
  const [loading, setLoading] = useState(canView);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [selected, setSelected] = useState<Account | null>(null);
  const [creating, setCreating] = useState(false);
  const [loanOpen, setLoanOpen] = useState(false);
  const [depositing, setDepositing] = useState(false);
  const [openedDeposit, setOpenedDeposit] = useState<string | null>(null);
  const [depositVersion, setDepositVersion] = useState(0);
  const depositClose = useRef<DepositClose | null>(null);
  const pendingPanel = useRef<(() => void) | null>(null);
  const [checkAccountId, setCheckAccountId] = useState<string | null>(null);
  const [checkHolds, setCheckHolds] = useState(new Map<string, BalanceCheckHold>());
  const checkAccess = canSaveChecks ? 'save' : canReadChecks ? 'read' : 'none';
  const [previousCheckAccess, setPreviousCheckAccess] = useState(checkAccess);
  if (previousCheckAccess !== checkAccess) {
    setPreviousCheckAccess(checkAccess);
    if (!canSaveChecks) setCheckHolds(restrictBalanceCheckHolds(checkHolds, canReadChecks));
    if (!canReadChecks) setCheckAccountId(null);
  }
  const showChecks = canReadChecks && section === 'accounts' && selected && selected.id === checkAccountId;
  const checkLeave = useLeaveGuard(Array.from(checkHolds.values()).some((hold) => hold.kind !== 'confirmed'));

  function holdCheck(accountId: string, hold?: BalanceCheckHold) {
    setCheckHolds((current) => {
      const next = new Map(current);
      if (hold) next.set(accountId, hold);
      else next.delete(accountId);
      return next;
    });
  }

  function requestPanel(next: () => void) {
    if ((depositing || openedDeposit) && depositClose.current) {
      pendingPanel.current = next;
      depositClose.current.requestClose();
      return;
    }
    next();
  }

  function finishDepositPanel() {
    setDepositing(false);
    setOpenedDeposit(null);
    const next = pendingPanel.current;
    pendingPanel.current = null;
    next?.();
  }

  function stayOnDeposit() {
    pendingPanel.current = null;
  }

  async function load(term = search, { rethrow = false } = {}) {
    if (!canView) {
      return true;
    }
    setLoading(true);
    setLoadError(null);
    try {
      const page = await client.list(term);
      setAccounts(page.accounts);
      setTotal(page.balanceTotal);
      setSelected((current) => (current ? page.accounts.find((account) => account.id === current.id) ?? current : current));
      return true;
    } catch (error) {
      setLoadError(failureMessage(error));
      if (rethrow) {
        throw error;
      }
      return false;
    } finally {
      setLoading(false);
    }
  }

  useEffect(() => {
    if (!canView) {
      return undefined;
    }
    let cancelled = false;
    void client.list('').then(
      (page) => {
        if (!cancelled) {
          setAccounts(page.accounts);
          setTotal(page.balanceTotal);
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
  }, [canView, client]);

  return (
    <Box
      data-testid="account-workspace"
      sx={{
        height: 'calc(100vh - 52px)',
        minWidth: 0,
        minHeight: 0,
        display: 'flex',
        flexDirection: 'column',
        overflow: 'hidden',
        p: 2,
        gap: 2,
      }}
    >
      <Typography component="h1" sx={{ fontSize: 24, fontWeight: 700, flexShrink: 0 }}>Cash & Bank</Typography>
      <Tabs value={section} aria-label="Cash and bank" sx={{ flexShrink: 0 }} onChange={(_event, value: 'accounts' | 'transactions' | 'employees') => {
        if (section === 'employees' && value !== 'employees') {
          pendingSection.current = value;
          employeeClose.current?.requestClose();
          return;
        }
        setSection(value);
      }}>
        <Tab value="accounts" label="Accounts" />
        <Tab value="transactions" label="Transactions" disabled={!canView && !canSeeCustomerMoney} />
        <Tab value="employees" label="Employees" disabled={!canSeeEmployeeMoney} />
      </Tabs>
      <Typography sx={{ fontSize: tokens.size.body, color: 'text.secondary', flexShrink: 0 }}>
        A supplier payment is recorded on the posted purchase. History shows it as Supplier payment, without the supplier or the purchase. A customer receipt can stay unapplied or be allocated to that customer’s obligations. Allocation does not move account money or mark work paid. A Director can correct an incorrect transfer or receipt. That does not move money again.
      </Typography>
      {canRecordAdvance || canCorrectAdvance ? (
        <Typography sx={{ fontSize: tokens.size.body, color: 'text.secondary', flexShrink: 0 }}>
          A supplier deposit records money already paid to a supplier. Recording it does not create a purchase and does not instruct a bank to send money. Applying or releasing that deposit does not send a payment.
        </Typography>
      ) : null}
      {canSeeEmployeeMoney ? (
        <Typography sx={{ fontSize: tokens.size.body, color: 'text.secondary', flexShrink: 0 }}>
          An expense advance gives an active employee company cash. Unused cash is recorded when that employee returns it. Applying the advance to a purchase changes what the employee still holds and what the purchase still owes. It does not move company cash and does not add cost. A mistaken expense advance cannot yet be corrected.
        </Typography>
      ) : null}
      {canRecordRefund ? (
        <Typography sx={{ fontSize: tokens.size.body, color: 'text.secondary', flexShrink: 0 }}>
          A supplier refund records money a supplier has already sent back against one existing advance. It does not change what the purchase still owes and does not instruct a bank to send money.
        </Typography>
      ) : null}
      {!canView && section !== 'employees' ? <EmptyState title="You do not have permission to view accounts." /> : null}
      {canView ? (
        <Box sx={{ flex: '1 1 auto', minHeight: 0, display: section === 'accounts' ? 'grid' : 'none', gap: 2, gridTemplateColumns: { md: 'minmax(0, 1fr) 400px' }, gridTemplateRows: 'minmax(0, 1fr)', alignItems: 'stretch' }}>
          <Box data-testid="account-list" sx={{ display: 'grid', gap: 1.5, minWidth: 0, minHeight: 0, overflow: 'auto', alignContent: 'start' }}>
            <Box sx={{ display: 'flex', gap: 1, flexWrap: 'wrap', alignItems: 'center' }}>
              <TextField
                label="Search accounts"
                value={search}
                onChange={(event) => setSearch(event.target.value)}
                size="small"
                sx={{ minWidth: 220 }}
              />
              <Button variant="outlined" onClick={() => void load(search)}>Search</Button>
              {canManage ? <Button variant="contained" onClick={() => requestPanel(() => { setSelected(null); setOpenedDeposit(null); setDepositing(false); setCreating(true); })}>Add account</Button> : null}
              {canRecordAdvance ? <Button variant="contained" onClick={() => requestPanel(() => { setSelected(null); setCreating(false); setOpenedDeposit(null); setDepositing(true); })}>Record supplier deposit</Button> : null}
              {canRecordLoan ? <Button variant="outlined" onClick={() => setLoanOpen(true)}>Record a loan event</Button> : null}
              {import.meta.env.DEV && showDebts && <Button variant="outlined" disabled={loading} onClick={() => setDebtOpen(true)}>Independent supplier debts</Button>}
            </Box>
            <Typography sx={{ fontSize: tokens.size.body }}>AMD balance {formatStoredDecimal(total)}</Typography>
            {loading ? <LoadingState label="Loading accounts" /> : null}
            {loadError ? <ErrorState title="Accounts could not be loaded" detail={loadError} onRetry={() => void load(search)} /> : null}
            {!loading && !loadError && accounts.length === 0 ? <EmptyState title="No accounts yet." detail="An opening amount is the balance at the start of the opening date. It is not a payment." /> : null}
            {!loading && !loadError && accounts.length > 0 ? (
              <DataTable
                rows={accounts}
                getRowKey={(account) => account.id}
                emptyTitle="No accounts yet."
                columns={[
                  { id: 'kind', header: 'Kind', render: (account) => <KindLabel kind={account.kind} /> },
                  { id: 'name', header: 'Account', render: (account) => account.name },
                  { id: 'balance', header: 'Balance', render: (account) => `${formatStoredDecimal(account.balance)} AMD` },
                  { id: 'opening', header: 'Opening', render: (account) => `${account.openingOn} · ${formatStoredDecimal(account.openingAmount)} AMD` },
                  ...(canNameEmployee ? [{ id: 'employee', header: 'Responsible', render: (account: Account) => account.responsibleEmployee?.fullName ?? 'None' }] : []),
                  { id: 'open', header: 'Details', render: (account) => <Button size="small" onClick={() => requestPanel(() => { setCreating(false); setDepositing(false); setOpenedDeposit(null); setSelected(account); })}>Open</Button> },
                ]}
              />
            ) : null}
            {canOpenAdvance ? (
              <SupplierDepositList
                client={advances}
                version={depositVersion}
                onOpen={(advanceId) => requestPanel(() => { setCreating(false); setSelected(null); setDepositing(false); setOpenedDeposit(advanceId); })}
              />
            ) : null}
          </Box>
          <Box data-testid="account-panel" sx={{ minWidth: 0, minHeight: 0, overflow: 'auto' }}>
            {depositing && canRecordAdvance ? (
              <SupplierDepositForm
                client={advances}
                accounts={accounts}
                closeRef={depositClose}
                onStay={stayOnDeposit}
                onClose={finishDepositPanel}
                onRecorded={() => {
                  setDepositVersion((version) => version + 1);
                  setHistoryVersion((version) => version + 1);
                  void load(search);
                  finishDepositPanel();
                }}
              />
            ) : null}
            {openedDeposit && !depositing ? (
              <SupplierDepositDetail
                client={advances}
                advanceId={openedDeposit}
                accounts={accounts}
                canCorrect={canCorrectAdvance}
                canRecordRefund={canRecordRefund}
                canCorrectRefund={canCorrectRefund}
                refunds={refunds}
                closeRef={depositClose}
                onStay={stayOnDeposit}
                onClose={finishDepositPanel}
                onChanged={() => {
                  setDepositVersion((version) => version + 1);
                  setHistoryVersion((version) => version + 1);
                  void load(search);
                }}
              />
            ) : null}
            {creating && canManage && !depositing && !openedDeposit ? (
              <AccountDraftPanel
                canNameEmployee={canNameEmployee}
                loadEmployees={loadEmployees}
                client={client}
                onClose={() => setCreating(false)}
                onCreated={(account) => {
                  setCreating(false);
                  setSelected(account);
                  void load(search);
                }}
              />
            ) : null}
            {selected && !creating && !depositing && !openedDeposit ? (
              <AccountDetails
                account={selected}
                canNameEmployee={canNameEmployee}
                client={client}
                historyVersion={historyVersion}
                onClose={() => { setCheckAccountId(null); setSelected(null); }}
                onBalanceChecks={canReadChecks ? () => setCheckAccountId(selected.id) : undefined}
              />
            ) : null}
          </Box>
        </Box>
      ) : null}
      {canSeeEmployeeMoney ? (
        <Box sx={{ flex: '1 1 auto', minHeight: 0, display: section === 'employees' ? 'flex' : 'none', flexDirection: 'column' }}>
          <ExpenseAdvanceEmployees
            client={expenseAdvances}
            payoutClient={reimbursementPayouts}
            correctionClient={reimbursementCorrections}
            accountClient={client}
            accounts={accounts}
            canRecord={canRecordExpense}
            canRecordPayout={canRecordPayout}
            canCorrectPayout={canCorrectReimbursementPayout(user)}
            closeRef={employeeClose}
            onRecorded={async () => {
              await load(search, { rethrow: true });
              setHistoryVersion((version) => version + 1);
            }}
            onPayoutCorrected={async (accountIds) => {
              const [, histories] = await Promise.all([
                load(search, { rethrow: true }),
                Promise.all(accountIds.map((id) => client.history(id))),
              ]);
              // An open account can be outside the current search results.
              setSelected((current) => {
                const history = histories.find((item) => item.accountId === current?.id);
                return current && history ? { ...current, balance: history.balance } : current;
              });
              setHistoryVersion((version) => version + 1);
            }}
            onLeave={() => {
              const next = pendingSection.current;
              pendingSection.current = null;
              if (next) {
                setSection(next);
              }
            }}
          />
        </Box>
      ) : null}
      {canView || canSeeCustomerMoney ? (
        <Box sx={{ flex: '1 1 auto', minHeight: 0, display: section === 'transactions' ? 'flex' : 'none', flexDirection: 'column' }}>
          <CashBankTransfers
            key={`${canSeeCustomerMoney}:${user.permissions.includes(viewWorkPermission)}`}
            canTransfer={canTransfer}
            canCorrect={canCorrect}
            canRecordReceipt={canRecordReceipt}
            canCorrectReceipt={canCorrectReceipt}
            canSeeCustomerMoney={canSeeCustomerMoney}
            canAllocateReceipt={canAllocateReceipt}
            canViewAccounts={canView}
            accountClient={client}
            transferClient={transferClient}
            correctionClient={correctionClient}
            receiptClient={receiptClient}
            onRecorded={() => {
              setHistoryVersion((version) => version + 1);
              void load(search);
            }}
          />
        </Box>
      ) : null}
      {showChecks && (
        <BalanceChecksDialog key={`${selected.id}:${canSaveChecks}`} account={selected} canSave={canSaveChecks}
          hold={checkHolds.get(selected.id)} onHold={(hold) => holdCheck(selected.id, hold)}
          onDenied={() => setCheckHolds((current) => restrictBalanceCheckHolds(current))}
          onClose={() => setCheckAccountId(null)} />
      )}
      {import.meta.env.DEV && showDebts && debtOpen && <SupplierDebtDialog
        key={`${canPayDebt}:${canCorrectDebt}`} canPay={canPayDebt} canCorrect={canCorrectDebt}
        accounts={accounts} onClose={() => setDebtOpen(false)}
        refreshAccounts={async () => {
          setSearch('');
          await load('', { rethrow: true });
          setHistoryVersion(version => version + 1);
        }} />}
      <LoanEventDialog open={loanOpen} accounts={canView ? accounts : []} canRead={canReadLoan} canRecord={canRecordLoan}
        onClose={() => setLoanOpen(false)}
        onRecorded={() => {
          setHistoryVersion((version) => version + 1);
          void load(search);
        }} />
      <Dialog open={!!checkLeave.pendingTo} onClose={checkLeave.stay}>
        <DialogTitle>Leave before checking the save result?</DialogTitle>
        <DialogContent>The original request is held in Cash & Bank for this signed-in user only.</DialogContent>
        <DialogActions>
          <Button onClick={checkLeave.leave}>Leave anyway</Button>
          <Button onClick={checkLeave.stay}>Stay and check</Button>
        </DialogActions>
      </Dialog>
    </Box>
  );
}

function AccountDetails({
  account,
  canNameEmployee,
  client,
  historyVersion,
  onClose,
  onBalanceChecks,
}: {
  account: Account;
  canNameEmployee: boolean;
  client: AccountsClient;
  historyVersion: number;
  onClose: () => void;
  onBalanceChecks?: () => void;
}) {
  const [history, setHistory] = useState<AccountHistory | null>(null);
  const [historyError, setHistoryError] = useState<string | null>(null);
  const [page, setPage] = useState(1);

  useEffect(() => {
    let cancelled = false;
    void client.history(account.id, page).then(
      (result) => {
        if (!cancelled) {
          setHistory(result);
          setHistoryError(null);
        }
      },
      (error: unknown) => {
        if (!cancelled) {
          setHistoryError(failureMessage(error));
        }
      },
    );
    return () => {
      cancelled = true;
    };
  }, [account.id, client, historyVersion, page]);

  return (
    <DetailsActionPanel
      title={account.name}
      actions={<>
        {onBalanceChecks && <Button variant="outlined" onClick={onBalanceChecks}>Balance checks</Button>}
        <Button variant="outlined" onClick={onClose}>Close</Button>
      </>}
    >
      <Box sx={{ display: 'grid', gap: 1 }}>
        <KindLabel kind={account.kind} />
        <Typography sx={{ fontSize: tokens.size.body }}>Balance {formatStoredDecimal(account.balance)} AMD</Typography>
        <Typography sx={{ fontSize: tokens.size.body }}>Opening date {account.openingOn}</Typography>
        <Typography sx={{ fontSize: tokens.size.body }}>Opening amount {formatStoredDecimal(account.openingAmount)} AMD</Typography>
        <Typography sx={{ fontSize: tokens.size.body }}>
          {canNameEmployee ? `Responsible employee ${account.responsibleEmployee?.fullName ?? 'None'}` : 'Responsible employee is hidden.'}
        </Typography>
        <Typography sx={{ fontSize: tokens.size.body, color: 'text.secondary' }}>
          The opening amount is the balance at the start of this date. It is counted once and is not a movement, a payment, or revenue.
        </Typography>
        <Typography sx={{ fontSize: tokens.size.body, fontWeight: 700 }}>History</Typography>
        <Typography sx={{ fontSize: tokens.size.body, color: 'text.secondary' }}>
          Order is the business date, then the posting sequence of the effective record. Each page is one snapshot; a later page can shift if another record is saved. Superseded entries and corrective bookkeeping are not part of this running balance.
        </Typography>
        {historyError ? <Typography role="alert" sx={{ fontSize: tokens.size.body }}>{historyError}</Typography> : null}
        {history && history.entries.length === 0 ? <Typography sx={{ fontSize: tokens.size.body }}>No posted movements.</Typography> : null}
        {history?.entries.map((entry) => (
          <Typography key={entry.id} sx={{ fontSize: tokens.size.body }}>
            {entry.businessOn} · {entry.label} · {formatStoredDecimal(entry.amount)} {entry.currency}{entry.counterpartyAccountName ? ` · ${entry.counterpartyAccountName}` : ''} · sequence {entry.postingSequence} · balance {formatStoredDecimal(entry.balanceAfter)} AMD
          </Typography>
        ))}
        {history && history.totalCount > history.entries.length ? (
          <Box sx={{ display: 'flex', gap: 1 }}>
            {page > 1 ? <Button variant="outlined" onClick={() => setPage(page - 1)}>Previous</Button> : null}
            {page * history.pageSize < history.totalCount ? <Button variant="outlined" onClick={() => setPage(page + 1)}>Next</Button> : null}
          </Box>
        ) : null}
      </Box>
    </DetailsActionPanel>
  );
}

function AccountDraftPanel({
  canNameEmployee,
  loadEmployees,
  client,
  onClose,
  onCreated,
}: {
  canNameEmployee: boolean;
  loadEmployees: () => Promise<Employee[]>;
  client: AccountsClient;
  onClose: () => void;
  onCreated: (account: Account) => void;
}) {
  const keyRef = useRef(crypto.randomUUID());
  const pending = useRef<AccountDraft | null>(null);
  const inflight = useRef(false);
  const [name, setName] = useState('');
  const [kind, setKind] = useState('');
  const [amount, setAmount] = useState('');
  const [openingOn, setOpeningOn] = useState('');
  const [employeeId, setEmployeeId] = useState('');
  const [employees, setEmployees] = useState<Employee[]>([]);
  const [fields, setFields] = useState<Record<string, string>>({});
  const [error, setError] = useState<string | null>(null);
  const [submitting, setSubmitting] = useState(false);
  const [uncertain, setUncertain] = useState(false);
  const [reused, setReused] = useState(false);
  const [checking, setChecking] = useState(false);
  const [cancelAsked, setCancelAsked] = useState(false);
  const dirty = name.trim() !== '' || kind !== '' || amount.trim() !== '' || openingOn !== '' || employeeId !== '';
  const guard = useLeaveGuard(dirty && !submitting && !uncertain && !reused);
  const locked = submitting || uncertain || reused || checking;

  useEffect(() => {
    if (!canNameEmployee) {
      return;
    }
    void loadEmployees().then(setEmployees).catch(() => setEmployees([]));
  }, [canNameEmployee, loadEmployees]);

  function discard() {
    pending.current = null;
    onClose();
  }

  function build(): AccountDraft | null {
    const next: Record<string, string> = {};
    const trimmed = name.trim();
    if (trimmed.length < 1 || trimmed.length > 200) {
      next.name = 'Enter an account name up to 200 characters.';
    }
    if (kind !== 'cash' && kind !== 'bank') {
      next.kind = 'Choose cash or bank.';
    }
    if (!openingInRange(amount)) {
      next.openingAmount = openingMessage;
    }
    if (!/^\d{4}-\d{2}-\d{2}$/.test(openingOn)) {
      next.openingOn = 'Enter the opening date.';
    }
    setFields(next);
    if (Object.keys(next).length > 0) {
      return null;
    }
    return {
      name: trimmed,
      kind,
      currency: 'AMD',
      openingAmount: amount.trim(),
      openingOn,
      responsibleEmployeeId: employeeId === '' ? null : employeeId,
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
      const created = await client.create(draft, keyRef.current);
      pending.current = null;
      onCreated(created);
    } catch (caught) {
      const failure = classifyAccountFailure(caught);
      if (failure === 'uncertain') {
        setUncertain(true);
        setError(uncertainAccountMessage);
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
      const created = await client.resolve(keyRef.current);
      pending.current = null;
      onCreated(created);
    } catch (caught) {
      const failure = classifyAccountFailure(caught);
      if (failure === 'reused' || (caught instanceof ApiRequestError && caught.status === 404)) {
        setError(fromReused ? reusedMissingMessage : accountNotRecordedMessage);
        return;
      }
      setError(fromReused ? reusedUncheckedMessage : uncertainUncheckedMessage);
    } finally {
      setChecking(false);
    }
  }

  return (
    <DetailsActionPanel
      title="New account"
      actions={<Button variant="outlined" disabled={locked} onClick={() => { if (dirty) { setCancelAsked(true); } else { discard(); } }}>Cancel</Button>}
    >
      <Box sx={{ display: 'grid', gap: 1.5 }}>
        <TextField label="Account name" value={name} disabled={locked} error={Boolean(fields.name)} helperText={fields.name} onChange={(event) => setName(event.target.value)} />
        <TextField select label="Kind" value={kind} disabled={locked} error={Boolean(fields.kind)} helperText={fields.kind} onChange={(event) => setKind(event.target.value)}>
          <MenuItem value="cash">Cash</MenuItem>
          <MenuItem value="bank">Bank</MenuItem>
        </TextField>
        <TextField label="Currency" value="AMD" disabled />
        <TextField
          label="Opening amount"
          value={amount}
          disabled={locked}
          error={Boolean(fields.openingAmount)}
          helperText={fields.openingAmount || 'The opening amount is the balance at the start of this date. It is not a payment or revenue.'}
          onChange={(event) => setAmount(event.target.value)}
          slotProps={{ htmlInput: { inputMode: 'numeric' } }}
        />
        <TextField
          label="Opening date"
          type="date"
          value={openingOn}
          disabled={locked}
          error={Boolean(fields.openingOn)}
          helperText={fields.openingOn}
          onChange={(event) => setOpeningOn(event.target.value)}
          slotProps={{ inputLabel: { shrink: true } }}
        />
        {canNameEmployee ? (
          <TextField select label="Responsible employee" value={employeeId} disabled={locked} onChange={(event) => setEmployeeId(event.target.value)}>
            <MenuItem value="">None</MenuItem>
            {employees.map((employee) => <MenuItem key={employee.id} value={employee.id}>{employee.fullName}{employee.isActive ? '' : ' (inactive)'}</MenuItem>)}
          </TextField>
        ) : null}
        {error ? <Typography role="alert" sx={{ fontSize: tokens.size.body }}>{error}</Typography> : null}
        <Box sx={{ display: 'flex', gap: 1, flexWrap: 'wrap' }}>
          <Button variant="contained" disabled={checking || reused || (submitting && !uncertain)} onClick={() => void save()}>
            {submitting ? savingAccountLabel : uncertain ? 'Retry the original save' : 'Create account'}
          </Button>
          {uncertain || reused ? <Button variant="outlined" disabled={checking} onClick={() => void lookup(reused)}>{checkAccountLabel}</Button> : null}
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

function openingInRange(value: string): boolean {
  const text = value.trim();
  if (!isWholeAmd(text, true)) {
    return false;
  }
  return BigInt(text) <= maximumOpening;
}

function fieldErrors(error: unknown): Record<string, string> {
  if (!(error instanceof ApiRequestError) || !error.errors) {
    return {};
  }
  return Object.fromEntries(Object.entries(error.errors).map(([key, messages]) => [key, messages[0] ?? '']));
}

function KindLabel({ kind }: { kind: 'cash' | 'bank' }) {
  const cash = kind === 'cash';
  return (
    <Box sx={{ display: 'inline-flex', alignItems: 'center', gap: 0.75 }}>
      <Box component="svg" viewBox="0 0 24 24" aria-label={cash ? 'Cash' : 'Bank'} role="img" sx={{ width: 20, height: 20, fill: 'currentColor' }}>
        {cash ? (
          <path d="M3 7.5h18v9H3v-9Zm2.2 2h3.2v1.4H5.2V9.5Zm5.1 1.2a2.3 2.3 0 1 0 0 4.6 2.3 2.3 0 0 0 0-4.6ZM15.6 13.1h3.2v1.4h-3.2v-1.4Z" />
        ) : (
          <path d="M4 9.5 12 5l8 4.5V11H4V9.5ZM6 12.5h2v5H6v-5Zm5 0h2v5h-2v-5Zm5 0h2v5h-2v-5ZM4 19h16v1.5H4V19Z" />
        )}
      </Box>
      <span>{cash ? 'Cash' : 'Bank'}</span>
    </Box>
  );
}
