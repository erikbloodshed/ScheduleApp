# Bringing the earlier data over

`ScheduleApp.Import` copies everything from the earlier ScheduleApp's SQL Server database into the new one, once. It only reads
the earlier database. It keeps what it wrote only when every row and every payroll's net pay come out the same.

Run all of this on the PC that has both databases, in an administrator PowerShell 7, from this folder.

## Before

- PostgreSQL 19 is installed, and you know its postgres password.
- Everyone has closed the earlier app.
- Pick a quiet hour. Punches made meanwhile stay in the clocks, and come in at the end.

## Steps

1. **Stop the earlier push listener**, so that nothing is added while you copy:

   ```powershell
   Stop-Service ScheduleAppPushListener
   Set-Service ScheduleAppPushListener -StartupType Disabled
   ```

2. **Set the new server up**, without a port for the clocks yet:

   ```powershell
   pwsh -File scripts/Setup-Server.ps1
   ```

   Keep the fingerprint it prints. Don't open the new app before the next step is done.

3. **Copy the data.** `--settings` is the earlier app's own settings file, which names its database and has its attendance and
   payroll figures:

   ```powershell
   dotnet run --project src/ScheduleApp.Import -c Release -- `
     --settings "C:\path\to\the\earlier\app\appsettings.json" `
     --to "Host=localhost;Database=scheduleapp;Username=scheduleapp;Passfile=C:\ProgramData\ScheduleApp\Server\pgpass.conf"
   ```

   It lists each table with its rows, then each payroll with its net pay, and ends with **Done**. If it says that nothing was
   kept, the new database is still empty: put right what it names, and run it again. Use `--from` with a SQL Server connection when
   the settings file names another database than the one you want.

4. **Let the clocks in**, on the port they already send to:

   ```powershell
   pwsh -File scripts/Setup-Server.ps1 -ClockPort 8080
   ```

   On the same PC and port, nothing changes on the clocks. If the server is on another PC, set the server address in each
   clock's menu.

5. **Install the app** on each PC (`scripts/Install-ScheduleApp.ps1`), and compare the fingerprint it shows with step 2's.

6. **Check the last day's punches** in Attendance → Punch Records. If some are missing, use Send Again on the Punch Clocks
   screen, or Fetch from Clock.

## What to know afterwards

- **Everyone who could sign in still can, with the same password, as an administrator.** Go to Settings → Users and give each
  only what they need.
- An employee's ID can't be changed any more. Someone enrolled under the wrong number is added again under the right one.
- The earlier database is left as it was. If you have to go back, enable and start the push listener again; what was entered in
  the new app since isn't in the earlier one.

Holidays come over as regular ones, as the earlier app paid them all. Before opening a payroll, set the special days on the
Holidays screen.
