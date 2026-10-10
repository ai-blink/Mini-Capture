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

// Picture layers (UX rework S4, advanced editor only). Order bottom -> top: background (the editable image), user layers,
// then the fixed "annotations" layer (the existing pen/arrow/text/mosaic objects). Raster edits that change the canvas
// (crop, rotate, flip, resize, cut, paste ...) merge the layers into the background first (CommitAnnotationsToBitmap).
public partial class ViewerWindow
{
    private IReadOnlyList<ImageLayer> _layers = [];
    private Guid? _selectedLayerId;
    private bool _annotationsHidden;
    private bool _layerPanelWanted;
    private int _layerNudgeStep = 1;
    private readonly Dictionary<Guid, WpfImage> _layerVisuals = new();
    private WpfRectangle? _layerOutline;
    private StackPanel? _layerRows;
    private Slider? _layerOpacitySlider;
    private TextBlock? _layerOpacityText;
    private System.Windows.Controls.Button? _layerStepButton;
    private bool _layerUiBuilt;
    private bool _syncingLayerUi;

    // ---- model changes (each one undo step) ----------------------------------------------------

    private ImageLayer? SelectedLayer => _selectedLayerId is { } id ? _layers.FirstOrDefault(layer => layer.Id == id) : null;

    private void SetLayers(IReadOnlyList<ImageLayer> layers, string status)
    {
        _layers = layers;
        if (_selectedLayerId is { } id && layers.All(layer => layer.Id != id))
        {
            _selectedLayerId = null;
        }

        RefreshLayers();
        MarkAnnotationChanged(status);
    }

    // Piece "apply" becomes a new layer instead of being burnt into the background.
    private bool AddLayerFromPiece(BitmapSource piece, double centerX, double centerY, double scale, double angle, double opacity, bool sharp)
    {
        if (_editableImage is null)
        {
            return false;
        }

        if (_layers.Count >= ImageLayer.MaxLayers)
        {
            SetViewerStatus(Strings.Layers_Status_Max);
            return false;
        }

        var layer = ImageLayerOps.FromPiece(_editableImage.PixelWidth, _editableImage.PixelHeight, piece, centerX, centerY, scale, angle, opacity, sharp, string.Format(Strings.Layers_DefaultName, NextLayerNumber()));
        if (layer is null)
        {
            SetViewerStatus(Strings.Layers_Status_Empty);
            return false;
        }

        PushUndoSnapshot();
        _selectedLayerId = layer.Id;
        _layerPanelWanted = true;
        SetLayers([.. _layers, layer], Strings.Layers_Status_Added);
        return true;
    }

    private int NextLayerNumber()
    {
        var number = _layers.Count + 1;
        while (_layers.Any(layer => layer.Name == string.Format(Strings.Layers_DefaultName, number)))
        {
            number++;
        }

        return number;
    }

    private void UpdateSelectedLayer(Func<ImageLayer, ImageLayer> change, string status, object? coalesceKey = null, bool allowLocked = false)
    {
        if (SelectedLayer is not { } layer)
        {
            return;
        }

        if (layer.Locked && !allowLocked)
        {
            SetViewerStatus(Strings.Layers_Status_Locked);
            return;
        }

        PushUndoSnapshot(coalesceKey);
        var updated = change(layer);
        SetLayers(_layers.Select(item => item.Id == layer.Id ? updated : item).ToList(), status);
    }

    private void MoveSelectedLayer(int delta)
    {
        var index = _layers.ToList().FindIndex(layer => layer.Id == _selectedLayerId);
        if (index < 0)
        {
            return;
        }

        var moved = ImageLayerOps.Move(_layers, index, delta);
        if (ReferenceEquals(moved, _layers))
        {
            return;
        }

        PushUndoSnapshot();
        SetLayers(moved, Strings.Layers_Status_Reordered);
    }

    private void DuplicateSelectedLayer()
    {
        if (SelectedLayer is not { } layer)
        {
            return;
        }

        if (_layers.Count >= ImageLayer.MaxLayers)
        {
            SetViewerStatus(Strings.Layers_Status_Max);
            return;
        }

        PushUndoSnapshot();
        var copy = ImageLayerOps.Duplicate(layer, layer.Name + Strings.Layers_CopySuffix);
        var list = _layers.ToList();
        list.Insert(list.FindIndex(item => item.Id == layer.Id) + 1, copy);
        _selectedLayerId = copy.Id;
        SetLayers(list, Strings.Layers_Status_Duplicated);
    }

    private void DeleteSelectedLayer()
    {
        if (SelectedLayer is not { } layer)
        {
            return;
        }

        if (layer.Locked)
        {
            SetViewerStatus(Strings.Layers_Status_Locked);
            return;
        }

        PushUndoSnapshot();
        SetLayers(_layers.Where(item => item.Id != layer.Id).ToList(), Strings.Layers_Status_Deleted);
    }

    // Merges the selected layer into the layer below it, or into the background when it is the lowest layer.
    private void MergeSelectedLayerDown()
    {
        if (SelectedLayer is not { } layer || _editableImage is null)
        {
            return;
        }

        var index = _layers.ToList().FindIndex(item => item.Id == layer.Id);
        if (layer.Locked || (index > 0 && _layers[index - 1].Locked))
        {
            SetViewerStatus(Strings.Layers_Status_Locked);
            return;
        }

        // A hidden layer would be dropped by the merge (hidden = not drawn): ask the user to show it first.
        if (!layer.Visible || (index > 0 && !_layers[index - 1].Visible))
        {
            SetViewerStatus(Strings.Layers_Status_MergeHidden);
            return;
        }

        PushUndoSnapshot();
        if (index == 0)
        {
            var merged = ImageLayerOps.Flatten(ConvertToPbgra32(_editableImage), [layer]);
            var rest = _layers.Where(item => item.Id != layer.Id).ToList();
            _selectedLayerId = null;
            _layers = rest;
            SetEditableImage(merged, Strings.Layers_Status_MergedBackground);
            RefreshLayers();
            return;
        }

        var lower = _layers[index - 1];
        var combined = ImageLayerOps.MergeDown(lower, layer);
        var list = _layers.ToList();
        list[index - 1] = combined;
        list.RemoveAt(index);
        _selectedLayerId = combined.Id;
        SetLayers(list, Strings.Layers_Status_Merged);
    }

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

    private void SelectLayer(Guid id)
    {
        _selectedLayerId = id;
        RefreshLayers();
    }

    // Visibility / lock toggles act on the clicked row (which becomes the selection) and work on locked layers too.
    private void UpdateSelectedLayerById(Guid id, Func<ImageLayer, ImageLayer> change, string status)
    {
        _selectedLayerId = id;
        UpdateSelectedLayer(change, status, null, allowLocked: true);
    }

    private void RenameLayer(Guid id, string name)
    {
        if (_layers.FirstOrDefault(layer => layer.Id == id) is not { Locked: false } target)
        {
            RefreshLayers();
            return;
        }

        PushUndoSnapshot();
        SetLayers(_layers.Select(item => item.Id == target.Id ? item with { Name = name } : item).ToList(), Strings.Layers_Status_Renamed);
    }

    private void BeginLayerRename(Guid id, TextBlock nameText)
    {
        _selectedLayerId = id;
        if (SelectedLayer is not { } layer)
        {
            return;
        }

        if (layer.Locked)
        {
            SetViewerStatus(Strings.Layers_Status_Locked);
            return;
        }

        if (nameText.Parent is not Grid grid)
        {
            return;
        }

        var box = new WpfTextBox { Text = layer.Name, VerticalContentAlignment = VerticalAlignment.Center };
        Grid.SetColumn(box, 2);
        grid.Children.Remove(nameText);
        grid.Children.Add(box);
        box.Focus();
        box.SelectAll();

        // Commit once, on the layer that was opened (the selection may have moved to another row since).
        var finished = false;

        void Commit()
        {
            if (finished)
            {
                return;
            }

            finished = true;
            var text = box.Text.Trim();
            if (text.Length > 0 && text != layer.Name)
            {
                RenameLayer(layer.Id, text);
            }
            else
            {
                RefreshLayers();
            }
        }

        box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                Commit();
                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                finished = true;
                RefreshLayers();
                e.Handled = true;
            }
        };
        box.LostKeyboardFocus += (_, _) => Commit();
    }

    private void OnLayerPanelKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.OriginalSource is WpfTextBox)
        {
            return;
        }

        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        var alt = (Keyboard.Modifiers & ModifierKeys.Alt) == ModifierKeys.Alt;
        if (alt && key == Key.Up)
        {
            MoveSelectedLayer(1);
        }
        else if (alt && key == Key.Down)
        {
            MoveSelectedLayer(-1);
        }
        else if (key == Key.Delete)
        {
            DeleteSelectedLayer();
        }
        else if (key == Key.F2 && SelectedLayer is { } layer && _layerRows is not null)
        {
            var row = _layerRows.Children.OfType<Border>().FirstOrDefault(item => item.Tag is Guid id && id == layer.Id);
            if (row?.Child is Grid grid && grid.Children.OfType<TextBlock>().FirstOrDefault() is { } nameText)
            {
                BeginLayerRename(layer.Id, nameText);
            }
        }
        else if (!alt && key is Key.Up or Key.Down)
        {
            // plain arrows walk the list (top of the list = top layer)
            var index = _layers.ToList().FindIndex(item => item.Id == _selectedLayerId);
            var next = index + (key == Key.Up ? 1 : -1);
            if (next >= 0 && next < _layers.Count)
            {
                SelectLayer(_layers[next].Id);
            }
        }
        else
        {
            return;
        }

        e.Handled = true;
    }
}
