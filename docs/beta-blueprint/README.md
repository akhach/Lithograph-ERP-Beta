# Lithograph ERP beta — specification package v0.1
Date: 9 October 2026 (Asia/Yerevan).
Status: consolidated design baseline for review and staged implementation; not a claim that code is implemented or release-ready.

## Start here
Read in order:
1. 00_DECISIONS_AND_SCOPE.md
2. 01_UI_AND_ORDERS.md
3. 02_PARTNERS_PURCHASING_DESIGNERS.md
4. 03_FINANCIAL_RULES.md
5. 04_ARCHITECTURE_AND_PERMISSIONS.md
6. 05_IMPLEMENTATION_AND_ACCEPTANCE.md
7. 06_DESIGN_REFERENCES.md
8. 07_OPEN_DECISIONS.md
9. CURSOR_START_PROMPT.md

The package includes a curated set of actual screenshot references. The reference register assigns authority and limitations to each. Image text, colors, sample prices, dates and status badges are illustrative; written rules override them.

## Critical latest instruction
Orders is the main dashboard. The user explicitly rolled back simplification of Orders and New order on 9 October 2026. Preserve the full workspace and detailed three-column order workflow. Do not implement the later compact New order drawer. Finance/supporting-module simplification remains approved.

## How to use in Cursor
Extract this folder into a separate beta workspace, preferably under docs/beta/. Keep references alongside these Markdown files. Give Cursor CURSOR_START_PROMPT.md first. Have it inventory the repository and produce a concrete architecture proposal before migrations or business features.

Do not overwrite the existing prerelease, database, backups or deployment. Existing C# / PostgreSQL / React work may be inspected for reusable code, but these requirements supersede old behavior.

This package consolidates the conversation; it is not a reviewed repository audit. The present source code, schema, dependencies and test results have not been inspected during this task. The staged plan and engineering safeguards are implementation recommendations. Open decisions must not be disguised as user-approved features.

## Reading status
- REQUIRED: user decisions or essential consistency rules.
- PROPOSED: engineering baseline to validate before implementing.
- OPEN: unresolved behavior; see 07_OPEN_DECISIONS.md.

