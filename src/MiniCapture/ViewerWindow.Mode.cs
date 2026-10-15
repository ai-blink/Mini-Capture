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

    private void OnSimpleModeClick(object sender, RoutedEventArgs e) => SetEditorMode(advanced: false);

    private void OnAdvancedModeClick(object sender, RoutedEventArgs e) => SetEditorMode(advanced: true);

    private void SetEditorMode(bool advanced)
    {
        if (advanced == _advancedMode)
        {
            return;
        }

        _advancedMode = advanced;
        ApplyEditorMode();
        var settings = MiniCaptureSettingsStore.Load();
        SaveEditorMode(settings);
        MiniCaptureSettingsStore.Save(settings, notify: false);
    }

    private void ApplyEditorMode()
    {
        var advanced = _advancedMode ? Visibility.Visible : Visibility.Collapsed;
        SeedFillToolButton.Visibility = advanced;
        PixelPenToolButton.Visibility = advanced;
        SimpleModeRadio.IsChecked = !_advancedMode;
        AdvancedModeRadio.IsChecked = _advancedMode;
        // The two click-to-zoom tools duplicate the zoom buttons next to them, so only the advanced toolbox carries them.
        ZoomInToolButton.Visibility = advanced;
        ZoomOutToolButton.Visibility = advanced;
        ApplyAdvancedChrome();
        ApplyLayerPanelVisibility();
        RefreshLayers();

        if (!_advancedMode && IsAdvancedOnlyTool(_editTool))
        {
            SetEditTool(ViewerEditTool.Select);
        }

        // Settings-row pieces that only exist in the advanced layout (mask kind, region<->mask bridge) follow the mode even when the tool stays.
        UpdateSelectionKindGroup();
        UpdateSelectionRefineGroup();
    }
}
