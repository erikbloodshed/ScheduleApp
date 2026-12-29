# 0017. Shared/ is a copy of TinapayanSystems' own

**Status:** Accepted 2026-12-29. ScheduleApp's own.

## Context

The shop's other apps are in one repository, TinapayanSystems, and share the projects in its `Shared/`. ScheduleApp stays in a
repository of its own.

## Decision

- `Shared/` and the build files beside it (`Directory.Build.props`, `Directory.Packages.props`, `.globalconfig`,
  `BannedSymbols.txt`) are copied from TinapayanSystems as they were on 2026-12-28.
- A fault found in `Shared/` is fixed there first and copied here. Nothing of ScheduleApp's goes into it, so that it can be
  copied again whole, and ScheduleApp could move into that repository by moving one folder.

## Turned down

- **A NuGet package or a git submodule**: either is one more thing to publish or update for one more reader.
