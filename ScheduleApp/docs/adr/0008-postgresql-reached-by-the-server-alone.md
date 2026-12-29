# 0008. PostgreSQL 19, reached by the server alone

**Status:** Accepted 2026-12-29. Taken over from TinapayanMMS.

## Decision

- PostgreSQL 19 on the server's PC holds the database `scheduleapp`, its tables in the schema `schedule`, opened as the role
  `scheduleapp`. The role's password is in the service's own `pgpass.conf`, never in a setting.
- Names are snake_case, text compares without case, and times are local time, `timestamp without time zone`.
- Writes go through EF Core, and reads through Dapper.
- **Everything of an employee is kept by their Employee ID**, the number they have on the punch clock, as the earlier
  database kept it. So the ID can't be changed once someone is added: their punches would stop being theirs.

## Turned down

- **Staying on SQL Server Express**: the shop's other apps' backups, updates and tests are all written for PostgreSQL.
