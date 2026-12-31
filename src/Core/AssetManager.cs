using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

namespace GeminiMousePendant.Core;

public sealed class SpriteFrame : IDisposable
{
    public Bitmap Bitmap { get; }
    public double DelaySeconds { get; }

    public SpriteFrame(Bitmap bitmap, double delaySeconds)
    {
        Bitmap = bitmap;
        DelaySeconds = delaySeconds;
    }

    public void Dispose() => Bitmap.Dispose();
}

public sealed class AssetManager : IDisposable
{
    private readonly object _sync = new();
    private readonly Dictionary<PendantState, List<SpriteFrame>> _frames = new();
    private readonly HashSet<PendantState> _gifStates = new();
    private Bitmap? _fallbackBitmap;

    public object SyncRoot => _sync;

    private static readonly Dictionary<PendantState, string> StatePrefixes = new()
    {
        [PendantState.Idle] = "idle",
        [PendantState.MoveLeft] = "move_left",
        [PendantState.MoveRight] = "move_right",
        [PendantState.Click] = "click",
        [PendantState.Fling] = "fling",
        [PendantState.Sleep] = "sleep",
        [PendantState.Pet] = "pet",
    };

    public string AssetsDirectory { get; private set; } = ResolveAssetsDirectory();
    public string? IconPath => File.Exists(Path.Combine(AssetsDirectory, "app.ico"))
        ? Path.Combine(AssetsDirectory, "app.ico")
        : null;

    public event Action? AssetsReloaded;

    public AssetManager()
    {
        Reload();
    }

    public static string ResolveAssetsDirectory()
    {
        string local = Path.Combine(AppContext.BaseDirectory, "assets");
        if (Directory.Exists(local)) return local;

        // Dev fallback when running from bin/Debug/net8.0-windows
        string parent = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "assets"));
        if (Directory.Exists(parent)) return parent;

        Directory.CreateDirectory(local);
        return local;
    }

    public void Reload()
    {
        lock (_sync)
        {
            DisposeFrames();
            AssetsDirectory = ResolveAssetsDirectory();
            _gifStates.Clear();

            foreach (var (state, prefix) in StatePrefixes)
            {
                var list = LoadStateFrames(prefix, out bool isGif);
                if (list.Count > 0)
                {
                    _frames[state] = list;
                    if (isGif) _gifStates.Add(state);
                }
            }

            if (!_frames.ContainsKey(PendantState.Idle) || _frames[PendantState.Idle].Count == 0)
            {
                _fallbackBitmap ??= CreateFallbackGeminiStarBitmap();
                _frames[PendantState.Idle] = [new SpriteFrame((Bitmap)_fallbackBitmap.Clone(), 0.5)];
            }
        }

        AssetsReloaded?.Invoke();
    }

    public IReadOnlyList<SpriteFrame> GetFrames(PendantState state)
    {
        if (_frames.TryGetValue(state, out var list) && list.Count > 0)
            return list;

        // Graceful fallback
        if (state == PendantState.Pet && _frames.TryGetValue(PendantState.Click, out var clickList) && clickList.Count > 0)
            return clickList;

        return _frames[PendantState.Idle];
    }

    public bool IsGifState(PendantState state) => _gifStates.Contains(state);

    public int SpriteLogicalWidth => _frames.TryGetValue(PendantState.Idle, out var list) && list.Count > 0 ? list[0].Bitmap.Width : 40;
    public int SpriteLogicalHeight => _frames.TryGetValue(PendantState.Idle, out var list) && list.Count > 0 ? list[0].Bitmap.Height : 40;

    public int GetLoadedCount(PendantState state) => _frames.TryGetValue(state, out var list) ? list.Count : 0;

    public BitmapSource? CreatePreviewBitmapSource(PendantState state = PendantState.Idle)
    {
        lock (_sync)
        {
            var frames = GetFrames(state);
            if (frames.Count == 0) return null;

            IntPtr hBitmap = frames[0].Bitmap.GetHbitmap();
            try
            {
                var src = Imaging.CreateBitmapSourceFromHBitmap(
                    hBitmap,
                    IntPtr.Zero,
                    Int32Rect.Empty,
                    BitmapSizeOptions.FromEmptyOptions());
                src.Freeze();
                return src;
            }
            finally
            {
                Native.Win32.DeleteObject(hBitmap);
            }
        }
    }

    private List<SpriteFrame> LoadStateFrames(string prefix, out bool isGif)
    {
        isGif = false;
        var result = new List<SpriteFrame>();
        if (!Directory.Exists(AssetsDirectory)) return result;

        // 1. Check animated GIF first (user-friendly custom animation drop-in)
        string gifPath = Path.Combine(AssetsDirectory, $"{prefix}.gif");
        if (File.Exists(gifPath))
        {
            try
            {
                using var ms = new MemoryStream(File.ReadAllBytes(gifPath));
                using var img = Image.FromStream(ms);
                var dim = new FrameDimension(img.FrameDimensionsList[0]);
                int frameCount = img.GetFrameCount(dim);
                int[] delaysCs = ReadGifDelaysCentiseconds(img, frameCount);

                for (int i = 0; i < frameCount; i++)
                {
                    img.SelectActiveFrame(dim, i);
                    double sec = Math.Max(0.04, delaysCs[i] / 100.0);
                    result.Add(new SpriteFrame(ConvertToPArgb(img), sec));
                }
                isGif = frameCount > 1;
                return result;
            }
            catch
            {
                // Fall through to PNG loading
            }
        }

        // 2. Check numbered PNG frames: prefix_1.png, prefix_2.png, ...
        for (int idx = 1; idx <= 24; idx++)
        {
            string p = Path.Combine(AssetsDirectory, $"{prefix}_{idx}.png");
            if (!File.Exists(p)) break;
            var bmp = LoadPngAsPArgb(p);
            if (bmp != null) result.Add(new SpriteFrame(bmp, 0));
        }
        if (result.Count > 0) return result;

        // 3. Check single PNG: prefix.png
        string single = Path.Combine(AssetsDirectory, $"{prefix}.png");
        if (File.Exists(single))
        {
            var bmp = LoadPngAsPArgb(single);
            if (bmp != null) result.Add(new SpriteFrame(bmp, 0));
            if (result.Count > 0) return result;
        }

        // 4. Fallback to embedded default Gemini sprites so standalone single-file .exe works with zero external files!
        var asm = Assembly.GetExecutingAssembly();
        for (int idx = 1; idx <= 24; idx++)
        {
            using var stream = asm.GetManifestResourceStream($"GeminiMousePendant.EmbeddedAssets.{prefix}_{idx}.png");
            if (stream == null) break;
            try
            {
                using var img = Image.FromStream(stream);
                result.Add(new SpriteFrame(ConvertToPArgb(img), 0));
            }
            catch { }
        }

        return result;
    }

    private static Bitmap? LoadPngAsPArgb(string path)
    {
        try
        {
            using var ms = new MemoryStream(File.ReadAllBytes(path));
            using var img = Image.FromStream(ms);
            return ConvertToPArgb(img);
        }
        catch
        {
            return null;
        }
    }

    private static Bitmap ConvertToPArgb(Image source)
    {
        var dest = new Bitmap(source.Width, source.Height, PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(dest);
        g.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceCopy;
        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
        g.DrawImage(source, 0, 0, source.Width, source.Height);
        return dest;
    }

    private static int[] ReadGifDelaysCentiseconds(Image img, int frameCount)
    {
        var delays = new int[frameCount];
        Array.Fill(delays, 12);
        try
        {
            const int PropertyTagFrameDelay = 0x5100;
            if (img.PropertyIdList.Contains(PropertyTagFrameDelay))
            {
                var prop = img.GetPropertyItem(PropertyTagFrameDelay);
                if (prop?.Value != null)
                {
                    for (int i = 0; i < frameCount && (i * 4 + 3) < prop.Value.Length; i++)
                    {
                        int v = BitConverter.ToInt32(prop.Value, i * 4);
                        delays[i] = v > 1 ? v : 10;
                    }
                }
            }
        }
        catch
        {
            // Keep default delays
        }
        return delays;
    }

    private static Bitmap CreateFallbackGeminiStarBitmap()
    {
        var bmp = new Bitmap(64, 64, PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(bmp);
        g.Clear(Color.Transparent);
        using var brush = new SolidBrush(Color.FromArgb(255, 162, 146, 255));
        using var core = new SolidBrush(Color.White);
        g.FillPolygon(brush, new[]
        {
            new System.Drawing.Point(32, 6), new System.Drawing.Point(40, 24),
            new System.Drawing.Point(58, 32), new System.Drawing.Point(40, 40),
            new System.Drawing.Point(32, 58), new System.Drawing.Point(24, 40),
            new System.Drawing.Point(6, 32), new System.Drawing.Point(24, 24)
        });
        g.FillEllipse(core, 26, 26, 12, 12);
        return bmp;
    }

    private void DisposeFrames()
    {
        foreach (var list in _frames.Values)
        {
            foreach (var f in list) f.Dispose();
        }
        _frames.Clear();
    }

    public void Dispose()
    {
        DisposeFrames();
        _fallbackBitmap?.Dispose();
    }
}
