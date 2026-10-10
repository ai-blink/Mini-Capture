# layer-repro

Headless real-window check of the S4 layer flow (piece -> layer, nudge, duplicate, reorder, merge, undo/redo, flatten on canvas-changing edits, simple mode).
Run: `dotnet run -c Release --project notes/dev-tools/layer-repro/LayerRepro.csproj` - prints `OK` / `FAIL` lines. Same trick as `layout-repro` (assembly name `MiniCapture.Tests` for internals, private members through reflection).
