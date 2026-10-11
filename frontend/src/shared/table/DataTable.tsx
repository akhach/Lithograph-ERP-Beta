import type { ReactNode } from 'react';
import Box from '@mui/material/Box';
import { tokens } from '../../theme/tokens';
import { EmptyState } from '../states/AsyncStates';

export type DataColumn<Row> = {
  id: string;
  header: string;
  render: (row: Row) => ReactNode;
};

type DataTableProps<Row> = {
  columns: readonly DataColumn<Row>[];
  rows: readonly Row[];
  getRowKey: (row: Row) => string;
  emptyTitle: string;
  scroll?: boolean;
};

export function DataTable<Row>({ columns, rows, getRowKey, emptyTitle, scroll = true }: DataTableProps<Row>) {
  if (rows.length === 0) {
    return <EmptyState title={emptyTitle} />;
  }

  return (
    <Box sx={{ overflowX: scroll ? 'auto' : 'visible', bgcolor: 'background.paper', border: 1, borderColor: 'divider', borderRadius: 1 }}>
      <Box component="table" sx={{ width: '100%', borderCollapse: 'collapse', fontSize: tokens.size.body }}>
        <thead>
          <tr>
            {columns.map((column) => (
              <Box
                component="th"
                key={column.id}
                scope="col"
                sx={{
                  textAlign: 'left',
                  fontWeight: 700,
                  p: 1.25,
                  borderBottom: 1,
                  borderColor: 'divider',
                  bgcolor: 'background.default',
                }}
              >
                {column.header}
              </Box>
            ))}
          </tr>
        </thead>
        <tbody>
          {rows.map((row) => (
            <tr key={getRowKey(row)}>
              {columns.map((column) => (
                <Box
                  component="td"
                  key={column.id}
                  sx={{
                    p: 1.25,
                    borderBottom: 1,
                    borderColor: 'divider',
                    verticalAlign: 'top',
                    overflowWrap: 'break-word',
                  }}
                >
                  {column.render(row)}
                </Box>
              ))}
            </tr>
          ))}
        </tbody>
      </Box>
    </Box>
  );
}
