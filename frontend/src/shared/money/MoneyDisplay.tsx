import Box from '@mui/material/Box';
import { tokens } from '../../theme/tokens';

const amountPattern = /^-?\d+(\.\d+)?$/;
const currencyPattern = /^[A-Z]{3}$/;

type MoneyDisplayProps = {
  amount: string;
  currency: string;
  /** Display only. Hiding a value here is not authorization. */
  shown: boolean;
};

export function MoneyDisplay({ amount, currency, shown }: MoneyDisplayProps) {
  if (!shown) {
    return (
      <Box component="span" sx={{ fontSize: tokens.size.body }}>
        Hidden
      </Box>
    );
  }

  if (!amountPattern.test(amount) || !currencyPattern.test(currency)) {
    return (
      <Box component="span" sx={{ fontSize: tokens.size.body }}>
        Invalid amount
      </Box>
    );
  }

  const negative = amount.startsWith('-');
  const unsigned = negative ? amount.slice(1) : amount;
  const [whole, fraction] = unsigned.split('.');
  const grouped = whole.replace(/\B(?=(\d{3})+(?!\d))/g, ',');
  const formatted = `${negative ? '-' : ''}${grouped}${fraction ? `.${fraction}` : ''}`;

  return (
    <Box component="span" sx={{ fontSize: tokens.size.body, fontVariantNumeric: 'tabular-nums' }}>
      {formatted} {currency}
    </Box>
  );
}
