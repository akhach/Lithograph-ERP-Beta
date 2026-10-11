import { createTheme, type PaletteColor, type PaletteColorOptions } from '@mui/material/styles';
import { contrastText, inkOnPaper, markOnPaper, normalizeHex } from './contrast';
import { tokens } from './tokens';

declare module '@mui/material/styles' {
  interface Palette {
    brandInk: PaletteColor;
    brandSelection: PaletteColor;
  }
  interface PaletteOptions {
    brandInk?: PaletteColorOptions;
    brandSelection?: PaletteColorOptions;
  }
}

export function createAppTheme(primary: string, accent: string) {
  const safePrimary = normalizeHex(primary) ?? tokens.brand.primary;
  const safeAccent = normalizeHex(accent) ?? tokens.brand.accent;
  const focus = markOnPaper(safePrimary, tokens.surface.page);

  return createTheme({
    palette: {
      primary: { main: safePrimary, contrastText: contrastText(safePrimary) },
      secondary: { main: safeAccent, contrastText: contrastText(safeAccent) },
      brandInk: { main: inkOnPaper(safePrimary), contrastText: tokens.surface.paper },
      brandSelection: { main: markOnPaper(safeAccent, tokens.surface.paper), contrastText: tokens.surface.paper },
      background: { default: tokens.surface.page, paper: tokens.surface.paper },
      text: { primary: tokens.text.primary, secondary: tokens.text.secondary },
      divider: tokens.surface.line,
    },
    typography: {
      fontSize: tokens.size.body,
      htmlFontSize: 16,
      body1: { fontSize: tokens.size.body },
      body2: { fontSize: tokens.size.body },
      button: { fontSize: tokens.size.body, textTransform: 'none', fontWeight: 600 },
    },
    focusVisible: {
      outline: `2px solid ${focus}`,
      outlineOffset: '2px',
    },
    components: {
      MuiCssBaseline: {
        styleOverrides: {
          body: {
            fontSize: tokens.size.body,
            backgroundColor: tokens.surface.page,
            color: tokens.text.primary,
          },
          'a:focus-visible, button:focus-visible, input:focus-visible, textarea:focus-visible': {
            outline: `2px solid ${focus}`,
            outlineOffset: '2px',
          },
        },
      },
      MuiButton: {
        defaultProps: { color: 'primary', disableElevation: true, variant: 'contained' },
        styleOverrides: {
          root: {
            minHeight: tokens.size.control,
            textTransform: 'none',
            fontSize: tokens.size.body,
            fontWeight: 600,
          },
        },
      },
      MuiOutlinedInput: {
        styleOverrides: {
          root: {
            fontSize: tokens.size.body,
            '&.MuiInputBase-sizeSmall': { minHeight: tokens.size.control },
          },
          input: { fontSize: tokens.size.body },
        },
      },
      MuiInputLabel: {
        styleOverrides: {
          root: { fontSize: tokens.size.body },
        },
      },
    },
  });
}

export const theme = createAppTheme(tokens.brand.primary, tokens.brand.accent);
