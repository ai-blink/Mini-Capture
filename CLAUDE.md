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

## Implementation Guardrails

- Preferred stack for first build: C# WPF plus Win32 P/Invoke and Windows.Graphics.Capture.
- Keep Electron/WebView approaches out of the MVP unless the user explicitly changes the goal.
- Do not add OCR, upload/cloud sharing, or video/GIF recording (scrolling capture was approved on 2026-10-10, see below).
- Scope expansion approved by the user on 2026-10-05 (design `notes/brainstorm/20261005_editor_viewer_expansion_design.md`): seed/shape fill and mask editing (including mask PNG export) in the viewer, and a date view limited to the MiniCapture folder. Still out of scope: filters, a full brush/paint editor, and general file management (move/delete/copy/rename).
- Scope expansion approved by the user on 2026-10-07 (design `notes/brainstorm/20261007_ux_rework_design.md`, mocks `notes/mocks/2026-10-07_ux-rework/`): layers (last slice S4), simple/advanced editor modes with labeled icons, image overlay (drag-drop/paste, move/rotate/scale with numeric and keyboard fine control), pixel palette and precision panel, a selectable launcher-window mode, a viewer button added to the fan quick icons, and precision region selection during capture (arrow keys, X/Y/W/H fields, magnifier). Scrolling capture, OCR, upload/cloud sharing, and recording remain out of scope.
- Scope expansion approved by the user on 2026-10-10 (decision D-026): scrolling capture - (A) auto-scroll stitching of a window/region and (B) browser full-page capture through the DevTools protocol - plus custom timer delays, a restyled launcher/popups, and drag-to-move for empty window areas. OCR, upload/cloud sharing and video/GIF recording remain out of scope.
- Preserve the approved Windows Explorer-style file browser direction: left tree, address/search, right file pane, details/small/medium/large image icon views.
- Floating button and overlays must avoid being captured where Windows support allows it.

## Project Docs

- Intent: `doc/INTENT.md`
- App workflow docs: `doc/app-dev/`
- Live development docs: `rules/dev-*.md`
- Roadmap: `rules/dev-roadmap.md`
