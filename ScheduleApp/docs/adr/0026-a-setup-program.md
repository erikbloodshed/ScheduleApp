# 0026. A setup program that puts everything back if it fails

**Status:** Accepted 2026-12-29, as the owner asked. Supersedes [ADR 0023](0023-set-up-by-script.md).

## Decision

- **`ScheduleApp-Setup-<version>.exe` installs, updates, repairs and removes ScheduleApp**, on the server's PC and on each
  workstation. It's TinapayanMMS's setup program (its ADRs 0030 and 0031) over the same shared half in `Shared/`: one exe that
  needs nothing installed, in a terminal, with the app and the server inside. `installer/ScheduleApp.Setup` is ScheduleApp's half.
- **What a PC lacks comes first, and stays**: WebView2, .NET 11 and, for the server, PostgreSQL 19. **ScheduleApp's own changes
  are one transaction**, journalled before each is made. A failure, a cancel, a closed window or a power cut puts back the files,
  the settings, the service, the firewall and the database. It's kept once the server answers with its new version.
- **A workstation finds the server** by a broadcast on UDP 5294, which the installed service answers (`Discovery/`). An answer only
  names a PC to try. What's trusted is the certificate's fingerprint, shown to be compared (ADR 0003).
- **The punch clocks' port is a change of its own** (`--clock-port`, or run setup again). A first install takes none unless told: the import wants
  an empty database, and a clock would start filling it. An update keeps the port. A port another program holds
  is refused before anything changes.
- **`Setup-Server.ps1` and `Install-ScheduleApp.ps1` are gone.** Neither had been run on a PC, and two ways to install would drift
  apart.
- `scripts/Test-Setup.ps1` tries it all on a test copy beside the shop's, with a service, port, role and database of its own.

## Consequences

- Building it needs Visual Studio's C++ tools, for NativeAOT.
- The exe carries the Syncfusion key, inside the app. It's kept within the shop, and `artifacts/` is never committed.
- It isn't signed, so Windows' SmartScreen warns on a PC's first run.
- The server's and PostgreSQL's ports are fixed, 5294 and 5432.

## Turned down

- **The shop's shared database** (TinapayanSystems' ADR 0004): ScheduleApp keeps its own (ADR 0008), so setup copies the whole of
  it aside before an update.
- **A script that goes back to an older version**: the Developer Manual has the steps, and an update that fails is put back by setup.
