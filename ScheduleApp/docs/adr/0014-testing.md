# 0014. Testing strategy

**Status:** Accepted 2026-12-29. Taken over from TinapayanMMS.

## Decision

| Level | Project | How |
|---|---|---|
| Rules and calculators | ApplicationCore.Tests | Plain unit tests |
| The database, backups, the import | Infrastructure.Tests | PostgreSQL |
| Use cases, rights, changes told | UseCases.Tests | PostgreSQL |
| Every use case over the wire, the clocks' port | Server.Tests | The real server, in memory or listening |
| Screen states | Presentation.Tests | Over the real use cases and PostgreSQL |
| Components, workbooks, the architecture | Components.Tests | bUnit, no database |
| Focus, typing, printing, dialogs | The window | By hand, for each screen a change reaches |

Each database project has a database of its own, `scheduleapp_test_<project>`. A fault that's fixed gets the test that would
have caught it.
