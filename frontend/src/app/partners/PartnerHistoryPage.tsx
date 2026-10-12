import { useEffect, useState } from 'react';
import { Link, useLocation, useParams, useSearchParams } from 'react-router';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import TextField from '@mui/material/TextField';
import ToggleButton from '@mui/material/ToggleButton';
import ToggleButtonGroup from '@mui/material/ToggleButtonGroup';
import Typography from '@mui/material/Typography';
import { failureMessage, type CurrentUser } from '../api/client';
import { ErrorState, LoadingState } from '../../shared/states/AsyncStates';
import { tokens } from '../../theme/tokens';
import { formatWall } from '../work/orderDeadline';
import { formatAgreedAmount } from '../work/agreedPrice';
import { OrderStatus } from '../work/orderCards';
import { viewWorkPermission } from '../work/workClient';
import {
  partnersClient,
  viewPartnersPermission,
  type PartnerCompany,
  type PartnerContact,
  type PartnersClient,
} from './partnersClient';
import {
  historyPageSize,
  partnerHistoryClient,
  type HistoryKind,
  type HistoryView,
  type PartnerHistoryChildPage,
  type PartnerHistoryClient,
  type PartnerHistoryItem,
  type PartnerHistoryPage as HistoryPage,
} from './partnerHistoryClient';

type PartnerHistoryPageProps = {
  user: CurrentUser;
  subject: 'company' | 'contact';
  partners?: PartnersClient;
  history?: PartnerHistoryClient;
};

const viewHelp: Record<HistoryView, string> = {
  company: 'This view lists the linked company\'s projects and standalone orders.',
  handled: 'This view lists work that still names this contact as the representative.',
  personal: 'This view lists work whose customer is this contact. Company work is not included.',
};

export function PartnerHistoryPage({
  user,
  subject,
  partners = partnersClient,
  history = partnerHistoryClient,
}: PartnerHistoryPageProps) {
  const location = useLocation();
  const params = useParams();
  const subjectId = (subject === 'company' ? params.companyId : params.contactId) ?? '';
  const [searchParams, setSearchParams] = useSearchParams();
  const canViewPartners = user.permissions.includes(viewPartnersPermission);
  const canViewWork = user.permissions.includes(viewWorkPermission);
  const requestedView = searchParams.get('view');
  const search = searchParams.get('q') ?? '';
  const page = Math.max(1, Number(searchParams.get('page') ?? '1') || 1);
  const childPage = Math.max(1, Number(searchParams.get('childPage') ?? '1') || 1);
  const expanded = searchParams.get('expanded');
  const [company, setCompany] = useState<PartnerCompany | null>(null);
  const [contact, setContact] = useState<PartnerContact | null>(null);
  const view: HistoryView = subject === 'company'
    ? 'company'
    : requestedView === 'handled' || requestedView === 'personal' || requestedView === 'company'
      ? requestedView
      : contact && !contact.companyId
        ? 'personal'
        : 'company';
  const [historyPage, setHistoryPage] = useState<HistoryPage | null>(null);
  const [children, setChildren] = useState<PartnerHistoryChildPage | null>(null);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [childError, setChildError] = useState<string | null>(null);
  const [loading, setLoading] = useState(canViewPartners && subjectId.length > 0);

  useEffect(() => {
    if (!canViewPartners || !subjectId) {
      return undefined;
    }
    let cancelled = false;
    const request = subject === 'company' ? partners.getCompany(subjectId) : partners.getContact(subjectId);
    void request.then(
      (record) => {
        if (cancelled) {
          return;
        }
        if (subject === 'company') {
          setCompany(record as PartnerCompany);
          setContact(null);
        } else {
          setContact(record as PartnerContact);
          setCompany(null);
        }
        setLoadError(null);
        if (!canViewWork) {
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
  }, [canViewPartners, canViewWork, partners, subject, subjectId]);

  useEffect(() => {
    if (!canViewPartners || !canViewWork || !subjectId) {
      return undefined;
    }
    let cancelled = false;
    void history.listHistory({ subject, id: subjectId, view, search, page, pageSize: historyPageSize }).then(
      (result) => {
        if (cancelled) {
          return;
        }
        setHistoryPage(result);
        setLoadError(null);
        setLoading(false);
      },
      (error: unknown) => {
        if (!cancelled) {
          setHistoryPage(null);
          setLoadError(failureMessage(error));
          setLoading(false);
        }
      },
    );
    return () => {
      cancelled = true;
    };
  }, [canViewPartners, canViewWork, history, page, search, subject, subjectId, view]);

  useEffect(() => {
    if (!canViewWork || !expanded || !historyPage?.items.some((item) => item.kind === 'project' && item.id === expanded)) {
      return undefined;
    }
    let cancelled = false;
    void history.listChildren(expanded, { subject, id: subjectId, view, search, page: childPage, pageSize: historyPageSize }).then(
      (result) => {
        if (!cancelled) {
          setChildren(result);
          setChildError(null);
        }
      },
      (error: unknown) => {
        if (!cancelled) {
          setChildren(null);
          setChildError(failureMessage(error));
        }
      },
    );
    return () => {
      cancelled = true;
    };
  }, [canViewWork, childPage, expanded, history, historyPage, search, subject, subjectId, view]);

  if (!canViewPartners) {
    return (
      <Box sx={{ px: 3, py: 2 }}>
        <Typography component="h1" sx={{ fontSize: 20, fontWeight: 700 }}>Partner details</Typography>
        <Typography sx={{ mt: 1, fontSize: tokens.size.body }}>You do not have permission to view business partners.</Typography>
      </Box>
    );
  }

  if (!subjectId) {
    return <ErrorState title="This partner was not found." />;
  }

  const name = company?.name ?? contact?.name ?? historyPage?.subjectName ?? 'Partner';
  const active = company?.isActive ?? contact?.isActive ?? historyPage?.subjectActive ?? true;
  const companyHistoryAvailable = historyPage
    ? historyPage.companyHistoryAvailable
    : subject === 'company' || Boolean(contact?.companyId);
  const companyNote = historyPage?.companyHistoryNote
    ?? (contact
      ? contact.companyName
        ? `Company history is the work for ${contact.companyName}.${contact.companyIsActive === false ? ' This company is inactive.' : ''}`
        : 'This contact is not linked to a company, so there is no company history.'
      : null);

  function replaceQuery(next: { view?: HistoryView; q?: string; page?: number; expanded?: string | null; childPage?: number }) {
    const paramsNext = new URLSearchParams(searchParams);
    if (subject === 'contact') {
      paramsNext.set('view', next.view ?? view);
    } else {
      paramsNext.delete('view');
    }
    const query = next.q ?? search;
    if (query.trim()) {
      paramsNext.set('q', query);
    } else {
      paramsNext.delete('q');
    }
    const nextPage = next.page ?? page;
    if (nextPage > 1) {
      paramsNext.set('page', String(nextPage));
    } else {
      paramsNext.delete('page');
    }
    const nextExpanded = next.expanded === undefined ? expanded : next.expanded;
    if (nextExpanded) {
      paramsNext.set('expanded', nextExpanded);
    } else {
      paramsNext.delete('expanded');
    }
    const nextChildPage = next.childPage ?? (next.expanded === undefined ? childPage : 1);
    if (nextExpanded && nextChildPage > 1) {
      paramsNext.set('childPage', String(nextChildPage));
    } else {
      paramsNext.delete('childPage');
    }
    setSearchParams(paramsNext);
  }

  const returnTo = `${location.pathname}${location.search}`;

  return (
    <Box sx={{ px: { xs: 2, sm: 3 }, py: 2, minWidth: 0 }}>
      <Button component={Link} to="/partners">Business partners</Button>
      <Typography component="h1" sx={{ mt: 1, fontSize: 20, fontWeight: 700, overflowWrap: 'anywhere' }}>{name}</Typography>
      <Typography sx={{ fontSize: tokens.size.body, color: 'text.secondary' }}>
        {subject === 'company' ? 'Company' : 'Contact'}
        {active ? '' : ' · Inactive'}
      </Typography>
      {company ? <IdentityLines phone={company.phone} email={company.email} client={company.isClient} supplier={company.isSupplier} stage={company.stage} /> : null}
      {contact ? (
        <>
          <IdentityLines phone={contact.phone} email={contact.email} client={contact.isClient} supplier={contact.isSupplier} stage={contact.stage} />
          <Typography sx={{ mt: 0.5, fontSize: tokens.size.body, overflowWrap: 'anywhere' }}>
            {contact.companyName ? `Linked company: ${contact.companyName}${contact.companyIsActive === false ? ' (inactive)' : ''}` : 'No linked company'}
          </Typography>
          {!contact.isActive ? (
            <Typography sx={{ mt: 0.5, fontSize: tokens.size.body }}>This contact is inactive. Earlier representative links stay in Handled by this contact.</Typography>
          ) : null}
        </>
      ) : null}
      {loadError ? <Box sx={{ mt: 2 }}><ErrorState title="Partner history could not be loaded." detail={loadError} /></Box> : null}
      {loading && !loadError ? <LoadingState label="Loading partner history" /> : null}
      {!loading && !loadError && !canViewWork ? (
        <Typography sx={{ mt: 2, fontSize: tokens.size.body }}>You do not have permission to view this work history.</Typography>
      ) : null}
      {!loading && !loadError && canViewWork && historyPage ? (
        <Box sx={{ mt: 2, minWidth: 0 }}>
          {subject === 'contact' ? (
            <Box sx={{ mb: 1.5, minWidth: 0 }}>
              <ToggleButtonGroup
                exclusive
                size="small"
                value={view}
                aria-label="History view"
                onChange={(_, next: HistoryView | null) => {
                  if (next) {
                    replaceQuery({ view: next, page: 1, expanded: null });
                  }
                }}
                sx={{ flexWrap: 'wrap' }}
              >
                <ToggleButton value="company" disabled={!companyHistoryAvailable}>Company history</ToggleButton>
                <ToggleButton value="handled">Handled by this contact</ToggleButton>
                <ToggleButton value="personal">Personal orders</ToggleButton>
              </ToggleButtonGroup>
              {companyNote ? <Typography sx={{ mt: 1, fontSize: tokens.size.body, overflowWrap: 'anywhere' }}>{companyNote}</Typography> : null}
              {view === 'company' && !companyHistoryAvailable ? null : <Typography sx={{ fontSize: tokens.size.body, color: 'text.secondary' }}>{viewHelp[view]}</Typography>}
            </Box>
          ) : (
            <Typography sx={{ mb: 1.5, fontSize: tokens.size.body, overflowWrap: 'anywhere' }}>{historyPage.companyHistoryNote}</Typography>
          )}
          {historyPage.pricingNote ? (
            <Typography sx={{ mb: 1.5, fontSize: tokens.size.body }}>{historyPage.pricingNote}</Typography>
          ) : null}
          {view === 'company' && !historyPage.companyHistoryAvailable ? null : (
            <>
              <TextField
                label="Search this history"
                placeholder="Search this history…"
                value={search}
                onChange={(event) => replaceQuery({ q: event.target.value, page: 1, expanded: null })}
                size="small"
                sx={{ mb: 1.5, maxWidth: 420, width: '100%' }}
              />
              {historyPage.total === 0 ? (
                <Typography sx={{ fontSize: tokens.size.body }}>
                  {search.trim() ? 'No work matches this search.' : 'No work in this view yet.'}
                </Typography>
              ) : (
                <Box sx={{ display: 'grid', gap: 1, minWidth: 0 }}>
                  {historyPage.items.map((item) => (
                    <HistoryRow
                      key={`${item.kind}-${item.id}`}
                      item={item}
                      timeZone={historyPage.timeZone}
                      returnTo={returnTo}
                      nested={false}
                      expanded={item.kind === 'project' && item.id === expanded}
                      onToggle={() => replaceQuery({ expanded: item.id === expanded ? null : item.id, childPage: 1 })}
                      childrenPage={item.id === expanded && children?.projectId === item.id ? children : null}
                      childError={item.id === expanded ? childError : null}
                      onChildPage={(next) => replaceQuery({ childPage: next })}
                    />
                  ))}
                </Box>
              )}
              <HistoryPager label="History pages" page={historyPage.page} pageSize={historyPage.pageSize} total={historyPage.total} onPage={(next) => replaceQuery({ page: next, expanded: null })} />
            </>
          )}
        </Box>
      ) : null}
    </Box>
  );
}

function IdentityLines({
  phone,
  email,
  client,
  supplier,
  stage,
}: {
  phone: string | null;
  email: string | null;
  client: boolean;
  supplier: boolean;
  stage: string;
}) {
  const roles = [client ? 'Client' : null, supplier ? 'Supplier' : null].filter(Boolean).join(', ') || 'No relationship role';
  return (
    <Typography sx={{ mt: 0.5, fontSize: tokens.size.body, overflowWrap: 'anywhere' }}>
      {`${roles} · ${stage === 'established' ? 'Established' : 'Potential'} · ${phone || 'No phone'} · ${email || 'No email'}`}
    </Typography>
  );
}

function HistoryRow({
  item,
  timeZone,
  returnTo,
  nested,
  expanded,
  onToggle,
  childrenPage,
  childError,
  onChildPage,
}: {
  item: PartnerHistoryItem;
  timeZone: string;
  returnTo: string;
  nested: boolean;
  expanded: boolean;
  onToggle: () => void;
  childrenPage: PartnerHistoryChildPage | null;
  childError: string | null;
  onChildPage: (page: number) => void;
}) {
  const href = item.kind === 'project'
    ? `/projects/${item.id}?historyReturn=${encodeURIComponent(returnTo)}`
    : `/orders/${item.id}?historyReturn=${encodeURIComponent(returnTo)}`;
  return (
    <Box component="article" aria-label={item.title} sx={{ minWidth: 0, p: 1.25, border: 1, borderColor: 'divider', borderRadius: 1, bgcolor: 'background.paper' }}>
      <Box sx={{ display: 'flex', flexWrap: 'wrap', gap: 1, alignItems: 'baseline', minWidth: 0 }}>
        <Box component={Link} to={href} sx={{ fontWeight: 700, color: 'inherit', overflowWrap: 'anywhere' }}>{item.title}</Box>
        <Typography component="span" sx={{ fontSize: 12, color: 'text.secondary' }}>{kindLabel(item.kind, nested)}</Typography>
      </Box>
      {item.kind === 'project-order' && item.projectTitle ? (
        <Typography sx={{ fontSize: tokens.size.body, overflowWrap: 'anywhere' }}>{`Part of project ${item.projectTitle}`}</Typography>
      ) : null}
      {item.quantity !== null ? <Typography sx={{ fontSize: tokens.size.body }}>{`Quantity ${item.quantity}`}</Typography> : null}
      {item.agreedTotal != null && item.agreedCurrency ? (
        <Typography sx={{ fontSize: tokens.size.body }}>{`Agreed price ${formatAgreedAmount(item.agreedTotal, item.agreedCurrency)}`}</Typography>
      ) : null}
      {item.orderTypeName ? <Typography sx={{ fontSize: tokens.size.body, overflowWrap: 'anywhere' }}>{`Order type ${item.orderTypeName}`}</Typography> : null}
      <Typography sx={{ fontSize: tokens.size.body, overflowWrap: 'anywhere' }}>
        {item.description ? `Specifications: ${item.description}` : 'No specifications recorded'}
      </Typography>
      <Box sx={{ display: 'flex', flexWrap: 'wrap', gap: 1, alignItems: 'center', mt: 0.5 }}>
        <OrderStatus status={item.derivedStatus} />
        <Typography sx={{ fontSize: tokens.size.body }}>{`Recorded ${formatWall(item.recordedAt, timeZone)}`}</Typography>
        {item.deadline ? <Typography sx={{ fontSize: tokens.size.body }}>{`Deadline ${formatWall(item.deadline, timeZone)}`}</Typography> : null}
      </Box>
      <Typography sx={{ fontSize: 12, color: 'text.secondary', overflowWrap: 'anywhere' }}>{item.referenceNumber}</Typography>
      {item.kind === 'project' ? (
        <Box sx={{ mt: 1 }}>
          <Button size="small" variant="outlined" aria-expanded={expanded} onClick={onToggle}>
            {expanded ? 'Hide orders' : 'Show orders'}
          </Button>
          {expanded ? (
            <Box sx={{ mt: 1, display: 'grid', gap: 1, minWidth: 0 }}>
              {childError ? <Typography role="alert" sx={{ fontSize: tokens.size.body }}>{childError}</Typography> : null}
              {childrenPage && childrenPage.items.length === 0 ? <Typography sx={{ fontSize: tokens.size.body }}>No orders in this project match.</Typography> : null}
              {childrenPage?.items.map((child) => (
                <HistoryRow
                  key={child.id}
                  item={child}
                  timeZone={timeZone}
                  returnTo={returnTo}
                  nested
                  expanded={false}
                  onToggle={() => undefined}
                  childrenPage={null}
                  childError={null}
                  onChildPage={() => undefined}
                />
              ))}
              {childrenPage ? <HistoryPager label="Project order pages" page={childrenPage.page} pageSize={childrenPage.pageSize} total={childrenPage.total} onPage={onChildPage} /> : null}
            </Box>
          ) : null}
        </Box>
      ) : null}
    </Box>
  );
}

function kindLabel(kind: HistoryKind, nested: boolean): string {
  if (kind === 'project') {
    return 'Project';
  }
  if (kind === 'project-order' && !nested) {
    return 'Project order';
  }
  return 'Order';
}

function HistoryPager({
  label,
  page,
  pageSize,
  total,
  onPage,
}: {
  label: string;
  page: number;
  pageSize: number;
  total: number;
  onPage: (page: number) => void;
}) {
  if (total <= pageSize) {
    return null;
  }
  const pageCount = Math.max(1, Math.ceil(total / pageSize));
  const start = (page - 1) * pageSize + 1;
  const end = Math.min(page * pageSize, total);
  return (
    <Box role="group" aria-label={label} sx={{ display: 'flex', flexWrap: 'wrap', gap: 1, alignItems: 'center', mt: 1 }}>
      <Typography sx={{ fontSize: tokens.size.body }}>{`Showing ${start}–${end} of ${total}`}</Typography>
      <Button variant="outlined" disabled={page <= 1} onClick={() => onPage(page - 1)}>Previous</Button>
      <Button variant="outlined" disabled={page >= pageCount} onClick={() => onPage(page + 1)}>Next</Button>
    </Box>
  );
}
