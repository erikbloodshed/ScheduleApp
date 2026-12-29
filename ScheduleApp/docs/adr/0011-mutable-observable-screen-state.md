# 0011. Mutable, observable screen state

**Status:** Accepted 2026-12-29. Taken over from TinapayanMMS.

## Decision

A screen's state is a plain class over the shared `ScreenState`, with `ScreenCommand`s and no MVVM library. The earlier app's
ReactiveUI view models weren't carried over: the shared components are written for these. Rx stays for what it's good at,
a load that a newer pick cancels (`LoadLatest`).
