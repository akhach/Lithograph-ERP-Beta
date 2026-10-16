# Project handoff

Status: 16 October 2026. Not production-ready. This is a management note, not an authorization to implement.

## Completed

Foundation through company settings, partners, orders, projects, agreed prices, calculator slices C1–C7c, and purchases B1a–B1d are implemented.

B2 is implemented, including the optional estimated-cost designation (A-CAL-24). An order estimated-cost card reads one designated saved output. A project estimated-cost card stays not derived. The project selling price is a separate approved amount (A-PRC-19). It is not calculated from child orders.

M1a is implemented through commit `07b6b4b`: cash and bank accounts, one opening amount, and the account panel. Movement posting is not implemented.

Current status and evidence: `IMPLEMENTATION_STATUS.md`.

## Next checkpoint

Proposed, not authorized: the movement foundation plus immediate transfers between two existing AMD accounts.

Packet: [finance-movement-foundation.md](finance-movement-foundation.md).

Actual blockers:

- Explicit approval of P-50 (immediate transfers only), P-51 (fee-free transfers only), and P-52 (posting permission). Silence does not approve them.
- Q-20 remains open for in-transit transfers and reconciliation. Q-25 remains open for who, other than the Director, may post movements.
- A bounded Opus review of the packet before the first money-movement implementation or migration.
- M1a does not satisfy the original M2 prerequisite. Generic incoming and outgoing posting stays unauthorized.

In-transit transfers, fees, corrections, customer and supplier settlements, employee settlements, reconciliation, and foreign currencies stay outside implementation until their own scope is approved.

## Who implements, and which reviews

- Implementation of an approved movement slice: Grok Extra High.
- Opus review before the first money-movement implementation or migration. That review is the next step. Do not implement from this handoff.
- Another review before accepting customer or supplier settlement.
- A final readiness review before real operational use.

## Still open outside this checkpoint

- W8 normal-mouse drag has not been checked with a physical mouse.
- W10 waits on Q-23.
- Quantity-break matching, basis conversion, and Q-06 stay open.
- Q-10, Q-32, and Q-33 stay open.
- Name changes, responsible-employee changes, retirement, and opening-amount corrections are not approved.
- No operational deployment has been run. The development database is `lithograph_beta_dev` and must be preserved. The test database is `lithograph_beta_test` and is left setup-required after tests.
- `D:\Lithograph ERP` stays read-only.
