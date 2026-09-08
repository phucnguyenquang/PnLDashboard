# PnL Dashboard (cTrader Indicator)

## Codex workflow

- This `AGENTS.md` is the project instruction entry point for Codex, including GPT-6 Astra.
- Read the affected implementation and callers before editing; reuse existing patterns and keep changes scoped to the requested outcome.
- Complete authorized work through verification. Resolve routine reversible choices from context; ask only when missing information materially changes correctness or scope, and continue independent work while waiting.
- Preserve existing user changes and project safeguards. Treat deployment instructions as a procedure to use when deployment is requested, not as an automatic step for every edit.
- For documentation-only changes, verify paths, commands, references, and the diff; no application build is required. For code changes, use the project checks below and report any runtime surface that remains unverified. Repeat checks only after relevant changes or failures.
- Keep the handoff concise: what changed, verification results, and remaining blockers. Do not present old verification notes as fresh evidence.

## Project Overview

A single-file cTrader / cAlgo C# **indicator** that draws an on-chart panel showing the account's
**profit/loss for the current trading day**. A focused day-reset regression check runs outside cTrader.

| File | Role |
|------|------|
| `PnLDashboard.cs` | The indicator — class `cAlgo.Indicators.PnLDashboard : Indicator`. The only source edited. |
| `PnLDashboard.csproj` | Local build target (net6.0 + `cTrader.Automate` NuGet) — compiles the `.cs` without the Automate IDE. |

The panel ("P/L HÔM NAY" / "P/L TODAY") shows three core rows plus optional stats:

- **Đã chốt (A) / Closed (A)** — realized `NetProfit` of trades closed today.
- **Đang mở (C) / Open (C)** — unrealized `NetProfit` of open positions.
- **Tổng (B=A+C) / Total** — the sum. Each is colored green when ≥ 0, red when negative.

## Architecture

- `[Indicator(IsOverlay = true, TimeZone = TimeZones.UTC, AccessRights = AccessRights.None)]`.
  Read-only: it only inspects `History`, `Positions`, and `Account` — it never trades.
- **`Initialize()`** — resolves the theme palette (dark default / light), parses optional hex color
  overrides (`ParseColor`), builds the UI once (`BuildUI`), does a first `UpdateUI()`, then starts a
  `Timer` (`RefreshSeconds`).
- **`Calculate(int index)`** — on each tick of the last bar (`index == Bars.Count - 1`) calls
  `UpdateUI()`.
- **`OnTimer()`** — also calls `UpdateUI()`, so account-wide P/L refreshes even when this chart's
  symbol is quiet (other symbols don't tick this instance).
- **Calc helpers:** `TodaysOpenUtc()` (session-day start in UTC for the chosen zone/hour),
  `TodaysClosed()` (today's closed trades, scope-filtered), `OpenPnL()` (scope-filtered open P/L).
- **UI:** `BuildUI()` assembles a fixed-width vertical `StackPanel` (header → accent line → rows →
  separators), wrapped in a `Border` anchored to a chart corner, added via `Chart.AddControl`.
  `MakeRow()` builds a label+value row; `MakeSeparator()` builds the divider/padding borders;
  `UpdateUI()` / `SetMoney()` refresh text + color; `Fmt()` formats numbers (sign, 2 dp, `K` for
  ≥ 1000). Value `TextBlock`s are cached in `_`-prefixed fields (`null` when their row is disabled).

## Parameters

| Group | Parameter | Default | Notes |
|-------|-----------|---------|-------|
| General | Light Theme | false | dark/light palette |
| General | Background Opacity | 210 | 0–255 |
| General | Language | Vietnamese | VI / English label set |
| General | Refresh Seconds | 1 | `Timer` interval |
| Calculation | Scope | Account | Account-wide vs current chart symbol |
| Calculation | Day Reset Zone | UTC | UTC / ServerTime / NewYork / London / Tokyo (ServerTime == UTC here) |
| Calculation | Day Reset Hour | 0 | 0–23, start-of-day hour in that zone |
| Extra Rows | Show Currency | false | append `Account.Asset.Name` to money values |
| Extra Rows | Show Return % | false | total as % of `Account.Balance` |
| Extra Rows | Show Trade Count | false | # trades closed today |
| Extra Rows | Show Win Rate | false | `wins/n (xx%)` of today's closed trades |
| Extra Rows | Show Best/Worst | false | best & worst closed trade today |
| Layout | Anchor | TopLeft | corner the panel docks to |
| Layout | Panel X / Panel Y | 20 / 20 | offset from the anchored corner |
| Layout | Panel Width | 200 | drives column + separator widths |
| Layout | Font Family | Courier New | must exist on the host OS |
| Layout | Base Font Size | 9 | value rows use +1, total uses +3 |
| Colors | Profit / Loss / Accent (#hex) | "" | blank → theme defaults; `RRGGBB` or `AARRGGBB` |

All extra rows default **off**, so out-of-the-box the panel matches the original 3-row look.

## Conventions

- Persistent state in `_`-prefixed instance fields; keep the section-header comment style.
- **Build the UI once** in `Initialize()`, then only mutate `TextBlock.Text` / `ForegroundColor`.
- All layout widths derive from `PanelWidth` (`ValueColW`, `LabelColW`, `MakeSeparator`) so the
  background, separators, and rows stay aligned — don't reintroduce hardcoded pixel widths.
- Parameter enums (`DayZone`, `ScopeMode`, `AnchorCorner`, `UiLanguage`) are `public` top-level types.
- **No external dependencies** — cTrader/cAlgo API only.

## Build / Verify

- **Local compile (primary loop):** `dotnet build "PnLDashboard.csproj" -p:AlgoPublish=false` in this folder. Catches all
  C# / cAlgo-API errors **without opening the Automate IDE** (net6.0 + `cTrader.Automate`).
- **Limitation:** `dotnet build` validates compilation only; it does **not** run or render the
  indicator. Only cTrader can host it on a chart with live account data.
- **Day-reset regression check:** `python3 tests/check_day_reset.py` (Python 3 and .NET SDK 6+).
  Compiles the production day-reset methods with a fixed clock and checks DST transitions and ordinary boundaries.
- **Visual check (final):** load in cTrader / cTrader Web and confirm the panel renders correctly.
  cTrader runtime verification is visual/manual.

## Deploy to cTrader

- **Deployed indicator name:** **`MentorDashboard`** (shown under this name in the cTrader Automate
  IDE / on charts). This project folder is named `PnLDashboard` and the class is `PnLDashboard`, but
  the live deployment predates the rename and ships as `MentorDashboard` — so the on-disk project
  name and the deployed name intentionally differ.
- **Target path:** `~/cAlgo/Sources/Indicators/MentorDashboard/` — note this is `~/cAlgo`, **not**
  `~/Documents/cAlgo` (a stale copy of that tree also exists; ignore it). Layout:
  ```
  ~/cAlgo/Sources/Indicators/
  ├── MentorDashboard.algo                 ← compiled output (cTrader rebuilds this)
  └── MentorDashboard/
      ├── MentorDashboard.sln
      └── MentorDashboard/
          ├── MentorDashboard.cs           ← deploy target: copy PnLDashboard.cs here
          └── MentorDashboard.csproj
  ```
- **To deploy:** back up the existing `MentorDashboard.cs` (timestamped, e.g.
  `MentorDashboard.cs.bak_YYYYMMDD_HHMMSS`), copy `PnLDashboard.cs` over it, then
  `dotnet build "MentorDashboard.csproj"` in its folder to confirm it compiles before opening cTrader.
  Update **in place** (don't create a new `PnLDashboard` indicator) so charts already running
  `MentorDashboard` pick up the changes — a separate project would just create a duplicate indicator.
- After building, **load the change in cTrader**: in Automate open MentorDashboard and click **Build**
  (or restart cTrader) so it regenerates the `.algo`. Existing chart instances keep their settings;
  defaults preserve the original 3-row look.
- This project folder remains the **source of truth**; the cTrader copy is one-way (deploy only).

## Gotchas

- **Day boundary:** with `Day Reset Zone = UTC` and `Day Reset Hour = 0` (defaults) "today" resets at
  UTC midnight (original behavior). For forex set e.g. `NewYork` + hour `17` to match the broker day.
  History/Position times are in the indicator's UTC timezone, so `TodaysOpenUtc()` returns UTC.
  A skipped DST reset hour advances to the first valid local minute; a repeated hour uses its
  first occurrence, so the day resets once. Boundaries are compared in UTC.
- **Scope:** default is **account-wide** — open/closed P/L spans all symbols, not just the chart.
- **`Font Family`** must be installed on the host OS or text falls back to a default font.
- **Layout:** everything is sized from `Panel Width`; values are right-aligned. If long values (large
  numbers + currency suffix) clip, increase `Panel Width`.
- **Refresh:** `OnTimer` keeps account-wide P/L current on quiet charts; lower `Refresh Seconds` only
  if needed (it re-queries `History`/`Positions` each tick).
