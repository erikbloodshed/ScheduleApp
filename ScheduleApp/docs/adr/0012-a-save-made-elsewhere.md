# 0012. A save made elsewhere is followed or refused, never merged

**Status:** Accepted 2026-12-29. Taken over from TinapayanMMS.

## Decision

- A form follows another PC's save only while nothing is typed in it.
- Otherwise its own save is refused, by comparing when the record was last saved with when the form read it, and says to
  load it again.
