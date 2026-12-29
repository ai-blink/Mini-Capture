using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using MiniCapture.Resources;

namespace MiniCapture;

public static class MiniCaptureSettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public static event EventHandler<MiniCaptureSettings>? SettingsChanged;

    /// <summary>Tests point this at a temporary file so they never touch the user's settings.</summary>
    internal static string? SettingsPathOverride
    {
        get => _settingsPathOverride;
        set
        {
            _settingsPathOverride = value;
            _lastGoodJson = null;
            _unreadableFileAtRisk = false;
            BrokenFileCopy = null;
            StartedWithDefaults = false;
        }
    }

    private static string? _settingsPathOverride;

    public static string SettingsPath =>
        SettingsPathOverride ?? Path.Combine(SettingsPathHelper.AppDataDirectory, "settings.json");

    private const int ReadAttempts = 3;
    private const int ReadRetryMilliseconds = 40;

    private static readonly object Gate = new();

    // The text of the last file that could be read. If the file breaks while the app runs, these settings stay in use.
    private static string? _lastGoodJson;

    // The file on disk could not be read and is not copied aside yet, so saving over it would destroy it.
    private static bool _unreadableFileAtRisk;

    /// <summary>True when the settings file could not be read and defaults are used instead.</summary>
    public static bool StartedWithDefaults { get; private set; }

    /// <summary>Where the unreadable settings file was copied to, if that worked.</summary>
    public static string? BrokenFileCopy { get; private set; }

    public static MiniCaptureSettings Load()
    {
        lock (Gate)
        {
            try
            {
                if (!File.Exists(SettingsPath))
                {
                    _unreadableFileAtRisk = false;
                    return new MiniCaptureSettings();
                }

                var json = ReadSettingsText();
                var settings = Parse(json);
                _lastGoodJson = json;
                _unreadableFileAtRisk = false;
                return settings;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                _unreadableFileAtRisk = !TryKeepUnreadableFile();
                if (_lastGoodJson is not null)
                {
                    return Parse(_lastGoodJson);
                }

                StartedWithDefaults = true;
                return new MiniCaptureSettings();
            }
        }
    }

    /// <summary>
    /// Writes a temporary file next to the settings and swaps it in, so a full disk or a crash leaves the old file whole.
    /// </summary>
    /// <exception cref="IOException">The file could not be written, or an unreadable old file could not be copied aside.</exception>
    public static void Save(MiniCaptureSettings settings, bool notify = true)
    {
        var normalized = NormalizeLoadedSettings(settings);
        var json = JsonSerializer.Serialize(normalized, JsonOptions);
        lock (Gate)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
            if (_unreadableFileAtRisk && File.Exists(SettingsPath) && !TryKeepUnreadableFile())
            {
                throw new IOException(Strings.Settings_Error_UnreadableNotKept);
            }

            ReplaceSettingsFile(json);
            _lastGoodJson = json;
            _unreadableFileAtRisk = false;
        }

        if (notify)
        {
            SettingsChanged?.Invoke(null, normalized.Clone());
        }
    }

    /// <summary>Like <see cref="Save"/>, but reports a failure instead of throwing: a lost setting must not close the app.</summary>
    public static bool TrySave(MiniCaptureSettings settings, out string message, bool notify = true)
    {
        try
        {
            Save(settings, notify);
            message = string.Empty;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            message = string.Format(Strings.Settings_Status_SaveFailed, ex.Message);
            return false;
        }
    }

    private static MiniCaptureSettings Parse(string json) =>
        NormalizeLoadedSettings(JsonSerializer.Deserialize<MiniCaptureSettings>(json, JsonOptions) ?? new MiniCaptureSettings());

    // Virus scanners and backup tools hold the file for a moment; that must not look like a broken file.
    private static string ReadSettingsText()
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                using var stream = new FileStream(SettingsPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var reader = new StreamReader(stream);
                return reader.ReadToEnd();
            }
            catch (IOException) when (attempt < ReadAttempts)
            {
                Thread.Sleep(ReadRetryMilliseconds);
            }
        }
    }

    private static void ReplaceSettingsFile(string json)
    {
        var temporaryPath = $"{SettingsPath}.{Guid.NewGuid():N}.tmp";
        try
        {
            using (var stream = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(System.Text.Encoding.UTF8.GetBytes(json));
                stream.Flush(flushToDisk: true);
            }

            File.Move(temporaryPath, SettingsPath, overwrite: true);
        }
        catch
        {
            TryDelete(temporaryPath);
            throw;
        }
    }

    // The copy is named after the broken file's own write time, so reading the same file again does not add copies.
    private static bool TryKeepUnreadableFile()
    {
        try
        {
            var stamp = File.GetLastWriteTime(SettingsPath);
            var copyPath = Path.Combine(
                Path.GetDirectoryName(SettingsPath)!,
                $"{Path.GetFileNameWithoutExtension(SettingsPath)}.broken-{stamp:yyyyMMdd-HHmmss}.json");
            if (!File.Exists(copyPath))
            {
                File.Copy(SettingsPath, copyPath);
            }

            BrokenFileCopy = copyPath;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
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
