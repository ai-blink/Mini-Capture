# Dev Decisions

## Vision

- D-001: Mini Capture is a lightweight capture-first Windows app, not a PicPick/ShareX clone.
- D-002: The app should optimize for fast capture, automatic PNG save, and quick review.

## UX

- D-003: The persistent entrypoint is a transparent always-on-top capture button.
- D-004: The file browser follows Windows Explorer conventions: tree, address/search, details and icon views.
- D-005: Image icon views support small, medium, and large thumbnail sizes.
- D-013: The partial mosaic tool offers exactly two types — sharp block averaging (existing) and Gaussian blur — chosen by the user over a wider 3-type option (adding circular blocks); block size is user-adjustable via a slider (6-64px) instead of a fixed constant. (Tool entry and apply model superseded by D-017; the two types and slider range remain.)
- D-017 (revised 2026-09-27 by the capture-editor comparison): Mosaic is drawn with the mosaic tool `▦`(B) — a drag creates a non-destructive `ViewerAnnotationKind.Mosaic` object (all four capture editors surveyed — Greenshot, ShareX, Flameshot, ksnip — keep pixelate/blur as a retained editable object drawn directly by its tool; the interim pixel-selection "apply mosaic" flow was removed). The object can be re-selected after deselect, moved, resized, re-typed/re-sized, or deleted, following the user's expectation that an applied effect stays editable; it is composed into the bitmap only at save/copy (or when crop/cut/paste commits annotations). The patch is computed from the base image, so shapes beneath it are not pixelated. Block size means image pixels, no longer divided by the zoom factor. Its create/move/resize/property changes are in the undo stack (D-019).
- D-018: Markup interaction follows the modal capture-editor convention (Greenshot/Flameshot/ksnip majority over ShareX hit-test-first): drawing tools always draw on drag; a click (<4 display px) in a drawing tool selects the pressed object instead of creating one; body-drag move is the `객체 선택`(V) tool's job; newly drawn objects stay selected without a tool switch (no forced switch, per ksnip #671); 8 resize handles; text re-edit is double-click in Select; Esc steps crop→drawing→selection→Select tool; single-key tool shortcuts V/M/R/E/A/T/P/B/H (no `Ctrl+D`, whose meaning conflicts across products). Toolbar icon buttons show a text label taken from `AutomationProperties.Name`. The user checked phase 1 in the running app and chose (2026-09-27) to keep Select-tool movement rather than hit-test-first.
- D-019: Edit undo/redo stores one `EditSnapshot(image, cloned annotation list)` per gesture — the state just before the action (Greenshot/ShareX/Flameshot/kImageAnnotator all snapshot annotations too). The frozen image is shared by reference; annotations are cloned without their on-screen element and re-cloned on restore. Continuous input (text typing, mosaic-size slider, typing right after creating a text box) coalesces into one step; selecting another object breaks the coalescing. Bitmap operations that commit annotations (rotate/crop/cut/paste) push a single snapshot, so one undo restores both the image and the editable annotations. Capacity stays 20.
- D-020: Light/dark theme is a user setting (`MiniCaptureSettings.Theme`: Light default / Dark / System = Windows `AppsUseLightTheme`), applied once at startup by merging `Themes/Light.xaml` or `Themes/Dark.xaml` into `App.Resources` — restart-to-apply like language, so windows keep `StaticResource`. Both files must define the same keys (test-enforced). Themed: SettingsWindow, HotkeyDetectDialog, ViewerWindow (existing `Viewer*`/`Settings*Brush` names kept, values moved out of the windows); dark mode also sets the DWM immersive-dark title bar. Not themed: floating capture button, capture overlays, the dark image canvas/dot pattern, the dark status badge, annotation color swatches. Toolbar buttons now use an own template because the Aero default painted a light-gray disabled background.
- D-015: `창 제외`에서 실행 중인 대상을 선택하면 제한 권한 조회로 확인 가능한 실행 파일 경로와 프로세스명을 함께 저장하고 파일 경로 기준을 기본값으로 사용한다. 이름 전용 항목은 나중에 경로가 확인될 때만 파일 경로 기본값으로 승격한다. 경로를 이미 가진 항목의 파일 경로·프로세스명 적용 기준은 라디오 버튼으로만 전환하며, 전환 중 다른 값을 삭제하거나 자동으로 재선택하지 않는다.

- D-021: UX rework (design `notes/brainstorm/20261007_ux_rework_design.md`, approved 2026-10-07): the fan quick icons stay (a fifth accent-green `뷰어` button continues the arc); the launcher window is an optional mode (`DisplayMode` window/button/both, S1c); the editor splits into simple (selection, copy/cut/paste, crop with four sides, resize, magnifier, guides, flips, labeled icons) and advanced; images are overlaid as non-destructive objects with separate move/size and rotate modes plus numeric/keyboard fine control (S2b, file drop limited by D-023); pixel palette and precision panel (S3); region-capture precision with arrow keys and X/Y/W/H (S3b); layers are in scope but built last (S4). Alternative fan layouts (separate viewer button, horizontal bar) are a later setting (S1b); diamond and double-arc layouts are out.
- D-022: The window exclusion list covers window picking (candidate filter, covered-target render) and, since 2026-10-07, region and full-screen captures: the excluded apps' visible windows are moved to (-20000,-20000) only for the screen copy and restored right after (with a `ProcessExit` safety net). A move was chosen over hide/minimize (keeps app state and taskbar) and over masking/recompositing (the user preferred the clean image; accepts a brief flicker).
- D-024: Region capture precision (S3b) is opt-in: the adjust stage after the drag is a setting (`RegionAdjustAfterSelect`, default off, so release-to-capture is unchanged) and Shift on release enables it once. Everything the keyboard does has an on-screen button (no Shift/Alt required) for on-screen-keyboard users. The frozen snapshot stays the capture source; on-screen keyboards (visible topmost no-activate windows of other processes whose process/title/class mentions osk/keyboard/키보드/tabtip) are clipped out of the overlay so they stay live and clickable (transparent pixels of the layered overlay pass mouse input through). Found the hard way: this PC uses `FlowType.OSK`, not Windows `osk.exe`, so class-name matching alone never worked.

## Architecture

- D-014: `ViewerWindow.xaml.cs` is split into 14 `partial class` files (1 anchor + 13 responsibility-scoped siblings, including the seam-A Annotations split) by responsibility (13-file granularity chosen over 6 coarse or 20+ fine, since editing-family responsibilities alone total ~1900 lines and would defeat a coarse split); all fields/consts/nested-types/enums stay in the anchor file (shared-state ownership is not reassigned by this refactor); the Annotations region uses "seam A" (create+render vs. mouse-interaction+commit as two files) since 505 lines was still too large as one file. `internal static` test-exposed helpers (`SortFiles`, `CompareFiles`, `IsSameFolderSelection`, `RequiresDetailsView`, `CalculateCropRectangle`, `DecodeImageFile`, `ApplyGaussianBlurRegion`, `BuildGaussianKernel`) keep their exact accessibility so `tests/MiniCapture.Tests` needs no changes.
- D-006: First implementation target is C# WPF plus Win32 P/Invoke and Windows.Graphics.Capture.
- D-007: Capture, save, file index, thumbnail, viewer, and explorer responsibilities remain separate.
- D-010: P1/P2 capture uses GDI `CopyFromScreen` with DWM visible bounds for window capture; Windows.Graphics.Capture is deferred to hardening/fallback work.
- D-011: `SetWindowDisplayAffinity(WDA_EXCLUDEFROMCAPTURE)` is applied best-effort to floating and overlay windows where Windows supports it.
- D-016: Multilingual UI (matching the README's EN/KO/ZH/JA promise) uses standard WPF `.resx` resources (`MiniCapture.Resources.Strings`, one independent setup per project — not shared with the sibling `pinte` app), with a hand-written `Strings.Designer.cs` since `dotnet build` alone (no Visual Studio) never runs the single-file generator that would normally produce it. Language switch takes effect after a restart (`CurrentUICulture` applied once at startup) rather than live XAML rebinding, and a self-restart must pass the exiting PID (`--restart-wait <pid>`) so the new process waits for the old single-instance mutex to release instead of racing it.
- D-023: Mini Capture is launched elevated through its shortcuts (run-as-admin flag in `MiniCapture.lnk`, Start Menu and `C:\app`) because UIPI blocks a normal-rights process from moving an elevated app's window. To keep file-association launches working, `SingleInstanceCoordinator` creates the named pipe (`NamedPipeServerStreamAcl`) and mutex (`MutexAcl`) with an explicit current-user ACE (the elevated token's default DACL would exclude the user's normal token) and treats `UnauthorizedAccessException` on the mutex as "a primary exists". Consequence: an elevated app receives no Explorer drag-and-drop (UIPI); use paste and file pickers where drops are planned.

## Scope

- D-008: OCR, upload/cloud sharing, scrolling capture, video/GIF capture, heavy editing, and general-purpose file management are out of V1. Later approved expansions (2026-10-05 fill/mask/date view; 2026-10-07 UX rework incl. layers, image overlay, precision tools — D-021) widen "heavy editing"; filters, a full brush/paint editor and file management stay out.

## Validation

- D-009: Manual Windows validation is required for overlay/capture behavior; unit tests should cover deterministic path/index/tree behavior.
- D-012: P0-P2 completion evidence is `dotnet build` plus UI Automation smoke checks for full, timer, window capture, result actions, and Esc cancel.

## D-025 (2026-10-10) Region adjust panel: fixed bottom corner + hold-repeat buttons
- The adjust panel never follows the selection (jumping positions, corner and "near the selection" placements were each rejected): it is fixed at the bottom centre, may overlap the selection, is draggable via the grip, ↺ resets. It uses the app theme colours. The lens lives inside the panel (always visible). All fine-adjust buttons use `HoldRepeatButton` (press = 1 step, 400 ms delay, 60 ms repeat, 30 ms after 1 s when the step is 1px).

## D-026 (2026-10-10) Launcher/popup restyle, custom timer, window drag, scrolling capture scope
- Launcher, timer, countdown and capture-result popups use the app theme keys with magnifier-style cards (radius 14, 34-40 px buttons, accent only on the primary action). Countdown is cancellable (Esc/Cancel); the timer accepts any 1-60 s; the result card auto-closes after 12 s without hover pause.
- Empty areas of normal windows move the window (`WindowDrag`); the floating button window and full-screen overlays are excluded, the viewer image stage opts out; popups move via offsets.
- Scope expansion approved by the user on 2026-10-10: scrolling capture, both A (auto-scroll stitching) and B (browser DevTools full page). OCR, upload/cloud and recording remain out of scope.

## D-027 (2026-10-10) Scrolling capture A details
- Esc and the card "중단" discard the capture; only "지금까지 저장" saves a partial result (the mock note said otherwise, two identical buttons made no sense). The preview is the latest frame, not a piece strip.
- The wheel is sent with `mouse_event` at the target centre; the pointer position is restored afterwards. Frames are screen copies, so the target must stay uncovered (the control card is capture-excluded).
- Workflow rule from the user: after every step update docs, commit and give a handoff prompt; continue without waiting for review.

## D-028 (2026-10-10) Scrolling capture B details
- Browser capture needs a debug port; recent Chrome/Edge refuse the default profile, so the helper opens a separate profile (no logins) - Chrome on 9222, Edge on 9223. The app runs elevated (D-023), so a browser started from it is elevated too (accepted).
- Failures (no image, protocol error, timeout 60 s) surface through the normal capture-failed status; the result card note says "browser full page" or the max-height trim.

## D-029 (2026-10-10) S1b quick layouts
- `QuickLayout` is a capture-settings combo (Fan / FanSeparateViewer / Bar), applied live. The default fan is untouched; the separate viewer button sits at the bottom-right of the 96 px quick window; the bar holds 8 buttons (timer, region, window, full, scroll, browser, region-set, viewer) and is also the only quick layout that exposes scroll capture (the launcher tile always does).

## D-030 (2026-10-10) S4 layers - v1 scope
- Layers hold pictures only (from the image overlay); pen/arrow/text/mosaic stay in the fixed annotation layer and raster tools (fill, pixel pen, mask) paint the background. Annotation-layer "hidden" also drops the annotations from saved/copied images.
- Layers are not kept through canvas-changing edits (crop, rotate, flip, resize, cut, paste): those flatten the layers into the background first, as the annotations already were. Per-layer transform and a layer-preserving file format stay out of scope (design 2026-10-07).

## D-031 (2026-10-11) Review fixes
- The debug-port browser is started non-elevated (`runas /trustlevel:0x20000`, plain start as fallback) because the DevTools port has no authentication. Scroll capture only sends wheel events while the pointer is over the target window, so users can reach the control card without their click landing on the page; a stalled pointer just pauses the capture.
- Hidden annotations/layers are dropped (not merged) when a canvas-changing edit flattens the stack; the status line says so and undo restores them. Hidden layers cannot be merged down.

## D-032 (2026-10-11) Scroll capture A: window render + edge columns
- Frames come from `NativeWindowApi.TryRenderWindow` (PrintWindow of the target only) when it works, fixed on the first frame, with the old screen copy as fallback: windows stacked over the target and dimming overlays (DimScreen) made every row differ and ended the capture at the first step (`MatchLost`, result = first frame).
- Row hashes also skip the left edge (8 px at 96 dpi, scaled): a dark Chrome frame shaded one level per row broke exact matching on the left, like the scrollbar column on the right. Reproduced and verified with a real Chrome window (temp profile, 300-line page: 70 pieces, ReachedEnd, seams checked). Browser capture picker is `Topmost` (it hid behind other windows and left the modal blocking the quick button).

## D-033 (2026-10-11) Scroll capture A: retry a failed match instead of stopping
- A failed row match (`FindShift` = -1) no longer ends the capture at once: the runner captures again at the same position (the page already moved, so it does not scroll further), up to 2 retries, then stops with MatchLost and keeps what it has. A successful step resets the counter.
- Basis: reading ShareX (`ScrollingCaptureManager.cs`, falls back to the best earlier match and marks the result partial) and ScrollSnap (`StitchingManager.swift`, drops the frame and keeps the reference) - both tolerate a bad frame, we stopped. Their matching is not a reason to switch: ShareX compares rows exactly (tolerance 0) and ScrollSnap leans on Apple Vision.
- Not done (follow-ups): search only near the expected shift from the notch count, require N consecutive matching rows, optional scroll-to-top before the first frame.
