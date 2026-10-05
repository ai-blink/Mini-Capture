# Dev Context

## Resume Point

- Branch: `main`; v0.2.0 pushed with GitHub release. Post-release layout fixes (mode-button labels, settings wrapping/combos) are committed and running in `C:\app`, unreleased (v0.2.1 candidate).
- GitHub: if `gh`/`git push` return 401, the cause is the invalid `GITHUB_TOKEN` env var overriding the keyring login — run with it removed (`Remove-Item Env:GITHUB_TOKEN`).
- P0-P4 and V1 viewer/browser/editor reinforcement are code-complete; interactive-desktop validation and the `ViewerWindow` split's manual GUI regression pass remain outstanding (see `rules/dev-progress.md` Next Actions).
- 2026-09-27 viewer editing UX: phase 1 (`00f3383`, D-017/D-018) user-checked in the running app; movement stays in `객체 선택`(V) by user decision. Phase 2 (D-019): `EditHistory<T>` + `EditSnapshot(image, cloned annotations)` — one undo step per gesture for add/move/resize/delete/mosaic property/text, typing and slider drags coalesced; rotate/crop/cut/paste undo in one step and restore editable annotations. Build 0/0, 33/33 tests, user-approved.
- 2026-10-05 polyline tool (`L`) done in 4 committed slices (`a60a955`→`209728d`, design `notes/brainstorm/20261005_line_tool_design.md`): closed/filled shapes, segment control points (3-7, arrow keys, straight/smooth/symmetric via `LineCurveMath`), toggleable point add/delete, connector anchors to rect/ellipse/text (`LineConnectors`, per-vertex `LineAnchor` + stable `EditableAnnotation.Id`). Deployed to `C:\app`. 2026-10-05 `a0c665d`: Select tool keeps the context-toolbar slot reserved and drags need 4px of window-space movement (fixes objects drifting on select/deselect; user-confirmed). Other slice interactions are still `NEEDS_USER_UI_CHECK`. Verify hunk-staged commits by building the committed tree in a clean worktree. Commit hygiene: `tests/MiniCapture.Tests/Program.cs` still carries an earlier uncommitted `IsIgnoredProcessName` hunk plus other uncommitted files (`MainWindow`, `SettingsWindow`, `WindowPickerService`, …) that were deployed in the same build but are not part of these commits.
- i18n: `.resx` infra + `SettingsWindow` localized with restart-to-apply (`--restart-wait <pid>` race fix). 2026-09-28 slice 2: `MainWindow`, tray, capture-mode texts, capture overlays (+52 keys, reflection-verified). 2026-09-28 slices 3-4: hotkey dialog, capture errors, folder tree, `ViewerWindow` (+233 keys). New UI text must go through `Strings.*` (add to all 4 `.resx` + `Strings.Designer.cs`).

## Immediate Next Step

- Editor/viewer expansion design approved 2026-10-05 (`notes/brainstorm/20261005_editor_viewer_expansion_design.md`, mocks in `notes/mocks/2026-10-05_calendar-view/`). Implement in order, each slice = build 0/0 → tests → `C:\app` deploy → user check: **S1** tree cleanup (Quick Access MiniCapture = childless shortcut, one real hierarchy under Pictures, auto-expand only current path ancestors) → **S2** `파일|날짜` date view (verify WPF `Calendar` day-count feasibility with the headless harness first) → **S3** shape fill color + seed fill → **S4** mask mode + 5 mask actions. Open items to verify are listed in design §11.
- **S1 status (2026-10-05, `cda005f`)**: code done + deployed to `C:\app` (build 0/0, 53/53 tests, committed tree verified in a clean worktree 51/51). Quick Access entries are childless shortcuts (`FolderTreeNode.IsShortcut`), the real hierarchy exists once under Pictures, `FolderTreeNode.SelectPath` opens only ancestors and closes nodes it opened earlier. `NEEDS_USER_UI_CHECK` — then start S2 (prototype WPF `Calendar` day-count first).
- Headless real-window harness (verified this session, repo copy `notes/dev-tools/layout-repro/`): a console project with `<AssemblyName>MiniCapture.Tests</AssemblyName>` (reaches internals), `new Application()` + `ThemeService.Apply`, `new ViewerWindow(null)`, inject an image via private `SetEditableImage`, drive private methods by reflection, measure `ContextToolbar`/`ImageScrollViewer`/`_zoom`/overlay origin. Use it for layout and interaction regressions instead of coordinate automation.
- User UI checks: continue from item 6 of the ordered list in `rules/dev-progress.md` Next Actions (1-5 passed 2026-09-28).
- Screen verification recipe (works here): single-instance mutex is global, so verify on the deployed `C:\app` build (publish → stop → copy → start); open settings with `MiniCapture.exe --settings`, find windows with Win32 `EnumWindows` by title (UIA top-level search misses owned windows), select sections via UIA `SelectionItemPattern`, capture with `PrintWindow`. Tests run with `dotnet run --project tests/MiniCapture.Tests/...` (`dotnet test` runs nothing).

## Constraints

- Preserve the C# WPF plus Win32 direction and raster-only export (annotations incl. mosaic are composed only at save/copy or when crop/cut/paste commits them).
- Drawing tools always draw on drag; object move belongs to the Select tool (user decision 2026-09-27).
- Every state-changing edit calls `PushUndoSnapshot()` before mutating (or records a drag-start snapshot); new edit actions must follow this.
- Selection paste uses the selected area's top-left as its target; without a selection it is centered on the canvas.
- Do not expand into OCR, cloud sharing, or scrolling/video capture. Approved 2026-10-05 (S1 tree cleanup → S2 date view → S3 fill → S4 mask mode, design `notes/brainstorm/20261005_editor_viewer_expansion_design.md`): seed/shape fill, mask editing incl. mask PNG, MiniCapture-only date view. Still out: layers, filters, full paint editor, general file management.
- i18n: one independent `.resx` setup per project; language switch is restart-required.
- Coordinate-based desktop automation is unreliable here (other windows cover the viewer and input leaks to them); hand real-app checks to the user.
- Treat `doc/app-dev/05-run-report.md` as the detailed verification baseline.

## Blockers

- None.
