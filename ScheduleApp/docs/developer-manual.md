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

- **The server**: `scripts/Setup-Server.ps1`, as an administrator, on the PC with PostgreSQL. The same command updates it.
- **Each PC**: `scripts/Install-ScheduleApp.ps1 -ServerAddress https://<server>:5294`. It builds the app, so it needs what
  section 1 lists. Update the server first: it refuses an app of another version.
- **A forgotten administrator's password**: `scripts/Reset-Password.ps1 -UserName <user>`, on the server's PC.

A backup is `pg_dump`'s custom format. To restore one, stop the service, set the database aside by renaming it, make an empty
`scheduleapp`, run `pg_restore --no-owner --single-transaction -d scheduleapp <file>` as the `scheduleapp` role, and start the service.
