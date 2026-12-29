# 0024. The earlier data comes over once, by a tool that checks it

**Status:** Accepted 2026-12-29. ScheduleApp's own.

## Decision

- `ScheduleApp.Import` copies the earlier SQL Server database into a new, empty PostgreSQL one ([how](../import.md)).
- **It only reads the earlier database**: it sends SELECTs alone, on a connection that says so.
- **It's all or nothing**: one transaction, kept only when every row read back is the same, column for column, and every
  payroll's net pay works out the same from both.
- Ids are kept, so nothing has to be matched up again. The earlier settings file comes over too.
- The earlier app's sign-ins become administrators, with their passwords: there, everyone could do everything.

## Turned down

- **Reading both databases for a while**: two places that could disagree about someone's pay.
