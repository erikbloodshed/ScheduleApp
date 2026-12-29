# 0006. A .NET MAUI Blazor Hybrid window

**Status:** Accepted 2026-12-29. Taken over from TinapayanMMS.

## Decision

The app is a .NET MAUI window on Windows, its screens Blazor components in one library (`ScheduleApp.Components`). Everything
only a window can do is behind an interface: file dialogs, printing, the window itself.

## Turned down

- **Keeping the WPF screens** over the new server: the shop's other apps share their components, title bar, keys and tests
  with each other, and WPF can use none of them.
- **A web page from the server**: printing, files and the keyboard work as the shop knows them only in the window.
