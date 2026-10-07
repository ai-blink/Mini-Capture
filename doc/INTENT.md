# Mini Capture Intent

Mini Capture is a lightweight Windows screenshot utility for fast daily capture work. It is intentionally smaller than PicPick or ShareX.

The app should provide:

- A transparent always-on-top capture button.
- Four capture modes: drag region, target window, full screen, and timer delay.
- Automatic PNG saving to a configured folder.
- One-click file open, folder open, and viewer open after capture.
- A fast image viewer with zoom, fit, 100%, and previous/next navigation.
- A Windows Explorer-style mini file browser with a left tree and details/small/medium/large icon views.

The product should not become a full capture suite, image editor, uploader, or general-purpose file manager.

Current work (2026-10-07, design `notes/brainstorm/20261007_ux_rework_design.md`):

- Goal: general users and quick-icon users reach capture -> viewer -> editing without instructions, and people who cannot use fine mouse control can do the same with numbers, buttons and the keyboard.
- Blocker being fixed: the quick icon had no visible way to the viewer, and the editor mixed basic and advanced tools.
- Priority: viewer button and launcher mode, simple/advanced editor with labeled icons, precision controls, image overlay, layers last.
- Acceptance: the viewer opens within two clicks from the quick button; the simple editor keeps everyday tools and hides specialist ones; precise region/position/rotation/size can be set without fine mouse movement; saved PNG sizes match typed sizes.

Approved design source:

- `notes/brainstorm/20260702_mini_capture_design.md`
- `notes/brainstorm/mini-capture-interactive.html`
