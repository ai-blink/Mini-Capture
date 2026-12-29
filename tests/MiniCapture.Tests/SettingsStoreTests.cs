using MiniCapture;
using static TestSupport;

internal static class SettingsStoreTests
{
    // Runs with a private settings file; the previous override (the suite-wide temporary file) comes back afterwards.
    private static void WithSettingsFile(Action<string> body)
    {
        var folder = CreateTemporaryFolder();
        var previous = MiniCaptureSettingsStore.SettingsPathOverride;
        MiniCaptureSettingsStore.SettingsPathOverride = Path.Combine(folder, "settings.json");
        try
        {
            body(MiniCaptureSettingsStore.SettingsPath);
        }
        finally
        {
            MiniCaptureSettingsStore.SettingsPathOverride = previous;
            Directory.Delete(folder, recursive: true);
        }
    }

    internal static void SettingsStore_FailedSaveKeepsTheOldFile()
    {
        WithSettingsFile(path =>
        {
            MiniCaptureSettingsStore.Save(new MiniCaptureSettings { TimerDelaySeconds = 7 }, notify: false);
            try
            {
                // NaN cannot be written as JSON, so this save dies half-way like a full disk would.
                MiniCaptureSettingsStore.Save(new MiniCaptureSettings { QuickButtonLeft = double.NaN }, notify: false);
                AssertTrue(false, "the broken save should fail");
            }
            catch (ArgumentException)
            {
            }

            AssertTrue(new FileInfo(path).Length > 0, "a failed save must not empty the settings file");
            AssertIntEqual(7, MiniCaptureSettingsStore.Load().TimerDelaySeconds, "timer delay after a failed save");
            AssertIntEqual(1, Directory.GetFiles(Path.GetDirectoryName(path)!).Length, "files left behind by a failed save");
        });
    }

    internal static void SettingsStore_KeepsACopyOfAnUnreadableFile()
    {
        WithSettingsFile(path =>
        {
            const string broken = "{ \"TimerDelaySeconds\": 7, \"Quick";
            File.WriteAllText(path, broken);
            var settings = MiniCaptureSettingsStore.Load();
            _ = MiniCaptureSettingsStore.Load();
            MiniCaptureSettingsStore.Save(settings, notify: false);

            var copies = Directory.GetFiles(Path.GetDirectoryName(path)!, "settings.broken-*.json");
            AssertIntEqual(1, copies.Length, "copies of the unreadable file");
            AssertTrue(File.ReadAllText(copies[0]) == broken, "the copy holds the original text");
        });
    }

    internal static void SettingsStore_ListenersCanReadAndSaveInsideTheChangeEvent()
    {
        WithSettingsFile(_ =>
        {
            void OnChanged(object? sender, MiniCaptureSettings changed)
            {
                var latest = MiniCaptureSettingsStore.Load();
                latest.ShortcutTimerDelaySeconds = 9;
                MiniCaptureSettingsStore.Save(latest, notify: false);
            }

            MiniCaptureSettingsStore.SettingsChanged += OnChanged;
            try
            {
                MiniCaptureSettingsStore.Save(new MiniCaptureSettings { TimerDelaySeconds = 4 });
            }
            finally
            {
                MiniCaptureSettingsStore.SettingsChanged -= OnChanged;
            }

            var saved = MiniCaptureSettingsStore.Load();
            AssertIntEqual(4, saved.TimerDelaySeconds, "timer delay");
            AssertIntEqual(9, saved.ShortcutTimerDelaySeconds, "value saved by the listener");
        });
    }
}