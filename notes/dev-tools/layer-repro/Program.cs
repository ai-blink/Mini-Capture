using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using MiniCapture;

var thread = new Thread(Run);
thread.SetApartmentState(ApartmentState.STA);
thread.Start();
thread.Join();

static void Run()
{
    var app = new Application();
    ThemeService.Apply(app, AppTheme.Light);
    var window = new ViewerWindow(null) { Width = 1100, Height = 800, Left = 20, Top = 20 };
    window.Show();
    Flush();
    const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
    var type = typeof(ViewerWindow);
    object? Get(string name) => type.GetField(name, Any)!.GetValue(window);
    void Set(string name, object? v) => type.GetField(name, Any)!.SetValue(window, v);
    object? Call(string name, params object?[] args) => type.GetMethod(name, Any)!.Invoke(window, args);
    T Field<T>(string name) => (T)window.FindName(name)!;
    int Layers() => ((System.Collections.ICollection)Get("_layers")!).Count;
    uint Px(BitmapSource b, int x, int y)
    {
        var p = new byte[4];
        new FormatConvertedBitmap(b, PixelFormats.Bgra32, null, 0).CopyPixels(new Int32Rect(x, y, 1, 1), p, 4, 0);
        return (uint)((p[3] << 24) | (p[2] << 16) | (p[1] << 8) | p[0]);
    }
    BitmapSource Solid(int w, int h, byte b, byte g, byte r)
    {
        var d = new byte[w * h * 4];
        for (var i = 0; i < w * h; i++)
        {
            d[i * 4] = b;
            d[(i * 4) + 1] = g;
            d[(i * 4) + 2] = r;
            d[(i * 4) + 3] = 255;
        }

        var s = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, d, w * 4);
        s.Freeze();
        return s;
    }
    void Check(bool ok, string what) => Console.WriteLine((ok ? "OK   " : "FAIL ") + what);

    Call("SetEditableImage", Solid(100, 80, 255, 255, 255), "harness", false);
    Flush();
    Set("_advancedMode", true);
    Call("ApplyEditorMode");
    Flush();
    var panel = Field<Border>("LayerPanel");
    Check(panel.Visibility == Visibility.Collapsed, "panel hidden until wanted / a layer exists");

    // piece -> layer (advanced mode)
    Call("StartPiece", Solid(20, 10, 0, 0, 255));
    Flush();
    Call("ApplyPiece");
    Flush();
    Check(Layers() == 1, $"apply makes a layer (count={Layers()})");
    Check(panel.Visibility == Visibility.Visible, "layer panel is shown once a layer exists");
    var canvas = Field<Canvas>("LayerCanvas");
    Check(canvas.Children.Count >= 1, $"layer visual added to the canvas ({canvas.Children.Count} children)");
    var exported = (BitmapSource)Call("ComposeImageForExport")!;
    Check(Px(exported, 50, 40) == 0xFFFF0000, $"export contains the layer (pixel {Px(exported, 50, 40):X8})");
    var bg = (BitmapSource)Get("_editableImage")!;
    Check(Px(bg, 50, 40) == 0xFFFFFFFF, "background itself is untouched");

    // nudge / duplicate / reorder / merge
    var first = ((System.Collections.IList)Get("_layers")!)[0]!;
    var x0 = (int)first.GetType().GetProperty("X")!.GetValue(first)!;
    Call("NudgeSelectedLayer", 5, 0);
    Call("NudgeSelectedLayer", 5, 0);
    var moved = ((System.Collections.IList)Get("_layers")!)[0]!;
    Check((int)moved.GetType().GetProperty("X")!.GetValue(moved)! == x0 + 10, "nudge moves the selected layer by 10");
    Call("DuplicateSelectedLayer");
    Check(Layers() == 2, $"duplicate (count={Layers()})");
    Call("MoveSelectedLayer", -1);
    Call("MergeSelectedLayerDown");
    Check(Layers() == 1, $"merge down (count={Layers()})");

    // undo / redo walk through the layer steps
    for (var i = 0; i < 12; i++)
    {
        Call("UndoEdit");
    }

    Check(Layers() == 0, $"undo all removes the layers (count={Layers()})");
    for (var i = 0; i < 12; i++)
    {
        Call("RedoEdit");
    }

    Check(Layers() >= 1, $"redo brings layers back (count={Layers()})");

    // a canvas-changing edit merges layers into the background
    Call("PushUndoSnapshot", new object?[] { null });
    Call("CommitAnnotationsToBitmap", "commit");
    Flush();
    Check(Layers() == 0, "commit (crop / rotate / flip path) flattens layers");
    bg = (BitmapSource)Get("_editableImage")!;
    var found = false;
    for (var x = 0; x < 100 && !found; x++)
    {
        found = Px(bg, x, 40) == 0xFFFF0000;
    }

    Check(found, "flattened layer is now in the background");
    Call("UndoEdit");
    Check(Layers() >= 1, $"undo of the flatten restores the layers (count={Layers()})");

    // simple mode: the piece is burnt into the background as before
    Set("_advancedMode", false);
    Call("ApplyEditorMode");
    Call("CommitAnnotationsToBitmap", "flatten");
    Call("StartPiece", Solid(10, 10, 0, 255, 0));
    Call("ApplyPiece");
    Flush();
    Check(Layers() == 0, $"simple mode merges the piece (count={Layers()})");
    window.Close();
}

static void Flush() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
