using System.Windows;
using System.Windows.Controls;

namespace MiniCapture;

public partial class ResizeImageDialog : Window
{
    private readonly int _originalWidth;
    private readonly int _originalHeight;
    private bool _updating;

    public ResizeImageDialog(int width, int height)
    {
        InitializeComponent();
        _originalWidth = width;
        _originalHeight = height;
        SetFields(width, height);
    }

    public int ResultWidth { get; private set; }

    public int ResultHeight { get; private set; }

    public bool Sharp => SharpCheck.IsChecked == true;

    private void SetFields(int width, int height)
    {
        _updating = true;
        try
        {
            WidthBox.Text = width.ToString();
            HeightBox.Text = height.ToString();
            PercentBox.Text = Math.Round(width * 100.0 / _originalWidth).ToString();
        }
        finally
        {
            _updating = false;
        }
    }

    private static bool TryParse(string text, out int value) => int.TryParse(text, out value) && value >= 1;

    private int Clamp(int value) => Math.Min(value, ImageTransformService.MaxSide);

    private void OnWidthChanged(object sender, TextChangedEventArgs e)
    {
        if (_updating || !TryParse(WidthBox.Text, out var width) || KeepRatioCheck.IsChecked != true)
        {
            return;
        }

        var height = Clamp((int)Math.Round(width * (double)_originalHeight / _originalWidth));
        _updating = true;
        HeightBox.Text = Math.Max(1, height).ToString();
        PercentBox.Text = Math.Round(width * 100.0 / _originalWidth).ToString();
        _updating = false;
    }

    private void OnHeightChanged(object sender, TextChangedEventArgs e)
    {
        if (_updating || !TryParse(HeightBox.Text, out var height) || KeepRatioCheck.IsChecked != true)
        {
            return;
        }

        var width = Clamp((int)Math.Round(height * (double)_originalWidth / _originalHeight));
        _updating = true;
        WidthBox.Text = Math.Max(1, width).ToString();
        PercentBox.Text = Math.Round(height * 100.0 / _originalHeight).ToString();
        _updating = false;
    }

    private void OnPercentChanged(object sender, TextChangedEventArgs e)
    {
        if (_updating || !TryParse(PercentBox.Text, out var percent))
        {
            return;
        }

        _updating = true;
        WidthBox.Text = Math.Max(1, Clamp((int)Math.Round(_originalWidth * percent / 100.0))).ToString();
        HeightBox.Text = Math.Max(1, Clamp((int)Math.Round(_originalHeight * percent / 100.0))).ToString();
        _updating = false;
    }

    private void OnOkClick(object sender, RoutedEventArgs e)
    {
        if (!TryParse(WidthBox.Text, out var width) || !TryParse(HeightBox.Text, out var height) ||
            width > ImageTransformService.MaxSide || height > ImageTransformService.MaxSide)
        {
            System.Windows.MessageBox.Show(this, string.Format(MiniCapture.Resources.Strings.Resize_Invalid, ImageTransformService.MaxSide),
                Title, MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        ResultWidth = width;
        ResultHeight = height;
        DialogResult = true;
    }
}
