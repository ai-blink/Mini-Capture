using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MiniCapture.Resources;

namespace MiniCapture;

// Mask actions: operate on the current mask (softened by the feather slider). Every action pushes one undo snapshot and
// leaves the mask as it is, so several actions can be applied to the same area.
public partial class ViewerWindow
{
    private int _maskFeather;
    private int _maskActionOpacity = 100;

    private void OnMaskActionsClick(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu { PlacementTarget = (UIElement)sender, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        AddMaskActionItem(menu, Strings.Viewer_MaskAction_Fill, ApplyMaskFill);
        AddMaskActionItem(menu, Strings.Viewer_MaskAction_Transparent, ApplyMaskTransparent);
        AddMaskActionItem(menu, Strings.Viewer_MaskAction_Mosaic, ApplyMaskMosaic);
        AddMaskActionItem(menu, Strings.Viewer_MaskAction_RemoveBackground, () => _ = ApplyMaskRemoveBackgroundAsync());
        menu.Items.Add(new Separator());
        AddMaskActionItem(menu, Strings.Viewer_MaskAction_Copy, CopyMaskRegion);
        AddMaskActionItem(menu, Strings.Viewer_MaskAction_Cut, CutMaskRegion);
        menu.Items.Add(new Separator());
        AddMaskActionItem(menu, Strings.Viewer_MaskAction_SavePng, SaveMaskPng);
        menu.IsOpen = true;
    }

    private static void AddMaskActionItem(ContextMenu menu, string header, Action action)
    {
        var item = new MenuItem { Header = header };
        item.Click += (_, _) => action();
        menu.Items.Add(item);
    }

    private void OnMaskActionOptionChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (MaskFeatherSlider is null || MaskActionOpacitySlider is null || MaskFeatherText is null || MaskActionOpacityText is null)
        {
            return;
        }

        _maskFeather = Math.Clamp((int)Math.Round(MaskFeatherSlider.Value), 0, 8);
        _maskActionOpacity = Math.Clamp((int)Math.Round(MaskActionOpacitySlider.Value), 5, 100);
        MaskFeatherText.Text = $"{_maskFeather}px";
        MaskActionOpacityText.Text = $"{_maskActionOpacity}%";
    }

    // The mask softened by the feather radius; null (with a status message) when there is nothing to act on.
    private byte[]? GetMaskWeights()
    {
        if (!EnsureMask() || _mask is null || MaskOps.Count(_mask) == 0)
        {
            SetViewerStatus(Strings.Viewer_Status_MaskEmpty);
            return null;
        }

        return MaskOps.Feather(_mask, _maskWidth, _maskHeight, _maskFeather);
    }

    private void ApplyMaskPixels(byte[] weights, Action<byte[]> edit, string status)
    {
        if (_editableImage is null)
        {
            return;
        }

        var pixels = CopyBgra(_editableImage);
        edit(pixels);
        var bitmap = BitmapSource.Create(_maskWidth, _maskHeight, _editableImage.DpiX, _editableImage.DpiY, PixelFormats.Bgra32, null, pixels, _maskWidth * 4);
        PushUndoSnapshot();
        SetEditableImage(bitmap, status);
        // Mosaic objects show a patch cut from the old pixels; cut them again from the changed image.
        foreach (var mosaic in _annotations.Where(annotation => annotation.Kind == ViewerAnnotationKind.Mosaic))
        {
            RefreshAnnotationVisual(mosaic);
        }
    }

    private void ApplyMaskFill()
    {
        if (GetMaskWeights() is not { } weights)
        {
            return;
        }

        var alpha = (byte)Math.Round(_maskActionOpacity * 255 / 100.0);
        ApplyMaskPixels(weights, pixels => MaskExport.FillWeighted(pixels, weights, _selectedColor, alpha),
            string.Format(Strings.Viewer_Status_MaskFilled, MaskOps.Count(_mask!)));
    }

    private void ApplyMaskTransparent()
    {
        if (GetMaskWeights() is not { } weights)
        {
            return;
        }

        ApplyMaskPixels(weights, pixels => MaskExport.MakeTransparent(pixels, weights), Strings.Viewer_Status_MaskMadeTransparent);
    }

    // Mask = the user's hint for the subject; GrabCut finds the real outline and everything outside it becomes transparent.
    private bool _isRemovingBackground;

    private async Task ApplyMaskRemoveBackgroundAsync()
    {
        if (_isRemovingBackground || _editableImage is null || !EnsureMask() || _mask is null || MaskOps.Count(_mask) == 0)
        {
            SetViewerStatus(Strings.Viewer_Status_MaskEmpty);
            return;
        }

        _isRemovingBackground = true;
        SetViewerStatus(Strings.Viewer_Status_BackgroundRemoving);
        var image = _editableImage;
        var pixels = CopyBgra(image);
        var hint = (byte[])_mask.Clone();
        var width = _maskWidth;
        var height = _maskHeight;
        try
        {
            var subject = await Task.Run(() => BackgroundRemover.ExtractSubject(pixels, hint, width, height));
            if (subject is null)
            {
                SetViewerStatus(Strings.Viewer_Status_BackgroundRemoveFailed);
                return;
            }

            // The image may have been changed or replaced while GrabCut ran; apply only to the one it was computed for.
            if (!ReferenceEquals(image, _editableImage))
            {
                return;
            }

            for (var index = 0; index < subject.Length; index++)
            {
                subject[index] = (byte)(255 - subject[index]);
            }

            ApplyMaskPixels(subject, edit => MaskExport.MakeTransparent(edit, subject), Strings.Viewer_Status_BackgroundRemoved);
        }
        finally
        {
            _isRemovingBackground = false;
        }
    }

    private void ApplyMaskMosaic()
    {
        if (GetMaskWeights() is not { } weights || _editableImage is null)
        {
            return;
        }

        var patch = CopyBgra(CreateMosaicPatch(_editableImage, new Int32Rect(0, 0, _maskWidth, _maskHeight), _mosaicType, _mosaicBlockSize));
        ApplyMaskPixels(weights, pixels => MaskExport.BlendByMask(pixels, patch, weights), Strings.Viewer_Status_MaskMosaicked);
    }

    private bool TryCopyMaskRegion(byte[] weights)
    {
        var bounds = MaskOps.Bounds(weights, _maskWidth, _maskHeight);
        if (bounds is null)
        {
            SetViewerStatus(Strings.Viewer_Status_MaskEmpty);
            return false;
        }

        var region = bounds.Value;
        var cropped = MaskExport.CropToMask(CopyBgra(ComposeImageForExport()), weights, _maskWidth, region);
        var bitmap = BitmapSource.Create(region.Width, region.Height, 96, 96, PixelFormats.Bgra32, null, cropped, region.Width * 4);
        bitmap.Freeze();
        try
        {
            ClipboardService.SetImageWithAlpha(bitmap);
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.ExternalException)
        {
            SetViewerStatus(string.Format(Strings.Viewer_Status_RegionCopyFailed, ex.Message));
            return false;
        }

        SetViewerStatus(string.Format(Strings.Viewer_Status_MaskCopied, region.Width, region.Height));
        return true;
    }

    private void CopyMaskRegion()
    {
        if (GetMaskWeights() is { } weights)
        {
            TryCopyMaskRegion(weights);
        }
    }

    private void CutMaskRegion()
    {
        if (GetMaskWeights() is not { } weights || !TryCopyMaskRegion(weights))
        {
            return;
        }

        PushUndoSnapshot();
        CommitAnnotationsToBitmap(Strings.Viewer_Status_CommittedBeforeCut);
        if (_editableImage is null)
        {
            return;
        }

        var pixels = CopyBgra(_editableImage);
        MaskExport.MakeTransparent(pixels, weights);
        var bitmap = BitmapSource.Create(_maskWidth, _maskHeight, _editableImage.DpiX, _editableImage.DpiY, PixelFormats.Bgra32, null, pixels, _maskWidth * 4);
        SetEditableImage(bitmap, Strings.Viewer_Status_MaskCut);
    }

    // Deliberately a file dialog: a .png silently written into the capture folder would show up as a capture in the file
    // list, the date view and the search.
    private void SaveMaskPng()
    {
        if (GetMaskWeights() is not { } weights)
        {
            return;
        }

        var sourcePath = _currentFile?.Path;
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = Strings.Viewer_Mask_SaveDialogTitle,
            Filter = Strings.Viewer_Mask_SaveFilter,
            DefaultExt = ".png",
            AddExtension = true,
            OverwritePrompt = true,
            FileName = (string.IsNullOrEmpty(sourcePath) ? "image" : System.IO.Path.GetFileNameWithoutExtension(sourcePath)) + "_mask.png"
        };
        if (!string.IsNullOrEmpty(sourcePath) && System.IO.Path.GetDirectoryName(sourcePath) is { } folder)
        {
            dialog.InitialDirectory = folder;
        }

        if (dialog.ShowDialog(this) != true)
        {
            return;
        }

        try
        {
            File.WriteAllBytes(dialog.FileName, MaskExport.EncodeMaskGray8(weights, _maskWidth, _maskHeight));
            if (_maskPoints.Count > 0)
            {
                var sidecar = new
                {
                    width = _maskWidth,
                    height = _maskHeight,
                    points = _maskPoints.Select(point => new { x = Math.Round(point.X, 1), y = Math.Round(point.Y, 1) }).ToArray()
                };
                File.WriteAllText(System.IO.Path.ChangeExtension(dialog.FileName, ".json"), JsonSerializer.Serialize(sidecar));
            }

            SetViewerStatus(string.Format(Strings.Viewer_Status_MaskPngSaved, dialog.FileName));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            SetViewerStatus(string.Format(Strings.Viewer_Status_MaskPngFailed, ex.Message));
        }
    }
}
