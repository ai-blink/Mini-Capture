namespace MiniCapture;

public sealed class ViewerImageViewState
{
    public string Path { get; set; } = string.Empty;

    public double Zoom { get; set; } = 1.0;

    public bool FitMode { get; set; } = true;

    public double HorizontalOffset { get; set; }

    public double VerticalOffset { get; set; }

    public ViewerImageViewState Clone() =>
        new()
        {
            Path = Path,
            Zoom = Zoom,
            FitMode = FitMode,
            HorizontalOffset = HorizontalOffset,
            VerticalOffset = VerticalOffset
        };
}
