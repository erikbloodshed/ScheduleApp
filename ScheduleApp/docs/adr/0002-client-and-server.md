# 0002. Client and server: the app reaches its use cases through ScheduleApp Server

**Status:** Accepted 2026-12-29. Taken over from TinapayanMMS.

## Context

The earlier ScheduleApp opened its SQL Server database from its own window, and a second program, the push listener, wrote
the clocks' punches into it. Whoever could open the app could change anyone's pay, and a rule checked only in the window is
no rule for someone who has the database's password.

## Decision

- **ScheduleApp Server**, a Windows service on the PC with PostgreSQL, is the only program that opens the database. It does
  the push listener's job too (0018).
- **The app runs on every PC** and reaches the server at `https://<server>:5294`. It holds no database password.
- **The use cases are the contract**: each `I*Queries` and `I*Editor` has its real class on the server and an HTTP one in
  `Client`. The screens hold the interface and can't tell which. `ContractTests` fails when one has no endpoint or client.
- **Failures cross as status codes and come back as the same exceptions**: 422 a rule's refusal, 409 a stale save, 401 no
  session, 403 a missing right.
- **The server answers only an app of its own version**, and names the PC to update.
- **The server brings the database up to date** as it starts, a backup first.

## Turned down

- **Every PC opening the database**, as before: rights couldn't be enforced.
- **The server inside one PC's window**: closing it would stop everyone, and the clocks.
