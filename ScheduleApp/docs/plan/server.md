# ScheduleApp Server

Part of [PLAN.md](../../PLAN.md). Why there's a server is ADR 0002; its certificate, ADR 0003; accounts, ADR 0004.

## What it is

An ASP.NET Core app: Kestrel on HTTPS, port 5294, with the use cases' endpoints under `/api/v1` and the SignalR hub
`/hubs/changes`; and a port of plain HTTP for the clocks, when its settings give one (ADR 0018). Installed, it's the Windows service
`ScheduleAppServer`; in development, a console app.

Its settings, certificate, log and password file are in `%ProgramData%\ScheduleApp\Server`, and its backups beside that in
`%ProgramData%\ScheduleApp\Backups`: only the service and administrators can read either. A server run by hand keeps its own in
`%LocalAppData%\ScheduleApp`. `--Server:DataFolder=` names another folder, whose `server.json` is read then.

## Settings (`server.json`)

| Setting | What it's for |
|---|---|
| `ConnectionStrings:Default` | The database |
| `Kestrel:Endpoints:Https:Url` | Where the app reaches it, `https://*:5294` |
| `PunchClocks:Port` | Where the clocks do; none or 0 for no uploads |
| `PunchClocks:Address` | The one network address the clocks' port listens on; all of them without it |
| `Backups:Folder`, `Backups:Daily` | Where backups go, and whether a server run by hand takes the day's |

## Starting

1. It tells Windows it has started, then waits for PostgreSQL for as long as it takes.
2. It brings the database up to date, a backup first. If it can't, it stops, and its log says why. It stops too on a database
   a newer server has updated.
3. It listens.

Its log is a file a day in its folder's `logs`, the last 31 kept.

## Commands

- `--fingerprint` prints the certificate's fingerprint, making the certificate if there's none.
- `--update-database` brings the database up to date and stops.
- `--reset-password <user>` gives the user the password on standard input's first line (`scripts/Reset-Password.ps1`).

Setup runs the first two (ADR 0026).

## Found by setup

The installed service answers setup's question on UDP port 5294 (`Server:Discovery:Port`): 256 bytes starting `ScheduleApp?1`, answered
with `ScheduleApp!1`, the PC's name and the HTTPS port. A server run by hand doesn't, unless `Server:Discovery:Enabled` is true.

## Endpoints

- `GET /status`, without a session: the server's name and version.
- Asking where the sign-in stands, making the first administrator, and signing in need no session. Everything else does.
- One endpoint per use-case method, in `Endpoints/`. The use case checks the rights.
- The app says its version with each request. Another than the server's is refused, but for signing out.
- Failures are status codes with `{ "error": "..." }`: 401 no session, 403 no right, 409 a stale save, 422 a rule.

## The clocks

The clocks' port speaks ZKTeco's push protocol under `/iclock`: `cdata` (hello, and punches), `getrequest` (what's there for
the clock to do), `devicecmd` (how it went), `fdata` (faces, dropped) and `ping`. A punch is saved before the clock is told it was
received. The clocks' latest 200 doings and what waits for each are in memory, so they start empty with the server.

It can also read a clock over the network itself, on the clock's port 4370 (Settings → Punch Clock, then Fetch).

## Backups

The installed service looks once an hour whether the day's backup is due (ADR 0020). `Settings → Backups` shows how they stand and
sets a second folder, which the service's own account has to be able to write to.
