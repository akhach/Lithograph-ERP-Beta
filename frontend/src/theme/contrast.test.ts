import { describe, expect, it } from 'vitest';
import Button from '@mui/material/Button';
import { ThemeProvider } from '@mui/material/styles';
import { render, screen } from '@testing-library/react';
import { createElement, type ReactNode } from 'react';
import { avatarColorChoices } from '../app/people/avatarColors';
import { StatusChip } from '../shared/status/StatusChip';
import { contrastText, inkOnPaper, markOnPaper } from './contrast';
import { statusColors } from './statusColors';
import { createAppTheme } from './theme';
import { tokens } from './tokens';

describe('brand contrast', () => {
  it('keeps the default navy and accent readable on the light surface', () => {
    expect(inkOnPaper(tokens.brand.primary)).toBe(tokens.brand.primary);
    expect(markOnPaper(tokens.brand.accent, tokens.surface.paper)).toBe(tokens.brand.accent);
    expect(contrastText(tokens.brand.primary)).toBe('#FFFFFF');
    expect(statusColors.awaitingPayment.background).not.toBe(tokens.brand.primary);
    expect(avatarColorChoices.map((choice) => choice.hex)).toEqual([
      '#EA580C',
      '#7C3AED',
      '#0F766E',
      '#DB2777',
      '#1D4ED8',
      '#DC2626',
      '#15803D',
      '#B45309',
    ]);
  });

  it('uses dark text and focus when the selected colors are white', () => {
    const white = createAppTheme('#FFFFFF', '#FFFFFF');
    expect(white.palette.primary.main).toBe('#FFFFFF');
    expect(white.palette.primary.contrastText).toBe(tokens.text.primary);
    expect(white.palette.brandInk.main).toBe(tokens.text.primary);
    expect(white.palette.brandSelection.main).toBe(tokens.text.primary);
    expect(white.palette.secondary.main).toBe('#FFFFFF');

    renderWithTheme(
      white,
      createElement(
        'div',
        null,
        createElement(Button, null, 'Save'),
        createElement(StatusChip, { status: 'awaitingPayment' }),
      ),
    );

    const button = screen.getByRole('button', { name: 'Save' });
    expect(getComputedStyle(button).getPropertyValue('--variant-containedBg').trim().toLowerCase()).toBe('#ffffff');
    expect(screen.getByText(statusColors.awaitingPayment.label)).toHaveStyle({
      backgroundColor: statusColors.awaitingPayment.background,
      color: statusColors.awaitingPayment.foreground,
    });
  });
});

function renderWithTheme(theme: ReturnType<typeof createAppTheme>, ui: ReactNode) {
  return render(createElement(ThemeProvider, { theme }, ui));
}
