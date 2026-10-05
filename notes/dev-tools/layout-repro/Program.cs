using System.Reflection;
using System.Windows;
using System.Windows.Controls;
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
    var window = new ViewerWindow(null) { Width = 980, Height = 800, Left = 20, Top = 20 };
    window.Show();
    Flush();

    const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
    var type = typeof(ViewerWindow);
    object? Get(string name) => type.GetField(name, Any)!.GetValue(window);
    T Field<T>(string name) => (T)window.FindName(name)!;
    object? Call(string name, params object?[] args) => type.GetMethod(name, Any)!.Invoke(window, args);
    var toolType = type.Assembly.GetType("MiniCapture.ViewerEditTool")!;
    void Tool(string t) => Call("SetEditTool", Enum.Parse(toolType, t));

    Call("SetEditableImage", BitmapSource.Create(2400, 1500, 96, 96, System.Windows.Media.PixelFormats.Bgra32, null, new byte[2400 * 1500 * 4], 2400 * 4), "repro", false);
    Flush();
    var toolbar = Field<Border>("ContextToolbar");
    var overlay = Field<FrameworkElement>("AnnotationOverlay");
    var finish = Field<Button>("LineFinishButton");
    var close = Field<Button>("LineCloseButton");
    var annotations = (System.Collections.IList)Get("_annotations")!;
    var linePoints = (System.Collections.IList)Get("_linePoints")!;

    string State(string label)
    {
        Flush();
        var sv = (ScrollViewer)toolbar.Child;
        return $"{label,-34} toolbarH={toolbar.ActualHeight,5:0.0} hScroll={sv.ComputedHorizontalScrollBarVisibility,-8} contentW={sv.ExtentWidth,5:0}/{sv.ViewportWidth:0} finishEnabled={finish.IsEnabled,-5} closeEnabled={close.IsEnabled,-5} drawingPts={linePoints.Count} annotations={annotations.Count}";
    }
    Point D(double fx, double fy) => new(overlay.ActualWidth * fx, overlay.ActualHeight * fy);
    string Last()
    {
        var a = annotations[annotations.Count - 1]!;
        var t = a.GetType();
        return $"closed={t.GetProperty("IsClosed")!.GetValue(a)} points={((System.Collections.IList)t.GetProperty("PixelPoints")!.GetValue(a)!).Count} segments={t.GetProperty("SegmentCount")!.GetValue(a)}";
    }

    Tool("Line");
    Console.WriteLine(State("Line 도구, 그리기 전"));

    // 1) 점 4개 + 더블클릭(4번째 점에서) -> 닫힌 도형
    Call("HandleLineClick", D(.2, .2), 1);
    Console.WriteLine(State("점 1개"));
    Call("HandleLineClick", D(.6, .2), 1);
    Console.WriteLine(State("점 2개"));
    Call("HandleLineClick", D(.6, .6), 1);
    Console.WriteLine(State("점 3개"));
    Call("HandleLineClick", D(.2, .6), 1);      // 더블클릭의 첫 클릭
    Call("HandleLineClick", D(.2, .6), 2);      // 더블클릭의 둘째 클릭
    Console.WriteLine(State("더블클릭 직후") + "  -> " + Last());

    // 2) 점 3개 + Enter(OnLineFinishClick) -> 열린 선
    Call("HandleLineClick", D(.3, .3), 1);
    Call("HandleLineClick", D(.7, .3), 1);
    Call("HandleLineClick", D(.7, .7), 1);
    Call("OnLineFinishClick", null, new RoutedEventArgs());
    Console.WriteLine(State("연결 종료 버튼(=Enter)") + "  -> " + Last());

    // 3) 점 3개 + 도형 닫기 버튼 -> 닫힌 도형
    Call("HandleLineClick", D(.35, .35), 1);
    Call("HandleLineClick", D(.75, .35), 1);
    Call("HandleLineClick", D(.75, .75), 1);
    Console.WriteLine(State("점 3개(닫기 버튼 전)"));
    Call("OnLineCloseClick", null, new RoutedEventArgs());
    Console.WriteLine(State("도형 닫기 버튼 직후") + "  -> " + Last());

    // 4) 점 2개 + 더블클릭 -> 열린 선 유지
    Call("HandleLineClick", D(.4, .4), 1);
    Call("HandleLineClick", D(.8, .4), 1);
    Call("HandleLineClick", D(.8, .4), 2);
    Console.WriteLine(State("점 2개 + 더블클릭") + "  -> " + Last());

    // 5) 열린 선을 Select 도구에서 선택하고 도형 닫기 버튼
    Tool("Select");
    var open = annotations[annotations.Count - 1]!;
    Call("SelectAnnotation", open);
    Console.WriteLine(State("Select, 2점 열린 선 선택") + "  (닫기 불가여야 함)");
    var three = annotations[annotations.Count - 3]!; // 2번에서 만든 3점 열린 선
    Call("SelectAnnotation", three);
    Console.WriteLine(State("Select, 3점 열린 선 선택"));
    Call("OnLineCloseClick", null, new RoutedEventArgs());
    Console.WriteLine(State("선택한 열린 선에 도형 닫기") + "  -> " + Last().Replace("closed=", "(last annotation) closed=") + " | selected=" + three.GetType().GetProperty("IsClosed")!.GetValue(three) + "/" + ((System.Collections.IList)three.GetType().GetProperty("Segments")!.GetValue(three)!).Count + " segments");
    Call("SelectAnnotation", new object?[] { null });
    Console.WriteLine(State("해제"));
    window.Close();
}

static void Flush() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
