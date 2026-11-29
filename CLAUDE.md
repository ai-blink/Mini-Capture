# Mini Capture Project Instructions

## Canonical Entrypoint

This file is the single canonical project instruction entrypoint. Do not create a competing authoritative `AGENTS.md`. If a compatibility shim is ever needed, it should point back to this file.

## Product Target

Build a lightweight Windows capture app that keeps a transparent always-on-top capture button available, supports four capture modes, saves PNG files automatically, and provides a fast viewer with a Windows Explorer-style mini file browser.

## Current Approved Design

- Product/UX design: `notes/brainstorm/20260702_mini_capture_design.md`
- Interactive planning mockup: `notes/brainstorm/mini-capture-interactive.html`
- Approved design commit: `03d01aa`
- Editor/viewer expansion design (approved 2026-10-05): `notes/brainstorm/20261005_editor_viewer_expansion_design.md`

## Completion Discipline

For non-trivial work:

- Define `Finish Line`, `Acceptance Checks`, `Scope Limit`, `Review Budget`, and `Stop Rule` before implementation.
- Fix only `BLOCKER` issues that prevent the finish line; record `FOLLOW_UP` and `IGNORE_FOR_V1` separately.
- Use at most two fix/review loops unless the user explicitly approves more.
- Stop after acceptance checks pass and update the roadmap/run report instead of continuing adjacent hardening.
- Keep implementation slices small and recoverable. Prefer git history and repeated validation over broad safety layers.

## Recurrence Prevention (learned from the 2026-10-11 scroll-capture work)

Scroll capture took six fix rounds because the real cause (a browser's fixed side strip) was found last. These rules exist so that does not repeat:

- **Reproduce the user's own case before calling anything fixed.** When the user says "doesn't work", first read what the app actually produced (saved captures under `~\Pictures\MiniCapture`, result-card text, logs) and look at the real target app. A clean stand-in page is not that case. The strip showed in the user's saved screenshots from the start.
- **"Verified" must name the environment.** State what was checked (app, DPI, elevated or not, pointer position) and mark everything else `NEEDS_USER_UI_CHECK`. Do not write "verified" for a different environment than the user's.
- **A test harness is code that can be wrong.** Make it match real conditions (DPI-aware, target window kept topmost and uncovered, pointer parked elsewhere, same render path). When a result looks like an app bug, rule out a harness artifact first (a DPI-unaware harness once looked like an end-of-page bug).
- **Never stop processes by name.** Stop only PIDs the harness started itself; start browsers with an isolated profile (`-no-remote -profile <temp>` / `--user-data-dir`). A name-based kill closed the user's running Notepad.
- **Do not state another project's behaviour from model memory.** Clone it and read the code (the LLM answers about ShareX contradicted each other and one was wrong: it compares rows exactly).
- **Native/threading changes get an independent review before "done"** (`/codex-review`): a synchronous `PrintWindow` on the UI thread and a mixed frame source were both introduced by our own change.
- **Confirm the deployed state yourself**, not from a task notification: compare `C:\app\MiniCapture\MiniCapture.dll` write time with the build and check the new process start time. Notifications can belong to an earlier task.
- **Shell hygiene:** absolute paths and `git -C`, never `cd` in Bash; do not pipe a long-running harness through `head`; write source edits with the Edit/Write tools, not Python string escapes (a `\f` in a path became a form feed and broke a build).
- **After two failed rounds on the same symptom, stop guessing:** collect evidence (saved outputs, a trace of each source call, the user's screenshot) and report what is known and unknown before the next change.

## Implementation Guardrails

- Preferred stack for first build: C# WPF plus Win32 P/Invoke and Windows.Graphics.Capture.
- Keep Electron/WebView approaches out of the MVP unless the user explicitly changes the goal.
- Do not add OCR, upload/cloud sharing, or video/GIF recording (scrolling capture was approved on 2026-10-10, see below).
- Scope expansion approved by the user on 2026-10-05 (design `notes/brainstorm/20261005_editor_viewer_expansion_design.md`): seed/shape fill and mask editing (including mask PNG export) in the viewer, and a date view limited to the MiniCapture folder. Still out of scope: filters, a full brush/paint editor, and general file management (move/delete/copy/rename).
- Scope expansion approved by the user on 2026-10-07 (design `notes/brainstorm/20261007_ux_rework_design.md`, mocks `notes/mocks/2026-10-07_ux-rework/`): layers (last slice S4), simple/advanced editor modes with labeled icons, image overlay (drag-drop/paste, move/rotate/scale with numeric and keyboard fine control), pixel palette and precision panel, a selectable launcher-window mode, a viewer button added to the fan quick icons, and precision region selection during capture (arrow keys, X/Y/W/H fields, magnifier). Scrolling capture, OCR, upload/cloud sharing, and recording remain out of scope.
- Scope expansion approved by the user on 2026-10-15 (decision D-039): automatic background removal with OpenCV GrabCut (OpenCvSharp4), a local ONNX model (Microsoft.ML.OnnxRuntime + IS-Net, about 170 MB downloaded once on first use into %LOCALAPPDATA%, no photo is uploaded) and a model-free quick auto mode. Filters, a full paint editor, OCR, upload/cloud sharing and recording remain out of scope.
- Scope expansion approved by the user on 2026-10-15 (design `notes/brainstorm/20261015_selection_filters_ux_design.md`, mocks `notes/mocks/2026-10-15_selection-filters-ux/`): selection/mask completion (magic wand, quick-select brush, edge refinement, invert, selection-mask bridge), selection-aware filter effects (blur, sharpen, pixelate, noise, black-and-white, sepia, invert, vignette) and a UI/UX clean-up. Basic tone sliders (brightness/contrast/saturation), a full paint editor, liquify/inpaint, OCR, upload/cloud sharing and recording remain out of scope.
- Scope expansion approved by the user on 2026-10-10 (decision D-026): scrolling capture - (A) auto-scroll stitching of a window/region and (B) browser full-page capture through the DevTools protocol - plus custom timer delays, a restyled launcher/popups, and drag-to-move for empty window areas. OCR, upload/cloud sharing and video/GIF recording remain out of scope.
- Preserve the approved Windows Explorer-style file browser direction: left tree, address/search, right file pane, details/small/medium/large image icon views.
- Floating button and overlays must avoid being captured where Windows support allows it.

## Project Docs

- Intent: `doc/INTENT.md`
- App workflow docs: `doc/app-dev/`
- Live development docs: `rules/dev-*.md`
- Roadmap: `rules/dev-roadmap.md`
