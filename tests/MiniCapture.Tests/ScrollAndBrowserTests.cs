using System.Drawing;
using System.ComponentModel;
using MiniCapture;
using static TestSupport;

internal static class ScrollAndBrowserTests
{
    internal static void ScrollMatch_FindsShiftAndStickyRows()
    {
        var page = ScrollTestRows(400, 1);
        // Frame = 10 fixed header rows + 80 page rows + 5 fixed footer rows.
        var header = ScrollTestRows(10, 2);
        var footer = ScrollTestRows(5, 3);
        int[] Frame(int offset) => header.Concat(page.Skip(offset).Take(80)).Concat(footer).ToArray();
        var first = Frame(0);
        var second = Frame(30);
        var (top, bottom) = ScrollMatch.StickyRows(first, second, first.Length / 3);
        AssertTrue(top == 10 && bottom == 5, $"sticky rows should be 10/5, got {top}/{bottom}");
        AssertTrue(ScrollMatch.FindShift(first, second, top, bottom, 0) == 30, "shift of 30 rows is found");
        AssertTrue(ScrollMatch.FindShift(second, second, top, bottom, 0) == 0, "identical frames mean the end");
        var unrelated = ScrollTestRows(95, 99);
        AssertTrue(ScrollMatch.FindShift(first, unrelated, top, bottom, 0) == -1, "unrelated frames give no match");
    }

    internal static void ScrollMatch_IgnoresShadedLeftWindowFrame()
    {
        // A dark window frame whose shade changes by one level per row (seen in Chrome) must not break row matching.
        using var a = ScrollTestBitmap(60, 40, 5);
        using var b = new System.Drawing.Bitmap(a);
        for (var y = 0; y < b.Height; y++)
        {
            for (var x = 0; x < 3; x++)
            {
                b.SetPixel(x, y, System.Drawing.Color.FromArgb(255, 26, 34 + (y % 2), 39));
            }
        }

        AssertTrue(!ScrollMatch.SameRows(ScrollMatch.HashRows(a, 4), ScrollMatch.HashRows(b, 4), 0, 40), "edge noise changes the hashes when the left edge is compared");
        AssertTrue(ScrollMatch.SameRows(ScrollMatch.HashRows(a, 4, 8), ScrollMatch.HashRows(b, 4, 8), 0, 40), "ignoring the left edge makes the rows equal again");
    }

    internal static void ScrollCapture_StitchesSyntheticPageWithHeaderAndFooter()
    {
        const int width = 60;
        using var page = ScrollTestBitmap(width, 1500, 11);
        using var header = ScrollTestBitmap(width, 20, 12);
        using var footer = ScrollTestBitmap(width, 12, 13);
        var source = new FakeScrollSource(page, header, footer, viewRows: 200, pixelsPerNotch: 40);
        var result = MiniCapture.ScrollCaptureRunner.RunAsync(source, 30000, new MiniCapture.ScrollCaptureControl(), null).GetAwaiter().GetResult();
        using var image = result.Image;
        AssertTrue(image is not null && result.End == MiniCapture.ScrollEnd.ReachedEnd, $"should reach the end, got {result.End}");
        AssertTrue(image!.Height == 20 + 1500 + 12, $"stitched height should be 1532, got {image.Height}");

        bool SameRow(System.Drawing.Bitmap a, int ay, System.Drawing.Bitmap b, int by)
        {
            for (var x = 0; x < width; x += 7)
            {
                if (a.GetPixel(x, ay) != b.GetPixel(x, by))
                {
                    return false;
                }
            }

            return true;
        }

        var wrong = 0;
        for (var y = 0; y < image.Height; y++)
        {
            var ok = y < 20 ? SameRow(image, y, header, y) : y < 20 + 1500 ? SameRow(image, y, page, y - 20) : SameRow(image, y, footer, y - 1520);
            wrong += ok ? 0 : 1;
        }

        AssertTrue(wrong == 0, $"{wrong} stitched rows differ from the original page");

        var aborted = MiniCapture.ScrollCaptureRunner.RunAsync(
            new FakeScrollSource(page, header, footer, 200, 40), 30000, new MiniCapture.ScrollCaptureControl { Abort = true }, null).GetAwaiter().GetResult();
        AssertTrue(aborted.Image is null && aborted.End == MiniCapture.ScrollEnd.Aborted, "abort returns no image");

        var capped = MiniCapture.ScrollCaptureRunner.RunAsync(
            new FakeScrollSource(page, header, footer, 200, 40), 600, new MiniCapture.ScrollCaptureControl(), null).GetAwaiter().GetResult();
        using var cappedImage = capped.Image;
        AssertTrue(capped.End == MiniCapture.ScrollEnd.HitMaxHeight && cappedImage is not null && cappedImage.Height < 1000, $"max height stops early, got {capped.End}/{cappedImage?.Height}");
    }

    internal static void ScrollCapture_SwitchesToFallbackScrollWhenFirstWayIsIgnored()
    {
        const int width = 60;
        using var page = ScrollTestBitmap(width, 1500, 11);
        using var header = ScrollTestBitmap(width, 20, 12);
        using var footer = ScrollTestBitmap(width, 12, 13);

        // The target ignores the first way of scrolling (e.g. posted wheel messages): the runner must switch once and then finish.
        var stubborn = new FakeScrollSource(page, header, footer, 200, 40, messageScrollWorks: false);
        var result = MiniCapture.ScrollCaptureRunner.RunAsync(stubborn, 30000, new MiniCapture.ScrollCaptureControl(), null).GetAwaiter().GetResult();
        using var image = result.Image;
        AssertTrue(stubborn.FallbackSwitches == 1, $"should switch scroll way exactly once, got {stubborn.FallbackSwitches}");
        AssertTrue(result.End == MiniCapture.ScrollEnd.ReachedEnd && image is not null && image.Height == 20 + 1500 + 12, $"fallback should still stitch the whole page, got {result.End}/{image?.Height}");

        // A source whose first way works never switches.
        var fine = new FakeScrollSource(page, header, footer, 200, 40);
        using var fineResult = MiniCapture.ScrollCaptureRunner.RunAsync(fine, 30000, new MiniCapture.ScrollCaptureControl(), null).GetAwaiter().GetResult().Image;
        AssertTrue(fine.FallbackSwitches == 0, "no switch when the first way works");

        // Nothing scrolls at all: after the one switch the page is reported as not scrollable.
        var dead = new FakeScrollSource(page, header, footer, 200, 0);
        var deadResult = MiniCapture.ScrollCaptureRunner.RunAsync(dead, 30000, new MiniCapture.ScrollCaptureControl(), null).GetAwaiter().GetResult();
        deadResult.Image?.Dispose();
        AssertTrue(deadResult.End == MiniCapture.ScrollEnd.NotScrollable && dead.FallbackSwitches == 1, $"unscrollable page ends NotScrollable after one switch, got {deadResult.End}/{dead.FallbackSwitches}");
    }

    internal static void ScrollCapture_IgnoresFixedSideStripWithIcons()
    {
        const int width = 60;
        const int strip = 12;
        using var page = ScrollTestBitmap(width, 1500, 11);
        using var header = ScrollTestBitmap(width, 20, 12);
        using var footer = ScrollTestBitmap(width, 12, 13);

        // Two icons on a strip that never scrolls differ from row to row: ~45 of ~230 rows, far above the 3% mismatch tolerance.
        // Without leaving the strip out of the hashes the first step cannot be matched and the capture stops after one frame.
        var source = new FakeScrollSource(page, header, footer, 200, 40) { SidebarColumns = strip };
        var result = MiniCapture.ScrollCaptureRunner.RunAsync(source, 30000, new MiniCapture.ScrollCaptureControl(), null).GetAwaiter().GetResult();
        using var image = result.Image;
        AssertTrue(result.End == MiniCapture.ScrollEnd.ReachedEnd && image is not null, $"a fixed side strip must not stop the capture, got {result.End}");
        AssertTrue(image!.Height == 20 + 1500 + 12, $"stitched height should be 1532, got {image.Height}");

        // Outside the strip the stitched rows are exactly the page.
        var wrong = 0;
        for (var y = 0; y < image.Height; y++)
        {
            for (var x = strip + 2; x < width; x += 5)
            {
                var expected = y < 20 ? header.GetPixel(x, y) : y < 20 + 1500 ? page.GetPixel(x, y - 20) : footer.GetPixel(x, y - 1520);
                wrong += image.GetPixel(x, y) == expected ? 0 : 1;
            }
        }

        AssertTrue(wrong == 0, $"{wrong} sampled pixels outside the strip differ from the page");

        // Pure helper: a flat strip is left alone, icon rows make it a skipped column, a normally scrolling pair yields nothing.
        using var a = new System.Drawing.Bitmap(80, 200, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using var b = new System.Drawing.Bitmap(80, 200, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (var ga = System.Drawing.Graphics.FromImage(a))
        using (var gb = System.Drawing.Graphics.FromImage(b))
        {
            ga.Clear(System.Drawing.Color.White);
            gb.Clear(System.Drawing.Color.White);
            for (var y = 0; y < 200; y += 3)
            {
                // page content (columns 20..79) moves between the frames; columns 0..9 hold the same icon in both
                ga.FillRectangle(System.Drawing.Brushes.Black, 20, y, 40, 1);
                gb.FillRectangle(System.Drawing.Brushes.Black, 20, y + 1, 40, 1);
            }

            ga.FillRectangle(System.Drawing.Brushes.Blue, 0, 30, 10, 10);
            gb.FillRectangle(System.Drawing.Brushes.Blue, 0, 30, 10, 10);
        }

        var skip = MiniCapture.ScrollMatch.StaticColumns(a, b, 0, 0);
        AssertTrue(skip is not null && skip[3] && !skip[30] && !skip[15], "icon strip columns are skipped, moving and flat columns are not");
    }

    internal static void ScrollCapture_SurvivesFramesThatCannotBeRendered()
    {
        const int width = 60;
        using var page = ScrollTestBitmap(width, 1500, 11);
        using var header = ScrollTestBitmap(width, 20, 12);
        using var footer = ScrollTestBitmap(width, 12, 13);

        // One whole look (3 tries) at step 3 delivers nothing: the runner looks again in place and the page still stitches completely.
        var busy = new FakeScrollSource(page, header, footer, 200, 40) { NoFrameOnScroll = 3, NoFrameCount = 3 };
        var recovered = MiniCapture.ScrollCaptureRunner.RunAsync(busy, 30000, new MiniCapture.ScrollCaptureControl(), null).GetAwaiter().GetResult();
        using var recoveredImage = recovered.Image;
        AssertTrue(recovered.End == MiniCapture.ScrollEnd.ReachedEnd && recoveredImage is not null && recoveredImage.Height == 20 + 1500 + 12, $"a busy target should not end the capture, got {recovered.End}/{recoveredImage?.Height}");

        // The target stops delivering frames for good: the capture ends with what it has (MatchLost) instead of hanging or mixing sources.
        var dead = new FakeScrollSource(page, header, footer, 200, 40) { NoFrameOnScroll = 3, NoFrameCount = int.MaxValue };
        var partial = MiniCapture.ScrollCaptureRunner.RunAsync(dead, 30000, new MiniCapture.ScrollCaptureControl(), null).GetAwaiter().GetResult();
        using var partialImage = partial.Image;
        AssertTrue(partial.End == MiniCapture.ScrollEnd.MatchLost && partialImage is not null && partialImage.Height > 200 && partialImage.Height < 1532, $"a dead target ends with a partial result, got {partial.End}/{partialImage?.Height}");
    }

    internal static void ScrollCapture_RecoversFromTransientBadFrame()
    {
        const int width = 60;
        using var page = ScrollTestBitmap(width, 1500, 11);
        using var header = ScrollTestBitmap(width, 20, 12);
        using var footer = ScrollTestBitmap(width, 12, 13);

        // The 3rd step shows only noise while settling (a repaint in progress); the next look at the same position is clean.
        var flaky = MiniCapture.ScrollCaptureRunner.RunAsync(
            new FakeScrollSource(page, header, footer, 200, 40, glitchOnScroll: 3), 30000, new MiniCapture.ScrollCaptureControl(), null).GetAwaiter().GetResult();
        using var flakyImage = flaky.Image;
        AssertTrue(flaky.End == MiniCapture.ScrollEnd.ReachedEnd, $"a transient bad frame should not end the capture, got {flaky.End}");
        AssertTrue(flakyImage is not null && flakyImage.Height == 20 + 1500 + 12, $"stitched height should be 1532, got {flakyImage?.Height}");
    }

    internal static void BrowserDebug_ParsesProtocolMessages()
    {
        const string list = "[{\"type\":\"page\",\"title\":\"Docs\",\"url\":\"https://example.com/\",\"webSocketDebuggerUrl\":\"ws://127.0.0.1:9222/devtools/page/A\"},"
            + "{\"type\":\"service_worker\",\"title\":\"sw\",\"url\":\"https://example.com/sw.js\",\"webSocketDebuggerUrl\":\"ws://x\"},"
            + "{\"type\":\"page\",\"title\":\"\",\"url\":\"https://b.example/\",\"webSocketDebuggerUrl\":\"ws://127.0.0.1:9222/devtools/page/B\"},"
            + "{\"type\":\"page\",\"title\":\"tools\",\"url\":\"devtools://devtools/x\",\"webSocketDebuggerUrl\":\"ws://y\"}]";
        var tabs = MiniCapture.BrowserDebugProtocol.ParseTabs(list, "Chrome");
        AssertTrue(tabs.Count == 2, $"only real pages are listed, got {tabs.Count}");
        AssertTrue(tabs[0].Title == "Docs" && tabs[1].Title == "https://b.example/", "an empty title falls back to the url");
        AssertTrue(MiniCapture.BrowserDebugProtocol.ParseBrowserName("{\"Browser\":\"Edg/118.0\"}") == "Edge", "Edg/ is Edge");
        AssertTrue(MiniCapture.BrowserDebugProtocol.ParseBrowserName("{\"Browser\":\"Chrome/118.0\"}") == "Chrome", "Chrome/ is Chrome");

        using var reply = System.Text.Json.JsonDocument.Parse("{\"id\":1,\"result\":{\"cssContentSize\":{\"x\":0,\"y\":0,\"width\":1200.5,\"height\":8000}}}");
        var result = MiniCapture.BrowserDebugProtocol.ReplyFor(reply, 1);
        AssertTrue(result is not null && MiniCapture.BrowserDebugProtocol.ParseContentSize(result.Value) == (1200.5, 8000), "content size is read");
        AssertTrue(MiniCapture.BrowserDebugProtocol.ReplyFor(reply, 2) is null, "another id is ignored");
        using var eventMessage = System.Text.Json.JsonDocument.Parse("{\"method\":\"Page.frameNavigated\"}");
        AssertTrue(MiniCapture.BrowserDebugProtocol.ReplyFor(eventMessage, 1) is null, "events are ignored");
        using var error = System.Text.Json.JsonDocument.Parse("{\"id\":3,\"error\":{\"code\":-32000,\"message\":\"Cannot take screenshot\"}}");
        var failed = false;
        try
        {
            MiniCapture.BrowserDebugProtocol.ReplyFor(error, 3);
        }
        catch (InvalidOperationException ex)
        {
            failed = ex.Message.Contains("Cannot take screenshot");
        }

        AssertTrue(failed, "a protocol error is raised with its message");
        var command = MiniCapture.BrowserDebugProtocol.ScreenshotCommand(2, 1201, 8000);
        AssertTrue(command.Contains("\"captureBeyondViewport\":true") && command.Contains("\"height\":8000"), "screenshot command asks for the whole page");
    }

    internal static void BrowserDebug_CapturesFullPageThroughFakeBrowser()
    {
        var port = 0;
        using (var probe = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0))
        {
            probe.Start();
            port = ((System.Net.IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();
        }

        using var listener = new System.Net.HttpListener();
        listener.Prefixes.Add($"http://127.0.0.1:{port}/");
        try
        {
            listener.Start();
        }
        catch (System.Net.HttpListenerException)
        {
            Console.WriteLine("SKIP fake-browser e2e: local HTTP listener not allowed");
            return; // the parsing test above still covers the protocol
        }

        byte[] png;
        using (var bitmap = new System.Drawing.Bitmap(40, 25))
        using (var memory = new MemoryStream())
        {
            bitmap.Save(memory, System.Drawing.Imaging.ImageFormat.Png);
            png = memory.ToArray();
        }

        string? screenshotCommand = null;
        var server = Task.Run(async () =>
        {
            while (listener.IsListening)
            {
                System.Net.HttpListenerContext context;
                try
                {
                    context = await listener.GetContextAsync();
                }
                catch (Exception)
                {
                    return;
                }

                var path = context.Request.Url!.AbsolutePath;
                if (context.Request.IsWebSocketRequest)
                {
                    var socketContext = await context.AcceptWebSocketAsync(null);
                    var socket = socketContext.WebSocket;
                    var buffer = new byte[16384];
                    for (var i = 0; i < 3; i++)
                    {
                        var received = await socket.ReceiveAsync(buffer, CancellationToken.None);
                        var text = System.Text.Encoding.UTF8.GetString(buffer, 0, received.Count);
                        string reply;
                        if (text.Contains("bringToFront"))
                        {
                            reply = "{\"id\":1,\"result\":{}}";
                        }
                        else if (text.Contains("getLayoutMetrics"))
                        {
                            reply = "{\"id\":2,\"result\":{\"cssContentSize\":{\"width\":40,\"height\":250}}}";
                            var noise = System.Text.Encoding.UTF8.GetBytes("{\"method\":\"Page.noise\"}");
                            await socket.SendAsync(noise, System.Net.WebSockets.WebSocketMessageType.Text, true, CancellationToken.None);
                        }
                        else
                        {
                            screenshotCommand = text;
                            reply = "{\"id\":3,\"result\":{\"data\":\"" + Convert.ToBase64String(png) + "\"}}";
                        }

                        await socket.SendAsync(System.Text.Encoding.UTF8.GetBytes(reply), System.Net.WebSockets.WebSocketMessageType.Text, true, CancellationToken.None);
                    }

                    await socket.CloseOutputAsync(System.Net.WebSockets.WebSocketCloseStatus.NormalClosure, "done", CancellationToken.None);
                    continue;
                }

                var body = path == "/json/version"
                    ? "{\"Browser\":\"Edg/118.0\"}"
                    : "[{\"type\":\"page\",\"title\":\"Fake\",\"url\":\"https://fake/\",\"webSocketDebuggerUrl\":\"ws://127.0.0.1:" + port + "/devtools/page/1\"}]";
                var bytes = System.Text.Encoding.UTF8.GetBytes(body);
                context.Response.ContentType = "application/json";
                await context.Response.OutputStream.WriteAsync(bytes);
                context.Response.Close();
            }
        });

        try
        {
            var tabs = MiniCapture.BrowserDebugClient.ListTabsAsync([port]).GetAwaiter().GetResult();
            AssertTrue(tabs.Count == 1 && tabs[0].Browser == "Edge" && tabs[0].Title == "Fake", "the fake browser tab is listed as Edge");
            var (image, trimmed) = MiniCapture.BrowserDebugClient.CaptureFullPageAsync(tabs[0], 200, CancellationToken.None).GetAwaiter().GetResult();
            AssertTrue(image.Length == png.Length && trimmed, "the png comes back and the 250 px page is trimmed to the 200 px limit");
            AssertTrue(screenshotCommand is not null && screenshotCommand.Contains("\"height\":200"), $"the clip height is the limit, got {screenshotCommand}");
        }
        finally
        {
            listener.Stop();
            server.Wait(2000);
        }
    }
}
