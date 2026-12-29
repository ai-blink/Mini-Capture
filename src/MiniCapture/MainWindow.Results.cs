using System.IO;
using MiniCapture.Resources;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.ComponentModel;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using WpfBrushes = System.Windows.Media.Brushes;
using WpfPoint = System.Windows.Point;
using WpfToolTip = System.Windows.Controls.ToolTip;

namespace MiniCapture;

public partial class MainWindow
{
    private int _resultElapsedMilliseconds;

    private void ShowCaptureResult(string path)
    {
        _lastCapturePath = path;
        ResultPathText.Text = System.IO.Path.GetFileName(path);
        ResultPathText.ToolTip = path;
        AutomationProperties.SetName(ResultPathText, path);
        AutomationProperties.SetName(CaptureButton, string.Format(Strings.Main_SavedName, path));
        LoadResultThumbnail(path);
        StatusPopup.IsOpen = false;
        UpdatePopupPlacement();
        ResultPopup.VerticalOffset = 58; // back to the default spot; the card can be dragged from there
        ResultPopup.IsOpen = true;
        StartResultAutoClose();
    }

    private void LoadResultThumbnail(string path)
    {
        ResultThumb.Source = null;
        ResultMetaText.Text = string.Empty;
        try
        {
            using var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var size = Math.Max(1, stream.Length / 1024);
            var frame = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).Frames[0];
            ResultMetaText.Text = $"{frame.PixelWidth} × {frame.PixelHeight} · {size:N0} KB";
            stream.Position = 0;
            var thumb = new BitmapImage();
            thumb.BeginInit();
            thumb.CacheOption = BitmapCacheOption.OnLoad;
            thumb.DecodePixelWidth = 660; // 2x of the 330 px preview area, sharp on high-DPI
            thumb.StreamSource = stream;
            thumb.EndInit();
            thumb.Freeze();
            ResultThumb.Source = thumb;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or InvalidOperationException or System.Runtime.InteropServices.ExternalException)
        {
            // The card still works without a preview.
        }

        if (_resultNote is not null)
        {
            ResultMetaText.Text = string.IsNullOrEmpty(ResultMetaText.Text) ? _resultNote : $"{ResultMetaText.Text} · {_resultNote}";
            _resultNote = null;
        }
    }

    // The card closes itself after a while; the bar and the caption show the time left.
    private void StartResultAutoClose()
    {
        _resultElapsedMilliseconds = 0;
        ((System.Windows.Media.ScaleTransform)ResultTimeBar.RenderTransform).ScaleX = 1;
        ResultCloseText.Text = string.Format(Strings.Main_Result_AutoClose, ResultAutoCloseMilliseconds / 1000);
        _resultCloseTimer.Tick -= OnResultCloseTick;
        _resultCloseTimer.Tick += OnResultCloseTick;
        _resultCloseTimer.Start();
    }

    private void OnResultCloseTick(object? sender, EventArgs e)
    {
        if (!ResultPopup.IsOpen)
        {
            _resultCloseTimer.Stop();
            return;
        }

        var bar = (System.Windows.Media.ScaleTransform)ResultTimeBar.RenderTransform;
        _resultElapsedMilliseconds += (int)_resultCloseTimer.Interval.TotalMilliseconds;
        bar.ScaleX = Math.Clamp(1 - ((double)_resultElapsedMilliseconds / ResultAutoCloseMilliseconds), 0, 1);
        ResultCloseText.Text = string.Format(Strings.Main_Result_AutoClose, (int)Math.Ceiling((ResultAutoCloseMilliseconds - _resultElapsedMilliseconds) / 1000.0));
        if (_resultElapsedMilliseconds >= ResultAutoCloseMilliseconds)
        {
            _resultCloseTimer.Stop();
            ResultPopup.IsOpen = false;
        }
    }

    private void ShowStatus(string message)
    {
        StatusText.Text = message;
        StatusText.Foreground = WpfBrushes.White;
        AutomationProperties.SetName(StatusText, message);
        StatusPopup.IsOpen = true;
        _statusTimer.Stop();
        _statusTimer.Start();
    }

    private void OnOpenFileClick(object sender, RoutedEventArgs e)
    {
        if (_lastCapturePath is not null)
        {
            ShellService.OpenFile(_lastCapturePath);
        }
    }

    private void OnOpenFolderClick(object sender, RoutedEventArgs e)
    {
        if (_lastCapturePath is not null)
        {
            ShellService.OpenContainingFolder(_lastCapturePath);
        }
    }

    private void OnOpenViewerClick(object sender, RoutedEventArgs e)
    {
        if (_lastCapturePath is not null)
        {
            OpenInternalViewer(_lastCapturePath);
        }
    }

    private async void OnCopyPathClick(object sender, RoutedEventArgs e)
    {
        if (_lastCapturePath is null)
        {
            return;
        }

        try
        {
            ShowStatus(Strings.Main_Status_PathCopying);
            await ClipboardService.SetTextAsync(_lastCapturePath);
            ShowStatus(Strings.Main_Status_PathCopied);
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            ShowStatus(string.Format(Strings.Main_Status_PathCopyFailed, ex.Message));
        }
    }

    private void OnCopyImageClick(object sender, RoutedEventArgs e)
    {
        if (_lastCapturePath is null || !File.Exists(_lastCapturePath))
        {
            return;
        }

        try
        {
            using var stream = File.Open(_lastCapturePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.StreamSource = stream;
            image.EndInit();
            image.Freeze();
            ClipboardService.SetImage(image);
            ShowStatus(Strings.Main_Status_ImageCopied);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or InvalidOperationException or System.Runtime.InteropServices.ExternalException)
        {
            ShowStatus(string.Format(Strings.Main_Status_ImageCopyFailed, ex.Message));
        }
    }

    private void OnDismissResultClick(object sender, RoutedEventArgs e)
    {
        ResultPopup.IsOpen = false;
    }

    public bool ConfirmViewerClose()
    {
        if (_viewerWindow is null)
        {
            return true;
        }

        if (_viewerWindow.HasUnsavedEdits)
        {
            _viewerWindow.Activate();
        }

        return _viewerWindow.ConfirmClose();
    }

    private void OpenInternalViewer(string? path)
    {
        if (_viewerWindow is null || !_viewerWindow.IsVisible)
        {
            _viewerWindow = new ViewerWindow(path);
            _viewerWindow.Closed += (_, _) => _viewerWindow = null;
            _viewerWindow.Show();
            _viewerWindow.RestoreAndActivate();
            return;
        }

        _viewerWindow.OpenImage(path);
    }
}
