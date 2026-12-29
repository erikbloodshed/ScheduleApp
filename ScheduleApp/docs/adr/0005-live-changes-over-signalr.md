# 0005. Live changes over SignalR

**Status:** Accepted 2026-12-29. Taken over from TinapayanMMS.

## Decision

- After a use case commits, the server tells every signed-in app which area changed, never the record itself. A screen
  loads what it shows again, with its reader's own rights.
- A screen loads once for all that one save changed. A lost connection is tried again until it's back.
- A form someone is typing in isn't reloaded under them (0012).

A clock's punches are told of the same way, so an open attendance screen shows them as they come in.
