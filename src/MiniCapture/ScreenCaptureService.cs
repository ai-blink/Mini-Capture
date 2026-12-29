using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using FormsScreen = System.Windows.Forms.Screen;
using MiniCapture.Resources;

namespace MiniCapture;

public static class ScreenCaptureService
{
    public static Bitmap CopyFullScreen()
    {
        return CopyRegion(GetVirtualScreenBounds());
    }

    private static readonly TimeSpan WindowRenderTimeout = TimeSpan.FromMilliseconds(1500);

    public static async Task<string> CaptureWindowAsync(WindowCaptureTarget target)
    {
        // Render the window itself so excluded/overlapping windows on top of it are not captured.
        using var rendered = await TryRenderWindowAsync(target);
        return rendered is null ? CaptureRegion(target.Bounds) : SaveBitmap(rendered);
    }

    /// <summary>
    /// PrintWindow waits for the target app to paint, so it runs off the UI thread with a timeout;
    /// a hung target yields null (caller falls back to a screen copy) instead of freezing Mini Capture.
    /// </summary>
    public static async Task<Bitmap?> TryRenderWindowAsync(WindowCaptureTarget target)
    {
        var render = Task.Run(() => NativeWindowApi.TryRenderWindow(target.Hwnd, target.Bounds));
        if (await Task.WhenAny(render, Task.Delay(WindowRenderTimeout)) == render)
        {
            return await render;
        }

        _ = render.ContinueWith(late => late.Result?.Dispose(), TaskContinuationOptions.OnlyOnRanToCompletion);
        return null;
    }

    public static string SaveBitmap(Bitmap bitmap)
    {
        var filePath = CreateCapturePath(DateTime.Now);
        bitmap.Save(filePath, ImageFormat.Png);
        return filePath;
    }

    public static string CaptureRegion(Rectangle region)
    {
        using var bitmap = CopyRegion(region);
        return SaveBitmap(bitmap);
    }

    public static Bitmap CopyRegion(Rectangle region)
    {
        if (region.Width <= 0 || region.Height <= 0)
        {
            throw new InvalidOperationException(Strings.Capture_Error_TooSmall);
        }

        var bitmap = new Bitmap(region.Width, region.Height, PixelFormat.Format32bppArgb);
        try
        {
            using var graphics = Graphics.FromImage(bitmap);
            graphics.CopyFromScreen(region.Left, region.Top, 0, 0, region.Size, CopyPixelOperation.SourceCopy);
            return bitmap;
        }
        catch
        {
            bitmap.Dispose();
            throw;
        }
    }

    public static ScreenCaptureSnapshot CaptureSnapshot()
    {
        var bounds = GetVirtualScreenBounds();
        var bitmap = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format32bppArgb);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.CopyFromScreen(bounds.Left, bounds.Top, 0, 0, bounds.Size, CopyPixelOperation.SourceCopy);
        return new ScreenCaptureSnapshot(bounds, bitmap);
    }

    public static string SaveSnapshotRegion(ScreenCaptureSnapshot snapshot, Rectangle region)
    {
        var clipped = Rectangle.Intersect(region, snapshot.Bounds);
        if (clipped.Width <= 0 || clipped.Height <= 0)
        {
            throw new InvalidOperationException(Strings.Capture_Error_OutsideFrozen);
        }

        var sourceRegion = new Rectangle(
            clipped.Left - snapshot.Bounds.Left,
            clipped.Top - snapshot.Bounds.Top,
            clipped.Width,
            clipped.Height);

        var filePath = CreateCapturePath(DateTime.Now);
        using var bitmap = new Bitmap(clipped.Width, clipped.Height, PixelFormat.Format32bppArgb);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.DrawImage(
            snapshot.Bitmap,
            new Rectangle(0, 0, clipped.Width, clipped.Height),
            sourceRegion,
            GraphicsUnit.Pixel);
        bitmap.Save(filePath, ImageFormat.Png);
        return filePath;
    }

    public static Rectangle GetVirtualScreenBounds()
    {
        var screens = FormsScreen.AllScreens;
        if (screens.Length == 0)
        {
            throw new InvalidOperationException(Strings.Capture_Error_NoScreen);
        }

        var bounds = screens[0].Bounds;
        for (var i = 1; i < screens.Length; i++)
        {
            bounds = Rectangle.Union(bounds, screens[i].Bounds);
        }

        return bounds;
    }

    private static string CreateCapturePath(DateTime timestamp)
    {
        var directory = SettingsPathHelper.CaptureDirectoryFor(timestamp);
        Directory.CreateDirectory(directory);

        for (var attempt = 0; attempt < 100; attempt++)
        {
            var suffix = attempt == 0 ? string.Empty : $"_{attempt:00}";
            var fileName = $"{timestamp:yyyyMMdd_HHmmss_fff}{suffix}.png";
            var path = Path.Combine(directory, fileName);
            if (!File.Exists(path))
            {
                return path;
            }
        }

        throw new IOException(Strings.Capture_Error_NoUniqueName);
    }
}
