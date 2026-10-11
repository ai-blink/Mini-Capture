using System.Drawing;
using System.ComponentModel;
using MiniCapture;

internal static class TestSupport
{
    internal static bool Near(double expected, double actual) => Math.Abs(expected - actual) < 1e-6;

    internal static ViewerWindow.EditableAnnotation MakePolyline(bool closed, params (double X, double Y)[] points)
    {
        var annotation = new ViewerWindow.EditableAnnotation { Kind = ViewerAnnotationKind.Line, IsClosed = closed };
        foreach (var (x, y) in points)
        {
            annotation.PixelPoints.Add(new System.Windows.Point(x, y));
        }

        annotation.EnsureSegments();
        return annotation;
    }

    internal static byte[] MakeBgra(int width, int height, Func<int, int, byte> gray)
    {
        var pixels = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var offset = (y * width + x) * 4;
                pixels[offset] = pixels[offset + 1] = pixels[offset + 2] = gray(x, y);
                pixels[offset + 3] = 255;
            }
        }

        return pixels;
    }

    internal static byte[] OpaqueGray(int pixels, byte gray)
    {
        var data = new byte[pixels * 4];
        for (var i = 0; i < pixels; i++)
        {
            data[i * 4] = data[i * 4 + 1] = data[i * 4 + 2] = gray;
            data[i * 4 + 3] = 255;
        }

        return data;
    }

    internal static string RepoRoot([System.Runtime.CompilerServices.CallerFilePath] string testFile = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(testFile)!, "..", ".."));

    internal static SingleInstanceCoordinator CreatePrimary(string mutexName, string pipeName)
    {
        if (!SingleInstanceCoordinator.TryCreate(mutexName, pipeName, out var primary) || primary is null)
        {
            throw new InvalidOperationException("Expected the isolated test instance to acquire its mutex.");
        }

        return primary;
    }

    internal static WindowCaptureTarget Target(int hwnd, Rectangle bounds, string title)
    {
        return new WindowCaptureTarget(new IntPtr(hwnd), bounds, title);
    }

    internal static string CreateTemporaryFolder()
    {
        var folder = Path.Combine(Path.GetTempPath(), $"MiniCapture.Tests.{Guid.NewGuid():N}");
        Directory.CreateDirectory(folder);
        return folder;
    }

    internal static IEnumerable<FolderTreeNode> Flatten(IEnumerable<FolderTreeNode> nodes)
    {
        foreach (var node in nodes)
        {
            yield return node;
            foreach (var child in Flatten(node.Children))
            {
                yield return child;
            }
        }
    }

    internal static bool PathsEqual(string? left, string? right)
    {
        return !string.IsNullOrWhiteSpace(left) &&
            !string.IsNullOrWhiteSpace(right) &&
            string.Equals(Path.GetFullPath(left), Path.GetFullPath(right), StringComparison.OrdinalIgnoreCase);
    }

    internal static System.Windows.Media.Imaging.BitmapSource MakeFlipSource(int width, int height, Func<int, int, uint> pixel)
    {
        var pixels = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                BitConverter.GetBytes(pixel(x, y)).CopyTo(pixels, ((y * width) + x) * 4);
            }
        }

        return System.Windows.Media.Imaging.BitmapSource.Create(width, height, 96, 96, System.Windows.Media.PixelFormats.Bgra32, null, pixels, width * 4);
    }

    internal static uint ReadFlipPixel(System.Windows.Media.Imaging.BitmapSource image, int x, int y)
    {
        var converted = new System.Windows.Media.Imaging.FormatConvertedBitmap(image, System.Windows.Media.PixelFormats.Bgra32, null, 0);
        var pixel = new byte[4];
        converted.CopyPixels(new System.Windows.Int32Rect(x, y, 1, 1), pixel, 4, 0);
        return BitConverter.ToUInt32(pixel, 0);
    }

    internal static int[] ScrollTestRows(int count, int seed)
    {
        var rng = new Random(seed);
        return Enumerable.Range(0, count).Select(_ => rng.Next()).ToArray();
    }

    internal static System.Drawing.Bitmap ScrollTestBitmap(int width, int height, int seed)
    {
        var rng = new Random(seed);
        var bitmap = new System.Drawing.Bitmap(width, height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                bitmap.SetPixel(x, y, System.Drawing.Color.FromArgb(255, rng.Next(256), rng.Next(256), rng.Next(256)));
            }
        }

        return bitmap;
    }

    internal static void AssertTrue(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }

    internal static void AssertIntEqual(int expected, int actual, string label)
    {
        if (expected != actual)
        {
            throw new InvalidOperationException($"Expected {label} {expected}, got {actual}.");
        }
    }

    internal static void AssertFileOrder(
        IReadOnlyList<string> expectedNames,
        IReadOnlyList<CaptureImageFile> actual,
        string label)
    {
        var actualNames = actual.Select(file => file.FileName).ToArray();
        if (!expectedNames.SequenceEqual(actualNames, StringComparer.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"Expected {label} [{string.Join(", ", expectedNames)}], got [{string.Join(", ", actualNames)}].");
        }
    }

    internal static void AssertEqual(WindowCaptureTarget expected, WindowCaptureTarget? actual)
    {
        if (actual is null)
        {
            throw new InvalidOperationException($"Expected {expected.Title}, got no target.");
        }

        if (actual.Value.Hwnd != expected.Hwnd || actual.Value.Bounds != expected.Bounds || actual.Value.Title != expected.Title)
        {
            throw new InvalidOperationException($"Expected {expected.Title}, got {actual.Value.Title}.");
        }
    }
}
