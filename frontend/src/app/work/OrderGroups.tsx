import { useEffect, useLayoutEffect, useRef, type ReactNode } from 'react';
import Box from '@mui/material/Box';
import Typography from '@mui/material/Typography';
import { indicatorColors, tokens } from '../../theme/tokens';
import type { DashboardMoveControls } from './useDashboardMove';
import { canMoveRecord, columnDropState } from './movePlan';
import { GroupedOrderTable, OrderCard } from './orderCards';
import { readScrollMap, writeScrollMap } from './ordersScroll';
import { entryKey, type OrderListGroup, type OrderListItem } from './workClient';

const deadlineColumns = [
  ['urgent', 'Urgent'],
  ['past_deadline', 'Past deadline'],
  ['today', 'Today'],
  ['next_7_days', 'Next 7 days'],
  ['later', 'Later'],
  ['no_deadline', 'No deadline'],
] as const;

const statusColumns = [
  ['needs_clarification', 'Needs clarification'],
  ['pricing', 'Pricing'],
  ['in_production', 'In production'],
  ['on_hold', 'On hold'],
  ['awaiting_payment', 'Awaiting payment'],
] as const;

type ColumnSpec = readonly (readonly [string, string])[];

function alignGroups(specs: ColumnSpec, groups: readonly OrderListGroup[]) {
  return specs.map(([id, title]) => {
    const found = groups.find((group) => group.id === id);
    return { id, title, total: found?.total ?? 0, items: found?.items ?? [] };
  });
}

export function OrderGroups({
  view,
  groupBy,
  groups,
  scrollKey,
  move = null,
}: {
  view: 'gallery' | 'list';
  groupBy: 'deadline' | 'status';
  groups: readonly OrderListGroup[];
  scrollKey: string;
  move?: DashboardMoveControls | null;
}) {
  const columns = alignGroups(groupBy === 'status' ? statusColumns : deadlineColumns, groups);
  const scrollTops = useRef<Record<string, number>>(readScrollMap(scrollKey));
  useEffect(() => {
    if (!move?.draggingId) {
      return undefined;
    }
    const onDragOver = (event: DragEvent) => {
      const pointed = document.elementFromPoint(event.clientX, event.clientY);
      const column = pointed?.closest('[data-column]');
      const scroller = column?.querySelector('[data-scroll="column"]');
      if (!(scroller instanceof HTMLElement)) {
        return;
      }
      const rect = scroller.getBoundingClientRect();
      if (event.clientY < rect.top + 36) {
        scroller.scrollTop -= 16;
      } else if (event.clientY > rect.bottom - 36) {
        scroller.scrollTop += 16;
      }
    };
    document.addEventListener('dragover', onDragOver);
    return () => document.removeEventListener('dragover', onDragOver);
  }, [move?.draggingId]);
  if (view === 'list') {
    return (
      <PageScroller scrollKey={scrollKey}>
        <GroupedOrderTable columns={columns} moveControl={move?.moveControl} />
      </PageScroller>
    );
  }

  return (
    <Box
      sx={{
        display: 'grid',
        gridTemplateColumns: `repeat(${columns.length}, minmax(0, 1fr))`,
        gap: 0.75,
        height: '100%',
        minHeight: 0,
        overflow: 'hidden',
      }}
    >
      {columns.map((column) => {
        const dropState = move?.draggingColumn ? columnDropState(groupBy, column.id, move.draggingColumn) : null;
        return (
          <Box
            key={column.id}
            data-column={column.id}
            data-drop-state={dropState ?? undefined}
            onDragOver={(event) => {
              if (!move?.draggingId) {
                return;
              }
              event.preventDefault();
              if (event.dataTransfer) {
                event.dataTransfer.dropEffect = dropState === 'same' ? 'none' : 'move';
              }
            }}
            onDrop={(event) => {
              if (!move?.draggingId) {
                return;
              }
              event.preventDefault();
              const pointed = event.target instanceof Element ? event.target : null;
              if (pointed?.closest('[data-drop-target="payment_pending"]')) {
                move.onDrop('payment_pending');
                return;
              }
              move.onDrop(column.id);
            }}
            sx={{
              display: 'flex',
              flexDirection: 'column',
              minWidth: 0,
              minHeight: 0,
              bgcolor: 'background.paper',
              border: 1,
              borderColor: 'divider',
              borderRadius: 1,
              outline: dropState === 'valid' ? tokens.focus : dropState === 'invalid' ? `2px solid ${indicatorColors.errorBorder}` : 'none',
              outlineOffset: '-2px',
            }}
          >
            <GroupHeading id={column.id} title={column.title} shown={column.items.length} total={column.total} dropState={dropState} />
            <ColumnScroller label={column.title} columnId={column.id} scrollKey={scrollKey} scrollTops={scrollTops}>
              <GroupEntries items={column.items} total={column.total} columnId={column.id} move={move} dragging={Boolean(move?.draggingId)} />
            </ColumnScroller>
          </Box>
        );
      })}
    </Box>
  );
}

function GroupHeading({
  id,
  title,
  shown,
  total,
  dropState,
}: {
  id: string;
  title: string;
  shown: number;
  total: number;
  dropState: 'valid' | 'invalid' | 'same' | null;
}) {
  return (
    <Box sx={{ px: 1, pt: 1, pb: 0.5, flex: '0 0 auto' }}>
      <Typography id={`group-${id}`} component="h2" sx={{ fontSize: tokens.size.body, fontWeight: 700, overflowWrap: 'break-word', m: 0 }}>
        {title}
      </Typography>
      <Typography sx={{ fontSize: 12, color: 'text.secondary' }}>{`${shown} of ${total}`}</Typography>
      {dropState === 'valid' ? <Typography sx={{ fontSize: 12, color: 'text.secondary' }}>Drop here</Typography> : null}
      {dropState === 'invalid' ? (
        <Typography sx={{ fontSize: 12, color: indicatorColors.errorForeground }}>Not a move target</Typography>
      ) : null}
    </Box>
  );
}

function GroupEntries({
  items,
  total,
  columnId,
  move,
  dragging,
}: {
  items: OrderListItem[];
  total: number;
  columnId: string;
  move: DashboardMoveControls | null;
  dragging: boolean;
}) {
  const pending = columnId === 'no_deadline' ? items.filter((item) => item.subsection === 'payment_pending') : [];
  const leading = columnId === 'no_deadline' ? items.filter((item) => item.subsection !== 'payment_pending') : items;
  if (items.length === 0) {
    return (
      <Typography sx={{ px: 1, pb: 1, fontSize: tokens.size.body, color: 'text.secondary' }}>
        {total === 0 ? 'No matches' : 'No items on this page'}
      </Typography>
    );
  }

  return (
    <Box sx={{ display: 'flex', flexDirection: 'column', gap: 0.75, px: 0.75, pb: 1 }}>
      {leading.length > 0 ? <CardList items={leading} columnId={columnId} move={move} /> : null}
      {pending.length > 0 ? (
        <Box
          component="section"
          aria-label="Work finished · Payment pending"
          data-drop-target="payment_pending"
          data-drop-state={dragging ? 'invalid' : undefined}
          onDragOver={(event) => {
            if (!dragging) {
              return;
            }
            event.preventDefault();
            event.stopPropagation();
            if (event.dataTransfer) {
              event.dataTransfer.dropEffect = 'move';
            }
          }}
          onDrop={(event) => {
            if (!move) {
              return;
            }
            event.preventDefault();
            event.stopPropagation();
            move.onDrop('payment_pending');
          }}
          sx={{ outline: dragging ? `2px solid ${indicatorColors.errorBorder}` : 'none', outlineOffset: '-2px', borderRadius: 1 }}
        >
          <Typography component="h3" sx={{ fontSize: tokens.size.body, fontWeight: 700, overflowWrap: 'break-word', m: 0, mb: 0.75 }}>
            Work finished · Payment pending
          </Typography>
          {dragging ? (
            <Typography sx={{ fontSize: 12, color: indicatorColors.errorForeground, mb: 0.75 }}>Not a move target</Typography>
          ) : null}
          <CardList items={pending} columnId={columnId} move={move} />
        </Box>
      ) : null}
    </Box>
  );
}

function CardList({
  items,
  columnId,
  move,
}: {
  items: OrderListItem[];
  columnId: string;
  move: DashboardMoveControls | null;
}) {
  return (
    <Box sx={{ display: 'flex', flexDirection: 'column', gap: 0.75 }}>
      {items.map((item) => (
        <OrderCard
          key={entryKey(item)}
          order={item}
          compact
          draggable={Boolean(move) && !move?.dragLocked && canMoveRecord(item)}
          busy={move?.pendingId === item.id}
          onDragStart={move ? () => move.onDragStart(item, columnId) : undefined}
          onDragEnd={move?.onDragEnd}
          action={move?.moveControl(item, columnId)}
        />
      ))}
    </Box>
  );
}

function PageScroller({ scrollKey, children }: { scrollKey: string; children: ReactNode }) {
  const ref = useRef<HTMLDivElement>(null);
  useLayoutEffect(() => {
    const node = ref.current;
    if (!node) {
      return undefined;
    }
    const saved = readScrollMap(scrollKey).page;
    if (saved !== undefined) {
      node.scrollTop = saved;
    }
    return () => {
      const positions = readScrollMap(scrollKey);
      positions.page = node.scrollTop;
      writeScrollMap(scrollKey, positions);
    };
  }, [scrollKey]);
  return (
    <Box
      ref={ref}
      role="region"
      aria-label="Grouped list"
      data-scroll="page"
      onScroll={(event) => {
        const positions = readScrollMap(scrollKey);
        positions.page = event.currentTarget.scrollTop;
        writeScrollMap(scrollKey, positions);
      }}
      sx={{ height: '100%', maxHeight: '100%', overflowX: 'hidden', overflowY: 'auto', minHeight: 0 }}
    >
      {children}
    </Box>
  );
}

function ColumnScroller({
  label,
  columnId,
  scrollKey,
  scrollTops,
  children,
}: {
  label: string;
  columnId: string;
  scrollKey: string;
  scrollTops: { current: Record<string, number> };
  children: ReactNode;
}) {
  const ref = useRef<HTMLDivElement>(null);
  useLayoutEffect(() => {
    const node = ref.current;
    const positions = scrollTops.current;
    if (!node) {
      return undefined;
    }
    const saved = positions[columnId];
    if (saved !== undefined) {
      node.scrollTop = saved;
    }
    return () => {
      positions[columnId] = node.scrollTop;
      const stored = readScrollMap(scrollKey);
      stored[columnId] = node.scrollTop;
      writeScrollMap(scrollKey, stored);
    };
  }, [columnId, scrollKey, scrollTops]);
  useEffect(() => {
    const node = ref.current;
    if (!node) {
      return undefined;
    }
    const onWheel = (event: WheelEvent) => {
      event.preventDefault();
      node.scrollTop += event.deltaY;
      const stored = readScrollMap(scrollKey);
      stored[columnId] = node.scrollTop;
      writeScrollMap(scrollKey, stored);
    };
    node.addEventListener('wheel', onWheel, { passive: false });
    return () => node.removeEventListener('wheel', onWheel);
  }, [columnId, scrollKey]);

  return (
    <Box
      ref={ref}
      role="region"
      aria-label={`${label} cards`}
      data-scroll="column"
      sx={{ overflowY: 'auto', overflowX: 'hidden', flex: '1 1 auto', minHeight: 0 }}
    >
      {children}
    </Box>
  );
}
