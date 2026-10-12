import { useState, type ReactNode } from 'react';
import { render, screen } from '@testing-library/react';
import { describe, expect, it, vi } from 'vitest';
import userEvent from '@testing-library/user-event';
import Button from '@mui/material/Button';
import CssBaseline from '@mui/material/CssBaseline';
import { ThemeProvider } from '@mui/material/styles';
import { InitialsAvatar } from './avatar/InitialsAvatar';
import { ConflictBanner } from './conflict/ConflictBanner';
import { DeadlineDisplay } from './deadline/DeadlineDisplay';
import { LabeledTextField } from './form/LabeledTextField';
import { formatStoredDecimal } from './money/formatStoredDecimal';
import { MoneyDisplay } from './money/MoneyDisplay';
import { StatusChip } from './status/StatusChip';
import { statusColors } from '../theme/statusColors';
import { DataTable } from './table/DataTable';
import { theme } from '../theme/theme';
import { tokens } from '../theme/tokens';
import { UrgentFlame } from './urgency/UrgentFlame';

function renderWithTheme(ui: ReactNode) {
  return render(
    <ThemeProvider theme={theme}>
      <CssBaseline />
      {ui}
    </ThemeProvider>,
  );
}

describe('shared primitives', () => {
  it('renders every avatar at the same size', () => {
    renderWithTheme(
      <>
        <InitialsAvatar initials="ex" color="#F97316" label="Example EX" />
        <InitialsAvatar initials="ample" color="#7C3AED" label="Example AM" />
      </>,
    );

    for (const label of ['Example EX', 'Example AM']) {
      const avatar = screen.getByRole('img', { name: label });
      expect(avatar).toHaveStyle({
        width: `${tokens.size.avatar}px`,
        height: `${tokens.size.avatar}px`,
      });
    }
    expect(screen.getByRole('img', { name: 'Example AM' })).toHaveTextContent('AM');
  });

  it('uses the same status color for the same status', () => {
    renderWithTheme(
      <>
        <StatusChip status="inProduction" />
        <StatusChip status="inProduction" />
        <StatusChip status="awaitingPayment" />
        <StatusChip status="onHold" />
      </>,
    );

    const production = screen.getAllByText(statusColors.inProduction.label);
    expect(production).toHaveLength(2);
    expect(production[0]).toHaveStyle({ backgroundColor: statusColors.inProduction.background });
    expect(production[1]).toHaveStyle({ backgroundColor: statusColors.inProduction.background });
    expect(screen.getByText(statusColors.awaitingPayment.label)).toHaveStyle({
      backgroundColor: statusColors.awaitingPayment.background,
    });
    expect(statusColors.awaitingPayment.background).not.toBe(tokens.brand.primary);
    expect(statusColors.awaitingPayment.background).not.toBe(tokens.brand.accent);
    expect(screen.getByText(statusColors.onHold.label)).toHaveStyle({
      backgroundColor: statusColors.onHold.background,
    });
    expect(statusColors.onHold.background).not.toBe(tokens.surface.page);
  });

  it('toggles urgency from the pointer and the keyboard', async () => {
    const user = userEvent.setup();
    renderWithTheme(<FlameHarness />);

    const flame = screen.getByRole('button', { name: 'Urgent' });
    expect(flame).toHaveAttribute('aria-pressed', 'false');

    await user.click(flame);
    expect(flame).toHaveAttribute('aria-pressed', 'true');

    flame.focus();
    await user.keyboard('{Enter}');
    expect(flame).toHaveAttribute('aria-pressed', 'false');
  });

  it('shows a deadline in Asia/Yerevan', () => {
    renderWithTheme(<DeadlineDisplay value="2026-10-10T14:00:00.000Z" />);

    const time = screen.getByText(/18:00/);
    expect(time).toHaveTextContent('10 Oct 2026');
    expect(time).toHaveAttribute('dateTime', '2026-10-10T14:00:00.000Z');
  });

  it('drops trailing zeros in a stored decimal without rounding other digits', () => {
    expect(formatStoredDecimal('4.500000')).toBe('4.5');
    expect(formatStoredDecimal('1.123456')).toBe('1.123456');
    expect(formatStoredDecimal('0.000100')).toBe('0.0001');
    expect(formatStoredDecimal('70000')).toBe('70,000');
    expect(formatStoredDecimal('10.0')).toBe('10');
  });

  it('hides a money amount without removing the need for a real permission check', () => {
    renderWithTheme(<MoneyDisplay amount="86420.13" currency="AMD" shown={false} />);

    expect(screen.getByText('Hidden')).toBeInTheDocument();
    expect(screen.queryByText(/86420/)).not.toBeInTheDocument();
    expect(screen.queryByText(/AMD/)).not.toBeInTheDocument();
  });

  it('shows an inline validation error and clears it when the value is valid', async () => {
    const user = userEvent.setup();
    renderWithTheme(<NameForm />);

    await user.click(screen.getByRole('button', { name: 'Check' }));
    expect(screen.getByText('Enter a name.')).toBeInTheDocument();
    expect(screen.getByLabelText(/Example name/)).toHaveAttribute('aria-invalid', 'true');

    await user.type(screen.getByLabelText(/Example name/), 'Example');
    await user.click(screen.getByRole('button', { name: 'Check' }));
    expect(screen.queryByText('Enter a name.')).not.toBeInTheDocument();
    expect(screen.getByText('Example accepted.')).toBeInTheDocument();
  });

  it('asks for a reload when a conflict is shown', async () => {
    const user = userEvent.setup();
    const onReload = vi.fn();
    renderWithTheme(<ConflictBanner onReload={onReload} />);

    await user.click(screen.getByRole('button', { name: 'Reload' }));
    expect(onReload).toHaveBeenCalledOnce();
  });

  it('shows an empty table state', () => {
    renderWithTheme(
      <DataTable
        columns={[{ id: 'name', header: 'Name', render: (row: { id: string; name: string }) => row.name }]}
        rows={[]}
        getRowKey={(row) => row.id}
        emptyTitle="Nothing to show"
      />,
    );

    expect(screen.getByText('Nothing to show')).toBeInTheDocument();
    expect(screen.queryByRole('table')).not.toBeInTheDocument();
  });

  it('paints contained buttons with the brand primary rather than the default blue', () => {
    renderWithTheme(<Button>Save example</Button>);

    const button = screen.getByRole('button', { name: 'Save example' });
    const style = getComputedStyle(button);
    expect(style.backgroundColor).toBe('var(--variant-containedBg)');
    expect(style.getPropertyValue('--variant-containedBg').trim().toLowerCase()).toBe(tokens.brand.primary.toLowerCase());
  });
});

function FlameHarness() {
  const [pressed, setPressed] = useState(false);
  return <UrgentFlame pressed={pressed} onPressedChange={setPressed} />;
}

function NameForm() {
  const [name, setName] = useState('');
  const [error, setError] = useState<string | undefined>();
  const [saved, setSaved] = useState(false);

  return (
    <form
      noValidate
      onSubmit={(event) => {
        event.preventDefault();
        if (name.trim() === '') {
          setError('Enter a name.');
          setSaved(false);
          return;
        }
        setError(undefined);
        setSaved(true);
      }}
    >
      <LabeledTextField id="example-name" label="Example name" value={name} onChange={setName} error={error} required />
      <Button type="submit">Check</Button>
      {saved ? <p>Example accepted.</p> : null}
    </form>
  );
}
