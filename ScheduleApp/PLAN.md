# ScheduleApp — Project Guide

## At a glance

ScheduleApp says who works when, matches the punch clocks' punches to it, and works out pay from both. It took over from a WPF
app on SQL Server (`legacy/` in git, until commit `7ae09c4`), whose attendance and pay rules it keeps.

| | |
|---|---|
| Server | ASP.NET Core on .NET 11, a Windows service: HTTPS on 5294, and a port for the clocks |
| App | .NET MAUI Blazor Hybrid on Windows, Syncfusion Blazor |
| Database | PostgreSQL 19: EF Core 11 to write, Dapper to read |
| Tests | TUnit, AwesomeAssertions, bUnit |

Where the detail is: [the server](docs/plan/server.md), [the window](docs/plan/maui-app.md),
[the build plan](docs/plan/build-plan.md), [why](docs/adr/README.md), [the pay rules](docs/payroll-policy.md).

## Solution

| Project | What it holds |
|---|---|
| `src/ScheduleApp.Domain` | The entities |
| `src/ScheduleApp.ApplicationCore` | The rules, the attendance and payroll calculators, the repositories' interfaces |
| `src/ScheduleApp.Infrastructure` | EF Core, Dapper, backups, reading a clock over the network |
| `src/ScheduleApp.UseCases` | What the screens can ask for: the wire's contract, and what the server does for it |
| `src/ScheduleApp.Server` | Endpoints, sessions, live changes, the clocks' port |
| `src/ScheduleApp.Client` | Each use case over HTTPS |
| `src/ScheduleApp.Presentation` | The screens' states, with no UI framework |
| `src/ScheduleApp.Components` | The screens, workbooks and payslips |
| `src/ScheduleApp.Maui` | The window |
| `src/ScheduleApp.Import` | The one-time copy of the earlier database |

## Domain

- **Employee**: known by the Employee ID they have on the punch clock (`Pin`). Their schedule, punches and pay are kept by it,
  so it's never changed. One who leaves is blacklisted, not deleted.
- **Schedule entry**: one employee's day: Normal, Flexible, Split Shift, Rest Day, Leave or Official Business. It can have
  its own windows and rates, which win over the employee's, which win over the shop's.
- **Punch**: from a clock, or a manual entry with who entered it and why. Kept as it came; what it counts for is worked out.
- **Pairing**: which punches of a flexible day belong together, when someone has said so by hand.
- **Holiday**: a date with a name, regular or special (non-working), which pay differently (ADR 0025).
- **Payroll**: a period, a name, and who's in it. **Its lines** are entered per employee and period: single amounts, and
  itemised incentives and charges. Everything else on a payslip is worked out each time.
- **Policies**: how punches are matched and what hours are worth, one row each, for everyone.
- **User**: signs in, with rights per area. An administrator has them all.

## How a payslip comes about

1. `AttendanceReader` gets the period's schedule, punches and pairings.
2. `AttendanceCalculator` gives each punch to one shift, and makes a summary of each day: worked, short, overtime, night.
3. `UsualLines` enters the employee's usual amounts for the period where they aren't yet (ADR 0019).
4. `PayrollCalculator` turns the summaries and lines into the payslip.

Steps 2 and 4 read and write nothing, so the same schedule and punches always give the same pay.

## Conventions

- Failures are `BusinessRuleException`s in words for whoever is at the screen. Other exceptions are logged and said plainly.
- Hours, rates and pesos are `decimal`. Hours are rounded to 2 decimals a day, pesos once a line, ties away from zero.
- Times are local. A `DateTime` never crosses the wire as UTC.
- What's saved through a use case checks the right, checks the version, commits, then tells the others.
- Comments say what the code does now, and why where it isn't plain.
- Warnings are errors in the check. Files end their lines with LF.
