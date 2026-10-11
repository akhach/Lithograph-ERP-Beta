import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import CssBaseline from '@mui/material/CssBaseline';
import { ThemeProvider } from '@mui/material/styles';
import { ApiRequestError } from '../api/client';
import { theme } from '../../theme/theme';
import { QuickClientCaller } from './QuickClientCaller';
import type { ClientSelectionItem, QuickClientApi, QuickClientMatch, QuickClientOutcome, QuickClientWrite } from './partnersClient';

const north: ClientSelectionItem = {
  kind: 'company',
  id: 'aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa',
  name: 'North Press',
  isActive: true,
};

const second: ClientSelectionItem = {
  kind: 'company',
  id: 'cccccccc-cccc-4ccc-8ccc-cccccccccccc',
  name: 'Second Press',
  isActive: true,
};

const dormant: ClientSelectionItem = {
  kind: 'contact',
  id: 'bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb',
  name: 'Old Client',
  isActive: false,
};

const companyMatch: QuickClientMatch = {
  matchKind: 'company',
  matchedName: 'North Press',
  partyKind: 'company',
  partyId: north.id,
  partyName: north.name,
  context: 'Company',
  phone: '010111222',
  email: null,
  isClient: true,
  isSupplier: false,
  isActive: true,
  stage: 'potential',
  selectable: true,
};

const representativeMatch: QuickClientMatch = {
  matchKind: 'representative',
  matchedName: 'Ani Rep',
  partyKind: 'company',
  partyId: north.id,
  partyName: north.name,
  context: 'Representative at North Press',
  phone: '055111222',
  email: null,
  isClient: false,
  isSupplier: false,
  isActive: true,
  stage: 'potential',
  selectable: true,
};

const supplierMatch: QuickClientMatch = {
  ...companyMatch,
  matchKind: 'company',
  matchedName: 'Paper Mill',
  partyId: 'dddddddd-dddd-4ddd-8ddd-dddddddddddd',
  partyName: 'Paper Mill',
  isClient: false,
  isSupplier: true,
  selectable: false,
};

const inactiveMatch: QuickClientMatch = {
  ...companyMatch,
  matchedName: 'Old Client',
  partyId: dormant.id,
  partyName: dormant.name,
  isActive: false,
  selectable: false,
};

function page(items: ClientSelectionItem[], total = items.length) {
  return { items, page: 1, pageSize: 20, total };
}

function renderCaller(api: QuickClientApi) {
  render(
    <ThemeProvider theme={theme}>
      <CssBaseline />
      <QuickClientCaller api={api} />
    </ThemeProvider>,
  );
}

async function openDialog(user: ReturnType<typeof userEvent.setup>) {
  await user.click(screen.getByRole('button', { name: 'New client' }));
  return screen.findByRole('dialog', { name: 'New client' });
}

async function fillCompany(user: ReturnType<typeof userEvent.setup>, name = 'North Press') {
  await user.type(screen.getByRole('textbox', { name: /Company name/ }), name);
  await user.click(screen.getByRole('combobox', { name: /Stage/ }));
  await user.click(await screen.findByRole('option', { name: 'Potential' }));
}

describe('Quick client caller', () => {
  it('preserves the draft on cancel, validation failure, and create and select', async () => {
    const user = userEvent.setup();
    const create = vi.fn(async (): Promise<QuickClientOutcome> => ({ outcome: 'created', party: north, representative: null }));
    const searchClients = vi.fn(async (_search: string, eligible: 'new' | 'inactive') =>
      eligible === 'new' ? page([north]) : page([dormant]));
    renderCaller({ create, searchClients });

    const title = screen.getByLabelText('Draft title');
    const note = screen.getByLabelText('Draft note');
    await user.type(title, ' extra');
    await user.type(note, ' extra');

    await openDialog(user);
    await user.click(screen.getByRole('button', { name: 'Cancel' }));
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    expect(title).toHaveValue('Brochure cover extra');
    expect(note).toHaveValue('Keep the Friday deadline extra');
    expect(screen.getByText('No client selected')).toBeInTheDocument();
    expect(create).not.toHaveBeenCalled();

    await openDialog(user);
    await user.type(screen.getByRole('textbox', { name: /Company name/ }), 'North Press');
    await user.type(screen.getByRole('textbox', { name: 'Email' }), 'desk');
    await user.click(screen.getByRole('button', { name: 'Create & select' }));
    expect(screen.getByText('Enter a valid email address.')).toBeInTheDocument();
    expect(screen.getByText('Choose Potential or Established.')).toBeInTheDocument();
    expect(create).not.toHaveBeenCalled();
    expect(title).toHaveValue('Brochure cover extra');
    expect(screen.getByRole('dialog')).toBeInTheDocument();

    await user.clear(screen.getByRole('textbox', { name: 'Email' }));
    await user.click(screen.getByRole('combobox', { name: /Stage/ }));
    await user.click(await screen.findByRole('option', { name: 'Potential' }));
    await user.click(screen.getByRole('button', { name: 'Create & select' }));
    expect(await screen.findByText('Selected client: North Press (Company)')).toBeInTheDocument();
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    expect(title).toHaveValue('Brochure cover extra');
    expect(note).toHaveValue('Keep the Friday deadline extra');
    expect(create).toHaveBeenCalledTimes(1);
  });

  it('warns on duplicates, selects an eligible client, and confirms a separate record with the same key', async () => {
    const user = userEvent.setup();
    const calls: { body: QuickClientWrite; key: string }[] = [];
    const create = vi.fn(async (body: QuickClientWrite, key: string): Promise<QuickClientOutcome> => {
      calls.push({ body, key });
      if (!body.confirmSeparate) {
        return {
          outcome: 'confirmation',
          message: 'A similar partner already exists. Select an eligible client or confirm a separate record.',
          matches: [companyMatch, representativeMatch, supplierMatch, inactiveMatch],
          truncated: false,
        };
      }
      return {
        outcome: 'created',
        party: { kind: 'company', id: 'eeeeeeee-eeee-4eee-8eee-eeeeeeeeeeee', name: 'North Press copy', isActive: true },
        representative: null,
      };
    });
    renderCaller({
      create,
      searchClients: vi.fn(async () => page([])),
    });

    await openDialog(user);
    await fillCompany(user);
    await user.click(screen.getByRole('button', { name: 'Create & select' }));
    const dialog = await screen.findByRole('dialog', { name: 'New client' });
    expect(await within(dialog).findByText(/Representative at North Press/)).toBeInTheDocument();
    expect(within(dialog).getByText('No client role. Creating a separate record does not add Client to this partner.')).toBeInTheDocument();
    expect(within(dialog).getByText('Inactive. This client cannot be selected for new work.')).toBeInTheDocument();
    expect(within(dialog).queryByRole('button', { name: 'Select company Paper Mill' })).not.toBeInTheDocument();
    expect(within(dialog).queryByRole('button', { name: 'Select company Old Client' })).not.toBeInTheDocument();

    await user.click(within(dialog).getAllByRole('button', { name: 'Select company North Press' })[0]);
    expect(screen.getByText('Selected client: North Press (Company)')).toBeInTheDocument();
    expect(screen.getByLabelText('Draft title')).toHaveValue('Brochure cover');
    expect(create).toHaveBeenCalledTimes(1);
    expect(calls[0].body.confirmSeparate).toBe(false);

    await openDialog(user);
    await fillCompany(user, 'Separate Press');
    await user.click(screen.getByRole('button', { name: 'Create & select' }));
    await user.click(await screen.findByRole('button', { name: 'Create a separate record' }));
    expect(await screen.findByText('Selected client: North Press copy (Company)')).toBeInTheDocument();
    expect(calls[1].key).toBe(calls[2].key);
    expect(calls[1].body.confirmSeparate).toBe(false);
    expect(calls[2].body.confirmSeparate).toBe(true);
    expect(calls[1].body.name).toBe('Separate Press');
    expect(screen.getByLabelText('Draft note')).toHaveValue('Keep the Friday deadline');
  });

  it('shows an individual without a representative and rotates the key after a reused request', async () => {
    const user = userEvent.setup();
    const keys: string[] = [];
    let attempts = 0;
    const create = vi.fn(async (_body: QuickClientWrite, key: string): Promise<QuickClientOutcome> => {
      keys.push(key);
      attempts += 1;
      if (attempts === 1) {
        throw new ApiRequestError(422, 'IDEMPOTENCY_KEY_REUSED', 'Use a new request key.');
      }
      return { outcome: 'created', party: { kind: 'contact', id: dormant.id, name: 'Լիլիթ', isActive: true }, representative: null };
    });
    renderCaller({ create, searchClients: vi.fn(async () => page([])) });

    await openDialog(user);
    await user.click(screen.getByRole('button', { name: 'Individual' }));
    expect(screen.queryByLabelText('Representative name')).not.toBeInTheDocument();
    expect(screen.getByText('This creates one client contact, not a company.')).toBeInTheDocument();
    await user.type(screen.getByRole('textbox', { name: /Person/ }), 'Լիլիթ');
    await user.click(screen.getByRole('combobox', { name: /Stage/ }));
    await user.click(await screen.findByRole('option', { name: 'Established' }));
    await user.click(screen.getByRole('button', { name: 'Create & select' }));
    expect(await screen.findByText('This form changed after a save was started. Submit again to create the client.')).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Create & select' }));
    expect(await screen.findByText('Selected client: Լիլիթ (Contact)')).toBeInTheDocument();
    expect(keys[0]).not.toBe(keys[1]);
    expect(screen.getByLabelText('Draft title')).toHaveValue('Brochure cover');
  });

  it('ignores a second click while the create is in progress', async () => {
    let release: (value: QuickClientOutcome) => void = () => undefined;
    const gate = new Promise<QuickClientOutcome>((resolve) => {
      release = resolve;
    });
    const create = vi.fn(() => gate);
    renderCaller({ create, searchClients: vi.fn(async () => page([])) });
    const user = userEvent.setup();
    await openDialog(user);
    await fillCompany(user);
    const submit = screen.getByRole('button', { name: 'Create & select' });
    fireEvent.click(submit);
    fireEvent.click(submit);
    release({ outcome: 'created', party: north, representative: null });
    expect(await screen.findByText('Selected client: North Press (Company)')).toBeInTheDocument();
    expect(create).toHaveBeenCalledTimes(1);
  });

  it('lists active clients for selection and does not select inactive clients', async () => {
    const user = userEvent.setup();
    const searchClients = vi.fn(async (_search: string, eligible: 'new' | 'inactive', pageNumber: number) => {
      if (eligible === 'inactive') {
        return page([dormant]);
      }
      if (pageNumber === 1) {
        return page([north], 2);
      }
      return page([second], 2);
    });
    renderCaller({ create: vi.fn(), searchClients });

    await user.click(await screen.findByRole('button', { name: 'Select company North Press' }));
    expect(screen.getByText('Selected client: North Press (Company)')).toBeInTheDocument();
    expect(screen.getByLabelText('Draft title')).toHaveValue('Brochure cover');

    await user.click(screen.getByRole('button', { name: 'Load more active clients' }));
    await user.click(await screen.findByRole('button', { name: 'Select company Second Press' }));
    expect(screen.getByText('Selected client: Second Press (Company)')).toBeInTheDocument();
    expect(searchClients).toHaveBeenCalledWith(expect.any(String), 'new', 2);

    await user.click(screen.getByRole('checkbox', { name: 'Show inactive clients' }));
    expect(await screen.findByText('Old Client · Inactive. Not available for new work.')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /Old Client/ })).not.toBeInTheDocument();
    expect(screen.getByText('Selected client: Second Press (Company)')).toBeInTheDocument();
  });
});
