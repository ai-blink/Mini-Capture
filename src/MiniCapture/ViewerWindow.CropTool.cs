using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using IOPath = System.IO.Path;
using WpfBinding = System.Windows.Data.Binding;
using WpfBrushes = System.Windows.Media.Brushes;
using WpfClipboard = System.Windows.Clipboard;
using WpfPoint = System.Windows.Point;
using WpfRect = System.Windows.Rect;
using WpfColor = System.Windows.Media.Color;
using WpfCursors = System.Windows.Input.Cursors;
using WpfEllipse = System.Windows.Shapes.Ellipse;
using WpfFlowDirection = System.Windows.FlowDirection;
using WpfPath = System.Windows.Shapes.Path;
using WpfPen = System.Windows.Media.Pen;
using WpfRectangle = System.Windows.Shapes.Rectangle;
using WpfShape = System.Windows.Shapes.Shape;
using MiniCapture.Resources;

namespace MiniCapture;

public partial class ViewerWindow
{
    private void OnCropToolClick(object sender, RoutedEventArgs e)
    {
        if (_editableImage is null)
        {
            SetViewerStatus(Strings.Viewer_Status_NothingToCrop);
            return;
        }

        if (_isCropMode)
        {
            CloseCropMode();
            SetViewerStatus(Strings.Viewer_Status_CropCancelled);
            return;
        }

        FinishLine(closed: false);
        _isCropMode = true;
        _editTool = ViewerEditTool.Pan;
        SelectAnnotation(null);
        ResetCropControls();
        CropPanel.Visibility = Visibility.Visible;
        UpdateToolButtons();
        RenderAnnotations();
        SetViewerStatus(Strings.Viewer_Status_CropStarted);
    }

    private void OnCropValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_isUpdatingCropControls || !_isCropMode)
        {
            return;
        }

        SynchronizeCropControls();
        RenderAnnotations();
    }

    private void OnCropTextLostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        ApplyCropTextValue(sender as System.Windows.Controls.TextBox);
    }

    private void OnCropTextPreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key != Key.Enter)
        {
            return;
        }

        ApplyCropTextValue(sender as System.Windows.Controls.TextBox);
        e.Handled = true;
    }

    private void OnCancelCropClick(object sender, RoutedEventArgs e)
    {
        CloseCropMode();
        SetViewerStatus(Strings.Viewer_Status_CropCancelled);
    }

    private void OnApplyCropClick(object sender, RoutedEventArgs e)
    {
        ApplyCrop();
    }
}
