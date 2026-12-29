# Build plan

| Part | State |
|---|---|
| Domain, rules, attendance and payroll calculators | Done, compared with the earlier app's |
| PostgreSQL, backups, updates | Done |
| Use cases, server, client, sessions, rights, live changes | Done |
| The clocks: uploads, commands, fetching, files | Done; not yet tried with a real clock |
| Screens: Schedule, Holidays, Employees, Attendance, Punch Clocks, Payroll, Settings | Done, looked at in the window |
| Excel in and out, payslips to print and to PDF | Done |
| The one-time import | Done, tried on a copy of the shop's data |
| Scripts to set a server and a PC up | Written; `Setup-Server.ps1` and `Install-ScheduleApp.ps1` not yet run on a PC |

## Left

- Set up the server on the shop's PC, import, and point the clocks at it ([import.md](../import.md)).
- A setup program like TinapayanMMS's (ADR 0023).
- Holidays told apart, regular from special ([payroll-policy.md](../payroll-policy.md), Part 3). It lowers some pay, so it
  waits for the owner's decision.
- A test that a database behind is backed up and then updated, once there's a second migration.
- Remove `legacy/` once the shop has moved over.

## Log

- **2026-12-29**: Ported from the WPF app onto TinapayanSystems' structure, with the owner's choices: the whole stack, client
  and server, a branch of this repository, a one-time import.
- **2026-12-29**: Old and new calculators compared on 4,000 random cases. Attendance was the same in all. About 1 payslip in
  250 differed by a centavo, where a figure lies exactly on half of one and the old `double` arithmetic fell short of it.
- **2026-12-29**: The import tried on the shop's data: all 13 tables the same, and all 7 payrolls the same net pay (184
  payslips), also against the earlier app's own calculators.
