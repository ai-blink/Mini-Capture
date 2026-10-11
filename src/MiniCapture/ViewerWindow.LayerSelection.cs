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
