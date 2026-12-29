# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

**`PLAN.md` is the project guide**: the parts, the domain and the conventions. What's done and what's left is in
`docs/plan/build-plan.md`; the server's design in `docs/plan/server.md`, the window's in `docs/plan/maui-app.md`. When a decision
changes, rewrite what they say, and log it in the build plan.

ScheduleApp keeps a bakeshop's schedules, attendance and payroll. It's client and server (ADR 0002): **ScheduleApp Server** alone
opens PostgreSQL and takes the punch clocks' uploads; **the app**, a .NET MAUI Blazor Hybrid window, reaches it over HTTPS.

## Commands

Run from this folder. `../global.json` pins the SDK and makes Microsoft.Testing.Platform the test runner: VSTest's flags
(`--filter`, `--collect`) don't work.

```sh
dotnet build ScheduleApp.slnx --no-incremental -warnaserror                        # the check: no warnings
pwsh -File scripts/Test-All.ps1                                                    # every test project, side by side
pwsh -File scripts/Test-All.ps1 Presentation Components                            # only these
dotnet test --project tests/ScheduleApp.ApplicationCore.Tests --treenode-filter "/*/*/UsualLinesTests/*"
dotnet run --project src/ScheduleApp.Server                                        # https://localhost:5294
dotnet run --project src/ScheduleApp.Maui
dotnet ef migrations add <Name>
dotnet ef dbcontext optimize --output-dir CompiledModels --namespace ScheduleApp.Infrastructure.CompiledModels
```

- **The tests need PostgreSQL 19** and the `scheduleapp` role (`scripts/Setup-Database.ps1`). `ConnectionStrings__Default`
  names another server. They use databases of their own, `scheduleapp_test_<project>`.
- **Building the app needs** the `maui-windows` workload and the `SYNCFUSION_LICENSE_KEY` user environment variable. Close
  the app and the server before building: they lock their DLLs.
- **A check that writes runs on a scratch database and port**: `ConnectionStrings__Default` and
  `Kestrel__Endpoints__Https__Url` for the server, `Server__Address` and `Server__Fingerprint` for the app.
- **Migrations come only from `dotnet ef`.** After a change to the model, regenerate the compiled one too.
- **Never touch the shop's live programs**: the installed services of ScheduleApp and the shop's other apps, their
  databases, and the earlier app's SQL Server database, which is only ever read.
- **Never run setup unasked**, nor `scripts/Test-Setup.ps1`: they change the PC, as an administrator. Setup carries the
  Syncfusion key, so `artifacts/` is never committed or sent anywhere.
- Never print `pgpass.conf`. Docker isn't used.

## Rules the build enforces

- **Layers** (ADR 0010): Components never references Infrastructure, nor Server Presentation.
- **Numbers are `decimal`** (ADR 0013): no `double` turned into one, and every rounding names its `MidpointRounding`.
- **Sizes**: a screen's state takes at most six things, and a Presentation file is at most 700 lines. Split the class; don't
  add it to a list.
- **A new use-case method needs an endpoint and a client**, or `ContractTests` fails.

## Working on it

- **The pay rules are `docs/payroll-policy.md`**, and `PayrollCalculator` wins where they differ. A change to one changes both.
- **`Shared/` is a copy** (ADR 0017): nothing of ScheduleApp's goes in it.
- **The earlier WPF and SQL Server app** is in git at commit `7ae09c4`, in `legacy/`, for looking up how something worked.
- A change users can see updates `docs/user-manual.md` in the same change.
- **Check a screen in the window before calling it done**: bUnit has no web view. Two `@(...)` in one attribute with quotes
  between them don't compile: use one `@(a + b)`.
- A new Syncfusion component goes into `src/ScheduleApp.Components/wwwroot/syncfusion.js`, or it fails in the window.
- How tests are written is in `tests/CLAUDE.md`.
