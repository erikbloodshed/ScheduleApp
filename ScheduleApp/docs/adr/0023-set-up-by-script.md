# 0023. Set up by script, for now

**Status:** Superseded by [ADR 0026](0026-a-setup-program.md), 2026-12-29.

## Decision

- `Setup-Server.ps1` installs or updates the server, and `Install-ScheduleApp.ps1` the app on each PC. Both build from this
  repository.
- The database is brought up to date by a command of its own (`--update-database`) before the service starts, so an update
  that fails says why and leaves the service stopped.

## Turned down for now

- **TinapayanMMS's setup program**, which undoes a failed install and finds the server on the network. Its shared half is in
  `Shared/` already; ScheduleApp's own half is still to write.
