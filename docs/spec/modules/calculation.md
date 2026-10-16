# Calculation module — engine, templates, and order calculations (C4–C7)

Status: Revision 3.11 — 16 October 2026. A template version may designate one calculated number as its total estimated cost (A-CAL-24). The engine stays 3.0 because that designation is template configuration, not an engine-language change. A purchase-sourced supplier price is a third manual calculator source (A-PUR-30). B1 preparation does not change calculator behavior. The C4 engine in §3–§8 is implemented (Q-38 resolved; P-39…P-43 confirmed as amended). The C5 template foundation in §9, §10, and §13 is implemented (P-32 confirmed; Q-39, Q-40, Q-41, and Q-43 resolved as A-CAL-15…18). C6 implements the designer and the explicit test action (A-CAL-19). C7a implements order-calculator evaluation, permission checks, and manual rate selection. Quotation options carry the quotation summary's supplier and item facts, and the option lists are searched, counted, and paged in PostgreSQL. C7b stores immutable calculation results and the order and New order calculator. A saved result's child rows cannot be added after that result commits. C7c accepts a current saved result as the agreed price of a standalone order through the existing S1 workflow. Whether an earlier or previous-type result may be accepted is unresolved, and those requests are temporarily rejected. That rejection is not an approved business rule. Q-42 and Q-44 are resolved (A-CAL-21, A-CAL-23). Purchase recoverable tax is A-PUR-20…23 and does not change this module. Q-06, quantity-break matching, and basis conversion stay open.

This file is the home of the calculator's **engineering mechanisms** (`00_DOCUMENT_INDEX.md` §3). Business rules stay in `03_DECISION_REGISTER.md` and are cited by ID: A-CAL-01…24, A-PRC-09, A-PRC-15…19, A-PUR-11, A-PUR-14…19, A-PUR-30, A-CAT-03. P-32, P-34, and P-39…P-43 are confirmed. Open choices are Q-06 and the deferred matching and conversion remainder of Q-14. Purchase recoverable tax is A-PUR-20…23 and A-PUR-26…29. Those rules do not change this module.

## 1. Slice boundaries

| Slice | Owns | Does not own |
|---|---|---|
| **C4** engine | A pure library in `Lithograph.Application/Modules/Calculation/Engine`: tokenizer, parser, reference binding, type and unit checker, dependency analysis, compiled program, evaluator, function catalog, limits, typed states and errors, engine version | Persistence, endpoints, UI, permissions, sensitivity classes, catalog or purchasing reads |
| **C5** templates | Implemented: template and version tables, Draft/Published/Retired, immutability trigger, one draft per template, stable field ids, canonical formula storage, catalog field-version pins, rate-source slots, sensitivity requirement sets, releases, publish validation, order-type link, template permissions, unit codes | Designer UI, order calculations |
| **C6** designer | Three-pane designer UI, formula editor with server validation, rate-source slot configuration, publish action | Live preview (A-CAL-14), automatic price matching (A-PUR-19), order calculations |
| **C7a** evaluation | Load and draft evaluation for an order or an unsaved order type; manual quotation and internal-rate selection; permission checks on every request | Saved results (C7b), order UI (C7b), agreed-price acceptance (C7c), automatic matching (A-PUR-19) |
| **C7b** saved results and UI | Immutable results and history; order and New order calculator; order-type-change presentation (A-CAL-22) | Agreed-price acceptance (C7c) |
| **C7c** acceptance | Director acceptance through the agreed-price workflow | Project-price inference (A-PRC-19), currency conversion (Q-06), tax arithmetic (A-CAL-23) |

## 2. Reuse of the prerelease engine (R-01)

Source: `D:\Lithograph ERP\backend\src\LithographERP.Application\Modules\Calculator\` and tests in `D:\Lithograph ERP\backend\tests\LithographERP.UnitTests\`. Read only. The prerelease catalog has **18** functions (`CalculatorFunctions.cs`). The beta catalog has the **17** names in A-CAL-07; Q-38 omitted COUNT.

| Prerelease part | Keep | Change before use in the beta |
|---|---|---|
| `FormulaTokenizer` | Hand-written scanner; invariant-culture `decimal` literals | ASCII digits, letters, and whitespace only (`char.IsDigit` and `char.IsLetter` accept other scripts). Reject a literal with more than 28 significant digits instead of letting `decimal.TryParse` round it. Add `{fieldId}` canonical references |
| `FormulaParser` | Recursive descent; non-associative comparisons; arity checked at parse | Depth and node counters checked before each recursive step (§8). Unknown function and wrong arity stay parse errors |
| `FormulaTypeChecker` | Number/boolean kinds; IF branches must match | Becomes mandatory: only a checked, compiled program can be evaluated. Adds units (§7) |
| `FormulaEvaluator` | IF evaluates one branch; AND/OR short-circuit; `decimal` only | Returns typed states instead of throwing (§4). No message text carries a field key |
| `CalculatorMath` | Checked `decimal` arithmetic; typed division by zero | Remove `Snap` (rounds every `Root` and non-integer `Pow` result to 12 decimals). Remove the 1e-13 quotient snap in `ToMultiple`. Use `decimal.Round` for non-negative digits so `ROUND(100, 27)` does not overflow. Report underflow instead of returning 0 |
| `DependencyGraph` | Static references from every branch; cycle path | Iterative walk in ordinal field-id order. Evaluation order is the postorder of that walk. The reported path and the depth limit are deterministic |
| `CalculatorEngine` | Evaluates in dependency order | Defaults are recorded as provenance, not silently substituted (§10). A failed upstream field produces `UPSTREAM_ERROR` with the origin id, not the upstream message |
| `TemplateDefinitionValidator`, `FieldKeyRules` | Element checks, snake_case keys, reserved `true`/`false` | C5 material. Count table columns toward the element limit. Reserve function names as keys |
| `OrderCalculatorEvaluation` | Rejecting manipulated input keys | Do not port: it rounds the selling price to 2 decimals, returns 0 for an incomplete calculation, ignores input decimal places, and filters errors only by the failing field's own visibility |
| Prerelease UI | — | Do not port: it converts calculator inputs and template numbers with JavaScript `Number` |

## 3. Syntax (A-CAL-08)

```text
formula    = comparison
comparison = additive [ ( "=" | "!=" | "<" | "<=" | ">" | ">=" ) additive ]
additive   = term { ( "+" | "-" ) term }
term       = unary { ( "*" | "/" ) unary }
unary      = ( "-" | "+" ) unary | primary
primary    = number | boolean | reference | call | "(" comparison ")"
call       = function "(" [ comparison { "," comparison } ] ")"
reference  = key | "{" fieldId "}"
number     = digit { digit } [ "." digit { digit } ]
boolean    = "true" | "false"
key        = [a-z] { [a-z0-9_] }            (at most 64 characters)
```

- Any character outside ASCII is a syntax error. Formulas contain no strings. Whitespace is space, tab, CR, or LF.
- Function names and `true`/`false` are case-insensitive. Keys are lowercase. A key may not equal a function name or a boolean (any case).
- A comparison cannot be chained: `a < b < c` is a syntax error.
- The `%` operator is not in the grammar (Q-38, P-43).
- `key` is the authoring form. `{fieldId}` is the stored form (§9). The engine accepts either, given the template's key-to-id map, and can render either.
- Canonical text keeps parentheses around a comparison used as an operand of another comparison, because a comparison does not associate. The right operand of an equal-precedence `+`, `-`, `*`, or `/` stays parenthesized, so that grouping is unchanged. Both the authoring text and the canonical text must fit in 4,000 characters (§8).
- No text values, lookups, table-row or cell references, member access, assignment, or user-defined functions.

## 4. Engine contract (C4)

**Program definition** — a list of fields. Each field has an id (opaque, stable), a role (`input` or `calculated`), a kind (`number` or `boolean`), a unit (§7, numbers only), and, when calculated, a formula and an optional final rounding rule `{ mode, digits }` (§6). C5 maps its richer element types onto these two roles: constants, catalog values, and rate-source values are inputs whose values the server supplies.

**Compile** — `Compile(definition, keyMap?) → CompiledProgram | CompileErrors`. It tokenizes, parses, binds references, checks kinds and units, checks limits, analyses dependencies, and rejects cycles. A compiled program is immutable and is the only thing `Evaluate` accepts. Its evaluation order, and the factors of a unit tag, are not mutable aliases of the collections used to construct them.

**Evaluate** — `Evaluate(program, inputs) → EvaluationResult`. `inputs` maps input ids to a number, a boolean, or nothing. Every calculated field gets one state:

| State | Meaning |
|---|---|
| `Value` | A number with its unit, or a boolean |
| `Missing` | The runtime path read an input that has no value. Carries the ids of the missing inputs it read |
| `Error` | A runtime error arose in this field (`DIVISION_BY_ZERO`, `INVALID_ARGUMENT`, `NUMERIC_OVERFLOW`, `NUMERIC_UNDERFLOW`, `NUMERIC_CONVERGENCE`), or in a field it read (`UPSTREAM_ERROR` with the origin field id) |

A missing input is never 0. A failure never becomes 0. Each calculated field is evaluated at most once per evaluation; a later reference reuses that state. C4 does not substitute a default. A value supplied for a calculated field does not replace its formula. An input rejected for excess decimal places or the wrong kind is `INVALID_ARGUMENT` with that input as its origin. A later calculated field reports `UPSTREAM_ERROR` and keeps that same origin.

**Combining states.** An operator or non-lazy function evaluates all operands left to right. If any operand is `Error`, the result is the first such error. Otherwise, if any operand is `Missing`, the result is `Missing` with the union of their missing ids. `IF` evaluates its condition; a non-value condition is the result, otherwise only the chosen branch is evaluated. `AND` and `OR` evaluate left to right and stop at the first operand that decides the result or is not a value.

**Static and runtime analysis are different.** Static analysis covers every branch: references, required inputs, cycles, units, kinds, and (in C5) sensitivity requirement sets. Runtime evaluation follows only the chosen branch. A branch that is not taken never causes `Missing` or `Error`, and it still counts for cycles and permissions.

**Errors.** Compile codes: `FORMULA_SYNTAX`, `FORMULA_UNKNOWN_FUNCTION`, `FORMULA_ARGUMENT_COUNT`, `FORMULA_TYPE_MISMATCH`, `FORMULA_UNIT_MISMATCH`, `FORMULA_UNKNOWN_REFERENCE`, `FORMULA_LITERAL_PRECISION`, `FORMULA_CYCLE` (with the id path), `FORMULA_LIMIT_EXCEEDED` (with the limit name). Each error carries a field id and, for syntax, a character offset. Messages are fixed per code and never contain a key, label, value, or formula fragment. C5–C7 render keys and labels only for callers allowed to see them (§11).

**Engine version.** `EngineVersion` is `major.minor`. Major increases for any change that could alter a value, a state, or the validity of an existing program. Minor increases for additions that cannot affect existing programs, such as a new function. The C4 correction is **2.0**. It changes negative-digit rounding, records the failing input as an error origin, and rejects a formula whose canonical text would exceed the length limit. Each of those can change a value, a state, or whether a program is valid. **3.0** records each input's state in the evaluation result. That changes the state set, so the major increases. The rule is not relaxed to keep 2.0. 1.0 was the first approved engine. A published or retired template version keeps the engine major recorded when it was published; those rows are not rewritten. Saving or publishing a current draft records the current major. A later major requires a new release authorization (A-CAL-17). Results record the full version (§12).

**Limits.** Structural limits are checked before evaluation. Value-dependent limits are checked during evaluation (§8). There are no timeouts.

## 5. Functions and operators (A-CAL-07, P-43)

All arguments are evaluated before the function runs, except `IF`, `AND`, and `OR`. "Same unit" means identical unit tags (§7). Domain errors are `INVALID_ARGUMENT`.

| Function | Arguments | Result |
|---|---|---|
| `SUM` | 1–100 numbers, same unit | Sum in argument order, same unit |
| `AVERAGE` | 1–100 numbers, same unit | `SUM / count`, same unit |
| `MIN`, `MAX` | 1–100 numbers, same unit | Smallest or largest, same unit |
| `ROUND(x, d)` | `d` dimensionless whole number −28…28 | Nearest multiple of 10⁻ᵈ; a midpoint goes away from zero. `ROUND(2.5, 0)` = 3, `ROUND(-2.5, 0)` = −3, `ROUND(148.5, -1)` = 150. `ROUND(100, -28)` = 0. `ROUND(4.999999999999999999999999999, -1)` = 0 |
| `ROUNDUP(x, d)` | as `ROUND` | Away from zero. `ROUNDUP(-1.01, 0)` = −2. `ROUNDUP(0.1, -28)` = 10²⁸. `ROUNDUP(-0.1, -28)` = −10²⁸ |
| `ROUNDDOWN(x, d)` | as `ROUND` | Toward zero. `ROUNDDOWN(-1.99, 0)` = −1 |
| `CEILING(x[, s])` | `s` > 0 and the same unit as `x`. When `s` is omitted it is 1 in the unit of `x`. A written `1` is dimensionless | Smallest multiple of `s` ≥ `x` (toward +∞). `CEILING(-2.5)` = −2. `CEILING(0.10000000000001, 0.1)` = 0.2. Computed exactly from the remainder; no tolerance |
| `FLOOR(x[, s])` | as `CEILING` | Largest multiple of `s` ≤ `x` (toward −∞). `FLOOR(-2.5)` = −3. `FLOOR(0.19999999999999, 0.1)` = 0.1 |
| `ABS(x)` | number | Same unit |
| `SQRT(x)` | dimensionless, ≥ 0 | Newton iteration in `decimal`, at most 100 steps, no snapping. A repeated guess is returned. A two-value cycle keeps the candidate whose square is closer; a tie keeps the lesser candidate. If neither happens within the step limit, the result is `NUMERIC_CONVERGENCE` and the last guess is not returned. `SQRT(2.25)` = 1.5. `SQRT(2)` keeps more than 12 decimal places |
| `POWER(b, e)` | dimensionless; `e` a whole number with \|e\| ≤ 1,000, checked when the value is known | A non-whole exponent is `INVALID_ARGUMENT`. `POWER(0, 0)` is invalid. `POWER(0, -1)` is division by zero. A negative exponent is computed from the reciprocal of the base in scientific form, so a representable result is kept when the positive power would be too small to store. A non-zero result that cannot be represented and would become 0 is `NUMERIC_UNDERFLOW`. `POWER(4, 0.5)` is invalid |
| `MOD(a, b)` | same unit; the result has the sign of the divisor | Unit of `a`. `MOD(-10, 3)` = 2. `b` = 0 is division by zero |
| `IF(c, t, f)` | boolean `c`; `t` and `f` same kind and unit | One branch only |
| `AND`, `OR` | 2–100 booleans | Left to right, short-circuit |
| `NOT` | 1 boolean | Boolean |

| Operator | Rule |
|---|---|
| `+`, `-` (binary) | Same unit |
| `*`, `/` | Units multiply or divide (§7). `/` by 0 is division by zero |
| unary `-`, `+` | Unit unchanged |
| `=`, `!=` | Same kind; numbers need the same unit. Exact `decimal` equality (`1.0 = 1.00` is true) |
| `<`, `<=`, `>`, `>=` | Numbers, same unit |

## 6. Decimal and rounding (A-CAL-10)

- All arithmetic is `System.Decimal` with checked overflow (`NUMERIC_OVERFLOW`). The engine contains no `double`, `float`, or `Math.*` call; a source-scan test enforces this, like the existing reviewed-write source test.
- Intermediate results are not rounded by the engine. `decimal` holds 28–29 significant digits: when an exact result needs more (for example `1 / 3`), the runtime keeps the nearest representable value. That is a representation limit, documented and tested, not business rounding. Equality after such a division can be false (`1 / 3 * 3 = 1` is false).
- `*` and `/` with non-zero operands that produce 0 return `NUMERIC_UNDERFLOW`.
- A literal with more than 28 significant digits is `FORMULA_LITERAL_PRECISION`, never rounded.
- Rounding happens only through `ROUND`, `ROUNDUP`, `ROUNDDOWN`, `CEILING`, `FLOOR`, or a field's declared final rounding rule. The rule uses the same three modes and is applied once, after the formula value, and is recorded in the program. A selling-price output intended for customer-price approval must declare one of those modes at 0 digits and unit AMD (A-CAL-15). A negative digit count rounds to a multiple of a power of ten using the exact remainder of the integer coefficient. The value is not divided by that power first, so a nonzero remainder cannot disappear or become a midpoint before the mode is chosen. A rounding result of 0 is a rounded value. A result that does not fit is `NUMERIC_OVERFLOW`.
- A calculator number input declares decimal places from 0 through 8 (P-39). A supplied value with more fractional digits is `INVALID_ARGUMENT` and is never truncated or rounded. Other modules keep their own limits: A-PUR-15 and A-PUR-18 stay at six decimal places, and A-PRC-15 stays whole AMD.
- Every API boundary from C5 on carries calculator numbers as decimal strings, as C3 does. The browser never converts them to JavaScript numbers.

## 7. Units (A-CAL-11, P-40)

A unit tag is a map from unit codes to non-zero whole exponents, with at most 4 codes and exponents −4…4. Dimensionless is the empty map. Codes are opaque to the engine: lowercase `[a-z][a-z0-9_]{0,31}`, or one of the currency codes in A-PUR-16. The vocabulary is A-CAL-16.

| Construct | Unit rule |
|---|---|
| Literal number | Dimensionless |
| `+`, `-`, comparisons, `MIN`, `MAX`, `SUM`, `AVERAGE`, `IF` branches, `CEILING`/`FLOOR` significance, `MOD` | Operands must have identical tags. An omitted `CEILING` or `FLOOR` significance is 1 in the unit of the value |
| `*`, `/` | Exponents add or subtract; a code whose exponent reaches 0 is removed |
| `ROUND*`, `ABS`, unary minus | Same tag as the value; digits are dimensionless |
| `SQRT`, `POWER` | Dimensionless only |
| Calculated field | The inferred tag must equal the declared tag (`FORMULA_UNIT_MISMATCH`) |

There are no conversion factors, prefixes, or aliases. A conversion is written explicitly with a field that carries the ratio unit, for example `area_mm2 / mm2_per_m2` where `mm2_per_m2` has unit `mm^2/m^2`. Multiplying by a bare literal never changes a unit. AMD and USD are different codes, so they cannot be added. A field or intermediate expression that uses two currency codes is an exchange rate and is rejected at publication (A-CAL-18). A calculation that stays in one currency, including a dimensionless ratio of that currency, is allowed.

Batch and unit bases (A-PUR-14) stay separate. A unit-rate slot supplies one value with unit `currency/quantity_unit`. A batch slot supplies a total with unit `currency` and a batch quantity with unit `quantity_unit`. A formula that needs a per-unit figure divides explicitly. C3 stores the basis as text, so the user who selects a quotation in C7 confirms which quantity unit its basis means (A-PUR-11). The system never infers it from the text.

## 8. Limits (A-CAL-13, P-39)

Structural limits are checked before evaluation. Value-dependent limits are checked during evaluation. There are no timeouts. Each calculated field is evaluated at most once; a later reference reuses that state.

| Limit | Value | When | Reason |
|---|---|---|---|
| Formula length | 4,000 UTF-16 characters | Before evaluation | The limit applies to text submitted for parsing and to the canonical stored text. Compile rejects a formula whose stored form would exceed 4,000 characters, so an accepted formula can be compiled again. The limit is not raised to absorb longer field ids |
| Template elements | 200, counting layout elements and every table column | Before evaluation. C4 counts fields; table columns are C5 | Approved count; the prerelease did not count columns, which allowed about 8,000 fields |
| Nesting depth | 32 | Before evaluation | The parser and checker recurse once per parenthesis, unary, or function argument. Depth 33 is rejected before that recursion. A binary chain does not add depth. 32 is far beyond a readable formula |
| Nodes per formula | 1,000 | Before evaluation | 4,000 characters can produce about 2,000 nodes; 1,000 bounds per-formula work and leaves every plausible formula unaffected |
| Arguments per variadic call | 100 | Before evaluation | Replaces `int.MaxValue`; a longer list is unreviewable. The extra argument is rejected before it is parsed |
| Dependency depth | 64 calculated fields in one chain | Before evaluation | Bounds the dependency walk and the length of a reported cycle path. An input does not count |
| Nodes per template | 20,000 | Before evaluation | Evaluation is one memoized pass. The node limit bounds the work. C4 does not use a timing gate |
| Literal digits | 28 significant | Before evaluation | No silent literal rounding. A scale greater than 28 is rejected even when fewer digits are significant, because `decimal` would otherwise round it |
| Unit tag | 4 codes, exponents −4…4 | Before evaluation | Bounded unit algebra. Exceeding it is `FORMULA_LIMIT_EXCEEDED`, not a unit mismatch |
| Input decimal places | 0–8 on a calculator number input | The setting is checked before evaluation. A supplied value with more fractional digits is rejected during evaluation | Calculator inputs only. A-PUR-15, A-PUR-18, and A-PRC-15 are unchanged |
| Declared final rounding digits | −28…28 | Before evaluation | A declared rule outside the range is a compile limit error |
| Rounding-digit value | −28…28, whole, dimensionless | During evaluation | `ROUND(1, 29)` compiles and is `INVALID_ARGUMENT` when evaluated |
| `SQRT` iterations | 100 | During evaluation | If the iteration does not reach a fixed point or a resolved two-value cycle, the result is `NUMERIC_CONVERGENCE` |
| `POWER` exponent | whole number, \|e\| ≤ 1,000 | During evaluation | `POWER(10, 1001)` is `INVALID_ARGUMENT`. A whole exponent inside the bound that does not fit is overflow or underflow |
| Overflow, underflow, division by zero | `decimal` range; a non-zero product or quotient that becomes 0 | During evaluation | Typed errors. A rounding result of 0 is a valid rounded value, not underflow |

## 9. Stable references and parameter evolution (A-CAL-12, P-41)

- **Template fields.** Each field has an immutable id assigned by the server when it is created and copied into every later draft of the same template. Its key and label can change. Stored formulas use `{fieldId}`. The designer shows keys. Renaming a key or reordering fields changes no stored formula.
- **Catalog fields.** A template field bound to a catalog field stores the catalog field id and the field-definition version id (A-CAT-03). Renaming the catalog field changes nothing. A pin from a draft, published, or retired template counts as use of that catalog version, so a type or unit change saves a new version and leaves the pinned row unchanged (A-CAT-03, A-CAL-12). Label, required, and sort order still change on the existing version. When the catalog field gets a new version with a different type or unit, the next draft shows that the binding needs review, and publication is blocked until the designer explicitly binds the new version, which re-runs the unit and type check. A published version keeps its pin. An archived field cannot be newly bound.
- **Rate sources.** A slot declares its source kind (supplier quotation, purchase price, or internal rate), whether it is a unit rate or a batch, and its units. Each source adds `supplier_price` to the field's effective requirement set, including when the declared class is omitted or is another class, and including a reference in either conditional branch (A-CAL-09, A-PUR-30, P-32). A selection stores the quotation-version id, the purchase-price-version id, or the internal-rate-version id. Versions are immutable (A-PUR-13, A-PUR-17). The engine stays 3.0. Adding the purchase-price slot does not change the formula language, so the major is not increased. A new major would refuse every published calculator that records major 3.
- **Reproducibility.** A result stores the template version id, the engine version, every input value with its provenance, each selected rate snapshot, and every output state (§12). Re-evaluating that snapshot with the same engine major yields the same outputs; C4 and C7 test this. History is never recomputed.

## 10. Templates and sensitivity (C5)

- Versions are Draft, Published, or Retired. Published and Retired versions cannot be updated or deleted, enforced by a database trigger (R-03 pattern). One draft per template, enforced by a partial unique index. Publishing retires the previous published version in the same transaction.
- Field roles: input, constant, calculated, catalog value, rate value. Constants and input defaults are template data with the field's own class. When an input has no entered value and has a default, the result records provenance `default`, so a default is never mistaken for an entered value.
- **Requirement set.** Each field has its own class. Its requirement set is its own class, any class imposed by its rate source, and the classes of every field it can read, over all branches, transitively. This is static, so the branch taken at runtime never changes who may see a field (A-CAL-09, A-CAL-06).
- **Releases.** An explicit release replaces one output's requirement set with `{selling_price}` at calculation time. C5 records the authorizing Director and a hash of the authorized closure (formula, dependencies, constants, defaults, bindings, the pinned catalog type and unit, calculator units, rounding, and the engine major). Publication recomputes that hash for the current engine major and requires the author still to be an active Director (A-CAL-17). An unrelated field does not invalidate it. Rebinding a catalog dependency, or a later engine-major change, requires a new authorization. A published version keeps the authorization recorded for the major it was published with. Publication fails when a field shown to `selling_price` holders depends on other classes without a current release.
- **Decimal text.** Constant, default, and pinned number values are returned as invariant fixed-point strings. The text uses the stored decimal scale and does not use exponent notation.
- **Designer DTO.** Structure and formulas are visible with design or publish permission. Constant values, defaults, and pinned rate values are returned only when the designer holds their classes; otherwise they appear as restricted references without values (P-32). A literal typed into a formula is visible to designers, so restricted figures belong in classed constants, not in literals. An omitted restricted element is kept on save. A submitted change to a restricted value is rejected.
- **Publish validation.** Compile succeeds under the current engine major, including the canonical stored form and its length; no unknown or newly archived bindings; a type or unit change on a pin is reviewed before publication; units are active or unchanged from the previous published element (A-CAL-16); the dependency graph contains no currency conversion (A-CAL-18); release authorization matches the current draft and the current engine major (A-CAL-17); the element limit counts layout elements and table columns; a customer-price output declares whole-AMD rounding (A-CAL-15). Save, publish, revise, and release take the catalog category lock, then the template lock, then the unit lock. Create takes the catalog category lock and then the unit lock. A unit retirement takes only the unit lock, so it waits for a publication that already holds that lock and cannot commit a new use of a code that publication has already accepted.

## 11. Leakage rules (C5–C7)

- Runtime DTOs contain only fields whose requirement set or release the caller satisfies; restricted keys and labels are omitted.
- A field state is projected by the caller's classes. An `UPSTREAM_ERROR` or `Missing` whose origin or missing inputs include a field the caller cannot see becomes `CALCULATION_UNAVAILABLE`, without key, label, value, or formula. An input rejected for excess precision or the wrong kind keeps that input as its origin, including when a later field reports the failure. "Awaiting price selection" is used only for a `Missing` state whose hidden ids are all rate inputs the caller may know about. A hidden rate the caller may not know about, a mixed hidden cost and known rate, or an error whose origin is hidden does not use that phrase. C4 provides this as a pure function. C5–C7 apply it to responses. Hidden ids do not appear in the projected message.
- Compile and validation errors are projected the same way for designers.
- Submitting a value for a key the caller cannot see or edit is rejected.
- Logs contain codes and ids only.
- The designer test action (A-CAL-19) is `POST /api/calculation/templates/{id}/test`. It evaluates the identified draft token on the server, writes nothing, and uses the same projection. An explicit check validates a draft payload without saving it. Order-calculator draft feedback is A-CAL-21.

## 12. Order calculations (C7)

C7a loads and evaluates a draft and writes nothing. C7b stores the immutable result below. Acceptance as an agreed price is C7c.

- **C7a endpoints.** `GET /api/calculation/orders/{orderId}/calculator` and `POST /api/calculation/orders/{orderId}/evaluations` require `calculation.use` and `work.view_work`. `GET /api/calculation/order-types/{orderTypeId}/calculator` and `POST /api/calculation/order-types/{orderTypeId}/evaluations` require `calculation.use` and do not create an order. `GET /api/calculation/rate-options/quotations`, `GET /api/calculation/rate-options/purchase-prices`, and `GET /api/calculation/rate-options/internal-rates` require `calculation.use` and `purchasing.view_supplier_prices`. Each accepts an optional `search`, `page`, and `pageSize`. The service checks the same permissions again. Design permission is not required. Partner and catalog directory searches keep their own permissions.
- **C7a evaluation.** One identified published template version is evaluated with the caller's visible inputs and server-resolved rate versions. Decimal values cross the API as exact decimal strings. A published version whose engine major is not 3 is refused and is not executed on the 3.0 host (A-CAL-17). A request for a version that is no longer the published version returns 409. Nothing is saved (A-CAL-21).
- **C7a rates.** A rate amount comes from the stored supplier-quotation version or internal-rate version named in the request. The client does not send an amount. A designer pin is not an order rate. No default version is stored on a template element. C7b reuses the latest saved selection on the same order and the same current order type when the caller omits selections and cannot view supplier prices. A caller who can view supplier prices must send the version. A selection copied from another order, or any version sent by a caller who cannot view supplier prices, is rejected. A missing required rate stays missing and uses the safe projection (P-34, P-42). Selection checks are A-PUR-19 and A-CAL-23. The two source lists are separate. A quotation option carries the same supplier and item facts as the quotation summary: supplier id, name, and active flag, and the optional item id and name. Search covers supplier name, item name, and price-basis text for quotations, and rate name and price-basis text for internal rates. The filter is applied before the count and the page, both in PostgreSQL. `IsCurrent` is the highest sequence of that quotation or rate, including versions outside the page and outside the search. Ordering is by parent id, then sequence, then version id.
- **Result** (Calculation owns it; immutable): order id, original order type id and name, sequence unique per order, template version id, engine major and minor, inputs as decimal strings or booleans with provenance (`entered`, `default`, `catalog` with item id and field-version id, `rate` with the version id), rate snapshots (amount, currency, basis text, batch quantity, quantity range, tax label, recorded validity, version id, supplier or internal-rate identity, both confirmations, authorized by, authorized at, and the earlier result when the selection was reused), raw output states, whether a release authorization existed at save, calculated by, calculated at, idempotency key. The current result is the highest sequence; there is no mutable "current" marker. A read projects the stored states with the current caller's permissions and the stored template version. A stored decimal output is parsed exactly, including a 29-significant-digit value that fits `decimal`. Inputs and formula literals stay limited to 28 significant digits.
- **Save.** `POST /api/calculation/orders/{orderId}/results` requires `calculation.use` and `work.view_work`, an idempotency key, the expected latest sequence, and the expected order version. The server evaluates from trusted definitions. Before that evaluation it takes the same Work advisory locks as an order edit: the project lock and then the order lock for a project child, or the order lock for a standalone order. It re-reads the order after the lock. A stale sequence, order version, or template version returns 409. The unique (order, sequence) index remains the sequence constraint. There is no separate sequence lock and no row lock. The same key and payload replays the stored result. A different payload with that key returns 422. History is `GET /api/calculation/orders/{orderId}/results`, paged, and one result is `GET /api/calculation/orders/{orderId}/results/{sequence}`. Saving does not approve a price, change a receivable, finish work, or record a payment. A committed result rejects a later insert into its inputs, rates, or outputs, as well as an update or delete.
- **Evaluate** writes nothing and returns projected states (A-CAL-21).
- **Purchase-price source (A-PUR-30).** `GET /api/calculation/rate-options/purchase-prices` requires `calculation.use` and `purchasing.view_supplier_prices`. It lists every stored version, including an earlier version, and pages the search in PostgreSQL. Search matches the supplier name, price basis, and quantity unit. It matches the stored specification only when the caller may also read the purchase. An option shows the supplier id, name, and active flag, the amount, currency, basis, quantity unit, batch or range, tax label, and version. The purchase id, line id, purchase date, and specification are included only with purchase access. A purchase date is not a validity period. The server reads the immutable version. A client-supplied amount is ignored. Currency, a batch total on a unit slot, quantity-unit confirmation, and cost-basis confirmation use the existing checks. Tax is not calculated and nothing is converted. A saved rate row stores `purchase_price_version_id` and copies the amount, currency, basis, batch, range, tax label, and supplier identity. The quantity unit stays on the sealed price version. A later price revision or purchase correction does not change the saved row. P-34 reuse loads that version only for the same order and the same current order type. Changing the source on a draft changes the release fingerprint of every output that can read that slot. Publishing that draft needs a new Director authorization. The published version stays unchanged.
- **Price selection** requires `supplier_price` view, is explicit, and names a version id (A-PUR-19, A-PUR-30, A-CAL-23). A later quotation revision or purchase-price revision never changes a saved result (A-PUR-13, A-PUR-30). A foreign-currency calculation stays in its own currency (A-CAL-18). Q-06 stays open.
- **Accept as agreed price** (standalone orders only; C7c). `POST /api/work/orders/{orderId}/agreed-price/calculation` reuses the S1 workflow with source `calculation`, the result id, and the output field id. The request does not carry an amount, a currency, a release flag, or an authorization. The caller is a Director (P-35), rechecked on the command, on replay, and on recovery. The result belongs to the order. The released selling-price output is `Value`, unit `AMD`, and a whole amount from 1 through 999,999,999,999 (A-PRC-15); otherwise the request is rejected, never rounded. The Director chooses the tax treatment (A-PRC-16). Expected price sequence and order version follow P-37. The Work check constraint on `source_kind` widens to `manual` and `calculation`, with the result id and output field id required for `calculation` and both null for `manual`. The result foreign key is restrict. A committed replay returns the stored price and does not read the selling price again. Whether an earlier calculation, or a calculation stored for a previous order type, may be accepted is unresolved. Until that policy is decided, C7c temporarily rejects those requests and does not offer the action for them. That temporary rejection is not an approved business rule. An uncertain acceptance or `IDEMPOTENCY_KEY_REUSED` keeps the original key and request. Recovery uses the existing price-approval lookup and checks that the committed approval belongs to this order. A failed lookup can be repeated. It does not create a new key or another approval.
- **Projects (A-PRC-19).** A project child can be calculated and its results saved as estimates. It cannot be accepted as a price. The project total is approved separately; no sum of child results is presented as, or turned into, a project price.
- **Order-type change (A-CAL-22).** A saved result keeps the order type it was calculated for. The new calculator does not receive incompatible inputs. When an agreed price exists and a saved result belongs to another type, the order shows “Order type changed—review agreed price.” The agreed price is unchanged.
- **Estimated-cost designation (A-CAL-24).** `for_estimated_total` may be set on at most one calculated numeric field in a template version. Draft validation and publication reject an input, a non-numeric field, a layout element, and more than one designated field. The column defaults to false, so existing rows stay undesignated and are not rewritten. Publish and revise copy the flag onto the new version. A published version, a retired version, and a saved result are not updated. A rename does not change the stable field id. The release fingerprint gains an `estimated_total` part only when the flag is set, so an existing authorization stays valid until a designated field is inside that output's dependency closure. The engine remains 3.0. The flag is not `ForCustomerPrice` (A-CAL-15) and it does not add the `estimated_cost` class (A-CAL-20).
- **Estimated-cost card (B2, A-CAL-24).** `GET /api/calculation/orders/{orderId}/estimated-cost` and `GET /api/calculation/projects/{projectId}/estimated-cost` require `work.view_work` and `costs.view_estimated`. They do not require `calculation.use`. The order read uses one repeatable-read snapshot: the order type, then the latest saved result, then the designation on that result's pinned template version, then that output's state and stored text. It does not evaluate again. `missing` means no saved result. `previous_order_type` means the latest result belongs to another order type; it names that type and the sequence and includes no amount. `undesignated` means the pinned version does not have exactly one designated field. `unavailable` means the designated output is absent, missing, in error, or not an exact decimal; the response has no field id, formula, code, or message. `saved` returns that stored text as `amount` and the pinned field's unit when the field has one. Zero is `saved` with amount `0`. The read does not round, convert, or assume AMD. A project estimated-cost read returns `not_derived`. It does not read child results. The project selling price is approved separately and is not derived from child calculations (A-PRC-19). `calculation.use`, `sales.view_selling_price`, `purchasing.view_supplier_prices`, and `costs.view_actual` do not grant this read. A permitted total does not include the supplier rates behind it.

## 13. Permissions and concurrency for C5–C7

| Action | Permission | Notes |
|---|---|---|
| Edit template drafts | `calculation.design_templates` | Catalog sync adds it only to the Director role. It can be granted later. It does not reveal restricted values (P-32) |
| Publish | `calculation.publish_templates` | Catalog sync adds it only to the Director role. It can be granted later. It is not release authorization |
| Authorize a release | Active Director membership (A-CAL-17) | Not a grantable permission. Release is visibility, not `sales.agree_price` |
| Maintain unit codes | Active Director membership (A-CAL-16) | Create, rename the label, and retire. No delete |
| Calculate and evaluate | `calculation.use` (enforced from C7a; A-CAL-20) | Field visibility per §10–§11. This permission does not show estimated costs or supplier prices |
| Select a supplier quotation, purchase price, or internal rate | `purchasing.view_supplier_prices` | Manage is not needed to select. The three lists stay separate (A-PUR-19, A-PUR-30) |
| Accept as agreed price | Director membership (P-35) | Standalone orders only |

- Draft edits carry the draft's version token; stale writes return 409 (P-09).
- Publish takes the template's advisory lock through the lock helper, re-reads the draft token, validates, retires, and publishes in one runner transaction.
- Order-type ↔ template link: Work stores the template id on the order type; changing it never alters saved results (A-DET-08, A-CAL-22).
- Saving a result takes the Work project and order advisory locks described in §12, through the lock helper, and re-reads the order before it writes. Reading a saved result takes no lock. Accept-as-price takes the existing P-37 locks.

## 14. C4 acceptance checks

Each check is an executed unit test in the beta test project.

1. The catalog contains exactly the 17 names in A-CAL-07, and `VLOOKUP` and `COUNT` are unknown.
2. Each function has a normal case, each boundary in §5, and each domain error.
3. Each rounding mode, including negative values, midpoints, negative digits, digits −28 and 28, and `ROUND(100, 27)` without overflow.
4. `CEILING(0.10000000000001, 0.1)` = 0.2 and `FLOOR` mirror cases; no tolerance snapping.
5. `SQRT(2)` keeps more than 12 decimal places; `SQRT(2.25)` = 1.5; `SQRT(-1)` is invalid.
6. `1 / 0`, `MOD(1, 0)`, and `POWER(0, -1)` are `DIVISION_BY_ZERO`; overflow and underflow are typed.
7. A missing input yields `Missing` with its id, never 0, and propagates; an untaken `IF` branch and a short-circuited operand cause neither `Missing` nor `Error`.
8. An upstream error yields `UPSTREAM_ERROR` with the origin id; no message contains a key, label, value, or formula text.
9. A cycle is rejected with its id path, deterministically, including a cycle that passes only through an untaken branch.
10. Unknown references, wrong kinds, wrong arity, and every unit rule in §7 are compile errors.
11. Each limit in §8 accepts its maximum and rejects maximum + 1, including nesting depth 33 without a stack overflow.
12. Non-ASCII characters and literals with more than 28 significant digits are rejected.
13. Authoring keys and canonical `{fieldId}` forms round-trip; renaming a key does not change the canonical text.
14. Evaluating the same compiled program and inputs twice yields identical states, and a snapshot re-evaluates identically.
15. A source-scan test finds no `double`, `float`, or `Math.` in the engine folder.
16. The prerelease cases in `CalculatorFunctionTests`, `FormulaEvaluatorTests`, `FormulaParserTests`, and the engine and cycle cases in `DependencyAndTemplateTests` are ported, with expected values changed only where this file changes semantics, and each change is listed in the slice report.
