# 0022. The window's tabs

**Status:** Accepted 2026-12-29. TinapayanMMS's ADRs 0058 and 0059.

## Decision

The window has tabs, each showing one screen. A screen that's open in another tab is gone to there, as it has one state. What
isn't saved is asked about before its tab closes. When more are open than fit, two buttons scroll them.
