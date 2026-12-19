import { useEffect, useState } from 'react';
import Box from '@mui/material/Box';
import { styled } from '@mui/material/styles';
import { Link, NavLink, Outlet } from 'react-router';
import { navItems } from '../navItems';
import { tokens } from '../../theme/tokens';
import type { CurrentUser } from '../api/client';
import { defaultBranding, type Branding } from '../company/companyClient';
import { ordersReturnEvent, ordersReturnPath } from '../work/ordersReturn';
import { AccountMenu } from './AccountMenu';
import { AvailabilityNotice } from './AvailabilityNotice';
import { salaryViewPermission } from '../finance/salaryClient';
import { LocalFinanceProfile } from '../finance/financeProfile';

const ShellLink = styled(NavLink)(({ theme }) => ({
  display: 'inline-flex',
  alignItems: 'center',
  height: tokens.size.control,
  padding: '0 10px',
  textDecoration: 'none',
  fontSize: tokens.size.body,
  fontWeight: 600,
  color: theme.palette.text.primary,
  borderRadius: 6,
  whiteSpace: 'nowrap',
  '&.active': {
    color: theme.palette.brandInk.main,
    fontWeight: 700,
    boxShadow: `inset 0 -2px 0 ${theme.palette.brandSelection.main}`,
  },
}));

const Wordmark = styled(Link)(({ theme }) => ({
  display: 'inline-flex',
  alignItems: 'center',
  height: tokens.size.control,
  maxWidth: 220,
  minWidth: 0,
  marginRight: 12,
  overflow: 'hidden',
  textDecoration: 'none',
  color: theme.palette.brandInk.main,
  fontSize: 18,
  fontWeight: 700,
  letterSpacing: '0.01em',
  whiteSpace: 'nowrap',
}));

type AppShellProps = {
  user: CurrentUser;
  branding?: Branding;
  onLogout: () => Promise<void>;
  onChangePassword: (currentPassword: string, newPassword: string) => Promise<void>;
};

export function AppShell({ user, branding = defaultBranding, onLogout, onChangePassword }: AppShellProps) {
  const [ordersTo, setOrdersTo] = useState(ordersReturnPath);
  useEffect(() => {
    const update = () => setOrdersTo(ordersReturnPath());
    window.addEventListener(ordersReturnEvent, update);
    update();
    return () => window.removeEventListener(ordersReturnEvent, update);
  }, []);
  return (
    <Box sx={{ minHeight: '100vh', bgcolor: 'background.default' }}>
      <Box
        component="a"
        href="#main"
        sx={{
          position: 'absolute',
          left: 8,
          top: -40,
          zIndex: 2,
          bgcolor: 'background.paper',
          color: (theme) => theme.palette.brandInk.main,
          px: 1.5,
          py: 1,
          borderRadius: 1,
          '&:focus': { top: 8 },
        }}
      >
        Skip to content
      </Box>
      <Box
        component="header"
        sx={{
          position: 'sticky',
          top: 0,
          zIndex: 1,
          display: 'flex',
          alignItems: 'center',
          gap: 0.5,
          px: 2,
          minHeight: 52,
          bgcolor: 'background.paper',
          borderBottom: 1,
          borderColor: 'divider',
          overflowX: 'auto',
        }}
      >
        <CompanyMark key={branding.logoFileId ?? 'text'} branding={branding} homeTo={ordersTo} />
        <Box component="nav" aria-label="Primary" sx={{ display: 'flex', alignItems: 'center', gap: 0.5 }}>
          {navItems.map((item) => (
            <ShellLink key={item.to} to={item.to === '/' ? ordersTo : item.to} end>
              {item.label}
            </ShellLink>
          ))}
          {user.permissions.includes(salaryViewPermission) && <ShellLink to="/salaries" end>Salary periods</ShellLink>}
        </Box>
        {import.meta.env.DEV ? (
          <Box component="nav" aria-label="Development" sx={{ ml: 2 }}>
            <ShellLink to="/dev/components" end>
              Component gallery
            </ShellLink>
          </Box>
        ) : null}
        <AccountMenu user={user} onLogout={onLogout} onChangePassword={onChangePassword} />
      </Box>
      <Box component="main" id="main" tabIndex={-1} sx={{ outline: 'none' }}>
        <LocalFinanceProfile value={user.localFinancialOpening === true}>
          {user.officeView ? <AvailabilityNotice key={user.id}><Outlet /></AvailabilityNotice> : <Outlet />}
        </LocalFinanceProfile>
      </Box>
    </Box>
  );
}

function CompanyMark({ branding, homeTo }: { branding: Branding; homeTo: string }) {
  const [failed, setFailed] = useState(false);
  const showLogo = Boolean(branding.logoFileId) && !failed;

  return (
    <Wordmark to={homeTo} aria-label={branding.name}>
      {showLogo ? (
        <Box
          component="img"
          alt=""
          src={`/api/files/${branding.logoFileId}/content`}
          onError={() => setFailed(true)}
          sx={{ display: 'block', maxHeight: 36, maxWidth: 180, width: 'auto', height: 'auto', objectFit: 'contain' }}
        />
      ) : (
        <Box component="span" sx={{ overflow: 'hidden', textOverflow: 'ellipsis' }}>
          {branding.name}
        </Box>
      )}
    </Wordmark>
  );
}
