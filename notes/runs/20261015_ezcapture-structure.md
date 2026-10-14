# ezCapture structure survey (2026-10-15)

Scope: static PE/CLI metadata only (`rea inspect-managed-members` on `C:\Program Files\MobSoft\ezCapture\ezCapture.dll`: 591 types, 4109 methods). Nothing was run, decompiled or copied; only type/member names were read. The raw dump stays in the scratchpad. This is a structure comparison, not a source of code or assets for Mini Capture.

## Shape

- WPF + MVVM (CommunityToolkit.Mvvm). One window per capture mode: `CaptureObject/Scroll/SizeSpecified/CustomSize/CustomCircle/CustomRound/Video/Viewer/AiEdit`, plus `MainWindow`.
- Capture = strategy objects: `ICaptureStrategy{CaptureType, Execute}` with FullScreen / Region / SizeSpecified / Scroll / Video strategies. `EnumCaptureType` also has Window, UnitArea, Drag_Circle, Drag_Round.
- Editor = `DrawCanvas` + one `DrawItem*` and one `DrawItem*Mode` per tool (Selector, Pen, Highlight, Square, Circle, Text, Mosaic, Eraser, two BackgroundRemovers). `IDrawItem{Drawing, DrawEnd, AdronerVisble/Hidden}`, `IUndoRedo{Undo, Redo, MakeUndoRedoContext}`.
- History = `CaptureEditHistory` (undoStack/redoStack, `AddNewTask`, `Clear`) over `IEditHistoryAction{Undo, Redo}`; actions typed by `UndoRedoContentType` (ImgSource, Pen, Boundary, Clear, Orientation).
- Output services: `ImageSaveService`, `ClipboardService`, `CaptureResultHandler`, `PrintService`; `ScrollImageStitcher` for scroll capture; `ImageBorderService`.
- Native libs: OpenCvSharp (background removal), ffmpeg (video), WebView2 + Google Lens + AI prompt/realtime socket/gRPC (cloud AI edit, OCR).

## Versus Mini Capture

- Editor toolset is smaller than ours: no layers, polyline, seed fill, mask export, precision panel, image overlay.
- Their extras are out of scope for us (CLAUDE.md): video, OCR, cloud AI, upload.
- Idea worth noting (not adopted): history actions typed by content kind; our `EditHistory` snapshots the whole state instead, which is simpler and already tested.
- Our history panel could label rows only if every edit passes a name (kept as a follow-up).
