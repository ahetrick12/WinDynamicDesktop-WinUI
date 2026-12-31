---
name: port-upstream
description: Bring new commits or releases from upstream WinDynamicDesktop (t1m0thyj/WinDynamicDesktop) into this WinUI 3 fork. Use when asked to update, sync, merge or port from upstream, or to check whether upstream has anything new.
---

# Port upstream changes

Read `winui/README.md` first if you don't know how this fork is put together. In short: `src/` is upstream's code,
unchanged. `winui/` compiles it and replaces only the UI files that its project file lists with `<Compile Remove>`.
Most upstream changes therefore need a merge and nothing else. The work is in the replaced files, where a merge
succeeds but **has no effect on the app**.

## 1. See what's new

```powershell
powershell -ExecutionPolicy Bypass -File .claude/skills/port-upstream/check-upstream.ps1
```

Add `-Target v5.8.0` to look at one release. If the user only asked what's new, summarize the report and stop.
Otherwise default to the newest release tag, and to `upstream/main` if they want unreleased fixes too.

The report must end with no differences in `src/`. If there are any, find out why before merging.

## 2. Merge

Start from a clean working tree on `winui`, on a new branch such as `port/v5.8.0`:

```powershell
git merge --no-ff <target>
```

`src/` should never conflict. If it does, someone edited it here: take upstream's version and move the local change
into `winui/`.

The root `README.md` starts with a note about this fork. If it conflicts, keep the note and take upstream's text below it.

## 3. Port

For each file under **PORT BY HAND**, read `git diff <base> <target> -- <file>` and the commit message, then make the
same change in behavior in its counterpart:

| Upstream | Here |
|---|---|
| `Program.cs` | `winui/Program.cs` |
| `UpdateChecker.cs` | `winui/UpdateChecker.cs` (points to this skill instead of a download) |
| `MessageDialog.cs` | `winui/Dialogs/MessageDialog.cs` |
| `*Dialog.cs`, `*Dialog.Designer.cs` | Same name in `winui/Dialogs/` |
| `Skia/ThemePreviewerViewModel.cs` | `winui/Controls/PreviewImages.cs` (which images), `ThemePreview.xaml.cs` (slideshow) |
| `Skia/ThemePreviewer.cs`, `ThemePreviewRenderer.cs`, `ImageCache.cs` | `winui/Controls/ThemePreview.xaml(.cs)` |

Port what the change does, not its code. Many upstream UI fixes are about WinForms or Skia (DPI, control layout, dark
mode, disposal) and don't apply. Check that the problem can't happen here, then record it as not applicable.

For files under **REVIEW**:
- A new dialog or control needs a WinUI version and a `<Compile Remove>` line for each upstream file.
- `ThemeDialogUtils`: `DeleteTheme` and the `ListView` methods are compiled but not used; `ThemeDialog.xaml.cs` has its
  own. Port changes to those too.
- `ThemeThumbLoader`: `CacheThumbnails` and `GetThumbnailSize` have counterparts in `winui/Controls/ThemeItem.cs`.
- `TrayMenu`: new items appear by themselves, because the WinUI menu is built from these.

Update package versions as listed under **PACKAGES**. Leave `Microsoft.WindowsAppSDK` alone unless asked.

Rules for code in `winui/`:
- Never edit `src/`.
- Reuse upstream's exact English strings with `_()` or `{h:Tr Text='...'}`, so that its translations apply.
- Anything that can show a `MessageDialog` or call `ShowDialog` must first leave the XAML event handler, with
  `await Task.Yield()` or `RequestClose()`. Otherwise the dialog may not respond.
- Keep the control names that upstream uses (`okButton`, `radioButton3`, ...). Its system tests look for them.

## 4. Verify

The .NET SDK may only be in the user profile. If `dotnet` has no SDK, use
`$env:LOCALAPPDATA\Microsoft\dotnet\dotnet.exe` and set `DOTNET_ROOT` to that folder.

```powershell
dotnet build winui/WinDynamicDesktop.WinUI.csproj -c Debug
dotnet build winui/WinDynamicDesktop.WinUI.csproj -c Release
dotnet test test/WinDynamicDesktop.Tests.csproj --filter "type!=system"
```

Fix new warnings. Compile errors about missing members usually mean that the core now expects something new from a
replaced class; add it there.

Then run the Debug build and try every window that changed. Debug builds can run next to an installed copy. Set
`WDD_DATA_DIR` to an empty folder so the user's settings aren't touched. **Applying a theme changes the user's real
wallpaper, so ask before testing that.** Don't run the system tests locally for the same reason.

Run `check-upstream.ps1` again. `src/` must not differ from upstream.

## 5. Report

List what was merged automatically, what was ported and where, what was skipped as not applicable and why, and what
you couldn't test. Leave merging into `winui` and pushing to the user unless they asked for it.
