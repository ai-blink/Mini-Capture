using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MiniCapture;

public static class MiniCaptureSettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public static event EventHandler<MiniCaptureSettings>? SettingsChanged;

    public static string SettingsPath =>
        Path.Combine(SettingsPathHelper.AppDataDirectory, "settings.json");

    public static MiniCaptureSettings Load()
    {
        try
        {
            if (!File.Exists(SettingsPath))
            {
                return new MiniCaptureSettings();
            }

            using var stream = File.OpenRead(SettingsPath);
            return NormalizeLoadedSettings(JsonSerializer.Deserialize<MiniCaptureSettings>(stream, JsonOptions) ?? new MiniCaptureSettings());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return new MiniCaptureSettings();
        }
    }

    public static void Save(MiniCaptureSettings settings, bool notify = true)
    {
        SettingsPathHelper.EnsureAppDataDirectory();
        using var stream = File.Create(SettingsPath);
        var normalized = NormalizeLoadedSettings(settings);
        JsonSerializer.Serialize(stream, normalized, JsonOptions);
        if (notify)
        {
            SettingsChanged?.Invoke(null, normalized.Clone());
        }
    }

    private static MiniCaptureSettings NormalizeLoadedSettings(MiniCaptureSettings settings)
    {
        if (settings.TimerDelaySeconds < 0)
        {
            settings.TimerDelaySeconds = 0;
        }
        else if (settings.TimerDelaySeconds > 60)
        {
            settings.TimerDelaySeconds = 60;
        }

        if (settings.ShortcutTimerDelaySeconds <= 0)
        {
            settings.ShortcutTimerDelaySeconds = 5;
        }
        else if (settings.ShortcutTimerDelaySeconds > 60)
        {
            settings.ShortcutTimerDelaySeconds = 60;
        }

        settings.ScrollCaptureMaxHeight = settings.ScrollCaptureMaxHeight <= 0 ? 30000 : Math.Clamp(settings.ScrollCaptureMaxHeight, 2000, 100000);

        settings.SetHotkeySlots(CaptureHotkeyKind.Window, settings.GetHotkeySlots(CaptureHotkeyKind.Window));
        settings.SetHotkeySlots(CaptureHotkeyKind.Region, settings.GetHotkeySlots(CaptureHotkeyKind.Region));
        settings.SetHotkeySlots(CaptureHotkeyKind.FullScreen, settings.GetHotkeySlots(CaptureHotkeyKind.FullScreen));
        settings.SetHotkeySlots(CaptureHotkeyKind.Timer, settings.GetHotkeySlots(CaptureHotkeyKind.Timer));
        settings.DisabledImageExtensions = FileAssociationRegistrar.NormalizeDisabledExtensions(settings.DisabledImageExtensions).ToList();
        settings.AdditionalImageExtensions = FileAssociationRegistrar.NormalizeAdditionalExtensions(
                settings.AdditionalImageExtensions)
            .ToList();
        settings.WindowCaptureExclusionTargets = MiniCaptureSettings.NormalizeWindowCaptureExclusionTargets(
                settings.WindowCaptureExclusionTargets,
                settings.LegacyWindowCaptureExcludedExecutablePaths)
            .Select(target => target.Clone())
            .ToList();
        settings.LegacyWindowCaptureExcludedExecutablePaths = null;
        return settings;
    }
}
