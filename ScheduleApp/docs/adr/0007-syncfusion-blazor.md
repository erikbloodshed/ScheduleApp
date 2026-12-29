# 0007. Syncfusion's Blazor components, light, with a Mauve accent

**Status:** Accepted 2026-12-29. Taken over from TinapayanMMS.

## Decision

- A Syncfusion component is used where one fits; where none does, the shared ones are (`NumberField`, `TextField`, `PickField`).
- The theme is Tailwind 3.4 light in Catppuccin Latte's colours, as the shop's other apps have.
- The page loads the scripts of only the components it uses: a new one is added to `syncfusion.js`, or
  `SyncfusionScriptsTests` fails.
- The licence key is compiled in from the `SYNCFUSION_LICENSE_KEY` user environment variable, and is never in git.
