# 0010. Layers and use cases

**Status:** Accepted 2026-12-29. Taken over from TinapayanMMS.

## Decision

```
Maui ─► Components ─► Presentation ─► UseCases (interfaces, records) ─► ApplicationCore ─► Domain
           └─► Client ─ HTTPS ─► Server ─► UseCases (implementations) ─► Infrastructure
```

- **Domain**: the entities. **ApplicationCore**: the rules, with the attendance and payroll calculators, which read and write
  nothing. **Infrastructure**: EF Core, Dapper, backups, and the clocks' network protocol.
- **UseCases** own the transaction, the rights, the saved-version check and the change published.
- **Presentation** holds each screen's state, and no UI framework. **Components** draws it.
- Components never references Infrastructure, nor Server Presentation. `LayerTests` checks each reference.
- **Import** (0024) stands apart: a console tool over Infrastructure, which nothing references.
