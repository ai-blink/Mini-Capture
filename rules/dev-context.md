# Dev Context

## Resume Point

- Branch `main`, last commits: S1c-2 commit, `abd0f62` (S1c-1), `d227b0f` (single-instance ACL for an elevated primary), `3ffc522` (exclusion list for region/full-screen), `64f809e` (hotkey popup only on change), `91eb589` (S1a viewer button), `2e31682` (window capture rendering), `8fbbebb` (UX rework design + mocks). Working tree clean except untracked tool folders. `C:\app` runs the latest build, started elevated through the shortcut. v0.2.0 is the last release; v0.2.1 is an unreleased candidate (layout fixes + everything since).
- Design to follow: `notes/brainstorm/20261007_ux_rework_design.md` (approved 2026-10-07; decisions D-021..D-023). HTML mocks: `notes/mocks/2026-10-07_ux-rework/ux-rework-mocks.html` (tabs: launcher, simple/advanced editor, palette/precision, region precision, image overlay, layers, order) and `quick-layouts.html` (five fan layouts).
- Slice order and Finish Lines: `rules/dev-roadmap.md`. Done: S1a, S1c, S2a, S2b, S2c, S3, S3b (+ crop handles). Queue: region-set UI redesign -> S1b alternative layouts -> S4 layers.
- GitHub: if `gh`/`git push` return 401, an invalid `GITHUB_TOKEN` env var is overriding the keyring login — run with it removed (`Remove-Item Env:GITHUB_TOKEN`).

## Immediate Next Step

- Done and committed: S1a-S1c, S2a, S2b, S2c, S3, S3b, crop handles, region-set entry, save-button responsiveness, default extensions + SVG. Region-set UI redesign, launcher/timer/countdown/result-popup restyle and window drag are done and committed (user checks pending: bottom-centre panel + theme colours, launcher tiles, custom timer, countdown cancel, result card, empty-area window drag). Scrolling capture A (auto-scroll stitching) is built and deployed (user check pending). The user asked (2026-10-10) to continue through the whole queue without waiting for review, committing + updating docs + writing a handoff prompt after every step. Scrolling capture B (browser full page) is built and deployed too. S1b quick icon layouts are built and deployed too (setting QuickLayout). S4 layers are built and deployed (layers survive only until a canvas-changing edit merges them). The queue the user asked for is finished; remaining: user UI checks, then S1b alternative fan layouts, S4 layers, psd/ai decoders (Magick.NET, pending decision), named saved regions (pending).
- 2026-10-11 user reports: quick button did nothing (hidden modal browser picker -> fixed `307179e`); scroll capture A stopped at the first step -> fixed over D-032..D-036 (window render + edge columns, retry on a failed match, wheel messages so the pointer need not stay over the window, async render without source mixing, fixed side strips left out of the hashes); **user-confirmed working on a real browser window on 2026-10-11** (the decisive cause was the browser's fixed side strip, D-036). Known limit: an inner scroll container (a modal whose list scrolls over a fixed page) is not handled; keep the target window uncovered while capturing. Browser capture B is judged too complex by the user. Unclear user notes: 'overlay button no reaction' (viewer add-image button not reproduced), 'box height larger' (sent by mistake).
- Tests (2026-10-11): `tests/MiniCapture.Tests` is split by area (`WindowCaptureTests`, `FileBrowserTests`, `FillAndMaskTests`, `ViewerInteractionTests`, `LineTests`, `PlatformTests`, `ScrollAndBrowserTests`; shared helpers in `TestSupport`, the fake scroll source in `FakeScrollSource`). To add a test: write an `internal static void Area_Behaviour()` method in the matching class and list it in the `tests` array in `Program.cs`; the runner fails with the method name if a test method is not listed.
- User checks still pending (`NEEDS_USER_UI_CHECK`): window-capture rendering (`2e31682`). User-confirmed 2026-10-07: exclusion for region/full-screen with Everything, elevated launch, image double-click.

## Operating notes

- **Elevation (D-023)**: shortcuts run Mini Capture as administrator. A normal-rights shell cannot stop it (`Stop-Process` denied), cannot drive it through UIA, and cannot drop files onto it. Replace a running build with one elevated step: `Start-Process pwsh -Verb RunAs -File <deploy script>` (UAC click needed) that stops the process, copies `bin\Release\net8.0-windows\*` (+ `en`, `ja`, `zh-CN`) into `C:\app`, and starts the Start Menu shortcut. Planned image-overlay drops must offer paste and a file picker.
- **Exclusion list (D-022)**: window picking filters candidates; region/full-screen captures move excluded windows off-screen for the copy (`ExcludedWindowHider`). A hard kill mid-capture can leave a window at (-20000,-20000) until it is moved.
- **Settings save side effects**: any `MiniCaptureSettingsStore.Save(..., notify: true)` re-registers hotkeys (message only on a real hotkey change or failure).
- **Probe recipes** (scratchpad only, not in the repo): UIA invokes `CaptureButton` -> mode buttons (`ModeFullScreenButton`, `ModeDragButton`, `ModeViewerButton`); popups and tooltips are excluded from UIA top-level search, so use Win32 `EnumWindows` + `PrintWindow`; region drags need `SetProcessDPIAware` + `SetCursorPos` + `mouse_event`. Count a marker color in the saved PNG to prove what was or was not captured.
- Headless real-window harness for the viewer (repo copy `notes/dev-tools/layout-repro/`): a console project with `<AssemblyName>MiniCapture.Tests</AssemblyName>`, `new Application()` + `ThemeService.Apply`, `new ViewerWindow(null)`, inject an image via private `SetEditableImage`, drive private methods by reflection. `CaptureMouse()` sends a synthetic MouseMove at the real cursor, so brush strokes cannot be asserted exactly.
- Tests: `dotnet run --project tests/MiniCapture.Tests/MiniCapture.Tests.csproj -c Release` (`dotnet test` runs nothing); 79/79 pass. Build: `dotnet build src/MiniCapture/MiniCapture.csproj -c Release`.
- New UI text goes through `Strings.*` (4 `.resx` + `Strings.Designer.cs`); the language switch is restart-required.

## Constraints

- Preserve the C# WPF + Win32 direction; raster-only export (annotations composed at save/copy or when crop/cut/paste commits them).
- Drawing tools always draw on drag; object move belongs to the Select tool. Every state-changing edit calls `PushUndoSnapshot()` first.
- Scope (`CLAUDE.md`): approved expansions 2026-10-05 (fill/mask/date view) and 2026-10-07 (UX rework incl. layers, image overlay, precision tools). Still out: OCR, upload/cloud, scrolling capture, video/GIF, filters, a full paint editor, general file management.
- Coordinate-based desktop automation of other windows is unreliable here; hand real-app checks to the user. `doc/app-dev/05-run-report.md` is the detailed verification baseline.
- Never discard or overwrite the user's `%LOCALAPPDATA%\MiniCapture\settings.json`; probes that edit it must back it up and remove only their own entry.

## Blockers

- None.
