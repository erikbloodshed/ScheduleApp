# 0018. The punch clocks have a port of their own

**Status:** Accepted 2026-12-29. ScheduleApp's own.

## Context

A ZKTeco clock speaks plain HTTP to fixed paths and can't sign in. Everything else of the server's is HTTPS, and signed in.

## Decision

- **A second port, plain HTTP, for the clocks alone** (`PunchClocks:Port`). Only `/iclock` answers there, and `/iclock`
  answers nowhere else. With no port set, the server takes no uploads.
- **All a clock can do is add punches.** It's told they were received only once they're saved, so it sends again whatever
  failed; a punch that's there already isn't added twice.
- **Punches alone are kept.** The clock's own log, faces and fingerprints are taken, so it doesn't send them for ever, and
  dropped.
- What a clock is waiting to be told, and what it did lately, are in memory only.
- The firewall lets the port in from the shop's own network alone.

## Consequences

Anyone on the shop's network could send a false punch, as they could before. Each punch keeps where it came from.
