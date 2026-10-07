using System.Windows;
using MiniCapture.Resources;

namespace MiniCapture;

// Whole-image flip and resize (UX rework S2c-1); same undo/commit pattern as RotateImage.
public partial class ViewerWindow
{
    private void OnFlipHorizontalClick(object sender, RoutedEventArgs e) => FlipImage(horizontal: true);

    private void OnFlipVerticalClick(object sender, RoutedEventArgs e) => FlipImage(horizontal: false);

    private void FlipImage(bool horizontal)
    {
        if (_editableImage is null)
        {
            return;
        }

        PushUndoSnapshot();
        CommitAnnotationsToBitmap(Strings.Viewer_Status_CommittedBeforeEdit);
        var flipped = ImageTransformService.Flip(ConvertToPbgra32(_editableImage), horizontal);
        SetEditableImage(flipped, horizontal ? Strings.Viewer_Status_FlippedH : Strings.Viewer_Status_FlippedV);
    }

    private void OnResizeImageClick(object sender, RoutedEventArgs e)
    {
        if (_editableImage is null)
        {
            return;
        }

        var dialog = new ResizeImageDialog(_editableImage.PixelWidth, _editableImage.PixelHeight) { Owner = this };
        if (dialog.ShowDialog() != true ||
            (dialog.ResultWidth == _editableImage.PixelWidth && dialog.ResultHeight == _editableImage.PixelHeight))
        {
            return;
        }

        PushUndoSnapshot();
        CommitAnnotationsToBitmap(Strings.Viewer_Status_CommittedBeforeEdit);
        var resized = ImageTransformService.Resize(ConvertToPbgra32(_editableImage), dialog.ResultWidth, dialog.ResultHeight, dialog.Sharp);
        SetEditableImage(resized, string.Format(Strings.Viewer_Status_Resized, dialog.ResultWidth, dialog.ResultHeight));
    }
}
