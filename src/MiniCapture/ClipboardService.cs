using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media.Imaging;
using MiniCapture.Resources;
using DrawingBitmap = System.Drawing.Bitmap;
using FormsClipboard = System.Windows.Forms.Clipboard;
using WpfClipboard = System.Windows.Clipboard;

namespace MiniCapture;

internal static class ClipboardService
{
    private const int ClipboardCannotOpenHResult = unchecked((int)0x800401D0);

    /// <summary>Waits about 12 s for a clipboard held by another app, without blocking the calling (UI) thread.</summary>
    /// <exception cref="InvalidOperationException">The clipboard stayed busy; the message says so and names the holder when known.</exception>
    public static async Task SetTextAsync(string text)
    {
        try
        {
            await SetTextAsync(text, t => RunOnStaThreadAsync(() => WpfClipboard.SetText(t)), Task.Delay, maxAttempts: 10);
        }
        catch (COMException ex) when (ex.HResult == ClipboardCannotOpenHResult)
        {
            var holder = GetClipboardHolderName();
            throw new InvalidOperationException(
                holder is null ? Strings.Clipboard_Busy : string.Format(Strings.Clipboard_BusyHolder, holder),
                ex);
        }
    }

    public static void SetImage(BitmapSource image)
    {
        using var bitmap = CreateClipboardBitmap(image);
        FormsClipboard.SetImage(bitmap);
    }

    /// <summary>Like <see cref="SetImage"/>, plus a "PNG" format so apps that understand it keep the transparency.</summary>
    public static void SetImageWithAlpha(BitmapSource image)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        var png = new MemoryStream();
        encoder.Save(png);
        png.Position = 0;

        var data = new System.Windows.DataObject();
        data.SetData("PNG", png);
        data.SetImage(image);
        WpfClipboard.SetDataObject(data, true);
    }

    internal static DrawingBitmap CreateClipboardBitmap(BitmapSource image)
    {
        ArgumentNullException.ThrowIfNull(image);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));

        using var stream = new MemoryStream();
        encoder.Save(stream);
        stream.Position = 0;

        using var decoded = new DrawingBitmap(stream);
        return new DrawingBitmap(decoded);
    }

    internal static async Task SetTextAsync(
        string text,
        Func<string, Task> setText,
        Func<TimeSpan, Task> delay,
        int maxAttempts)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maxAttempts, 1);

        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await setText(text);
                return;
            }
            catch (COMException ex) when (
                ex.HResult == ClipboardCannotOpenHResult &&
                attempt < maxAttempts)
            {
                await delay(TimeSpan.FromMilliseconds(50 * attempt));
            }
        }
    }

    // WPF's clipboard calls sleep and retry for about a second while another app holds the clipboard,
    // so on the UI thread each attempt freezes the app. They need an STA thread; a new one per attempt is enough for a rare click.
    internal static Task RunOnStaThreadAsync(Action action)
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                action();
                completion.SetResult();
            }
            catch (Exception ex)
            {
                completion.SetException(ex);
            }
        })
        {
            IsBackground = true,
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return completion.Task;
    }

    private static string? GetClipboardHolderName()
    {
        var window = GetOpenClipboardWindow();
        if (window == IntPtr.Zero || GetWindowThreadProcessId(window, out var processId) == 0)
        {
            return null;
        }

        try
        {
            using var process = Process.GetProcessById((int)processId);
            return process.ProcessName;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            return null;
        }
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetOpenClipboardWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
}
