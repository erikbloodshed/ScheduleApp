# 0021. A new record is saved once, however often it's sent

**Status:** Accepted 2026-12-29. TinapayanMMS's ADR 0054.

## Decision

A form gives each new record a key. The server keeps it with what the save came to, so a save sent again because its answer
was lost is told the same answer, and makes no second record. It covers manual entries, payroll lines and payrolls.
