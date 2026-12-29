# ScheduleApp Developer Manual

## 1. What you need

- Windows 11, the .NET SDK in `../global.json`, and the `maui-windows` workload:
  `dotnet workload install maui-windows --skip-manifest-update`.
- PostgreSQL 19, on its own port, 5432.
- The `SYNCFUSION_LICENSE_KEY` user environment variable, which the build compiles into the app.

## 2. Setting a PC up

```powershell
pwsh -File scripts/Setup-Database.ps1         # the scheduleapp role, and your pgpass.conf
dotnet build ScheduleApp.slnx
pwsh -File scripts/Test-All.ps1
```

Then run the server, and the app in another terminal:

```powershell
dotnet run --project src/ScheduleApp.Server
dotnet run --project src/ScheduleApp.Maui
```

The server makes its database, `scheduleapp`, on its first start. The app shows the certificate's fingerprint to trust, then asks
for the first administrator.

If a server is installed on the same PC, it holds port 5294 and the same database name. Give yours others:

```powershell
$env:Kestrel__Endpoints__Https__Url = 'https://localhost:5295'
$env:ConnectionStrings__Default = 'Host=localhost;Database=scheduleapp_dev;Username=scheduleapp'
dotnet run --project src/ScheduleApp.Server
```

and set `$env:Server__Address = 'https://localhost:5295'` for the app.

## 3. Adding to it

**A use case.** Add the method to its interface in `UseCases`, with records for what it takes and gives; write it in the class
beside it, checking the right first; map it in `Server/Endpoints`, add its records to the area's `WireJson`, and its call to
`Client`. `ContractTests` tells you what's missing.

**A screen.** A state in `Presentation`, a page in `Components/Pages`, a line in `ServiceRegistration.cs` and one in
`Layout/AppMenu.cs`.

**A column.** Change the entity and its configuration, then:

```powershell
dotnet ef migrations add <Name>
dotnet ef dbcontext optimize --output-dir CompiledModels --namespace ScheduleApp.Infrastructure.CompiledModels
```

If the earlier database had it too, the import has to bring it (`src/ScheduleApp.Import/EarlierDatabase.cs`).

**A pay rule.** Change `PayrollCalculator`, its tests, and [payroll-policy.md](payroll-policy.md).

## 4. Trying the clocks without a clock

Give the server a port for them and speak their protocol:

```powershell
$env:PunchClocks__Port = '8099'
curl "http://localhost:8099/iclock/cdata?SN=TEST1"
curl -X POST "http://localhost:8099/iclock/cdata?SN=TEST1&table=ATTLOG&Stamp=0" --data-binary "101`t2026-12-01 08:00:00`t0`t1"
```

`ClockPortTests` does the same.

## 5. Installing

```powershell
pwsh -File scripts/Build-Installer.ps1            # artifacts\installer\ScheduleApp-Setup-<version>.exe
pwsh -File scripts/Build-Installer.ps1 -Offline   # with .NET, WebView2 and PostgreSQL inside
```

It also needs Visual Studio's C++ tools. Commit first: the version is the count of commits. **The exe carries the Syncfusion key, so
keep it within the shop.**

- **Installing and updating**: run it on the server's PC, then on each other PC. The server refuses an app of another version.
- **With nothing to answer**: `--server --yes`, or `--workstation <the server's PC> --fingerprint <its fingerprint> --yes`. `--help`
  lists the rest.
- **The punch clocks' port**: run setup again on the server's PC, or give `--clock-port 8080 --yes`.
- **What it did** is in `%ProgramData%\ScheduleApp\Setup\Logs`. A setup that was cut short is put back when Windows next starts.
- **A forgotten administrator's password**: `Reset-Password.ps1 -UserName <user>`, in `Program Files\ScheduleApp\Scripts` on the
  server's PC.

**Trying a change to setup**: build it, then run `scripts/Test-Setup.ps1` in an administrator PowerShell 7. It installs, updates, repairs and
uninstalls a test copy (service `ScheduleAppServerTest`, port 5299, database `scheduleapp_setuptest`), failing at points on the
way, and takes it away again. The shop's own isn't touched.

**Going back to an older version**: uninstall in Settings → Apps, which leaves the data. Restore the `before-update` backup as below.
Then run the older setup.

A backup is `pg_dump`'s custom format. To restore one, stop the service (`ScheduleAppServer`), set the database aside by renaming it, make an empty
`scheduleapp`, run `pg_restore --no-owner --single-transaction -d scheduleapp <file>` as the `scheduleapp` role, and start the service.
