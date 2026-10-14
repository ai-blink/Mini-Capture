using System.Windows;
using MiniCapture.Resources;

namespace MiniCapture;

// Simple/advanced editor mode (UX rework S2a). Simple hides only the specialist tools (Fill, Mask; Hand stays because it is the viewer's default tool); nothing is removed.
public partial class ViewerWindow
{
    private bool _advancedMode;

    private static bool IsAdvancedOnlyTool(ViewerEditTool tool) =>
        tool is ViewerEditTool.SeedFill or ViewerEditTool.Mask or ViewerEditTool.PixelPen;

    private void RestoreEditorMode(MiniCaptureSettings settings)
    {
        _advancedMode = settings.ViewerAdvancedMode ?? false;
        ApplyEditorMode();
    }

    private void SaveEditorMode(MiniCaptureSettings settings) => settings.ViewerAdvancedMode = _advancedMode;

    private void OnEditorModeClick(object sender, RoutedEventArgs e)
    {
        _advancedMode = !_advancedMode;
        ApplyEditorMode();
        var settings = MiniCaptureSettingsStore.Load();
        SaveEditorMode(settings);
        MiniCaptureSettingsStore.Save(settings, notify: false);
    }

    private void ApplyEditorMode()
    {
        var advanced = _advancedMode ? Visibility.Visible : Visibility.Collapsed;
        SeedFillToolButton.Visibility = advanced;
        MaskToolButton.Visibility = advanced;
        PixelPenToolButton.Visibility = advanced;
        EditorModeButton.Content = _advancedMode ? Strings.Viewer_Mode_Advanced : Strings.Viewer_Mode_Simple;
        ApplyAdvancedChrome();
        ApplyLayerPanelVisibility();
        RefreshLayers();

        if (!_advancedMode && IsAdvancedOnlyTool(_editTool))
        {
            SetEditTool(ViewerEditTool.Select);
        }
    }
}
