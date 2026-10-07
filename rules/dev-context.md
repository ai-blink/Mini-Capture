# Dev Context

## Resume Point

- Branch `main`, last commits: `d227b0f` (single-instance ACL for an elevated primary), `3ffc522` (exclusion list for region/full-screen), `64f809e` (hotkey popup only on change), `91eb589` (S1a viewer button), `2e31682` (window capture rendering), `8fbbebb` (UX rework design + mocks). Working tree clean except untracked tool folders. `C:\app` runs the latest build, started elevated through the shortcut. v0.2.0 is the last release; v0.2.1 is an unreleased candidate (layout fixes + everything since).
- Design to follow: `notes/brainstorm/20261007_ux_rework_design.md` (approved 2026-10-07; decisions D-021..D-023). HTML mocks: `notes/mocks/2026-10-07_ux-rework/ux-rework-mocks.html` (tabs: launcher, simple/advanced editor, palette/precision, region precision, image overlay, layers, order) and `quick-layouts.html` (five fan layouts).
- Slice order and Finish Lines: `rules/dev-roadmap.md`. Done: S1a. Queue: **S1c** launcher-window panel + `DisplayMode` (window/button/both) + fan keyboard navigation + mirrored flip arc -> S2 simple/advanced editor (labeled icons; adds resize, magnifier, guides, flips) -> S2b image overlay -> S3 pixel palette/precision -> S3b region precision (check DPI scale first) -> S1b alternative layouts -> S4 layers.
- GitHub: if `gh`/`git push` return 401, an invalid `GITHUB_TOKEN` env var is overriding the keyring login — run with it removed (`Remove-Item Env:GITHUB_TOKEN`).

## Immediate Next Step

- Start **S1c**: write its Finish Line / Acceptance / Scope Limit in `rules/dev-roadmap.md`, show target files + change + impact, get consent, then implement (build 0/0 -> tests -> deploy -> user check). Known S1c inputs: on a top-edge quick button WPF flips the popup below and the fan sits ~34 px lower (mirror the arc instead); keyboard Tab/arrow/Enter through the fan; `Strings.*` keys in 4 `.resx` + `Strings.Designer.cs`.
- User checks still pending (`NEEDS_USER_UI_CHECK`): S1a button look/hover/edge positions; window-capture rendering (`2e31682`). User-confirmed 2026-10-07: exclusion for region/full-screen with Everything, elevated launch, image double-click.

## Operating notes

- **Elevation (D-023)**: shortcuts run Mini Capture as administrator. A normal-rights shell cannot stop it (`Stop-Process` denied), cannot drive it through UIA, and cannot drop files onto it. Replace a running build with one elevated step: `Start-Process pwsh -Verb RunAs -File <deploy script>` (UAC click needed) that stops the process, copies `bin\Release\net8.0-windows\*` (+ `en`, `ja`, `zh-CN`) into `C:\app`, and starts the Start Menu shortcut. Planned image-overlay drops must offer paste and a file picker.
- **Exclusion list (D-022)**: window picking filters candidates; region/full-screen captures move excluded windows off-screen for the copy (`ExcludedWindowHider`). A hard kill mid-capture can leave a window at (-20000,-20000) until it is moved.
- **Settings save side effects**: any `MiniCaptureSettingsStore.Save(..., notify: true)` re-registers hotkeys (message only on a real hotkey change or failure).
- **Probe recipes** (scratchpad only, not in the repo): UIA invokes `CaptureButton` -> mode buttons (`ModeFullScreenButton`, `ModeDragButton`, `ModeViewerButton`); popups and tooltips are excluded from UIA top-level search, so use Win32 `EnumWindows` + `PrintWindow`; region drags need `SetProcessDPIAware` + `SetCursorPos` + `mouse_event`. Count a marker color in the saved PNG to prove what was or was not captured.
- Headless real-window harness for the viewer (repo copy `notes/dev-tools/layout-repro/`): a console project with `<AssemblyName>MiniCapture.Tests</AssemblyName>`, `new Application()` + `ThemeService.Apply`, `new ViewerWindow(null)`, inject an image via private `SetEditableImage`, drive private methods by reflection. `CaptureMouse()` sends a synthetic MouseMove at the real cursor, so brush strokes cannot be asserted exactly.
- Tests: `dotnet run --project tests/MiniCapture.Tests/MiniCapture.Tests.csproj -c Release` (`dotnet test` runs nothing); 69/69 pass. Build: `dotnet build src/MiniCapture/MiniCapture.csproj -c Release`.
- New UI text goes through `Strings.*` (4 `.resx` + `Strings.Designer.cs`); the language switch is restart-required.

## Constraints

- Preserve the C# WPF + Win32 direction; raster-only export (annotations composed at save/copy or when crop/cut/paste commits them).
- Drawing tools always draw on drag; object move belongs to the Select tool. Every state-changing edit calls `PushUndoSnapshot()` first.
- Scope (`CLAUDE.md`): approved expansions 2026-10-05 (fill/mask/date view) and 2026-10-07 (UX rework incl. layers, image overlay, precision tools). Still out: OCR, upload/cloud, scrolling capture, video/GIF, filters, a full paint editor, general file management.
- Coordinate-based desktop automation of other windows is unreliable here; hand real-app checks to the user. `doc/app-dev/05-run-report.md` is the detailed verification baseline.
- Never discard or overwrite the user's `%LOCALAPPDATA%\MiniCapture\settings.json`; probes that edit it must back it up and remove only their own entry.

## Blockers

- None.
