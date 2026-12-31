# WinDynamicDesktop with a WinUI 3 interface

A fork of [WinDynamicDesktop](https://github.com/t1m0thyj/WinDynamicDesktop) by Timothy Johnson with the interface
rebuilt in WinUI 3. Licensed under the MPL 2.0, like the original.

## How it fits together

| Folder | Contents |
|---|---|
| `../src` | Upstream's code. **Never edited here**, so upstream changes merge cleanly. |
| `Hosting` | Runs WinUI and the core on one thread; base window, tray menu, translations in XAML |
| `Dialogs` | WinUI versions of upstream's dialogs, with the same class names and members |
| `Controls` | Theme preview and theme list items |

The project compiles `../src` directly and leaves out only the files listed under "Replaced by WinUI" in
`WinDynamicDesktop.WinUI.csproj`. The core keeps calling `new ThemeDialog()` or `MessageDialog.ShowWarning()` and gets
the WinUI version.

- **Message loop:** the core depends on the WinForms message loop, so `App.OnLaunched` starts it on the WinUI thread.
- **Menus:** upstream's `ToolStripMenuItem`s still hold the text, state and click handlers, but are never shown.
  `MenuBuilder` creates WinUI menus from them each time one opens.
- **Blocking dialogs:** the core expects dialogs that return a result. `FluentWindow.ShowDialog` does that with a nested
  message loop. Don't call it directly from a XAML event handler; use `await Task.Yield()` or `RequestClose()` first.

## Building

Needs the .NET 10 SDK, but not Visual Studio. The PC it runs on needs the .NET 10 Desktop Runtime and Windows App
Runtime 2.

    dotnet build winui/WinDynamicDesktop.WinUI.csproj -c Release

Don't redirect the output with `-o`: the compiled XAML files don't get copied, and the app fails to open its windows.

Release builds can't run at the same time as another copy of WinDynamicDesktop. Debug builds can.

The schedule uses Windows location by default. Searching for a city is hidden unless there's a free
[LocationIQ](https://locationiq.com) key in `.env` as `LOCATIONIQ_API_KEY=...` when building, since upstream's key isn't
public.

On its first run, the app copies themes, scripts and settings from the Microsoft Store version if that's installed. To
import again, delete `settings.json` from the folder below. Set `WDD_IMPORT_DIR` to import from another folder.

Settings and themes are in `%LOCALAPPDATA%\WinDynamicDesktop.WinUI`. To use another folder, put its path in
`WinDynamicDesktop.pth` next to the exe, or in the `WDD_DATA_DIR` environment variable.

## Updating from upstream

Ask Claude Code to port the latest upstream release, or run `/port-upstream`. The app's own update check compares the
upstream version it was built from with upstream's latest release, and points to this instead of a download.

## If the core moves to Rust later

The core's boundary is what `winui/` uses from it: `ThemeManager`, `ThemeLoader`, `ThemeShuffler`, `SolarScheduler`,
`SunriseSunsetService`, `EventScheduler`, `JsonConfig` and `Localization`. The solar calculations, theme loading and
settings don't involve any UI and could become a Rust library called from C# one at a time, with the WinUI code staying
in place. Each part that moves has to be ported by hand on every upstream change from then on, so start with those that
rarely change; `SolarScheduler` and `ThemeManager` had no changes by people between 5.6.0 and December 2026.
