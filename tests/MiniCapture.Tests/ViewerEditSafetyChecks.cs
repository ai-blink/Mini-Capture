using System.Reflection;
using System.Windows.Threading;
using MiniCapture;
using static TestSupport;

// Runs inside ThemedWindows_ConstructWithoutResourceErrors (needs its Application). The viewer is never shown and the
// questions are answered by the test, so no window opens.
internal static class ViewerEditSafetyChecks
{
    private const BindingFlags Flags = BindingFlags.NonPublic | BindingFlags.Instance;

    private static object? Call(ViewerWindow viewer, string name, params object?[] args) =>
        typeof(ViewerWindow).GetMethod(name, Flags)!.Invoke(viewer, args);

    private static T Get<T>(ViewerWindow viewer, string name) => (T)typeof(ViewerWindow).GetField(name, Flags)!.GetValue(viewer)!;

    private static void Load(ViewerWindow viewer, string path)
    {
        AssertTrue(CaptureFileIndex.TryCreateOpenCandidate(path, out var file) && file is not null, $"{path} opens");
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        var task = (Task)Call(viewer, "LoadImageAsync", file)!;
        var frame = new DispatcherFrame();
        _ = task.ContinueWith(_ => frame.Continue = false, TaskScheduler.FromCurrentSynchronizationContext());
        Dispatcher.PushFrame(frame);
        task.GetAwaiter().GetResult();
    }

    private static string? CurrentName(ViewerWindow viewer) => Get<CaptureImageFile?>(viewer, "_currentFile")?.FileName;

    // Left half black, right half white, 20x10.
    private static string WriteImage(string folder, string name)
    {
        var path = Path.Combine(folder, name);
        using var bitmap = new System.Drawing.Bitmap(20, 10);
        using var graphics = System.Drawing.Graphics.FromImage(bitmap);
        graphics.Clear(System.Drawing.Color.White);
        graphics.FillRectangle(System.Drawing.Brushes.Black, 0, 0, 10, 10);
        bitmap.Save(path, System.Drawing.Imaging.ImageFormat.Png);
        return path;
    }

    private static System.Drawing.Size SizeOnDisk(string path)
    {
        using var bitmap = new System.Drawing.Bitmap(path);
        return bitmap.Size;
    }

    internal static void UnsavedEditsAreNeverDroppedSilently()
    {
        var folder = CreateTemporaryFolder();
        try
        {
            var a = WriteImage(folder, "a.png");
            var b = WriteImage(folder, "b.png");
            var wide = new System.Drawing.Size(20, 10);
            var tall = new System.Drawing.Size(10, 20);
            var questions = 0;
            var answer = UnsavedEditChoice.KeepEditing;
            var viewer = new ViewerWindow(null);
            viewer.AskUnsavedEdits = () =>
            {
                questions++;
                return answer;
            };

            Load(viewer, a);
            Load(viewer, b);
            Load(viewer, a);
            AssertIntEqual(0, questions, "questions without edits");

            Call(viewer, "RotateImage", 90.0);
            Load(viewer, b);
            AssertTrue(questions == 1 && CurrentName(viewer) == "a.png" && viewer.HasUnsavedEdits, "staying keeps the edited image");

            Load(viewer, a);
            AssertTrue(questions == 1 && viewer.HasUnsavedEdits, "refreshing the same file keeps the edits without a question");

            AssertTrue(!viewer.ConfirmClose() && questions == 2 && viewer.HasUnsavedEdits, "closing can be refused");

            answer = UnsavedEditChoice.Save;
            Load(viewer, b);
            AssertTrue(CurrentName(viewer) == "b.png" && SizeOnDisk(a) == tall, "saving first, then moving on");

            Call(viewer, "RotateImage", 90.0);
            answer = UnsavedEditChoice.Discard;
            Load(viewer, a);
            AssertTrue(CurrentName(viewer) == "a.png" && !viewer.HasUnsavedEdits && SizeOnDisk(b) == wide, "discarding leaves the file alone");

            Call(viewer, "RotateImage", 90.0);
            questions = 0;
            AssertTrue(viewer.ConfirmClose() && viewer.ConfirmClose() && questions == 1, "a confirmed close asks only once");

            // A save that fails must not count as saved.
            var locked = new ViewerWindow(null) { AskUnsavedEdits = () => UnsavedEditChoice.Save };
            Load(locked, b);
            Call(locked, "RotateImage", 90.0);
            using (File.Open(b, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                Load(locked, a);
            }

            AssertTrue(CurrentName(locked) == "b.png" && locked.HasUnsavedEdits, "a failed save keeps the edited image");
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    internal static void HiddenAnnotationsAreNotDroppedSilentlyOnSave()
    {
        var folder = CreateTemporaryFolder();
        try
        {
            var path = WriteImage(folder, "secret.png");
            var before = File.ReadAllBytes(path);
            var answer = HiddenAnnotationChoice.Cancel;
            var viewer = new ViewerWindow(null) { AskHiddenAnnotations = () => answer };
            Load(viewer, path);
            Get<List<ViewerWindow.EditableAnnotation>>(viewer, "_annotations").Add(new ViewerWindow.EditableAnnotation
            {
                Kind = ViewerAnnotationKind.Mosaic,
                PixelBounds = new System.Windows.Rect(0, 0, 20, 10),
                MosaicType = ViewerMosaicType.Block,
                MosaicBlockSize = 20
            });
            Call(viewer, "MarkAnnotationChanged", "mosaic");
            typeof(ViewerWindow).GetField("_annotationsHidden", Flags)!.SetValue(viewer, true);

            AssertTrue(!(bool)Call(viewer, "TrySaveCurrentImage")! && File.ReadAllBytes(path).SequenceEqual(before), "cancelling writes nothing");

            answer = HiddenAnnotationChoice.ShowAndSave;
            AssertTrue((bool)Call(viewer, "TrySaveCurrentImage")!, "showing them saves");
            using var saved = new System.Drawing.Bitmap(path);
            AssertTrue(saved.GetPixel(2, 5).R is > 60 and < 200, $"the mosaic covers the picture in the file, got {saved.GetPixel(2, 5)}");
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
