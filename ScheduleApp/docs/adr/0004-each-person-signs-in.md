# 0004. Each person signs in: accounts, sessions and rights

**Status:** Accepted 2026-12-29. Taken over from TinapayanMMS.

## Context

The earlier app had accounts, but one kind: anyone who signed in could do everything.

## Decision

- **Rights are given per area, View and Edit**: Schedule, Employees, Attendance, Payroll, Punch Clocks and Settings. An
  administrator has them all, and alone manages users, sign-ins and backups. There's no Approve, as nothing here has an
  approval step.
- **The server checks them in the use cases.** The screens leave out what the user can't do, which is a courtesy.
- **Pay needs more than one right where it shows in more than one place**: an employee's rates and usual amounts are
  given only to whoever has the Employees right, wherever they ask from.
- Passwords are kept as salted PBKDF2 hashes, and at least one active administrator always remains.
- A sign-in starts a session, a random token kept hashed, which ends by itself, by an administrator, or as the app closes.
- What's entered by hand (a manual entry, a payroll line, a payroll) keeps the full name of whoever was signed in.
