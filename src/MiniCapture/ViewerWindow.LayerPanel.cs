using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MiniCapture.Resources;
using WpfImage = System.Windows.Controls.Image;
using WpfRectangle = System.Windows.Shapes.Rectangle;
using WpfTextBox = System.Windows.Controls.TextBox;

namespace MiniCapture;

public partial class ViewerWindow
{
    // ---- view ---------------------------------------------------------------------------------

    private void OnLayerToolClick(object sender, RoutedEventArgs e)
    {
        _layerPanelWanted = !_layerPanelWanted;
        RefreshLayers();
    }

    // Rebuilds the on-image visuals (position/opacity/visibility/order) and the panel rows from the model.
    private void RefreshLayers()
    {
        if (_editableImage is not null)
        {
            LayerCanvas.Width = _editableImage.PixelWidth;
            LayerCanvas.Height = _editableImage.PixelHeight;
        }

        var wanted = _layers.Select(layer => layer.Id).ToHashSet();
        foreach (var id in _layerVisuals.Keys.Where(id => !wanted.Contains(id)).ToList())
        {
            LayerCanvas.Children.Remove(_layerVisuals[id]);
            _layerVisuals.Remove(id);
        }

        for (var i = 0; i < _layers.Count; i++)
        {
            var layer = _layers[i];
            if (!_layerVisuals.TryGetValue(layer.Id, out var visual))
            {
                visual = new WpfImage { Stretch = Stretch.Fill, IsHitTestVisible = false };
                _layerVisuals[layer.Id] = visual;
                LayerCanvas.Children.Add(visual);
            }

            visual.Source = layer.Image;
            visual.Width = layer.Image.PixelWidth;
            visual.Height = layer.Image.PixelHeight;
            visual.Opacity = layer.Opacity;
            visual.Visibility = layer.Visible ? Visibility.Visible : Visibility.Collapsed;
            Canvas.SetLeft(visual, layer.X);
            Canvas.SetTop(visual, layer.Y);
            System.Windows.Controls.Panel.SetZIndex(visual, i);
        }

        UpdateLayerOutline();
        AnnotationOverlay.Visibility = _annotationsHidden ? Visibility.Hidden : Visibility.Visible;
        BuildLayerPanel();
        UpdateSaveButtons();
    }

    private void UpdateLayerOutline()
    {
        _layerOutline ??= new WpfRectangle
        {
            Stroke = new SolidColorBrush(System.Windows.Media.Color.FromRgb(25, 127, 120)),
            StrokeThickness = 2,
            StrokeDashArray = [4, 3],
            IsHitTestVisible = false
        };
        if (!LayerCanvas.Children.Contains(_layerOutline))
        {
            LayerCanvas.Children.Add(_layerOutline);
        }

        System.Windows.Controls.Panel.SetZIndex(_layerOutline, 1000);
        if (SelectedLayer is { } layer && LayerPanel.Visibility == Visibility.Visible)
        {
            _layerOutline.Width = layer.Image.PixelWidth;
            _layerOutline.Height = layer.Image.PixelHeight;
            Canvas.SetLeft(_layerOutline, layer.X);
            Canvas.SetTop(_layerOutline, layer.Y);
            _layerOutline.Visibility = Visibility.Visible;
        }
        else
        {
            _layerOutline.Visibility = Visibility.Collapsed;
        }
    }

    // Panel is advanced-editor only; it appears when the ribbon button is on or as soon as a layer exists.
    private void ApplyLayerPanelVisibility()
    {
        var show = _advancedMode && _editableImage is not null && (_layerPanelWanted || _layers.Count > 0);
        LayerPanel.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        LayerToolButton.Visibility = _advancedMode ? Visibility.Visible : Visibility.Collapsed;
        UpdateAdvancedDock();
    }

    private void BuildLayerPanel()
    {
        ApplyLayerPanelVisibility();
        if (LayerPanel.Visibility != Visibility.Visible)
        {
            return;
        }

        if (!_layerUiBuilt)
        {
            BuildLayerPanelFrame();
        }

        _syncingLayerUi = true;
        try
        {
            _layerRows!.Children.Clear();
            _layerRows.Children.Add(BuildFixedRow(Strings.Layers_Annotations, !_annotationsHidden, () =>
            {
                _annotationsHidden = !_annotationsHidden;
                RefreshLayers();
            }));
            for (var i = _layers.Count - 1; i >= 0; i--)
            {
                _layerRows.Children.Add(BuildLayerRow(_layers[i]));
            }

            _layerRows.Children.Add(BuildFixedRow(Strings.Layers_Background, null, null));

            var selected = SelectedLayer;
            _layerOpacitySlider!.IsEnabled = selected is not null;
            _layerOpacitySlider.Value = (selected?.Opacity ?? 1) * 100;
            _layerOpacityText!.Text = $"{(int)Math.Round((selected?.Opacity ?? 1) * 100)}%";
        }
        finally
        {
            _syncingLayerUi = false;
        }
    }

    private void BuildLayerPanelFrame()
    {
        _layerUiBuilt = true;
        var stack = new StackPanel { Margin = new Thickness(10), Width = 250 };
        LayerPanel.Child = stack;
        LayerPanel.Focusable = true;
        LayerPanel.PreviewKeyDown += OnLayerPanelKeyDown;

        var title = new TextBlock { Text = Strings.Viewer_Layers, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6) };
        title.SetResourceReference(TextBlock.ForegroundProperty, "ViewerTextBrush");
        stack.Children.Add(title);

        _layerRows = new StackPanel();
        stack.Children.Add(new ScrollViewer { MaxHeight = 220, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _layerRows });

        var order = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
        order.Children.Add(LayerButton("▲", Strings.Layers_Up, () => MoveSelectedLayer(1)));
        order.Children.Add(LayerButton("▼", Strings.Layers_Down, () => MoveSelectedLayer(-1)));
        order.Children.Add(LayerButton(Strings.Layers_Duplicate, null, DuplicateSelectedLayer));
        order.Children.Add(LayerButton(Strings.Layers_Delete, null, DeleteSelectedLayer));
        stack.Children.Add(order);
        stack.Children.Add(LayerButtonRow(LayerButton(Strings.Layers_MergeDown, null, MergeSelectedLayerDown)));

        var opacity = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
        var opacityLabel = new TextBlock { Text = Strings.Layers_Opacity, Width = 64, VerticalAlignment = VerticalAlignment.Center };
        opacityLabel.SetResourceReference(TextBlock.ForegroundProperty, "ViewerTextBrush");
        DockPanel.SetDock(opacityLabel, Dock.Left);
        _layerOpacityText = new TextBlock { Width = 38, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        _layerOpacityText.SetResourceReference(TextBlock.ForegroundProperty, "ViewerTextBrush");
        DockPanel.SetDock(_layerOpacityText, Dock.Right);
        _layerOpacitySlider = new Slider { Minimum = 0, Maximum = 100, SmallChange = 1, LargeChange = 10, VerticalAlignment = VerticalAlignment.Center };
        _layerOpacitySlider.ValueChanged += OnLayerOpacityChanged;
        opacity.Children.Add(opacityLabel);
        opacity.Children.Add(_layerOpacityText);
        opacity.Children.Add(_layerOpacitySlider);
        stack.Children.Add(opacity);

        // Position: hold-repeat arrows (1 px / 10 px), same behaviour as the region adjust panel.
        var move = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
        var moveLabel = new TextBlock { Text = Strings.Layers_Position, Width = 64, VerticalAlignment = VerticalAlignment.Center };
        moveLabel.SetResourceReference(TextBlock.ForegroundProperty, "ViewerTextBrush");
        move.Children.Add(moveLabel);
        move.Children.Add(NudgeButton("◀", -1, 0));
        move.Children.Add(NudgeButton("▶", 1, 0));
        move.Children.Add(NudgeButton("▲", 0, -1));
        move.Children.Add(NudgeButton("▼", 0, 1));
        _layerStepButton = LayerButton("1px", null, () =>
        {
            _layerNudgeStep = _layerNudgeStep == 1 ? 10 : 1;
            _layerStepButton!.Content = $"{_layerNudgeStep}px";
        });
        move.Children.Add(_layerStepButton);
        stack.Children.Add(move);

        var hint = new TextBlock { Text = Strings.Layers_Hint, FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };
        hint.SetResourceReference(TextBlock.ForegroundProperty, "ViewerMutedTextBrush");
        stack.Children.Add(hint);
    }

    private static StackPanel LayerButtonRow(params System.Windows.Controls.Button[] buttons)
    {
        var row = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 0) };
        foreach (var button in buttons)
        {
            row.Children.Add(button);
        }

        return row;
    }

    private static System.Windows.Controls.Button LayerButton(string text, string? tooltip, Action click)
    {
        var button = new System.Windows.Controls.Button { Content = text, MinWidth = 34, Height = 28, Padding = new Thickness(8, 2, 8, 2), Margin = new Thickness(0, 0, 4, 0), ToolTip = tooltip };
        button.Click += (_, _) => click();
        return button;
    }

    private System.Windows.Controls.Button NudgeButton(string glyph, int dx, int dy)
    {
        var button = new HoldRepeatButton { Content = glyph, MinWidth = 30, Height = 28, Margin = new Thickness(0, 0, 3, 0) };
        button.Click += (_, _) => NudgeSelectedLayer(dx * _layerNudgeStep, dy * _layerNudgeStep);
        return button;
    }

    private void NudgeSelectedLayer(int dx, int dy)
    {
        if (SelectedLayer is not { } layer)
        {
            return;
        }

        UpdateSelectedLayer(item => item with { X = item.X + dx, Y = item.Y + dy }, Strings.Layers_Status_Moved, ("layer-move", layer.Id));
    }

    private void OnLayerOpacityChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_syncingLayerUi || SelectedLayer is not { } layer)
        {
            return;
        }

        var opacity = Math.Round(e.NewValue) / 100;
        if (Math.Abs(opacity - layer.Opacity) < 0.001)
        {
            return;
        }

        UpdateSelectedLayer(item => item with { Opacity = opacity }, Strings.Layers_Status_Opacity, ("layer-opacity", layer.Id));
    }

    // Fixed rows: annotations (top, visibility only) and background (bottom, nothing to change).
    private Border BuildFixedRow(string name, bool? visible, Action? toggleVisible)
    {
        var row = new Border { Padding = new Thickness(6, 4, 6, 4), Margin = new Thickness(0, 0, 0, 3), CornerRadius = new CornerRadius(6) };
        row.SetResourceReference(Border.BackgroundProperty, "ViewerPanelRaisedBrush");
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(30) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        if (visible is not null && toggleVisible is not null)
        {
            grid.Children.Add(EyeButton(visible.Value, toggleVisible));
        }

        var label = new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center, FontStyle = FontStyles.Italic };
        label.SetResourceReference(TextBlock.ForegroundProperty, "ViewerMutedTextBrush");
        Grid.SetColumn(label, 1);
        grid.Children.Add(label);
        row.Child = grid;
        return row;
    }

    private static System.Windows.Controls.Button EyeButton(bool visible, Action toggle)
    {
        var button = new System.Windows.Controls.Button
        {
            Content = visible ? "" : "",
            FontFamily = new System.Windows.Media.FontFamily("Segoe MDL2 Assets"),
            Width = 26,
            Height = 26,
            Padding = new Thickness(0),
            Background = System.Windows.Media.Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Focusable = false,
            ToolTip = Strings.Layers_Visible
        };
        button.SetResourceReference(System.Windows.Controls.Control.ForegroundProperty, "ViewerTextBrush");
        button.Click += (_, _) => toggle();
        return button;
    }

    private Border BuildLayerRow(ImageLayer layer)
    {
        var selected = layer.Id == _selectedLayerId;
        var row = new Border { Padding = new Thickness(6, 4, 6, 4), Margin = new Thickness(0, 0, 0, 3), CornerRadius = new CornerRadius(6), Focusable = true, Tag = layer.Id };
        row.SetResourceReference(Border.BackgroundProperty, selected ? "ViewerAccentMutedBrush" : "ViewerPanelRaisedBrush");
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(30) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(30) });

        grid.Children.Add(EyeButton(layer.Visible, () => UpdateSelectedLayerById(layer.Id, item => item with { Visible = !item.Visible }, Strings.Layers_Status_Visibility)));

        var thumb = new WpfImage { Source = layer.Image, Width = 34, Height = 26, Stretch = Stretch.Uniform, Margin = new Thickness(0, 0, 6, 0), IsHitTestVisible = false };
        Grid.SetColumn(thumb, 1);
        grid.Children.Add(thumb);

        var name = new TextBlock { Text = layer.Name, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = Strings.Layers_RenameTip };
        name.SetResourceReference(TextBlock.ForegroundProperty, "ViewerTextBrush");
        Grid.SetColumn(name, 2);
        grid.Children.Add(name);

        var lockButton = EyeButton(false, () => UpdateSelectedLayerById(layer.Id, item => item with { Locked = !item.Locked }, Strings.Layers_Status_LockChanged));
        lockButton.Content = layer.Locked ? "" : "";
        lockButton.ToolTip = Strings.Layers_Lock;
        Grid.SetColumn(lockButton, 3);
        grid.Children.Add(lockButton);

        row.Child = grid;
        row.MouseLeftButtonDown += (_, e) =>
        {
            if (e.OriginalSource is System.Windows.Controls.Button || e.OriginalSource is DependencyObject source && FindAncestor<System.Windows.Controls.Button>(source) is not null)
            {
                return;
            }

            if (e.ClickCount == 2)
            {
                BeginLayerRename(layer.Id, name);
            }
            else
            {
                SelectLayer(layer.Id);
                LayerPanel.Focus();
            }

            e.Handled = true;
        };
        return row;
    }

    private static T? FindAncestor<T>(DependencyObject node) where T : DependencyObject
    {
        while (node is not null)
        {
            if (node is T match)
            {
                return match;
            }

            node = VisualTreeHelper.GetParent(node);
        }

        return null;
    }
}
