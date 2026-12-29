using System.IO;
using System.Net.Http;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using Cv = OpenCvSharp;

namespace MiniCapture;

// One-click "remove background": a salient-object segmentation network (IS-Net "general use" from the DIS project; the DIS code is Apache-2.0, the license of the weights is not confirmed,
// run locally with ONNX Runtime; nothing about the photo leaves the PC) produces a soft matte of the main subject. The model
// file is about 170 MB, so it is not part of the repository: it is downloaded once into %LOCALAPPDATA%\MiniCapture\models.
internal static class AiCutout
{
    internal const string ModelFileName = "isnet-general-use.onnx";
    internal const string ModelUrl = "https://github.com/danielgatis/rembg/releases/download/v0.0.0/isnet-general-use.onnx";
    private const long MinimumModelBytes = 100_000_000;
    // SHA-256 of the file published at ModelUrl (checked after every download).
    private const string ModelSha256 = "60920e99c45464f2ba57bee2ad08c919a52bbf852739e96947fbb4358c0d964a";
    private const int InputSize = 1024;

    private static InferenceSession? _session;
    private static readonly object SessionLock = new();

    internal static string ModelDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MiniCapture", "models");

    internal static string ModelPath => Path.Combine(ModelDirectory, ModelFileName);

    internal static bool IsModelAvailable() => File.Exists(ModelPath) && new FileInfo(ModelPath).Length >= MinimumModelBytes;

    /// <summary>Downloads the model next to the app data (to a temp name first, so a cut-off download is never mistaken for a model).</summary>
    internal static async Task DownloadModelAsync(IProgress<double>? progress, CancellationToken cancellation)
    {
        Directory.CreateDirectory(ModelDirectory);
        var temporary = ModelPath + ".download";
        using var client = new HttpClient { Timeout = TimeSpan.FromMinutes(30) };
        using var response = await client.GetAsync(ModelUrl, HttpCompletionOption.ResponseHeadersRead, cancellation);
        response.EnsureSuccessStatusCode();
        var total = response.Content.Headers.ContentLength ?? 0;
        await using (var source = await response.Content.ReadAsStreamAsync(cancellation))
        await using (var target = File.Create(temporary))
        {
            var buffer = new byte[1 << 16];
            long done = 0;
            int read;
            while ((read = await source.ReadAsync(buffer, cancellation)) > 0)
            {
                await target.WriteAsync(buffer.AsMemory(0, read), cancellation);
                done += read;
                if (total > 0)
                {
                    progress?.Report((double)done / total);
                }
            }
        }

        string actual;
        await using (var check = File.OpenRead(temporary))
        {
            actual = Convert.ToHexString(await System.Security.Cryptography.SHA256.HashDataAsync(check, cancellation));
        }

        if (!string.Equals(actual, ModelSha256, StringComparison.OrdinalIgnoreCase))
        {
            File.Delete(temporary);
            throw new InvalidDataException("The downloaded model file is incomplete or not the expected file.");
        }

        File.Move(temporary, ModelPath, overwrite: true);
    }

    /// <summary>
    /// The subject matte for a BGRA image: 0 = background, 1 = subject, soft values at the edge, at the image's own size.
    /// Null when the model is missing or the image is degenerate.
    /// </summary>
    internal static float[]? PredictMatte(byte[] bgra, int width, int height)
    {
        if (!IsModelAvailable() || width < 2 || height < 2 || bgra.Length != width * height * 4)
        {
            return null;
        }

        var session = GetSession();
        using var source = new Cv.Mat(height, width, Cv.MatType.CV_8UC4);
        System.Runtime.InteropServices.Marshal.Copy(bgra, 0, source.Data, bgra.Length);

        // Transparent pixels would read as black; show them as the usual mid grey instead.
        using var flat = new Cv.Mat();
        Cv.Cv2.CvtColor(source, flat, Cv.ColorConversionCodes.BGRA2BGR);
        FlattenTransparency(bgra, flat);

        using var resized = new Cv.Mat();
        Cv.Cv2.Resize(flat, resized, new Cv.Size(InputSize, InputSize), 0, 0, Cv.InterpolationFlags.Area);
        using var rgb = new Cv.Mat();
        Cv.Cv2.CvtColor(resized, rgb, Cv.ColorConversionCodes.BGR2RGB);

        // Same preprocessing the model was published with: scale by the brightest sample, subtract the ImageNet mean.
        var maximum = 1;
        for (var y = 0; y < InputSize; y++)
        {
            for (var x = 0; x < InputSize; x++)
            {
                var pixel = rgb.At<Cv.Vec3b>(y, x);
                maximum = Math.Max(maximum, Math.Max(pixel.Item0, Math.Max(pixel.Item1, pixel.Item2)));
            }
        }

        float[] mean = [0.485f, 0.456f, 0.406f];
        var input = new DenseTensor<float>([1, 3, InputSize, InputSize]);
        for (var y = 0; y < InputSize; y++)
        {
            for (var x = 0; x < InputSize; x++)
            {
                var pixel = rgb.At<Cv.Vec3b>(y, x);
                input[0, 0, y, x] = pixel.Item0 / (float)maximum - mean[0];
                input[0, 1, y, x] = pixel.Item1 / (float)maximum - mean[1];
                input[0, 2, y, x] = pixel.Item2 / (float)maximum - mean[2];
            }
        }

        float[] raw;
        lock (SessionLock)
        {
            var inputName = session.InputMetadata.Keys.First();
            using var results = session.Run([NamedOnnxValue.CreateFromTensor(inputName, input)]);
            raw = results.First().AsEnumerable<float>().ToArray();
        }

        if (raw.Length < InputSize * InputSize)
        {
            return null;
        }

        var low = float.MaxValue;
        var high = float.MinValue;
        for (var i = 0; i < InputSize * InputSize; i++)
        {
            low = Math.Min(low, raw[i]);
            high = Math.Max(high, raw[i]);
        }

        var range = Math.Max(1e-6f, high - low);
        using var small = new Cv.Mat(InputSize, InputSize, Cv.MatType.CV_32FC1);
        for (var y = 0; y < InputSize; y++)
        {
            for (var x = 0; x < InputSize; x++)
            {
                small.Set(y, x, (raw[y * InputSize + x] - low) / range);
            }
        }

        using var full = new Cv.Mat();
        Cv.Cv2.Resize(small, full, new Cv.Size(width, height), 0, 0, Cv.InterpolationFlags.Linear);
        var matte = new float[width * height];
        System.Runtime.InteropServices.Marshal.Copy(full.Data, matte, 0, matte.Length);
        return matte;
    }

    private static InferenceSession GetSession()
    {
        lock (SessionLock)
        {
            return _session ??= new InferenceSession(ModelPath);
        }
    }

    private static void FlattenTransparency(byte[] bgra, Cv.Mat flat)
    {
        var width = flat.Cols;
        var height = flat.Rows;
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var alpha = bgra[(y * width + x) * 4 + 3];
                if (alpha == 255)
                {
                    continue;
                }

                var pixel = flat.At<Cv.Vec3b>(y, x);
                var a = alpha / 255f;
                flat.Set(y, x, new Cv.Vec3b(
                    (byte)(pixel.Item0 * a + 128 * (1 - a)),
                    (byte)(pixel.Item1 * a + 128 * (1 - a)),
                    (byte)(pixel.Item2 * a + 128 * (1 - a))));
            }
        }
    }
}
