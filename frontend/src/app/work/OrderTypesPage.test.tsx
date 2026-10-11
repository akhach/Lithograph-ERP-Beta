import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import CssBaseline from '@mui/material/CssBaseline';
import { ThemeProvider } from '@mui/material/styles';
import type { CurrentUser } from '../api/client';
import { theme } from '../../theme/theme';
import { OrderTypesPage } from './OrderTypesPage';
import { manageOrderTypesPermission, viewWorkPermission, type OrderTypeClient, type OrderTypeOption } from './workClient';

const director: CurrentUser = {
  id: 'user-1',
  username: 'director',
  roles: ['Director'],
  permissions: [manageOrderTypesPermission],
};

const brochure: OrderTypeOption = { id: 'type-1', name: 'Brochure', isActive: true, version: 1 };

function renderTypes(user: CurrentUser, client: OrderTypeClient) {
  return render(
    <ThemeProvider theme={theme}>
      <CssBaseline />
      <OrderTypesPage user={user} client={client} />
    </ThemeProvider>,
  );
}

describe('Order types', () => {
  it('explains the empty list and creates an active type', async () => {
    const user = userEvent.setup();
    const created: OrderTypeOption = { id: 'type-2', name: 'Poster', isActive: true, version: 1 };
    const client: OrderTypeClient = {
      listOrderTypes: vi.fn(async () => []),
      createOrderType: vi.fn(async () => created),
      updateOrderType: vi.fn(),
    };
    renderTypes(director, client);
    expect(await screen.findByText('No order types yet.')).toBeInTheDocument();
    expect(screen.getByText(/No types are installed with the application/)).toBeInTheDocument();
    await user.type(screen.getByRole('textbox', { name: 'New order type' }), 'Poster');
    await user.click(screen.getByRole('button', { name: 'Create order type' }));
    expect(await screen.findByRole('textbox', { name: 'Name for Poster' })).toHaveValue('Poster');
    expect(client.createOrderType).toHaveBeenCalledWith('Poster', true);
  });

  it('saves an activation change and hides management without permission', async () => {
    const user = userEvent.setup();
    const saved: OrderTypeOption = { ...brochure, isActive: false, version: 2 };
    const client: OrderTypeClient = {
      listOrderTypes: vi.fn(async () => [brochure]),
      createOrderType: vi.fn(),
      updateOrderType: vi.fn(async () => saved),
    };
    const { unmount } = renderTypes(director, client);
    const active = await screen.findByRole('checkbox', { name: 'Active Brochure' });
    await user.click(active);
    await user.click(screen.getByRole('button', { name: 'Save order type' }));
    expect(client.updateOrderType).toHaveBeenCalledWith(brochure, 'Brochure', false);
    unmount();
    renderTypes({ ...director, permissions: [viewWorkPermission] }, client);
    expect(screen.getByText('You do not have permission to manage order types.')).toBeInTheDocument();
  });
});
