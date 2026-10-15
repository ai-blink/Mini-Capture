using System.Windows;
using System.Windows.Controls;
using WpfButton = System.Windows.Controls.Button;
using WpfHorizontalAlignment = System.Windows.HorizontalAlignment;
using WpfPanel = System.Windows.Controls.Panel;

namespace MiniCapture;

// Advanced editor layout: a menu bar, a vertical toolbox on the left and a dock on the right. The tool buttons are the same
// elements as in the ribbon (same names, handlers and highlight code); they are moved into the toolbox while the advanced
// mode is on and put back at their old ribbon positions when it is off, so nothing is duplicated.
public partial class ViewerWindow
{
    private readonly List<(WpfButton Button, WpfPanel Parent, int Index)> _toolboxOrigins = [];
    private readonly Dictionary<WpfButton, (WpfHorizontalAlignment Alignment, Thickness Margin)> _toolboxLooks = [];

    // Order of the toolbox: view/select, drawing, mosaic/fill/mask, crop.
    private WpfButton[] ToolboxButtons =>
    [
        PanToolButton, SelectToolButton, PixelSelectToolButton,
        PenToolButton, LineToolButton, ArrowToolButton, RectangleToolButton, EllipseToolButton, TextToolButton,
        MosaicToolButton, SeedFillToolButton, MaskToolButton, BackgroundRemoveToolButton, FilterToolButton, PixelPenToolButton,
        ZoomInToolButton, ZoomOutToolButton,
        CropToolButton
    ];

    private void ApplyAdvancedChrome()
    {
        if (_toolboxOrigins.Count == 0)
        {
            foreach (var button in ToolboxButtons)
            {
                if (button.Parent is WpfPanel parent)
                {
                    _toolboxOrigins.Add((button, parent, parent.Children.IndexOf(button)));
                    _toolboxLooks[button] = (button.HorizontalAlignment, button.Margin);
                }
            }
        }

        if (_advancedMode)
        {
            foreach (var (button, parent, _) in _toolboxOrigins)
            {
                parent.Children.Remove(button);
                AdvancedToolboxPanel.Children.Remove(button);
            }

            // Equal cells: the buttons size to their label, which left the two columns ragged (long English names).
            foreach (var button in ToolboxButtons)
            {
                button.HorizontalAlignment = WpfHorizontalAlignment.Stretch;
                button.Margin = new Thickness(2);
                AdvancedToolboxPanel.Children.Add(button);
            }
        }
        else
        {
            foreach (var (button, _, _) in _toolboxOrigins)
            {
                AdvancedToolboxPanel.Children.Remove(button);
                if (_toolboxLooks.TryGetValue(button, out var look))
                {
                    button.HorizontalAlignment = look.Alignment;
                    button.Margin = look.Margin;
                }
            }

            // Re-insert in ascending original order so every index is valid again.
            foreach (var (button, parent, index) in _toolboxOrigins.OrderBy(origin => origin.Index))
            {
                if (!parent.Children.Contains(button))
                {
                    parent.Children.Insert(Math.Min(index, parent.Children.Count), button);
                }
            }
        }

        var visibility = _advancedMode ? Visibility.Visible : Visibility.Collapsed;
        AdvancedMenuBar.Visibility = visibility;
        // Save and the copy buttons live in the ribbon in the simple layout; the advanced layout has no ribbon, so the header carries them.
        HeaderFileActions.Visibility = visibility;
        HeaderSimpleActions.Visibility = _advancedMode ? Visibility.Collapsed : Visibility.Visible;
        AdvancedToolbox.Visibility = visibility;
        // The menu bar replaces the ribbon in the advanced layout; every ribbon action is reachable from a menu.
        RibbonGroupsPanel.Visibility = _advancedMode ? Visibility.Collapsed : Visibility.Visible;
        ApplyLibraryForMode();
        UpdateAdvancedDock();
    }

    private void UpdateAdvancedDock()
    {
        if (_advancedMode)
        {
            EnsureAdvancedDockBuilt();
        }

        AdvancedDock.Visibility = _advancedMode ? Visibility.Visible : Visibility.Collapsed;
    }
}
