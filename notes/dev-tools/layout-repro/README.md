# layout-repro (throwaway verification harness)

Headless real-window harness for the WPF viewer. It builds a real `ViewerWindow`, injects an image,
drives private methods by reflection and prints layout numbers / editing results, so layout and
interaction regressions can be checked without coordinate-based desktop automation.

Run: `dotnet run --project notes/dev-tools/layout-repro/LayoutRepro.csproj -c Debug`

The `Program.cs` here is the last scenario used (polyline double-click / finish / close buttons at
window width 980). Replace the scenario part, keep the setup (STA thread, `ThemeService.Apply`,
`SetEditableImage`, `Flush()` = dispatcher ApplicationIdle).

Findings it produced (2026-10-05): selecting a polyline/mosaic in the Select tool showed the context
toolbar (0 -> 49px) and shifted stage/zoom/overlay origin -> objects drifted (fixed in `a0c665d`).
It is not part of the tests project and is not built by `dotnet build` of the app.
