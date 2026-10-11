namespace MiniCapture;

public enum WindowCaptureExclusionMatchMode
{
    FilePath,
    ProcessName
}

public sealed class WindowCaptureExclusionTarget
{
    public string ExecutablePath { get; set; } = string.Empty;

    public string ProcessName { get; set; } = string.Empty;

    public WindowCaptureExclusionMatchMode MatchMode { get; set; } = WindowCaptureExclusionMatchMode.FilePath;

    public WindowCaptureExclusionTarget Clone() =>
        new()
        {
            ExecutablePath = ExecutablePath,
            ProcessName = ProcessName,
            MatchMode = MatchMode
        };

    public bool HasSameIdentity(WindowCaptureExclusionTarget other)
    {
        if (!string.IsNullOrWhiteSpace(ExecutablePath) && !string.IsNullOrWhiteSpace(other.ExecutablePath))
        {
            return string.Equals(ExecutablePath, other.ExecutablePath, StringComparison.OrdinalIgnoreCase);
        }

        return string.Equals(ProcessName, other.ProcessName, StringComparison.OrdinalIgnoreCase);
    }
}
