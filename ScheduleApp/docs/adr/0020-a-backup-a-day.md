# 0020. The server takes a backup a day by itself

**Status:** Accepted 2026-12-29. TinapayanMMS's ADR 0037.

## Decision

- The installed server takes a backup a day, and one before each update. It can copy each to a second folder, and once a
  week restores the newest into a scratch database to prove that it can.
- When backups stop or one won't restore, every administrator's window says so until it's put right.
- A server run by hand takes none, unless `Backups:Daily` says so.
