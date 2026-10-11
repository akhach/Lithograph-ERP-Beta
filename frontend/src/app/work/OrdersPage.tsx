import { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { Link, useLocation, useSearchParams } from 'react-router';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import FormControlLabel from '@mui/material/FormControlLabel';
import MenuItem from '@mui/material/MenuItem';
import Switch from '@mui/material/Switch';
import TextField from '@mui/material/TextField';
import ToggleButton from '@mui/material/ToggleButton';
import ToggleButtonGroup from '@mui/material/ToggleButtonGroup';
import Typography from '@mui/material/Typography';
import { failureMessage, type CurrentUser } from '../api/client';
import { EmptyState, ErrorState, LoadingState } from '../../shared/states/AsyncStates';
import { indicatorColors, tokens } from '../../theme/tokens';
import { MovePicker } from './DashboardMove';
import { useDashboardMove, type DashboardMoveControls } from './useDashboardMove';
import { OrderCard, OrderTable } from './orderCards';
import { OrderGroups } from './OrderGroups';
import { readOrdersQuery, readOrdersView, writeOrdersQuery } from './ordersQuery';
import { rememberOrdersReturn } from './ordersReturn';
import { readScrollMap, writeScrollMap } from './ordersScroll';
import {
  entryKey,
  createWorkPermission,
  editWorkPermission,
  viewWorkPermission,
  workClient,
  type OrderGroupBy,
  type OrderListPage,
  type OrderQuery,
  type OrderView,
  type WorkClient,
} from './workClient';

type OrdersPageProps = {
  user: CurrentUser;
  client?: WorkClient;
  refreshMs?: number;
};

export function OrdersPage({ user, client = workClient, refreshMs = 60_000 }: OrdersPageProps) {
  const canView = user.permissions.includes(viewWorkPermission);
  const location = useLocation();
  const [params, setParams] = useSearchParams();
  const query = useMemo(() => readOrdersQuery(params), [params]);
  const queryKey = JSON.stringify(query);
  const view = readOrdersView(params);
  const paramsRef = useRef(params);
  const setParamsRef = useRef(setParams);
  useEffect(() => {
    paramsRef.current = params;
    setParamsRef.current = setParams;
  }, [params, setParams]);
  const [page, setPage] = useState<OrderListPage | null>(null);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [reload, setReload] = useState(0);
  const scrollKey = params.toString();
  const holdCount = useRef(0);
  const pendingPage = useRef<OrderListPage | null>(null);
  const requestGeneration = useRef(0);
  const setHeld = useCallback((held: boolean) => {
    holdCount.current += held ? 1 : -1;
    if (holdCount.current < 0) {
      holdCount.current = 0;
    }
    if (holdCount.current === 0 && pendingPage.current) {
      setPage(pendingPage.current);
      pendingPage.current = null;
    }
  }, []);
  const refreshOrders = useCallback(() => {
    pendingPage.current = null;
    setReload((value) => value + 1);
  }, []);
  const moves = useDashboardMove({
    enabled: canView && user.permissions.includes(editWorkPermission) && query.inProgress && Boolean(client.moveOrder && client.getOrder),
    mode: query.groupBy,
    clock: page ? { serverNow: page.serverNow, timeZone: page.timeZone, defaultDeadlineTime: page.defaultDeadlineTime } : null,
    moveOrder: client.moveOrder,
    getOrder: client.getOrder,
    setHeld,
    onRefresh: refreshOrders,
  });

  function replaceQuery(next: OrderQuery, nextView: OrderView = view) {
    const written = writeOrdersQuery(next, nextView);
    if (written.toString() !== params.toString()) {
      setParams(written, { replace: true });
    }
  }

  function patchQuery(next: Partial<OrderQuery>) {
    replaceQuery({ ...query, ...next, page: 1 });
  }

  useEffect(() => {
    if (!canView) {
      return undefined;
    }
    const current = JSON.parse(queryKey) as OrderQuery;
    const requestId = ++requestGeneration.current;
    let cancelled = false;
    void client.listOrders(current).then(
      (result) => {
        if (!cancelled && requestGeneration.current === requestId) {
          setLoadError(null);
          if (holdCount.current > 0) {
            pendingPage.current = result;
          } else {
            pendingPage.current = null;
            setPage(result);
          }
          if (holdCount.current === 0 && result.page < current.page) {
            const written = writeOrdersQuery({ ...current, page: result.page }, readOrdersView(paramsRef.current));
            if (written.toString() !== paramsRef.current.toString()) {
              setParamsRef.current(written, { replace: true });
            }
          }
        }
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
  }, [canView, client, queryKey, reload]);

  useEffect(() => {
    rememberOrdersReturn(location.search);
  }, [location.search]);

  useEffect(() => {
    const saved = readScrollMap(scrollKey).window ?? 0;
    if (saved > 0) {
      window.scrollTo(0, saved);
    }
    const onScroll = () => {
      const positions = readScrollMap(scrollKey);
      positions.window = window.scrollY;
      writeScrollMap(scrollKey, positions);
    };
    window.addEventListener('scroll', onScroll, { passive: true });
    return () => window.removeEventListener('scroll', onScroll);
  }, [scrollKey]);

  useEffect(() => {
    if (!canView || !query.inProgress) {
      return undefined;
    }
    const refresh = () => {
      if (document.visibilityState === 'visible') {
        setReload((value) => value + 1);
      }
    };
    const timer = window.setInterval(refresh, refreshMs);
    window.addEventListener('focus', refresh);
    document.addEventListener('visibilitychange', refresh);
    return () => {
      window.clearInterval(timer);
      window.removeEventListener('focus', refresh);
      document.removeEventListener('visibilitychange', refresh);
    };
  }, [canView, query.inProgress, refreshMs]);

  if (!canView) {
    return (
      <Box sx={{ px: 1.5, py: 1 }}>
        <PageTitle />
        <Typography sx={{ mt: 1, fontSize: tokens.size.body }}>You do not have permission to view orders.</Typography>
      </Box>
    );
  }

  const grouped = query.inProgress;
  return (
    <Box
      sx={{
        px: 1.5,
        py: 1,
        ...(grouped
          ? { display: 'flex', flexDirection: 'column', height: 'calc(100vh - 52px)', minHeight: 0, overflow: 'hidden' }
          : {}),
      }}
    >
      <PageTitle />
      <Box sx={{ display: 'flex', flexWrap: 'wrap', gap: 1, mt: 1, mb: 1, alignItems: 'center', flex: '0 0 auto' }}>
        <TextField
          label="Search orders"
          value={query.search}
          onChange={(event) => patchQuery({ search: event.target.value })}
          size="small"
          sx={{ minWidth: 160, flex: '1 1 160px' }}
        />
        <FormControlLabel
          control={<Switch checked={query.inProgress} onChange={(event) => patchQuery({ inProgress: event.target.checked })} />}
          label="In progress"
        />
        <FormControlLabel
          control={<Switch checked={query.assignedToMe} onChange={(event) => patchQuery({ assignedToMe: event.target.checked })} />}
          label="Assigned to me"
        />
        {query.inProgress ? (
          <ToggleButtonGroup
            exclusive
            size="small"
            value={query.groupBy}
            aria-label="Group by"
            onChange={(_, next: OrderGroupBy | null) => {
              if (next) {
                patchQuery({ groupBy: next });
              }
            }}
          >
            <ToggleButton value="deadline">Deadline</ToggleButton>
            <ToggleButton value="status">Status</ToggleButton>
          </ToggleButtonGroup>
        ) : null}
        <ToggleButtonGroup
          exclusive
          size="small"
          value={view}
          aria-label="View"
          onChange={(_, next: OrderView | null) => {
            if (next) {
              replaceQuery(query, next);
            }
          }}
        >
          <ToggleButton value="gallery">Gallery</ToggleButton>
          <ToggleButton value="list">List</ToggleButton>
        </ToggleButtonGroup>
        <TextField
          select
          label={query.inProgress ? 'Items per group' : 'Page size'}
          value={query.pageSize}
          helperText={query.inProgress ? `${query.pageSize} means up to ${query.pageSize} entries in each group.` : undefined}
          onChange={(event) => patchQuery({ pageSize: Number(event.target.value) === 100 ? 100 : 50 })}
          size="small"
          sx={{
            width: query.inProgress ? 250 : 120,
            '& .MuiFormHelperText-root': { fontSize: 12, mx: 0, mt: 0.25 },
          }}
        >
          <MenuItem value={50}>50</MenuItem>
          <MenuItem value={100}>100</MenuItem>
        </TextField>
        {user.permissions.includes(createWorkPermission) ? (
          <Button component={Link} to="/orders/new" variant="contained">New order</Button>
        ) : null}
      </Box>
      {moves.notice || moves.error || moves.canCheck ? (
        <Box sx={{ display: 'flex', flexWrap: 'wrap', gap: 1, alignItems: 'center', mb: 1 }}>
          {moves.notice ? <Typography role="status" sx={{ fontSize: tokens.size.body }}>{moves.notice}</Typography> : null}
          {moves.error ? (
            <Typography role="alert" sx={{ fontSize: tokens.size.body, color: indicatorColors.errorForeground }}>{moves.error}</Typography>
          ) : null}
          {moves.canCheck ? <Button variant="outlined" onClick={moves.check}>Check the move</Button> : null}
        </Box>
      ) : null}
      <Box sx={{ flex: grouped ? '1 1 auto' : undefined, minHeight: grouped ? 0 : undefined, overflow: grouped ? 'hidden' : undefined }}>
        {loadError ? (
          <ErrorState title="Orders could not be loaded." detail={loadError} onRetry={() => setReload((value) => value + 1)} />
        ) : page === null ? (
          <LoadingState label="Loading orders" />
        ) : (
          <OrdersBody view={view} page={page} query={query} scrollKey={scrollKey} move={moves.controls} />
        )}
      </Box>
      {page && !loadError ? <Pager page={page} onPage={(next) => replaceQuery({ ...query, page: next })} /> : null}
      {moves.picker ? (
        <MovePicker
          title={moves.picker.title}
          target={moves.picker.target}
          draft={moves.picker.draft}
          message={moves.picker.message}
          busy={moves.picker.busy}
          onCancel={moves.cancelPicker}
          onConfirm={moves.confirmPicker}
          onDraft={moves.changeDraft}
        />
      ) : null}
    </Box>
  );
}

function OrdersBody({
  view,
  page,
  query,
  scrollKey,
  move,
}: {
  view: OrderView;
  page: OrderListPage;
  query: OrderQuery;
  scrollKey: string;
  move: DashboardMoveControls | null;
}) {
  if (page.assignment === 'unlinked') {
    return (
      <EmptyState
        title="Assigned to me needs an employee link."
        detail="This login is not linked to an employee, so there are no assigned orders to show."
      />
    );
  }

  const emptyTitle = query.search.trim().length > 0
    ? 'No orders match.'
    : query.inProgress
      ? 'No orders in progress.'
      : 'No orders yet.';
  const grouped = page.groupBy !== null && page.groups !== null;

  const entries = grouped ? (
    <OrderGroups key={scrollKey} view={view} groupBy={page.groupBy!} groups={page.groups!} scrollKey={scrollKey} move={move} />
  ) : view === 'gallery' ? (
    page.items.length === 0 ? (
      <EmptyState title={emptyTitle} />
    ) : (
      <Box sx={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fill, minmax(240px, 1fr))', gap: 1.5 }}>
        {page.items.map((order) => (
          <OrderCard key={entryKey(order)} order={order} />
        ))}
      </Box>
    )
  ) : (
    <OrderTable rows={page.items} emptyTitle={emptyTitle} />
  );

  if (!grouped) {
    return entries;
  }

  return <Box sx={{ height: '100%', minHeight: 0, overflow: 'hidden' }}>{entries}</Box>;
}

function Pager({ page, onPage }: { page: OrderListPage; onPage: (page: number) => void }) {
  const grouped = page.groupBy !== null && page.groups !== null;
  const basis = grouped ? Math.max(...page.groups!.map((group) => group.total), 0) : page.total;
  if (basis === 0) {
    return null;
  }
  const pageCount = Math.max(1, Math.ceil(basis / page.pageSize));
  const start = (page.page - 1) * page.pageSize + 1;
  const end = Math.min(page.page * page.pageSize, basis);
  return (
    <Box sx={{ display: 'flex', alignItems: 'center', justifyContent: 'space-between', gap: 2, flexWrap: 'wrap', mt: 1, flex: '0 0 auto' }}>
      <Typography sx={{ fontSize: tokens.size.body }}>
        {grouped
          ? `Page ${page.page}. Each group shows at most ${page.pageSize} of its matches.`
          : `Showing ${start}–${end} of ${page.total}`}
      </Typography>
      <Box sx={{ display: 'flex', gap: 1 }}>
        <Button variant="outlined" disabled={page.page <= 1} onClick={() => onPage(page.page - 1)}>Previous</Button>
        <Button variant="outlined" disabled={page.page >= pageCount} onClick={() => onPage(page.page + 1)}>Next</Button>
      </Box>
    </Box>
  );
}

function PageTitle() {
  return (
    <Typography component="h1" sx={{ fontSize: 20, fontWeight: 700, color: (theme) => theme.palette.brandInk.main, flex: '0 0 auto' }}>
      Orders
    </Typography>
  );
}
