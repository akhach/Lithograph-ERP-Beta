import { useRef, useState, type DragEvent, type MouseEvent, type ReactNode } from 'react';
import { Link } from 'react-router';
import Box from '@mui/material/Box';
import Typography from '@mui/material/Typography';
import { InitialsAvatar } from '../../shared/avatar/InitialsAvatar';
import { DeadlineDisplay } from '../../shared/deadline/DeadlineDisplay';
import { StatusChip } from '../../shared/status/StatusChip';
import { DataTable, type DataColumn } from '../../shared/table/DataTable';
import { UrgentIndicator } from '../../shared/urgency/UrgentFlame';
import { indicatorColors, tokens } from '../../theme/tokens';
import { avatarColor } from '../people/avatarColors';
import { orderStatusId } from './orderStatus';
import { settlementLabel } from './settlementLabel';
import { formatAgreedAmount } from './agreedPrice';
import { entryKey, type OrderListItem } from './workClient';

export function OrderCard({
  order,
  compact = false,
  draggable = false,
  busy = false,
  onDragStart,
  onDragEnd,
  action,
}: {
  order: OrderListItem;
  compact?: boolean;
  draggable?: boolean;
  busy?: boolean;
  onDragStart?: () => void;
  onDragEnd?: () => void;
  action?: ReactNode;
}) {
  const label = order.recordType === 'project' ? `Project ${order.title}` : order.title;
  const dragged = useRef(false);
  return (
    <Box
      component="article"
      aria-label={label}
      aria-busy={busy || undefined}
      draggable={draggable || undefined}
      onDragStart={(event: DragEvent) => {
        dragged.current = true;
        if (event.dataTransfer) {
          event.dataTransfer.effectAllowed = 'move';
          event.dataTransfer.setData('text/plain', order.id);
        }
        onDragStart?.();
      }}
      onDragEnd={() => {
        onDragEnd?.();
        window.setTimeout(() => {
          dragged.current = false;
        }, 0);
      }}
      sx={{
        position: 'relative',
        bgcolor: 'background.paper',
        border: 1,
        borderColor: 'divider',
        borderRadius: 1,
        overflow: 'hidden',
        containerType: 'inline-size',
        minWidth: 0,
        cursor: draggable ? 'grab' : undefined,
        opacity: busy ? 0.72 : 1,
      }}
    >
      {order.recordType === 'project' ? (
        <Typography sx={{ px: 1, pt: 1, fontSize: tokens.size.body, fontWeight: 700 }}>Project</Typography>
      ) : (
        <OrderPreview fileId={order.previewFileId} compact={compact} />
      )}
      <Box sx={{ p: 1, display: 'flex', flexDirection: 'column', gap: 0.5 }}>
        <Box sx={{ display: 'flex', justifyContent: 'space-between', gap: 0.75, alignItems: 'flex-start' }}>
          <OrderTitle
            order={order}
            stretch
            onClick={(event) => {
              if (dragged.current) {
                event.preventDefault();
                event.stopPropagation();
                dragged.current = false;
              }
            }}
          />
          {order.assignee ? (
            <InitialsAvatar initials={order.assignee.initials} color={avatarColor(order.assignee.avatarColor)} label={order.assignee.fullName} />
          ) : null}
        </Box>
        <Typography sx={{ fontSize: tokens.size.body, overflowWrap: 'break-word' }}>{order.clientName}</Typography>
        <OrderStatus status={order.derivedStatus} />
        <SettlementLine state={order.settlementState} />
        <AgreedTotalLine total={order.agreedTotal} currency={order.agreedCurrency} />
        <DeadlineLine order={order} />
        {action ? <Box sx={{ position: 'relative', zIndex: 2 }}>{action}</Box> : null}
        <Typography
          className="order-reference"
          sx={{
            fontSize: 12,
            color: 'text.secondary',
            overflowWrap: 'break-word',
            '@container (max-width: 240px)': { display: 'none' },
          }}
        >
          {order.referenceNumber}
        </Typography>
      </Box>
    </Box>
  );
}

function OrderPreview({ fileId, compact }: { fileId: string | null; compact: boolean }) {
  const [failed, setFailed] = useState(false);
  const height = compact ? 64 : 96;
  const frame = {
    height,
    display: 'flex',
    alignItems: 'center',
    justifyContent: 'center',
    bgcolor: 'background.default',
    color: 'text.secondary',
    fontSize: tokens.size.body,
  } as const;
  if (!fileId || failed) {
    return <Box sx={frame}>{fileId && failed ? 'Image unavailable' : 'No image yet'}</Box>;
  }
  return (
    <Box sx={frame}>
      <Box
        component="img"
        alt=""
        draggable={false}
        loading="lazy"
        src={`/api/files/${fileId}/content`}
        onError={() => setFailed(true)}
        sx={{ maxWidth: '100%', maxHeight: '100%', objectFit: 'contain' }}
      />
    </Box>
  );
}

function OrderTitle({ order, stretch = false, onClick }: { order: OrderListItem; stretch?: boolean; onClick?: (event: MouseEvent) => void }) {
  const sx = {
    fontSize: tokens.size.body,
    fontWeight: 700,
    overflowWrap: 'break-word',
    color: 'inherit',
    textDecoration: 'none',
    m: 0,
  } as const;
  if (order.recordType !== 'order') {
    return (
      <Box
        component={Link}
        to={`/projects/${order.id}`}
        draggable={false}
        onClick={onClick}
        sx={{
          ...sx,
          ...(stretch ? { '&::after': { content: '""', position: 'absolute', inset: 0, zIndex: 0 } } : {}),
        }}
      >
        {order.title}
      </Box>
    );
  }
  return (
    <Box
      component={Link}
      to={`/orders/${order.id}`}
      draggable={false}
      onClick={onClick}
      sx={{
        ...sx,
        ...(stretch ? { '&::after': { content: '""', position: 'absolute', inset: 0, zIndex: 0 } } : {}),
      }}
    >
      {order.title}
    </Box>
  );
}

export function OrderStatus({ status }: { status: string }) {
  const id = orderStatusId(status);
  if (!id) {
    return <Typography sx={{ fontSize: tokens.size.body, overflowWrap: 'break-word' }}>{status === 'open' ? 'Open' : status}</Typography>;
  }
  return <StatusChip status={id} />;
}

export function AgreedTotalLine({ total, currency }: { total?: number | null; currency?: string | null }) {
  if (total == null || !currency) {
    return null;
  }
  return (
    <Typography sx={{ fontSize: tokens.size.body, overflowWrap: 'break-word' }}>
      {formatAgreedAmount(total, currency)}
    </Typography>
  );
}

export function SettlementLine({ state }: { state: string }) {
  const label = settlementLabel(state);
  if (!label) {
    return null;
  }
  return (
    <Typography sx={{ fontSize: tokens.size.body, overflowWrap: 'break-word', color: 'text.secondary' }}>
      {label}
    </Typography>
  );
}

const listColumns: DataColumn<OrderListItem>[] = [
  {
    id: 'title',
    header: 'Title',
    render: (row) => (
      <Box>
        {row.recordType === 'project' ? (
          <Typography sx={{ fontSize: 12, fontWeight: 700 }}>Project</Typography>
        ) : null}
        <OrderTitle order={row} />
        <Typography className="order-reference" sx={{ fontSize: 12, color: 'text.secondary', overflowWrap: 'break-word' }}>{row.referenceNumber}</Typography>
      </Box>
    ),
  },
  {
    id: 'client',
    header: 'Client',
    render: (row) => <Typography sx={{ fontSize: tokens.size.body, overflowWrap: 'break-word' }}>{row.clientName}</Typography>,
  },
  {
    id: 'status',
    header: 'Status',
    render: (row) => (
      <Box sx={{ display: 'flex', flexDirection: 'column', gap: 0.5, alignItems: 'flex-start' }}>
        <OrderStatus status={row.derivedStatus} />
        <SettlementLine state={row.settlementState} />
        <AgreedTotalLine total={row.agreedTotal} currency={row.agreedCurrency} />
      </Box>
    ),
  },
  {
    id: 'deadline',
    header: 'Deadline',
    render: (row) => <DeadlineLine order={row} />,
  },
  {
    id: 'assignee',
    header: 'Assignee',
    render: (row) => row.assignee ? (
      <Box sx={{ display: 'flex', alignItems: 'center', gap: 1 }}>
        <InitialsAvatar initials={row.assignee.initials} color={avatarColor(row.assignee.avatarColor)} label={row.assignee.fullName} />
        <Typography sx={{ fontSize: tokens.size.body, overflowWrap: 'break-word', minWidth: 0 }}>{row.assignee.fullName}</Typography>
      </Box>
    ) : (
      <Typography sx={{ fontSize: tokens.size.body, color: 'text.secondary' }}>No assignee</Typography>
    ),
  },
  {
    id: 'project',
    header: 'Project',
    render: (row) => row.recordType === 'project' ? (
      <Typography sx={{ fontSize: tokens.size.body }}>This project</Typography>
    ) : row.projectTitle ? (
      <Box>
        <Typography sx={{ fontSize: tokens.size.body, overflowWrap: 'break-word' }}>{row.projectTitle}</Typography>
        <Typography sx={{ fontSize: 12, color: 'text.secondary' }}>{row.projectReferenceNumber}</Typography>
      </Box>
    ) : (
      <Typography sx={{ fontSize: tokens.size.body }}>Standalone</Typography>
    ),
  },
];

export function OrderTable({ rows, emptyTitle, scroll = true }: { rows: readonly OrderListItem[]; emptyTitle: string; scroll?: boolean }) {
  return <DataTable columns={listColumns} rows={rows} getRowKey={entryKey} emptyTitle={emptyTitle} scroll={scroll} />;
}

export type GroupedColumn = {
  id: string;
  title: string;
  total: number;
  items: readonly OrderListItem[];
};

const groupedWidths = ['24%', '16%', '20%', '15%', '13%', '12%'] as const;

export function GroupedOrderTable({
  columns,
  moveControl,
}: {
  columns: readonly GroupedColumn[];
  moveControl?: (item: OrderListItem, columnId: string) => ReactNode;
}) {
  return (
    <Box
      component="table"
      sx={{
        width: '100%',
        tableLayout: 'fixed',
        borderCollapse: 'collapse',
        bgcolor: 'background.paper',
        border: 1,
        borderColor: 'divider',
        borderRadius: 1,
      }}
    >
      <colgroup>
        {groupedWidths.map((width) => (
          <col key={width} style={{ width }} />
        ))}
      </colgroup>
      <thead>
        <tr>
          {listColumns.map((column) => (
            <Box
              component="th"
              key={column.id}
              scope="col"
              sx={{
                textAlign: 'left',
                fontWeight: 700,
                fontSize: tokens.size.body,
                p: 1,
                borderBottom: 1,
                borderColor: 'divider',
                bgcolor: 'background.default',
                overflowWrap: 'break-word',
              }}
            >
              {column.header}
            </Box>
          ))}
        </tr>
      </thead>
      <tbody>
        {columns.map((column) => (
          <GroupRows key={column.id} column={column} moveControl={moveControl} />
        ))}
      </tbody>
    </Box>
  );
}

function GroupRows({
  column,
  moveControl,
}: {
  column: GroupedColumn;
  moveControl?: (item: OrderListItem, columnId: string) => ReactNode;
}) {
  const pending = column.id === 'no_deadline' ? column.items.filter((item) => item.subsection === 'payment_pending') : [];
  const leading = column.id === 'no_deadline' ? column.items.filter((item) => item.subsection !== 'payment_pending') : column.items;
  return (
    <>
      <tr>
        <Box
          component="th"
          scope="colgroup"
          colSpan={listColumns.length}
          sx={{ textAlign: 'left', bgcolor: 'background.default', px: 1, py: 0.75, borderBottom: 1, borderColor: 'divider' }}
        >
          <Typography id={`group-${column.id}`} component="h2" sx={{ fontSize: tokens.size.body, fontWeight: 700, m: 0 }}>
            {column.title}
          </Typography>
          <Typography sx={{ fontSize: 12, color: 'text.secondary' }}>{`${column.items.length} of ${column.total}`}</Typography>
        </Box>
      </tr>
      {column.items.length === 0 ? (
        <tr>
          <Box component="td" colSpan={listColumns.length} sx={{ px: 1, py: 1, fontSize: tokens.size.body, color: 'text.secondary' }}>
            {column.total === 0 ? 'No matches' : 'No items on this page'}
          </Box>
        </tr>
      ) : (
        <>
          {leading.map((item) => (
            <ItemRow key={entryKey(item)} item={item} columnId={column.id} moveControl={moveControl} />
          ))}
          {pending.length > 0 ? (
            <tr>
              <Box component="th" scope="colgroup" colSpan={listColumns.length} sx={{ textAlign: 'left', px: 1, py: 0.75, borderBottom: 1, borderColor: 'divider' }}>
                <Typography component="h3" sx={{ fontSize: tokens.size.body, fontWeight: 700, m: 0 }}>
                  Work finished · Payment pending
                </Typography>
              </Box>
            </tr>
          ) : null}
          {pending.map((item) => (
            <ItemRow key={entryKey(item)} item={item} columnId={column.id} moveControl={moveControl} />
          ))}
        </>
      )}
    </>
  );
}

function ItemRow({
  item,
  columnId,
  moveControl,
}: {
  item: OrderListItem;
  columnId: string;
  moveControl?: (item: OrderListItem, columnId: string) => ReactNode;
}) {
  return (
    <tr>
      {listColumns.map((column) => (
        <Box
          component="td"
          key={column.id}
          sx={{
            p: 1,
            borderBottom: 1,
            borderColor: 'divider',
            verticalAlign: 'top',
            overflowWrap: 'break-word',
            wordBreak: 'normal',
            minWidth: 0,
          }}
        >
          {column.render(item)}
          {column.id === 'title' && moveControl ? (
            <Box sx={{ mt: 0.5 }}>{moveControl(item, columnId)}</Box>
          ) : null}
        </Box>
      ))}
    </tr>
  );
}

function DeadlineLine({ order }: { order: OrderListItem }) {
  return (
    <Box sx={{ display: 'flex', alignItems: 'center', gap: 0.75, flexWrap: 'wrap' }}>
      <DeadlineDisplay value={order.deadline} />
      {order.isUrgent ? <UrgentIndicator /> : null}
      {order.overdue ? <OverdueMark /> : null}
    </Box>
  );
}

function OverdueMark() {
  return (
    <Box
      component="span"
      sx={{
        display: 'inline-flex',
        alignItems: 'center',
        gap: 0.5,
        color: indicatorColors.conflictForeground,
        fontSize: tokens.size.body,
        fontWeight: 700,
      }}
    >
      <Box component="svg" viewBox="0 0 14 14" aria-hidden width={14} height={14} sx={{ flex: '0 0 auto' }}>
        <path d="M7 1.5 13 12.5H1L7 1.5Z" fill="none" stroke="currentColor" strokeWidth="1.4" />
        <path d="M7 5.2v3.2" stroke="currentColor" strokeWidth="1.4" strokeLinecap="round" />
        <circle cx="7" cy="10.2" r="0.7" fill="currentColor" />
      </Box>
      Overdue
    </Box>
  );
}
