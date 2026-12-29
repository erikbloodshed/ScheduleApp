# Bringing the earlier data over

`ScheduleApp.Import` copies everything from the earlier ScheduleApp's SQL Server database into the new one, once. It only reads
the earlier database. It keeps what it wrote only when every row and every payroll's net pay come out the same.

Run all of this on the PC that has the earlier database, in an administrator PowerShell 7, from this folder.

## Before

- `ScheduleApp-Setup-<version>.exe` is built ([Developer Manual](developer-manual.md), section 5).
- If PostgreSQL 19 is on the PC already, you know its postgres password. Setup installs it otherwise.
- Everyone has closed the earlier app.
- Pick a quiet hour. Punches made meanwhile stay in the clocks, and come in at the end.

## Steps

1. **Stop the earlier push listener**, so that nothing is added while you copy:

   ```powershell
   Stop-Service ScheduleAppPushListener
   Set-Service ScheduleAppPushListener -StartupType Disabled
   ```

2. **Run setup** and choose the server's PC. It installs the server and the app, and takes nothing from the clocks yet. Keep the
   fingerprint it shows. Don't open the new app before the next step is done.

3. **Copy the data.** `--settings` is the earlier app's own settings file, which names its database and has its attendance and
   payroll figures. What was changed on its Settings screen is in `C:\ProgramData\ScheduleApp\shared.appsettings.json`, which is
   read over it (`--shared` names another):

   ```powershell
   dotnet run --project src/ScheduleApp.Import -c Release -- `
     --settings "C:\path\to\the\earlier\app\appsettings.json" `
     --to "Host=localhost;Database=scheduleapp;Username=scheduleapp;Passfile=C:\ProgramData\ScheduleApp\Server\pgpass.conf"
   ```

   It lists each table with its rows, then each payroll with its net pay, and ends with **Done**. If it says that nothing was
   kept, the new database is still empty: put right what it names, and run it again. Use `--from` with a SQL Server connection when
   the settings file names another database than the one you want.

4. **Let the clocks in**, on the port they already send to: run setup again, choose **Change the punch clocks' port** and give
   8080.

   On the same PC and port, nothing changes on the clocks. If the server is on another PC, set the server address in each
   clock's menu.

5. **Run setup on each other PC**, as a workstation. It finds the server. Compare the fingerprint it shows with step 2's.

6. **Check the last day's punches** in Attendance → Punch Records. If some are missing, use Send Again on the Punch Clocks
   screen, or Fetch from Clock.

## What to know afterwards

- **Everyone who could sign in still can, with the same password, as an administrator.** Go to Settings → Users and give each
  only what they need.
- An employee's ID can't be changed any more. Someone enrolled under the wrong number is added again under the right one.
- Something added to the earlier app after the copy isn't in the new one. To copy again, drop the new database, let setup or
  `ScheduleApp.Server --update-database` make it empty, and run step 3 once more.
- The earlier database is left as it was. If you have to go back, enable and start the push listener again; what was entered in
  the new app since isn't in the earlier one.

Holidays come over as regular ones, as the earlier app paid them all. Before opening a payroll, set the special days on the
Holidays screen.
