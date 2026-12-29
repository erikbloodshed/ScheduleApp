# Build plan

| Part | State |
|---|---|
| Domain, rules, attendance and payroll calculators | Done, compared with the earlier app's |
| PostgreSQL, backups, updates | Done |
| Use cases, server, client, sessions, rights, live changes | Done |
| The clocks: uploads, commands, fetching, files | Done; not yet tried with a real clock |
| Screens: Schedule, Holidays, Employees, Attendance, Punch Clocks, Payroll, Settings | Done, looked at in the window |
| Excel in and out, payslips to print and to PDF | Done |
| The one-time import | Done: the shop's data copied on 2026-12-29 |
| The setup program | Built; `Test-Setup.ps1` passes on a test copy (2026-12-29). Not yet used for the shop |

## Left

- Set up the server on the shop's PC and point the clocks at it ([import.md](../import.md)). The earlier app is still the one in use:
  copy its data again that day, for what was added since 2026-12-29.

## Log

- **2026-12-29**: Ported from the WPF app onto TinapayanSystems' structure, with the owner's choices: the whole stack, client
  and server, a branch of this repository, a one-time import.
- **2026-12-29**: Old and new calculators compared on 4,000 random cases. Attendance was the same in all. About 1 payslip in
  250 differed by a centavo, where a figure lies exactly on half of one and the old `double` arithmetic fell short of it.
- **2026-12-29**: The import tried on the shop's data: all 13 tables the same, and all 7 payrolls the same net pay (184
  payslips), also against the earlier app's own calculators.
- **2026-12-29**: Holidays told apart, regular from special, and paid by the Labor Code, as the owner asked (ADR 0025).
- **2026-12-29**: A setup program in place of the two scripts, as the owner asked (ADR 0026).
- **2026-12-29**: The shop's data copied into `scheduleapp`: 13 tables and 7 payrolls the same. The import now reads the earlier
  app's shared settings too, where the shop's own figures were. `legacy/` removed, and this branch made the main one.
