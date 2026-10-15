using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using MiniCapture.Resources;
using WpfButton = System.Windows.Controls.Button;

namespace MiniCapture;

// "Select area" is one toolbox button; which kind of selection (region, mask, background removal) is chosen in the settings row.
// The three tools stay separate tools underneath (their own state and shortcuts M / Q / K); only the entry point is shared.
// The "?" / F1 overlay lists the shortcuts straight from the real key map, so it cannot drift from it.
public partial class ViewerWindow
{
    private ViewerEditTool _lastSelectionTool = ViewerEditTool.PixelSelect;

    private static bool IsSelectionKindTool(ViewerEditTool tool) =>
        tool is ViewerEditTool.PixelSelect or ViewerEditTool.Mask or ViewerEditTool.BackgroundRemove;

    private void OnSelectionKindClick(object sender, RoutedEventArgs e)
    {
        if (sender is WpfButton { Tag: string tag } && Enum.TryParse<ViewerEditTool>(tag, out var tool))
        {
            SetEditTool(tool);
        }
    }

    private void UpdateSelectionKindGroup()
    {
        var shows = IsSelectionKindTool(_editTool);
        SelectionKindGroup.Visibility = shows ? Visibility.Visible : Visibility.Collapsed;
        if (!shows)
        {
            return;
        }

        _lastSelectionTool = _editTool;
        SelectionKindMaskButton.Visibility = _advancedMode ? Visibility.Visible : Visibility.Collapsed;
        foreach (var button in SelectionKindGroup.Children.OfType<WpfButton>())
        {
            SetViewButtonState(button, string.Equals(button.Tag as string, _editTool.ToString(), StringComparison.Ordinal));
        }
    }

    // ---- shortcut help overlay ------------------------------------------------------------------------------------

    private void OnShortcutHelpOverlayClick(object sender, MouseButtonEventArgs e)
    {
        ToggleShortcutHelp();
        e.Handled = true;
    }

    private void OnShortcutHelpCardClick(object sender, MouseButtonEventArgs e) => e.Handled = true;

    private void ToggleShortcutHelp()
    {
        if (ShortcutHelpOverlay.Visibility == Visibility.Visible)
        {
            ShortcutHelpOverlay.Visibility = Visibility.Collapsed;
            return;
        }

        BuildShortcutHelp();
        ShortcutHelpOverlay.Visibility = Visibility.Visible;
    }

    private WpfButton? ToolButtonFor(ViewerEditTool tool) => tool switch
    {
        ViewerEditTool.Pan => PanToolButton,
        ViewerEditTool.Select => SelectToolButton,
        ViewerEditTool.PixelSelect => PixelSelectToolButton,
        ViewerEditTool.Rectangle => RectangleToolButton,
        ViewerEditTool.Ellipse => EllipseToolButton,
        ViewerEditTool.Mosaic => MosaicToolButton,
        ViewerEditTool.Text => TextToolButton,
        ViewerEditTool.Pen => PenToolButton,
        ViewerEditTool.Arrow => ArrowToolButton,
        ViewerEditTool.Line => LineToolButton,
        ViewerEditTool.SeedFill => SeedFillToolButton,
        ViewerEditTool.Mask => MaskToolButton,
        ViewerEditTool.BackgroundRemove => BackgroundRemoveToolButton,
        ViewerEditTool.ZoomIn => ZoomInToolButton,
        ViewerEditTool.ZoomOut => ZoomOutToolButton,
        ViewerEditTool.PixelPen => PixelPenToolButton,
        ViewerEditTool.Filter => FilterToolButton,
        _ => null
    };

    private void BuildShortcutHelp()
    {
        ShortcutHelpRows.Children.Clear();
        Key[] toolKeys = [Key.V, Key.M, Key.Q, Key.K, Key.H, Key.R, Key.E, Key.A, Key.L, Key.T, Key.P, Key.B, Key.G, Key.I, Key.D, Key.Z, Key.X];
        foreach (var key in toolKeys)
        {
            if (!TryGetToolShortcut(key, out var tool) || (!_advancedMode && IsAdvancedOnlyTool(tool)))
            {
                continue;
            }

            if (ToolButtonFor(tool) is { } button)
            {
                AddShortcutHelpRow(key.ToString(), System.Windows.Automation.AutomationProperties.GetName(button));
            }
        }

        AddShortcutHelpRow("Ctrl+Z", Strings.Viewer_Undo);
        AddShortcutHelpRow("Ctrl+Y", Strings.Viewer_Redo);
        AddShortcutHelpRow("Ctrl+S", Strings.Viewer_Save);
        AddShortcutHelpRow("Ctrl+C", Strings.Viewer_Copy);
        AddShortcutHelpRow("Ctrl+X", Strings.Viewer_Cut);
        AddShortcutHelpRow("Ctrl+V", Strings.Viewer_Paste);
    }

    private void AddShortcutHelpRow(string keys, string name)
    {
        var row = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, Width = 270, Margin = new Thickness(0, 2, 0, 2) };
        row.Children.Add(new TextBlock
        {
            Width = 84,
            FontSize = 12,
            FontWeight = FontWeights.SemiBold,
            Foreground = ThemeBrush("ViewerAccentBrush"),
            Text = keys
        });
        row.Children.Add(new TextBlock
        {
            FontSize = 12,
            Foreground = ThemeBrush("ViewerTextBrush"),
            Text = name
        });
        ShortcutHelpRows.Children.Add(row);
    }
}
