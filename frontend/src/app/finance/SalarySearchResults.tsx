import { Button, Stack, Typography } from '@mui/material';
import type { ReactNode } from 'react';
import type { SalaryPage } from './salaryClient';

export function SearchResults<T>({ page, onPage, empty, disabled, children }: {
  page: SalaryPage<T>; onPage: (page: number) => void; empty: string; disabled: boolean; children: ReactNode;
}) {
  return <Stack spacing={0.5} sx={{ mt: 1, alignItems: 'flex-start' }}>
    {page.items.length ? children : <Typography variant="body2">{empty}</Typography>}
    {page.total > page.pageSize && <Stack direction="row" spacing={1} sx={{ alignItems: 'center' }}>
      <Button disabled={disabled || page.page === 1} onClick={() => onPage(page.page - 1)}>Previous</Button>
      <Typography variant="body2">Page {page.page} of {Math.ceil(page.total / page.pageSize)}</Typography>
      <Button disabled={disabled || page.page * page.pageSize >= page.total} onClick={() => onPage(page.page + 1)}>Next</Button>
    </Stack>}
  </Stack>;
}
