using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using Microsoft.Win32.SafeHandles;
using WpfCursor = System.Windows.Input.Cursor;

namespace MiniCapture;

/// <summary>Magnifier mouse cursors with a + / - inside the lens; the hot spot is the lens centre so a click lands where the lens points.</summary>
internal static class ZoomCursors
{
    private const int Size = 32;
    private const int HotSpot = 13;

    private static readonly Lazy<WpfCursor?> ZoomInCursor = new(() => Create(plus: true));
    private static readonly Lazy<WpfCursor?> ZoomOutCursor = new(() => Create(plus: false));

    /// <summary>Null when the cursor cannot be built; callers fall back to the cross cursor.</summary>
    public static WpfCursor? ZoomIn => ZoomInCursor.Value;

    public static WpfCursor? ZoomOut => ZoomOutCursor.Value;

    private static WpfCursor? Create(bool plus)
    {
        try
        {
            using var bitmap = new Bitmap(Size, Size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (var graphics = Graphics.FromImage(bitmap))
            {
                graphics.SmoothingMode = SmoothingMode.AntiAlias;
                graphics.Clear(Color.Transparent);
                const float radius = 9;
                var lens = new RectangleF(HotSpot - radius, HotSpot - radius, radius * 2, radius * 2);

                // White outline first so the cursor stays visible on dark and light images.
                using (var halo = new Pen(Color.White, 5.5f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                {
                    graphics.DrawEllipse(halo, lens);
                    graphics.DrawLine(halo, HotSpot + 6.5f, HotSpot + 6.5f, Size - 4, Size - 4);
                }

                using (var ink = new Pen(Color.FromArgb(255, 25, 40, 60), 2.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                using (var handle = new Pen(Color.FromArgb(255, 25, 40, 60), 3.4f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                {
                    graphics.FillEllipse(new SolidBrush(Color.FromArgb(70, 255, 255, 255)), lens);
                    graphics.DrawEllipse(ink, lens);
                    graphics.DrawLine(handle, HotSpot + 6.5f, HotSpot + 6.5f, Size - 4, Size - 4);
                    graphics.DrawLine(ink, HotSpot - 4.5f, HotSpot, HotSpot + 4.5f, HotSpot);
                    if (plus)
                    {
                        graphics.DrawLine(ink, HotSpot, HotSpot - 4.5f, HotSpot, HotSpot + 4.5f);
                    }
                }
            }

            var icon = bitmap.GetHicon();
            try
            {
                if (!GetIconInfo(icon, out var info))
                {
                    return null;
                }

                info.IsIcon = false;
                info.HotspotX = HotSpot;
                info.HotspotY = HotSpot;
                var cursorHandle = CreateIconIndirect(ref info);
                DeleteObject(info.ColorBitmap);
                DeleteObject(info.MaskBitmap);
                return cursorHandle == IntPtr.Zero ? null : CursorInteropHelper.Create(new SafeCursorHandle(cursorHandle));
            }
            finally
            {
                DestroyIcon(icon);
            }
        }
        catch (Exception)
        {
            return null;
        }
    }

    private sealed class SafeCursorHandle : SafeHandleZeroOrMinusOneIsInvalid
    {
        public SafeCursorHandle(IntPtr handle)
            : base(ownsHandle: true) => SetHandle(handle);

        protected override bool ReleaseHandle() => DestroyIcon(handle);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IconInfo
    {
        [MarshalAs(UnmanagedType.Bool)]
        public bool IsIcon;
        public int HotspotX;
        public int HotspotY;
        public IntPtr MaskBitmap;
        public IntPtr ColorBitmap;
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetIconInfo(IntPtr icon, out IconInfo info);

    [DllImport("user32.dll")]
    private static extern IntPtr CreateIconIndirect(ref IconInfo info);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr icon);

    [DllImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteObject(IntPtr handle);
}
