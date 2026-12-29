# 0016. Workbooks and printouts are made by the app, not the server

**Status:** Accepted 2026-12-29. ScheduleApp's own.

## Decision

- The app reads and writes Excel files and lays out payslips itself, from the same use cases the screens read. The server
  gets rows, never files. A clock's file is read in the app too, and its punches sent as rows.
- A file's rows are checked by the server's rules like any others, all of them or none.
- The workbooks keep the earlier app's columns, so files made before still come in.

## Why

A file is opened and saved on the PC of whoever asked for it, and a server that opens spreadsheets has one more thing to go
wrong for everyone.
