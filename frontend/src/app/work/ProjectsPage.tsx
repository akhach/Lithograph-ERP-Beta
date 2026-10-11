import { useEffect, useState } from 'react';
import { Link, useSearchParams } from 'react-router';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Typography from '@mui/material/Typography';
import { failureMessage, type CurrentUser } from '../api/client';
import { InitialsAvatar } from '../../shared/avatar/InitialsAvatar';
import { DeadlineDisplay } from '../../shared/deadline/DeadlineDisplay';
import { ErrorState, LoadingState } from '../../shared/states/AsyncStates';
import { UrgentIndicator } from '../../shared/urgency/UrgentFlame';
import { tokens } from '../../theme/tokens';
import { avatarColor } from '../people/avatarColors';
import { settlementLabel } from './settlementLabel';
import { workProgress } from './workProgress';
import { createWorkPermission, viewWorkPermission, workClient, type ProjectClient, type ProjectListPage } from './workClient';

const pageSize = 20;

type ProjectsPageProps = {
  user: CurrentUser;
  client?: Pick<ProjectClient, 'listProjects'>;
};

export function ProjectsPage({ user, client = workClient }: ProjectsPageProps) {
  const [params, setParams] = useSearchParams();
  const search = params.get('q') ?? '';
  const page = Math.max(1, Number(params.get('page') ?? '1') || 1);
  const [result, setResult] = useState<ProjectListPage | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [loading, setLoading] = useState(true);
  const canView = user.permissions.includes(viewWorkPermission);
  const canCreate = user.permissions.includes(createWorkPermission);

  useEffect(() => {
    if (!canView) {
      return undefined;
    }
    let ignore = false;
    void client.listProjects(search, page, pageSize).then(
      (loaded) => {
        if (!ignore) {
          setResult(loaded);
          setError(null);
          setLoading(false);
        }
      },
      (failure: unknown) => {
        if (!ignore) {
          setError(failureMessage(failure));
          setLoading(false);
        }
      },
    );
    return () => {
      ignore = true;
    };
  }, [canView, client, page, search]);

  function replaceQuery(next: { q?: string; page?: number }) {
    const paramsNext = new URLSearchParams(params);
    const query = next.q ?? search;
    const nextPage = next.page ?? page;
    if (query.trim()) {
      paramsNext.set('q', query);
    } else {
      paramsNext.delete('q');
    }
    if (nextPage > 1) {
      paramsNext.set('page', String(nextPage));
    } else {
      paramsNext.delete('page');
    }
    setParams(paramsNext);
  }

  if (!canView) {
    return (
      <Box sx={{ p: 2 }}>
        <Typography component="h1" sx={{ fontSize: 20, fontWeight: 700, m: 0 }}>Projects</Typography>
        <Typography sx={{ mt: 1 }}>You do not have permission to view projects.</Typography>
      </Box>
    );
  }

  const lastPage = result ? Math.max(1, Math.ceil(result.total / result.pageSize)) : 1;

  return (
    <Box sx={{ minWidth: 0, p: 2, overflowX: 'hidden' }}>
      <Box sx={{ display: 'flex', flexWrap: 'wrap', gap: 1, alignItems: 'center', mb: 2 }}>
        <Typography component="h1" sx={{ fontSize: 20, fontWeight: 700, m: 0 }}>Projects</Typography>
        <Box sx={{ flex: '1 1 8px' }} />
        {canCreate ? <Button component={Link} to="/projects/new" variant="contained">New project</Button> : null}
      </Box>
      <Box
        component="input"
        aria-label="Search projects"
        value={search}
        onChange={(event) => replaceQuery({ q: event.target.value, page: 1 })}
        placeholder="Search by name, client, or reference"
        sx={{
          boxSizing: 'border-box',
          width: 'min(420px, 100%)',
          minHeight: tokens.size.control,
          mb: 2,
          px: 1,
          border: 1,
          borderColor: 'divider',
          borderRadius: 1,
          font: 'inherit',
        }}
      />
      {loading ? <LoadingState label="Loading projects" /> : null}
      {error ? <ErrorState title="Projects could not be loaded." detail={error} /> : null}
      {result && result.total === 0 ? (
        <Typography>{search.trim() ? 'No projects match this search.' : 'No projects yet.'}</Typography>
      ) : null}
      <Box sx={{ display: 'flex', flexDirection: 'column', gap: 1, minWidth: 0 }}>
        {result?.items.map((project) => {
          const progress = workProgress(project.finishedChildCount, project.unfinishedChildCount, project.cancelledChildCount);
          const payment = settlementLabel(project.settlementState);
          return (
            <Box
              key={project.id}
              component="article"
              aria-label={project.title}
              sx={{ p: 1, border: 1, borderColor: 'divider', borderRadius: 1, minWidth: 0, display: 'flex', flexWrap: 'wrap', gap: 1, alignItems: 'center' }}
            >
              <Box sx={{ flex: '1 1 220px', minWidth: 0 }}>
                <Box
                  component={Link}
                  to={`/projects/${project.id}`}
                  sx={{ fontWeight: 700, color: 'inherit', overflowWrap: 'anywhere' }}
                >
                  {project.title}
                </Box>
                <Typography sx={{ fontSize: 12, color: 'text.secondary', overflowWrap: 'anywhere' }}>{project.referenceNumber}</Typography>
              </Box>
              <Typography sx={{ flex: '1 1 140px', minWidth: 0, fontSize: tokens.size.body, overflowWrap: 'anywhere' }}>{project.customerName}</Typography>
              <Box sx={{ flex: '1 1 220px', minWidth: 0 }}>
                <Typography sx={{ fontSize: tokens.size.body }}>{progress.counts}</Typography>
                <Typography sx={{ fontSize: 12, color: 'text.secondary' }}>Work progress is not payment or full completion.</Typography>
                {payment ? <Typography sx={{ fontSize: 12, color: 'text.secondary' }}>{payment}</Typography> : null}
              </Box>
              <Box sx={{ display: 'flex', alignItems: 'center', gap: 0.5 }}>
                <DeadlineDisplay value={project.deadline} />
                {project.isUrgent ? <UrgentIndicator /> : null}
              </Box>
              {project.assigneeInitials ? (
                <InitialsAvatar initials={project.assigneeInitials} color={avatarColor(project.assigneeColor ?? '')} label={project.assigneeName ?? project.assigneeInitials} />
              ) : (
                <Typography sx={{ fontSize: tokens.size.body, color: 'text.secondary' }}>No assignee</Typography>
              )}
            </Box>
          );
        })}
      </Box>
      {result && result.total > result.pageSize ? (
        <Box sx={{ display: 'flex', gap: 1, alignItems: 'center', mt: 2 }}>
          <Button variant="outlined" disabled={page <= 1} onClick={() => replaceQuery({ page: page - 1 })}>Previous page</Button>
          <Typography sx={{ fontSize: tokens.size.body }}>{`Page ${page} of ${lastPage}`}</Typography>
          <Button variant="outlined" disabled={page >= lastPage} onClick={() => replaceQuery({ page: page + 1 })}>Next page</Button>
        </Box>
      ) : null}
    </Box>
  );
}
