# ScheduleApp

Who works when, what the punch clocks recorded of it, and what it pays. The schedule is laid out by the month, the clocks'
punches are matched to it, and payroll is worked out from both, with payslips to print.

- Using it: the **[User Manual](docs/user-manual.md)**.
- Moving over from the earlier app: **[Bringing the earlier data over](docs/import.md)**.
- Installing it: **[Developer Manual](docs/developer-manual.md)**, section 5.
- What it pays, rule by rule: **[Payroll Policy](docs/payroll-policy.md)**.

## Developing

ScheduleApp is client and server on .NET 11. **ScheduleApp Server**, an ASP.NET Core Windows service, holds the PostgreSQL 19
database and takes the clocks' punches; **the app**, a .NET MAUI Blazor Hybrid window with Syncfusion Blazor screens, runs on
every PC and reaches the server over HTTPS.

```sh
dotnet build ScheduleApp.slnx
pwsh -File scripts/Test-All.ps1
dotnet run --project src/ScheduleApp.Server
dotnet run --project src/ScheduleApp.Maui
```

- [Developer Manual](docs/developer-manual.md): setting a PC up, and how the parts work.
- [CLAUDE.md](CLAUDE.md): commands, and what to know before changing code.
- [PLAN.md](PLAN.md): the project guide.
- [docs/adr](docs/adr/README.md): why it's built as it is.
- [docs/plan/build-plan.md](docs/plan/build-plan.md): what's done, and what's left.
