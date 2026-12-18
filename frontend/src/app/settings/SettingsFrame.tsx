import Box from '@mui/material/Box';
import Typography from '@mui/material/Typography';
import { styled } from '@mui/material/styles';
import { NavLink, Outlet } from 'react-router';
import { tokens } from '../../theme/tokens';

const TabLink = styled(NavLink)(({ theme }) => ({
  display: 'inline-flex',
  alignItems: 'center',
  height: tokens.size.control,
  padding: '0 12px',
  textDecoration: 'none',
  fontSize: tokens.size.body,
  fontWeight: 600,
  color: theme.palette.text.primary,
  borderRadius: 6,
  '&.active': {
    color: theme.palette.brandInk.main,
    fontWeight: 700,
    boxShadow: `inset 0 -2px 0 ${theme.palette.brandSelection.main}`,
  },
}));

export function SettingsFrame({ showStatus, showOpening }: { showStatus: boolean; showOpening?: boolean }) {
  return (
    <Box sx={{ p: 3 }}>
      <Typography component="h1" sx={{ fontSize: 20, fontWeight: 700, color: (theme) => theme.palette.brandInk.main }}>
        Settings
      </Typography>
      <Box component="nav" aria-label="Settings sections" sx={{ display: 'flex', flexWrap: 'wrap', gap: 1, mt: 2 }}>
        <TabLink to="/settings" end>
          Users & permissions
        </TabLink>
        <TabLink to="/settings/employees">Employees</TabLink>
        <TabLink to="/settings/company">Company</TabLink>
        <TabLink to="/settings/order-types">Order types</TabLink>
        <TabLink to="/settings/parameters">Parameters</TabLink>
        <TabLink to="/settings/calculator">Calculator</TabLink>
        {import.meta.env.DEV && showOpening && <TabLink to="/settings/business-initialization">Business initialization</TabLink>}
        {showStatus && <TabLink to="/settings/system-status">System Status</TabLink>}
      </Box>
      <Outlet />
    </Box>
  );
}
