import { useState } from 'react';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Menu from '@mui/material/Menu';
import MenuItem from '@mui/material/MenuItem';
import { InitialsAvatar } from '../../shared/avatar/InitialsAvatar';
import { avatarColor } from '../people/avatarColors';
import { tokens } from '../../theme/tokens';
import type { CurrentUser } from '../api/client';
import { ChangePasswordDialog } from '../auth/ChangePasswordDialog';

type AccountMenuProps = {
  user: CurrentUser;
  onLogout: () => Promise<void>;
  onChangePassword: (currentPassword: string, newPassword: string) => Promise<void>;
};

export function AccountMenu({ user, onLogout, onChangePassword }: AccountMenuProps) {
  const [anchor, setAnchor] = useState<HTMLButtonElement | null>(null);
  const [passwordOpen, setPasswordOpen] = useState(false);
  const initials = user.employee?.initials || user.username.replace(/[^0-9A-Za-z]/g, '').slice(0, 2).toUpperCase() || '?';
  const color = user.employee ? avatarColor(user.employee.avatarColor) : tokens.brand.primary;

  return (
    <Box sx={{ ml: 'auto', flexShrink: 0 }}>
      <Button
        variant="text"
        aria-haspopup="menu"
        aria-expanded={anchor ? true : undefined}
        aria-label={`Signed in as ${user.username}`}
        onClick={(event) => setAnchor(event.currentTarget)}
        sx={{ minWidth: tokens.size.control, width: tokens.size.control, height: tokens.size.control, p: 0, borderRadius: '50%' }}
      >
        <InitialsAvatar initials={initials} color={color} label={user.employee?.fullName ?? user.username} decorative />
      </Button>
      <Menu anchorEl={anchor} open={Boolean(anchor)} onClose={() => setAnchor(null)}>
        <MenuItem disabled>{user.employee ? `${user.employee.fullName} (${user.username})` : user.username}</MenuItem>
        <MenuItem
          onClick={() => {
            setAnchor(null);
            setPasswordOpen(true);
          }}
        >
          Change password
        </MenuItem>
        <MenuItem
          onClick={() => {
            setAnchor(null);
            void onLogout();
          }}
        >
          Logout
        </MenuItem>
      </Menu>
      <ChangePasswordDialog open={passwordOpen} onClose={() => setPasswordOpen(false)} onSubmit={onChangePassword} />
    </Box>
  );
}
