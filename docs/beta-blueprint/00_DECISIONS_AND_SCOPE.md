# Decisions and scope

## Product
Browser-based internal ERP for Lithograph, a printing/design/fabrication business in Armenia. Orders is the main daily dashboard. Projects collect related orders. Business partners covers companies and people, with client/supplier roles. Purchasing accumulates reusable price history. Cash & Bank records manual money movements. Designers allow administrators to configure parameters, calculators and reports.

## Team and identity
- Aram Khachatryan — CEO — AK — orange.
- Samvel Martirosyan — CTO — SM — violet.
- Artyom Tsaturyan — CDO — AT — teal.
- Suren Gasparyan — Project manager — SG — pink.
All four current workers must see selling prices and calculate incoming orders. Other financial and administrative rights need explicit assignment. Job titles never automatically grant permissions.
Avatars are initials plus a selectable bright color only. No uploaded employee photos.
Employees and login accounts are independent, optionally linked records.

## Approved simplification
Cash & Bank has three tabs: Transactions, Accounts, Employees.
Use one adaptive transaction panel and one reusable details/action panel pattern. Salary preparation, advance settlement and balance checking are contextual actions, not separate top-level pages.
Purchasing has Materials & services, Supplier prices and Purchases; a purchase panel can optionally record payment immediately.
Company settings has no live preview.
This does not authorize reducing Orders, New order or the detailed order workflow.

## Scope boundaries
Included in beta scope: orders/projects, partners, users/employees, permissions, gallery previews, checklists, folder links, parameter categories, price history, calculator templates, admin-designed reports, manual purchasing, manual cash/bank and employee settlements.
Warehouse stock movements are deferred to version 2. Do not infer available stock or consumption from purchases.
No OCR, invoice scanning or import-driven purchasing workflow; entry is manual.
No bank integration is assumed: Record payment records an already executed payment.
No statutory payroll engine or automatic Armenian tax calculations. Accountant-supplied deductions are manually recorded.
No dark mode.
No mandatory cost/profit report templates. Administrators design reports from permitted data.
Loans/funding, salary arrears and refunds must be representable, but detailed contractual scheduling is not approved as an additional module.

## Technology baseline
Retain C# + ASP.NET Core REST API, PostgreSQL, React + TypeScript + Material UI as the proposed beta baseline. Use one operational database with logical module boundaries. Exact supported dependency versions must be checked when coding.
Start the beta separately from the prerelease. A fresh build does not authorize deleting existing data.

## Precedence
1. Latest explicit user instruction.
2. Written requirements resolving earlier discussions.
3. Accepted screenshot structure.
4. Illustrative mockup details.
The 9 October rollback supersedes the simplified order/new-order proposals. No visual generation defect becomes a requirement.

## Revision history
v0.1: first consolidated package, 9 October 2026. All prices in references are examples, not supplier offers or production pricing rules.

