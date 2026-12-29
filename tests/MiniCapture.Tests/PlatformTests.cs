using System.Drawing;
using System.ComponentModel;
using MiniCapture;
using static TestSupport;

internal static class PlatformTests
{
    // The notices ship next to the exe; a package added or updated without updating them must not go unnoticed.
    internal static void ThirdPartyNotices_CoverEveryShippedPackage()
    {
        var notices = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "THIRD-PARTY-NOTICES.txt"));
        AssertTrue(File.Exists(Path.Combine(AppContext.BaseDirectory, "LICENSE")), "LICENSE travels with the app");
        using var deps = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "MiniCapture.Tests.deps.json")));
        var packages = deps.RootElement.GetProperty("libraries").EnumerateObject()
            .Where(library => library.Value.GetProperty("type").GetString() == "package")
            .Select(library => library.Name.Split('/'))
            // System.* comes from the .NET runtime, and NativeAssets packages share the notice of their main package.
            .Where(parts => !parts[0].StartsWith("System.", StringComparison.Ordinal) && !parts[0].Contains(".NativeAssets.", StringComparison.Ordinal))
            .ToList();
        AssertTrue(packages.Count >= 10, "package list found");
        foreach (var parts in packages)
        {
            AssertTrue(notices.Contains(parts[0], StringComparison.Ordinal) && notices.Contains(parts[1], StringComparison.Ordinal),
                $"THIRD-PARTY-NOTICES.txt names {parts[0]} {parts[1]}");
        }
    }

    internal static void ThemeService_ResolvesSettingToLightOrDark()
    {
        AssertTrue(ThemeService.Resolve(AppTheme.Light, false) == AppTheme.Light, "explicit light ignores the system");
        AssertTrue(ThemeService.Resolve(AppTheme.Dark, true) == AppTheme.Dark, "explicit dark ignores the system");
        AssertTrue(ThemeService.Resolve(AppTheme.System, true) == AppTheme.Light, "system light mode");
        AssertTrue(ThemeService.Resolve(AppTheme.System, false) == AppTheme.Dark, "system dark mode");
        AssertTrue(ThemeService.Resolve(AppTheme.System, null) == AppTheme.Light, "unreadable system setting falls back to light");
        AssertTrue(new MiniCaptureSettings { Theme = AppTheme.Dark }.Clone().Theme == AppTheme.Dark, "settings clone keeps the theme");
    }

    internal static void ThemeDictionaries_DefineTheSameKeys()
    {
        // 한 테마에만 있는 키는 그 테마에서 StaticResource 예외로 창이 뜨지 않는다.
        var themes = Path.Combine(RepoRoot(), "src", "MiniCapture", "Themes");
        HashSet<string> Keys(string file) =>
            System.Xml.Linq.XDocument.Load(Path.Combine(themes, file)).Root!.Elements()
                .Select(element => (string?)element.Attribute(System.Xml.Linq.XName.Get("Key", "http://schemas.microsoft.com/winfx/2006/xaml")) ?? string.Empty)
                .ToHashSet();
        var light = Keys("Light.xaml");
        var dark = Keys("Dark.xaml");
        AssertTrue(light.Count > 20, $"light theme should define the palette, got {light.Count} keys");
        AssertTrue(light.SetEquals(dark), $"theme keys differ: {string.Join(", ", light.Except(dark).Concat(dark.Except(light)))}");
    }

    internal static void ThemedWindows_ReferenceOnlyDefinedThemeKeys()
    {
        // 창에서 참조하는 Viewer*/Settings* 색 이름은 테마 파일이나 그 창 자체 리소스에 있어야 한다(없으면 창을 여는 순간 예외).
        var app = Path.Combine(RepoRoot(), "src", "MiniCapture");
        var themeKeys = System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(Path.Combine(app, "Themes", "Light.xaml")), "x:Key=\"(\\w+)\"")
            .Select(match => match.Groups[1].Value)
            .ToHashSet();
        // 창에서 분리한 스타일 파일(Styles/*.xaml)은 창 리소스에 병합되므로 그 안의 키도 창 자체 키로 본다.
        var styleFiles = Directory.GetFiles(Path.Combine(app, "Styles"), "*.xaml").Select(path => Path.Combine("Styles", Path.GetFileName(path)));
        foreach (var file in new[] { "ViewerWindow.xaml", "SettingsWindow.xaml", "HotkeyDetectDialog.xaml" }.Concat(styleFiles))
        {
            var xaml = File.ReadAllText(Path.Combine(app, file))
                + string.Concat(styleFiles.Select(style => File.ReadAllText(Path.Combine(app, style))));
            var localKeys = System.Text.RegularExpressions.Regex.Matches(xaml, "x:Key=\"(\\w+)\"").Select(match => match.Groups[1].Value).ToHashSet();
            var missing = System.Text.RegularExpressions.Regex.Matches(xaml, "(?:StaticResource|ResourceKey=\")\\s*((?:Viewer|Settings)\\w*Brush)")
                .Select(match => match.Groups[1].Value)
                .Where(key => !themeKeys.Contains(key) && !localKeys.Contains(key))
                .Distinct()
                .ToList();
            AssertTrue(missing.Count == 0, $"{file} references undefined theme keys: {string.Join(", ", missing)}");
        }
    }

    // Constructing a window parses its BAML, so a StaticResource that a split-out pane cannot see throws here. The pure-logic
    // tests never open a window, which is how a pane that lost the window's styles once passed build and 89 tests.
    // Registered last: it creates the process-wide Application, which the other tests assume is absent.
    internal static void ThemedWindows_ConstructWithoutResourceErrors()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var app = new System.Windows.Application();
                ThemeService.Apply(app, AppTheme.Light);
                _ = new SettingsWindow();
                var viewer = new ViewerWindow(null);
                CheckEditorModeRoundTrip(viewer);
                CheckBackgroundRemoveApply(viewer);
                CheckChoiceDialogButtons();
                ViewerEditSafetyChecks.UnsavedEditsAreNeverDroppedSilently();
                ViewerEditSafetyChecks.HiddenAnnotationsAreNotDroppedSilentlyOnSave();
                CheckCaptureMenuNamesFollowTheLanguage();
            }
            catch (Exception exception)
            {
                failure = exception;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        AssertTrue(failure is null, $"constructing the windows failed: {failure?.GetBaseException().Message}");
    }

    // What a screen reader (and voice control) calls the capture menu buttons. The window is only constructed, never shown.
    private static void CheckCaptureMenuNamesFollowTheLanguage()
    {
        var previous = Thread.CurrentThread.CurrentUICulture;
        try
        {
            foreach (var (language, region, seconds) in new[]
                     {
                         (AppLanguage.Korean, "드래그 영역 캡처", "타이머 3초"),
                         (AppLanguage.English, "Capture a dragged region", "Timer 3 seconds")
                     })
            {
                Thread.CurrentThread.CurrentUICulture = LocalizationService.GetCultureInfo(language);
                var window = new MainWindow();
                var regionName = System.Windows.Automation.AutomationProperties.GetName(window.ModeDragButton);
                AssertTrue(regionName == region, $"region button in {language}: {regionName}");
                var chip = window.TimerChips.Children.OfType<System.Windows.Controls.Button>().Single(button => (string)button.Tag == "3");
                System.Windows.Data.BindingOperations.GetBindingExpression(chip, System.Windows.Automation.AutomationProperties.NameProperty)!.UpdateTarget();
                var chipName = System.Windows.Automation.AutomationProperties.GetName(chip);
                AssertTrue(chipName == seconds, $"3-second button in {language}: {chipName}");
            }
        }
        finally
        {
            Thread.CurrentThread.CurrentUICulture = previous;
        }
    }

    private static void CheckChoiceDialogButtons()
    {
        var dialog = new ChoiceDialog("title", "message", "first", new string('x', 200), "last");
        var content = (System.Windows.FrameworkElement)dialog.Content;
        content.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
        content.Arrange(new System.Windows.Rect(content.DesiredSize));
        var buttons = dialog.ChoicePanel.Children.OfType<System.Windows.Controls.Button>().ToList();
        AssertIntEqual(3, buttons.Count, "answer buttons");
        AssertTrue(buttons.All(button => button.ActualHeight >= 44 && button.ActualWidth >= 200), "every answer is a large click target");
        AssertTrue(!buttons[0].IsCancel && buttons[2].IsCancel, "Esc picks the last answer");

        var cancel = (System.Windows.Controls.Button)new WindowPickerCancelWindow().Content;
        AssertTrue(cancel.MinHeight >= 44 && cancel.MinWidth >= 44, "the window picker's cancel button is a large click target");
    }

    internal static void ViewerSettings_KeepLibraryCollapsedAndEditorMode()
    {
        var clone = new MiniCaptureSettings { ViewerLibraryCollapsed = true, ViewerAdvancedMode = true }.Clone();
        AssertTrue(clone.ViewerLibraryCollapsed == true, "settings clone keeps the folded capture list");
        AssertTrue(clone.ViewerAdvancedMode == true, "settings clone keeps the editor mode");
        AssertTrue(new MiniCaptureSettings().ViewerLibraryCollapsed is null, "the capture list starts unfolded");
    }

    // The advanced layout moves the ribbon's tool buttons into its toolbox and the simple layout must put every one back
    // where it was (same order), otherwise the ribbon silently loses or reorders tools.
    private static void CheckEditorModeRoundTrip(ViewerWindow viewer)
    {
        const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        var field = typeof(ViewerWindow).GetField("_advancedMode", flags)!;
        var apply = typeof(ViewerWindow).GetMethod("ApplyEditorMode", flags)!;
        string Order() => string.Join(",", viewer.PanToolButton.Parent is System.Windows.Controls.Panel panel
            ? panel.Children.OfType<System.Windows.FrameworkElement>().Select(element => element.Name)
            : []);

        // The window starts in whatever mode the real settings file remembers, so pin the starting point to the simple layout.
        field.SetValue(viewer, false);
        apply.Invoke(viewer, null);
        var before = Order();
        field.SetValue(viewer, true);
        apply.Invoke(viewer, null);
        if (viewer.AdvancedDockPanel.Children.Count < 4 || viewer.AdvancedDock.Visibility != System.Windows.Visibility.Visible)
        {
            throw new InvalidOperationException($"advanced dock should hold navigator, layers, palette and history, has {viewer.AdvancedDockPanel.Children.Count}");
        }

        if (viewer.AdvancedToolboxPanel.Children.Count < 14 || viewer.AdvancedToolbox.Visibility != System.Windows.Visibility.Visible)
        {
            throw new InvalidOperationException($"advanced layout should hold the 14 tools, has {viewer.AdvancedToolboxPanel.Children.Count}");
        }

        field.SetValue(viewer, false);
        apply.Invoke(viewer, null);
        if (viewer.AdvancedToolboxPanel.Children.Count != 0 || Order() != before)
        {
            throw new InvalidOperationException($"simple layout should restore the ribbon order: before [{before}] after [{Order()}]");
        }
    }

    // The background-removal tool's last step: a finished GrabCut result makes everything outside the subject transparent,
    // keeps the subject opaque and leaves one undo step. (The loop/stroke gestures need a laid-out window, so they are not driven here.)
    private static void CheckBackgroundRemoveApply(ViewerWindow viewer)
    {
        const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        T Get<T>(string name) => (T)typeof(ViewerWindow).GetField(name, flags)!.GetValue(viewer)!;
        void Set(string name, object? value) => typeof(ViewerWindow).GetField(name, flags)!.SetValue(viewer, value);

        const int width = 40;
        const int height = 30;
        var pixels = new byte[width * height * 4];
        for (var index = 0; index < width * height; index++)
        {
            pixels[index * 4 + 3] = 255;
        }

        var image = System.Windows.Media.Imaging.BitmapSource.Create(width, height, 96, 96, System.Windows.Media.PixelFormats.Bgra32, null, pixels, width * 4);
        typeof(ViewerWindow).GetMethod("SetEditableImage", flags)!.Invoke(viewer, [image, "test", true]);
        Set("_advancedMode", true);
        typeof(ViewerWindow).GetMethod("SetEditTool", flags, [typeof(ViewerEditTool)])!.Invoke(viewer, [ViewerEditTool.BackgroundRemove]);

        var subject = new byte[width * height];
        for (var y = 10; y < 20; y++)
        {
            for (var x = 10; x < 20; x++)
            {
                subject[y * width + x] = 255;
            }
        }

        Set("_bgWidth", width);
        Set("_bgHeight", height);
        Set("_bgSubject", subject);
        typeof(ViewerWindow).GetMethod("ApplyBackgroundRemoval", flags)!.Invoke(viewer, null);

        var result = Get<System.Windows.Media.Imaging.BitmapSource>("_editableImage");
        var after = new byte[width * height * 4];
        result.CopyPixels(after, width * 4, 0);
        AssertTrue(after[(15 * width + 15) * 4 + 3] == 255, "the subject stays opaque");
        AssertTrue(after[(2 * width + 2) * 4 + 3] == 0, "the background becomes transparent");
        AssertTrue(Get<byte[]?>("_bgSubject") is null, "the tool session is cleared after applying");
    }

    internal static void DecodeImageFile_AllowsBackgroundDecode()
    {
        var folder = CreateTemporaryFolder();
        try
        {
            var path = Path.Combine(folder, "image.png");
            using (var bitmap = new System.Drawing.Bitmap(7, 5))
            {
                bitmap.Save(path, System.Drawing.Imaging.ImageFormat.Png);
            }

            var image = Task.Run(() => ViewerWindow.DecodeImageFile(path)).GetAwaiter().GetResult();

            AssertIntEqual(7, image.PixelWidth, "decoded image width");
            AssertIntEqual(5, image.PixelHeight, "decoded image height");
            AssertTrue(image.IsFrozen, "background-decoded image should be frozen before UI use");
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    internal static void IsGifFile_RecognizesGifExtensionOnly()
    {
        AssertTrue(ViewerWindow.IsGifFile(@"C:\captures\animation.GIF"), "GIF extension should enable animated preview");
        AssertTrue(!ViewerWindow.IsGifFile(@"C:\captures\still.png"), "non-GIF extension should keep the standard preview");
    }

    internal static void ClipboardService_RetriesClipboardCannotOpen()
    {
        const string expectedText = @"C:\captures\sample.png";
        var attempts = 0;
        var delays = new List<TimeSpan>();
        string? copiedText = null;

        ClipboardService.SetTextAsync(
            expectedText,
            text =>
            {
                attempts++;
                if (attempts < 3)
                {
                    throw new System.Runtime.InteropServices.COMException(
                        "The clipboard is temporarily unavailable.",
                        unchecked((int)0x800401D0));
                }

                copiedText = text;
                return Task.CompletedTask;
            },
            delay =>
            {
                delays.Add(delay);
                return Task.CompletedTask;
            },
            maxAttempts: 5).GetAwaiter().GetResult();

        AssertIntEqual(3, attempts, "clipboard write attempts");
        AssertIntEqual(2, delays.Count, "clipboard retry delays");
        AssertTrue(copiedText == expectedText, "clipboard retry should eventually copy the requested path");
    }

    internal static void ClipboardService_RunsClipboardWorkOffCallerThread()
    {
        var callerThreadId = Environment.CurrentManagedThreadId;
        var workerThreadId = callerThreadId;
        var apartment = ApartmentState.Unknown;

        ClipboardService.RunOnStaThreadAsync(() =>
        {
            workerThreadId = Environment.CurrentManagedThreadId;
            apartment = Thread.CurrentThread.GetApartmentState();
        }).GetAwaiter().GetResult();

        AssertTrue(workerThreadId != callerThreadId, "clipboard work should leave the calling (UI) thread");
        AssertTrue(apartment == ApartmentState.STA, "WPF clipboard calls need an STA thread");

        var failure = new System.Runtime.InteropServices.COMException("busy", unchecked((int)0x800401D0));
        try
        {
            ClipboardService.RunOnStaThreadAsync(() => throw failure).GetAwaiter().GetResult();
            AssertTrue(false, "a clipboard failure should reach the caller");
        }
        catch (System.Runtime.InteropServices.COMException ex)
        {
            AssertTrue(ReferenceEquals(ex, failure), "the retry loop needs the original COM error");
        }
    }

    internal static void ClipboardService_CreatesDetachedBitmap()
    {
        var pixels = new byte[]
        {
            0x10, 0x20, 0x30, 0xFF,
            0x40, 0x50, 0x60, 0xFF
        };
        var source = System.Windows.Media.Imaging.BitmapSource.Create(
            2,
            1,
            96,
            96,
            System.Windows.Media.PixelFormats.Bgra32,
            palette: null,
            pixels,
            stride: 8);

        using var bitmap = ClipboardService.CreateClipboardBitmap(source);

        AssertIntEqual(2, bitmap.Width, "clipboard bitmap width");
        AssertIntEqual(1, bitmap.Height, "clipboard bitmap height");
        var firstPixel = bitmap.GetPixel(0, 0);
        AssertIntEqual(0x30, firstPixel.R, "clipboard bitmap red channel");
        AssertIntEqual(0x20, firstPixel.G, "clipboard bitmap green channel");
        AssertIntEqual(0x10, firstPixel.B, "clipboard bitmap blue channel");
    }

    internal static void SingleInstance_ForwardsArgumentsToPrimary()
    {
        var id = Guid.NewGuid().ToString("N");
        var mutexName = $"Local\\MiniCapture.Tests.{id}";
        var pipeName = $"MiniCapture.Tests.{id}";
        using var primary = CreatePrimary(mutexName, pipeName);
        using var received = new ManualResetEventSlim();
        string[]? deliveredArguments = null;
        primary.StartListening(arguments =>
        {
            deliveredArguments = arguments;
            received.Set();
        });

        var expectedArguments = new[] { @"C:\\images\\sample.png" };
        AssertTrue(SingleInstanceCoordinator.NotifyPrimary(pipeName, expectedArguments), "secondary instance should reach the primary");
        AssertTrue(received.Wait(TimeSpan.FromSeconds(2)), "primary should receive forwarded arguments");
        AssertTrue(deliveredArguments is not null && deliveredArguments.SequenceEqual(expectedArguments), "forwarded arguments should be unchanged");
    }

    internal static void SvgImageDecoder_RendersShapesAtRequestedSize()
    {
        var folder = CreateTemporaryFolder();
        try
        {
            var path = Path.Combine(folder, "red.svg");
            File.WriteAllText(path, "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"100\" height=\"50\" viewBox=\"0 0 100 50\"><rect x=\"0\" y=\"0\" width=\"50\" height=\"50\" fill=\"#ff0000\"/></svg>");
            var natural = SvgImageDecoder.Decode(path);
            AssertIntEqual(SvgImageDecoder.MinLongSide, natural.PixelWidth, "small SVG is rendered up to the minimum long side");
            AssertIntEqual(SvgImageDecoder.MinLongSide / 2, natural.PixelHeight, "aspect ratio is kept");
            AssertTrue(ReadFlipPixel(natural, 10, 10) == 0xFFFF0000, "the red square covers the left half");
            AssertTrue((ReadFlipPixel(natural, natural.PixelWidth - 10, 10) >> 24) == 0, "the right half stays transparent");
            var thumbnail = SvgImageDecoder.Decode(path, 200);
            AssertIntEqual(200, thumbnail.PixelWidth, "thumbnail long side");
            AssertTrue(CaptureFileIndex.GetImageExtensions().Contains(".svg"), "svg is a default image extension");
            var broken = Path.Combine(folder, "broken.svg");
            File.WriteAllText(broken, "not svg at all");
            var failed = false;
            try { SvgImageDecoder.Decode(broken); } catch (NotSupportedException) { failed = true; }
            AssertTrue(failed, "a broken SVG should raise NotSupportedException so the viewer shows an open error");
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
