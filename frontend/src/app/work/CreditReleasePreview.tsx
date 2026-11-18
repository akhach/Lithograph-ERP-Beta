import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Typography from '@mui/material/Typography';
import { tokens } from '../../theme/tokens';
import { formatAgreedAmount } from './agreedPrice';
import type { CreditPreview } from './workClient';

export const creditReleaseStatement = 'The excess will remain as unapplied credit for this customer. No refund will be recorded.';
export const creditNoMovement = 'No money moves.';

export function CreditReleasePreviewPanel({
  preview,
  onCancel,
  locked = false,
}: {
  preview: CreditPreview;
  onCancel: () => void;
  locked?: boolean;
}) {
  return (
    <Box component="section" aria-label="Unapplied credit" sx={{ p: 1, border: 1, borderColor: 'divider', borderRadius: 1, display: 'grid', gap: 0.5 }}>
      <Typography sx={{ fontSize: tokens.size.body, fontWeight: 700 }}>Unapplied credit</Typography>
      <Typography sx={{ fontSize: tokens.size.body }}>{`Current agreed price: ${formatAgreedAmount(preview.currentAmount, preview.currency)}`}</Typography>
      <Typography sx={{ fontSize: tokens.size.body }}>{`Proposed agreed price: ${formatAgreedAmount(preview.proposedAmount, preview.currency)}`}</Typography>
      <Typography sx={{ fontSize: tokens.size.body }}>{`Allocated to this work: ${formatAgreedAmount(preview.allocatedAmount, preview.currency)}`}</Typography>
      <Typography sx={{ fontSize: tokens.size.body }}>{`Excess becoming unapplied credit: ${formatAgreedAmount(preview.excessAmount, preview.currency)}`}</Typography>
      <Typography sx={{ fontSize: tokens.size.body }}>{`Customer: ${preview.customerName}`}</Typography>
      <Box component="ul" aria-label="Allocations to release" sx={{ m: 0, pl: 2 }}>
        {preview.releases.map((release) => (
          <Typography component="li" key={`${release.receiptId}-${release.postingSequence}`} sx={{ fontSize: tokens.size.body }}>
            {`Release ${formatAgreedAmount(release.amount, preview.currency)} from ${release.accountName ?? 'this receipt'}`}
          </Typography>
        ))}
      </Box>
      <Typography sx={{ fontSize: tokens.size.body }}>{creditReleaseStatement}</Typography>
      <Typography sx={{ fontSize: tokens.size.body }}>{creditNoMovement}</Typography>
      <Button type="button" onClick={onCancel} disabled={locked}>Cancel</Button>
    </Box>
  );
}
