# The window

Part of [PLAN.md](../../PLAN.md). Why it's a MAUI Blazor Hybrid window is ADR 0006.

## Layout

The page draws the title bar, with Find (Ctrl+K) and the lock. Under it are the Menu (F10), Back and Forward, and the tabs (ADR
0022). A screen is a line in `Layout/AppMenu.cs`, which the Menu, Home and Find are all read from.

## Signing in

A locked window shows the sign-in page alone. On a new server it asks for the first administrator. The first time a PC
connects, it shows the server's fingerprint to compare. The app locks itself after the minutes in Settings → Sign-Ins, over
whatever is open, and signs out as it closes.

## A screen

- Its state is in Presentation, a `ScreenState` with `ScreenCommand`s. Its page inherits `ScreenBase<XState>`, names its load in
  `LoadCommand`, and the areas it loads again for in `ReloadsOn`.
- A dialog is a state of its own, with `IsOpen` and a `CloseCommand`; its `LoadCommand` is null.
- A load that a newer pick makes useless goes through `LoadLatest`.

## Files and printing

`Files/` holds a workbook for each kind of export, and reads three of them back (ADR 0016). Payslips have a print layout of
their own (`PayslipDialog`), four to a Letter page, which prints or saves as PDF through the web view.

## View state

What the window looked like is kept per Windows user in `%LocalAppData%\ScheduleApp\Maui`: its size, and what each screen
showed. It holds no records.

## Checking it

Focus, typing, dialogs, printing and Syncfusion's scripts work only in the real window. Run the server on a scratch database and
another port, point the Debug app at it, and go through every screen the change reaches, once as someone who may only view.
