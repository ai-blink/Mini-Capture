using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;

namespace MiniCapture;

internal sealed record BrowserTab(string Title, string Url, string WebSocketUrl, string Browser);

/// <summary>Chrome DevTools protocol messages and replies used for a full-page screenshot (pure parsing, unit-tested).</summary>
internal static class BrowserDebugProtocol
{
    /// <summary>Chrome and Edge launched by the helper use different ports so both can be open at once.</summary>
    public const int ChromePort = 9222;
    public const int EdgePort = 9223;

    public static IReadOnlyList<BrowserTab> ParseTabs(string json, string browser)
    {
        var tabs = new List<BrowserTab>();
        using var document = JsonDocument.Parse(json);
        if (document.RootElement.ValueKind != JsonValueKind.Array)
        {
            return tabs;
        }

        foreach (var item in document.RootElement.EnumerateArray())
        {
            var type = item.TryGetProperty("type", out var typeValue) ? typeValue.GetString() : null;
            var socket = item.TryGetProperty("webSocketDebuggerUrl", out var socketValue) ? socketValue.GetString() : null;
            var url = item.TryGetProperty("url", out var urlValue) ? urlValue.GetString() ?? string.Empty : string.Empty;
            if (type != "page" || string.IsNullOrEmpty(socket) || url.StartsWith("devtools://", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var title = item.TryGetProperty("title", out var titleValue) ? titleValue.GetString() ?? string.Empty : string.Empty;
            tabs.Add(new BrowserTab(string.IsNullOrWhiteSpace(title) ? url : title, url, socket, browser));
        }

        return tabs;
    }

    /// <summary>"Edg/118..." -> Edge, anything else -> Chrome.</summary>
    public static string ParseBrowserName(string versionJson)
    {
        using var document = JsonDocument.Parse(versionJson);
        var name = document.RootElement.TryGetProperty("Browser", out var value) ? value.GetString() ?? string.Empty : string.Empty;
        return name.StartsWith("Edg", StringComparison.OrdinalIgnoreCase) ? "Edge" : "Chrome";
    }

    public static string BringToFrontCommand(int id) => $"{{\"id\":{id},\"method\":\"Page.bringToFront\"}}";

    public static string LayoutMetricsCommand(int id) => $"{{\"id\":{id},\"method\":\"Page.getLayoutMetrics\"}}";

    public static string ScreenshotCommand(int id, double width, double height) =>
        string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $"{{\"id\":{id},\"method\":\"Page.captureScreenshot\",\"params\":{{\"format\":\"png\",\"fromSurface\":true,\"captureBeyondViewport\":true,\"clip\":{{\"x\":0,\"y\":0,\"width\":{width},\"height\":{height},\"scale\":1}}}}}}");

    /// <summary>The reply for <paramref name="id"/>: its <c>result</c> element, or null when the message belongs to another id / is an event. Throws on a protocol error.</summary>
    public static JsonElement? ReplyFor(JsonDocument message, int id)
    {
        var root = message.RootElement;
        if (!root.TryGetProperty("id", out var idValue) || idValue.GetInt32() != id)
        {
            return null;
        }

        if (root.TryGetProperty("error", out var error))
        {
            var text = error.TryGetProperty("message", out var messageValue) ? messageValue.GetString() : error.ToString();
            throw new InvalidOperationException(text);
        }

        return root.TryGetProperty("result", out var result) ? result : default(JsonElement);
    }

    public static (double Width, double Height)? ParseContentSize(JsonElement result)
    {
        foreach (var name in new[] { "cssContentSize", "contentSize" })
        {
            if (result.TryGetProperty(name, out var size) &&
                size.TryGetProperty("width", out var width) && size.TryGetProperty("height", out var height))
            {
                return (width.GetDouble(), height.GetDouble());
            }
        }

        return null;
    }

    public static byte[]? ParseScreenshot(JsonElement result) =>
        result.TryGetProperty("data", out var data) && data.GetString() is { Length: > 0 } text ? Convert.FromBase64String(text) : null;
}

internal static class BrowserDebugClient
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMilliseconds(800) };

    public static async Task<List<BrowserTab>> ListTabsAsync(IEnumerable<int> ports)
    {
        var tabs = new List<BrowserTab>();
        foreach (var port in ports)
        {
            try
            {
                var version = await Http.GetStringAsync($"http://127.0.0.1:{port}/json/version");
                var list = await Http.GetStringAsync($"http://127.0.0.1:{port}/json");
                tabs.AddRange(BrowserDebugProtocol.ParseTabs(list, BrowserDebugProtocol.ParseBrowserName(version)));
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
            {
                // No browser listening on this port.
            }
        }

        return tabs;
    }

    /// <summary>Renders the whole document of a tab (not just the viewport) as PNG bytes; the height is cut at <paramref name="maxHeight"/>.</summary>
    public static async Task<(byte[] Png, bool Trimmed)> CaptureFullPageAsync(BrowserTab tab, int maxHeight, CancellationToken cancellation)
    {
        using var socket = new ClientWebSocket();
        await socket.ConnectAsync(new Uri(tab.WebSocketUrl), cancellation);

        // A background tab may not paint, which would leave the screenshot waiting; failure here is harmless.
        try
        {
            await CallAsync(socket, 1, BrowserDebugProtocol.BringToFrontCommand(1), cancellation);
        }
        catch (InvalidOperationException)
        {
        }

        var metrics = await CallAsync(socket, 2, BrowserDebugProtocol.LayoutMetricsCommand(2), cancellation);
        var size = BrowserDebugProtocol.ParseContentSize(metrics) ?? throw new InvalidOperationException("The page size is unknown.");
        var trimmed = size.Height > maxHeight;
        var height = Math.Min(size.Height, maxHeight);

        var shot = await CallAsync(socket, 3, BrowserDebugProtocol.ScreenshotCommand(3, Math.Ceiling(size.Width), Math.Ceiling(height)), cancellation);
        var png = BrowserDebugProtocol.ParseScreenshot(shot) ?? throw new InvalidOperationException("The browser returned no image.");
        return (png, trimmed);
    }

    private static async Task<JsonElement> CallAsync(ClientWebSocket socket, int id, string command, CancellationToken cancellation)
    {
        await socket.SendAsync(Encoding.UTF8.GetBytes(command), WebSocketMessageType.Text, true, cancellation);
        while (true)
        {
            var text = await ReceiveTextAsync(socket, cancellation);
            using var document = JsonDocument.Parse(text);
            if (BrowserDebugProtocol.ReplyFor(document, id) is { } result)
            {
                return result.Clone();
            }
        }
    }

    private static async Task<string> ReceiveTextAsync(ClientWebSocket socket, CancellationToken cancellation)
    {
        var buffer = new byte[64 * 1024];
        using var message = new MemoryStream();
        WebSocketReceiveResult received;
        do
        {
            received = await socket.ReceiveAsync(buffer, cancellation);
            if (received.MessageType == WebSocketMessageType.Close)
            {
                throw new InvalidOperationException("The browser closed the connection.");
            }

            message.Write(buffer, 0, received.Count);
        }
        while (!received.EndOfMessage);

        return Encoding.UTF8.GetString(message.GetBuffer(), 0, (int)message.Length);
    }
}

/// <summary>Starts Chrome or Edge with a debug port and its own profile (recent versions refuse debugging the default profile).</summary>
internal static class BrowserLauncher
{
    private static readonly string ProfileRoot = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MiniCapture", "browser-debug");

    public static string? FindChrome() => FirstExisting(
        @"C:\Program Files\Google\Chrome\Application\chrome.exe",
        @"C:\Program Files (x86)\Google\Chrome\Application\chrome.exe",
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Google\Chrome\Application\chrome.exe"));

    public static string? FindEdge() => FirstExisting(
        @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe",
        @"C:\Program Files\Microsoft\Edge\Application\msedge.exe");

    public static bool Launch(bool edge)
    {
        var exe = edge ? FindEdge() : FindChrome();
        if (exe is null)
        {
            return false;
        }

        var port = edge ? BrowserDebugProtocol.EdgePort : BrowserDebugProtocol.ChromePort;
        var profile = Path.Combine(ProfileRoot, edge ? "edge" : "chrome");
        Directory.CreateDirectory(profile);
        var arguments = $"--remote-debugging-port={port} --user-data-dir=\"{profile}\" --no-first-run about:blank";
        // The debug port has no authentication, so the browser must not run with the app's administrator rights:
        // "runas /trustlevel:0x20000" starts it as a basic (non-elevated) user. Fall back to a plain start if that fails.
        try
        {
            Process.Start(new ProcessStartInfo("runas.exe", $"/trustlevel:0x20000 \"\\\"{exe}\\\" {arguments.Replace("\"", "\\\"")}\"") { UseShellExecute = false, CreateNoWindow = true });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Process.Start(new ProcessStartInfo(exe, arguments) { UseShellExecute = false });
        }

        return true;
    }

    private static string? FirstExisting(params string[] paths) => paths.FirstOrDefault(File.Exists);
}
