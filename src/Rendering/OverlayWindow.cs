using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Numerics;
using System.Runtime.InteropServices;
using GeminiMousePendant.Core;
using GeminiMousePendant.Models;
using GeminiMousePendant.Native;

namespace GeminiMousePendant.Rendering;

public sealed class OverlayWindow : IDisposable
{
    private const string WindowClassName = "GeminiMousePendantLayeredOverlayClass";
    private static bool _classRegistered;
    private static Win32.WndProcDelegate? _staticWndProc;

    private IntPtr _hwnd;
    private bool _visible;
    private double _topmostRefreshTimer;

    // Persistent Win32 DIBSection backbuffer (zero per-frame GetHbitmap allocation!)
    private IntPtr _screenDc;
    private IntPtr _memDc;
    private IntPtr _dibHBitmap;
    private IntPtr _oldBitmap;
    private IntPtr _dibBits;
    private Bitmap? _dibBitmap;
    private int _bufWidth;
    private int _bufHeight;

    // Reusable spline point buffer (zero per-frame heap churn)
    private readonly List<PointF> _splinePoints = new(128);

    public IntPtr Handle => _hwnd;
    public bool IsVisible => _visible;

    public OverlayWindow()
    {
        RegisterWindowClass();

        int exStyle =
            Win32.WS_EX_LAYERED |
            Win32.WS_EX_TRANSPARENT |
            Win32.WS_EX_TOPMOST |
            Win32.WS_EX_TOOLWINDOW |
            Win32.WS_EX_NOACTIVATE;

        _hwnd = Win32.CreateWindowEx(
            exStyle,
            WindowClassName,
            "Gemini Mouse Pendant Overlay",
            Win32.WS_POPUP,
            0, 0, 256, 256,
            IntPtr.Zero, IntPtr.Zero,
            Win32.GetModuleHandle(null),
            IntPtr.Zero);

        if (_hwnd == IntPtr.Zero)
            throw new InvalidOperationException($"Failed to create overlay window. Win32 error: {Marshal.GetLastWin32Error()}");

        _screenDc = Win32.GetDC(IntPtr.Zero);
        _memDc = Win32.CreateCompatibleDC(_screenDc);
    }

    private static void RegisterWindowClass()
    {
        if (_classRegistered) return;
        _staticWndProc = (hWnd, msg, wParam, lParam) => Win32.DefWindowProc(hWnd, msg, wParam, lParam);

        var wc = new Win32.WNDCLASSEX
        {
            cbSize = (uint)Marshal.SizeOf<Win32.WNDCLASSEX>(),
            lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_staticWndProc),
            hInstance = Win32.GetModuleHandle(null),
            lpszClassName = WindowClassName
        };

        Win32.RegisterClassEx(ref wc);
        _classRegistered = true;
    }

    public void PumpMessages()
    {
        while (Win32.PeekMessage(out var msg, IntPtr.Zero, 0, 0, Win32.PM_REMOVE))
        {
            Win32.TranslateMessage(ref msg);
            Win32.DispatchMessage(ref msg);
        }
    }

    public void SetVisible(bool visible)
    {
        if (_hwnd == IntPtr.Zero) return;
        if (_visible == visible) return;
        _visible = visible;
        Win32.ShowWindow(_hwnd, visible ? Win32.SW_SHOWNOACTIVATE : Win32.SW_HIDE);
        if (visible)
        {
            Win32.SetWindowPos(_hwnd, Win32.HWND_TOPMOST, 0, 0, 0, 0,
                Win32.SWP_NOMOVE | Win32.SWP_NOSIZE | Win32.SWP_NOACTIVATE);
        }
    }

    private void EnsureDibBuffer(int allocW, int allocH)
    {
        if (_dibBitmap != null && allocW <= _bufWidth && allocH <= _bufHeight &&
            (_bufWidth - allocW < 256) && (_bufHeight - allocH < 256))
        {
            return;
        }

        ReleaseDibBuffer();

        _bufWidth = allocW;
        _bufHeight = allocH;

        var bmi = new Win32.BITMAPINFO
        {
            bmiHeader = new Win32.BITMAPINFOHEADER
            {
                biSize = (uint)Marshal.SizeOf<Win32.BITMAPINFOHEADER>(),
                biWidth = _bufWidth,
                biHeight = -_bufHeight, // top-down DIB matching GDI+ scanline order!
                biPlanes = 1,
                biBitCount = 32,
                biCompression = 0 // BI_RGB
            }
        };

        _dibHBitmap = Win32.CreateDIBSection(_screenDc, ref bmi, Win32.DIB_RGB_COLORS, out _dibBits, IntPtr.Zero, 0);
        if (_dibHBitmap == IntPtr.Zero || _dibBits == IntPtr.Zero)
            throw new InvalidOperationException("CreateDIBSection failed.");

        _oldBitmap = Win32.SelectObject(_memDc, _dibHBitmap);
        _dibBitmap = new Bitmap(_bufWidth, _bufHeight, _bufWidth * 4, PixelFormat.Format32bppPArgb, _dibBits);
    }

    private void ReleaseDibBuffer()
    {
        _dibBitmap?.Dispose();
        _dibBitmap = null;

        if (_oldBitmap != IntPtr.Zero && _memDc != IntPtr.Zero)
        {
            Win32.SelectObject(_memDc, _oldBitmap);
            _oldBitmap = IntPtr.Zero;
        }
        if (_dibHBitmap != IntPtr.Zero)
        {
            Win32.DeleteObject(_dibHBitmap);
            _dibHBitmap = IntPtr.Zero;
        }
        _dibBits = IntPtr.Zero;
        _bufWidth = 0;
        _bufHeight = 0;
    }

    public unsafe void Render(
        double dt,
        PhysicsEngine physics,
        PendantConfig config,
        Bitmap spriteFrame,
        ParticleSystem particles,
        bool isAltHovering,
        double effectiveOpacity = -1.0)
    {
        if (_hwnd == IntPtr.Zero || !_visible) return;

        double scale = config.IntegerScaleSnap
            ? Math.Max(1.0, Math.Round(config.DisplayScale))
            : config.DisplayScale;

        float drawW = (float)(spriteFrame.Width * scale);
        float drawH = (float)(spriteFrame.Height * scale);
        float spriteDiag = (float)Math.Sqrt(drawW * drawW + drawH * drawH) * 0.65f + 24f;

        var nodes = physics.Nodes;
        float minX = float.MaxValue, minY = float.MaxValue;
        float maxX = float.MinValue, maxY = float.MinValue;

        void Expand(float x, float y, float pad)
        {
            if (x - pad < minX) minX = x - pad;
            if (y - pad < minY) minY = y - pad;
            if (x + pad > maxX) maxX = x + pad;
            if (y + pad > maxY) maxY = y + pad;
        }

        for (int i = 0; i < nodes.Length; i++)
            Expand(nodes[i].X, nodes[i].Y, 22f);

        Vector2 attach = physics.PendantAttachPos;
        Expand(attach.X, attach.Y, spriteDiag);

        var plist = particles.Particles;
        for (int i = 0; i < plist.Count; i++)
            Expand(plist[i].Position.X, plist[i].Position.Y, 24f);

        int winLeft = (int)Math.Floor(minX);
        int winTop = (int)Math.Floor(minY);
        int reqW = Math.Clamp((int)Math.Ceiling(maxX - winLeft) + 4, 128, 1280);
        int reqH = Math.Clamp((int)Math.Ceiling(maxY - winTop) + 4, 128, 1280);

        int allocW = ((reqW + 63) / 64) * 64;
        int allocH = ((reqH + 63) / 64) * 64;
        EnsureDibBuffer(allocW, allocH);

        // Ultra-fast clear of DIB pixel buffer to transparent (~0.02 ms)
        new Span<byte>((void*)_dibBits, _bufWidth * _bufHeight * 4).Clear();

        using (var g = Graphics.FromImage(_dibBitmap!))
        {
            g.CompositingMode = CompositingMode.SourceOver;

            // 1. Draw Smooth Catmull-Rom Rope (zero window-grid staircase shimmer!)
            if (config.RopeStyle != RopeStyle.Hidden && nodes.Length >= 2)
            {
                DrawSmoothRope(g, nodes, winLeft, winTop, config);
            }

            // 2. Draw Alt-Pin marker when Alt is held
            g.SmoothingMode = SmoothingMode.None;
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;

            if (physics.IsAltPinned && nodes.Length > 0)
            {
                DrawPixelStar4(
                    g,
                    (int)Math.Round(nodes[0].X - winLeft),
                    (int)Math.Round(nodes[0].Y - winTop),
                    3,
                    Color.FromArgb(245, 255, 224, 102),
                    Color.White);
            }

            // 3. Draw Crisp Pixel Gemini Catgirl Sprite (smooth position, pixel-stable angle, mochi squash-stretch!)
            float localAttachX = attach.X - winLeft;
            float localAttachY = attach.Y - winTop;

            var state = g.Save();
            g.TranslateTransform(localAttachX, localAttachY);
            float renderAngle = (float)physics.GetRenderedAngleDeg(config);
            if (Math.Abs(renderAngle) > 0.01f)
            {
                g.RotateTransform(renderAngle);
            }

            float sx = (float)physics.ScaleX;
            float sy = (float)physics.ScaleY;
            float effW = drawW * sx;
            float effH = drawH * sy;
            float offsetX = -(float)(config.PendantAnchorX * effW);
            float offsetY = -(float)(config.PendantAnchorY * effH);

            if (isAltHovering || physics.IsGrabbed)
            {
                using var pen = new Pen(
                    physics.IsGrabbed ? Color.FromArgb(220, 255, 162, 224) : Color.FromArgb(180, 134, 218, 255),
                    2f);
                pen.DashStyle = DashStyle.Dot;
                g.DrawRectangle(pen, offsetX - 3, offsetY - 3, effW + 6, effH + 6);
            }

            g.DrawImage(spriteFrame, new RectangleF(offsetX, offsetY, effW, effH));
            g.Restore(state);

            // 4. Draw Crisp Pixel Particles
            DrawParticles(g, particles, winLeft, winTop);
        }

        // Direct UpdateLayeredWindow from persistent DIB memory DC (zero GDI allocations!)
        Win32.GdiFlush();
        double finalOpacity = effectiveOpacity >= 0.0 ? effectiveOpacity : config.Opacity;
        byte alpha = (byte)Math.Clamp((int)Math.Round(finalOpacity * 255.0), 18, 255);
        var size = new Win32.SIZE(_bufWidth, _bufHeight);
        var srcPt = new Win32.POINT(0, 0);
        var dstPt = new Win32.POINT(winLeft, winTop);
        var blend = new Win32.BLENDFUNCTION
        {
            BlendOp = Win32.AC_SRC_OVER,
            BlendFlags = 0,
            SourceConstantAlpha = alpha,
            AlphaFormat = Win32.AC_SRC_ALPHA
        };
        Win32.UpdateLayeredWindow(_hwnd, _screenDc, ref dstPt, ref size, _memDc, ref srcPt, 0, ref blend, Win32.ULW_ALPHA);

        // Periodically reaffirm TOPMOST without activating
        _topmostRefreshTimer += dt;
        if (_topmostRefreshTimer >= 1.8)
        {
            _topmostRefreshTimer = 0;
            Win32.SetWindowPos(_hwnd, Win32.HWND_TOPMOST, 0, 0, 0, 0,
                Win32.SWP_NOMOVE | Win32.SWP_NOSIZE | Win32.SWP_NOACTIVATE);
        }
    }

    private void BuildCatmullRomCurve(ReadOnlySpan<Vector2> nodes, int winLeft, int winTop, int subdivsPerSegment = 5)
    {
        _splinePoints.Clear();
        int n = nodes.Length;
        if (n < 2) return;

        for (int i = 0; i < n - 1; i++)
        {
            Vector2 p0 = nodes[Math.Max(0, i - 1)];
            Vector2 p1 = nodes[i];
            Vector2 p2 = nodes[i + 1];
            Vector2 p3 = nodes[Math.Min(n - 1, i + 2)];

            int steps = (i == n - 2) ? subdivsPerSegment : subdivsPerSegment - 1;
            for (int s = 0; s <= steps; s++)
            {
                float t = (float)s / subdivsPerSegment;
                float t2 = t * t;
                float t3 = t2 * t;

                // Standard centripetal-like Catmull-Rom formula
                Vector2 pt = 0.5f * (
                    (2f * p1) +
                    (-p0 + p2) * t +
                    (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 +
                    (-p0 + 3f * p1 - 3f * p2 + p3) * t3);

                _splinePoints.Add(new PointF(pt.X - winLeft, pt.Y - winTop));
            }
        }
    }

    private void DrawSmoothRope(Graphics g, ReadOnlySpan<Vector2> nodes, int winLeft, int winTop, PendantConfig config)
    {
        BuildCatmullRomCurve(nodes, winLeft, winTop, subdivsPerSegment: 5);
        if (_splinePoints.Count < 2) return;

        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;

        float width = Math.Clamp(config.RopeThickness, 1, 5);
        Color outlineDark = Color.FromArgb(220, 42, 34, 78);
        int count = _splinePoints.Count;

        if (config.RopeStyle == RopeStyle.StarChain)
        {
            float coreW = width + 0.6f;
            // 1. Slim dark-indigo outer casing along smooth spline
            using (var outlinePen = new Pen(outlineDark, coreW + 1.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            {
                g.DrawLines(outlinePen, _splinePoints.ToArray());
            }

            // 2. Smooth Gemini sky-blue -> lavender -> pink inner cord
            for (int i = 0; i < count - 1; i++)
            {
                float t = (float)i / Math.Max(1, count - 2);
                using var segPen = new Pen(LerpGeminiColor(t), coreW) { StartCap = LineCap.Round, EndCap = LineCap.Round };
                g.DrawLine(segPen, _splinePoints[i], _splinePoints[i + 1]);
            }

            // 3. Crisp pixel Gemini 4-point stars gliding smoothly at evenly spaced nodes
            g.SmoothingMode = SmoothingMode.None;
            for (int i = 0; i < nodes.Length; i++)
            {
                if (i == 0 || i == nodes.Length - 1 || i % 3 == 0)
                {
                    int nx = (int)Math.Round(nodes[i].X - winLeft);
                    int ny = (int)Math.Round(nodes[i].Y - winTop);
                    Color starColor = i == 0
                        ? Color.FromArgb(255, 130, 226, 255)
                        : (i % 2 == 0 ? Color.FromArgb(255, 255, 226, 120) : Color.FromArgb(255, 214, 152, 255));
                    DrawPixelStar4(g, nx, ny, i == 0 ? 2 : 1, starColor, Color.White);
                }
            }
        }
        else if (config.RopeStyle == RopeStyle.GradientRibbon)
        {
            float ribW = width + 2.2f;
            using (var outlinePen = new Pen(outlineDark, ribW + 2.0f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            {
                g.DrawLines(outlinePen, _splinePoints.ToArray());
            }

            for (int i = 0; i < count - 1; i++)
            {
                float t = (float)i / Math.Max(1, count - 2);
                using var segPen = new Pen(LerpGeminiColor(t), ribW) { StartCap = LineCap.Round, EndCap = LineCap.Round };
                g.DrawLine(segPen, _splinePoints[i], _splinePoints[i + 1]);
            }

            // Soft inner silk highlight
            using var sheenPen = new Pen(Color.FromArgb(110, 255, 255, 255), Math.Max(1f, ribW * 0.32f))
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round,
                LineJoin = LineJoin.Round
            };
            g.DrawLines(sheenPen, _splinePoints.ToArray());
        }
        else if (config.RopeStyle == RopeStyle.RetroChain)
        {
            // Subtle inner dark wire + evenly arc-length spaced metallic keychain beads
            using (var wirePen = new Pen(outlineDark, Math.Max(1.5f, width * 0.7f)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            {
                g.DrawLines(wirePen, _splinePoints.ToArray());
            }

            float spacing = Math.Max(6.0f, width * 2.4f + 2.0f);
            float accum = 0f;
            int beadIdx = 0;
            float rOuter = Math.Max(2.8f, width * 0.85f + 1.4f);
            float rInner = Math.Max(1.7f, width * 0.60f + 0.8f);

            using var darkBrush = new SolidBrush(outlineDark);
            using var lightBead = new SolidBrush(Color.FromArgb(250, 228, 236, 250));
            using var midBead = new SolidBrush(Color.FromArgb(250, 152, 166, 198));

            void DrawBead(PointF pt, int idx)
            {
                g.FillEllipse(darkBrush, pt.X - rOuter, pt.Y - rOuter, rOuter * 2f, rOuter * 2f);
                g.FillEllipse((idx & 1) == 0 ? lightBead : midBead, pt.X - rInner, pt.Y - rInner, rInner * 2f, rInner * 2f);
            }

            DrawBead(_splinePoints[0], beadIdx++);
            for (int i = 1; i < count; i++)
            {
                PointF a = _splinePoints[i - 1];
                PointF b = _splinePoints[i];
                float seg = float.Hypot(b.X - a.X, b.Y - a.Y);
                if (seg < 0.001f) continue;

                float dist = accum + seg;
                while (dist >= spacing)
                {
                    float remain = spacing - accum;
                    float frac = remain / seg;
                    PointF pos = new(a.X + (b.X - a.X) * frac, a.Y + (b.Y - a.Y) * frac);
                    DrawBead(pos, beadIdx++);
                    a = pos;
                    seg = float.Hypot(b.X - a.X, b.Y - a.Y);
                    accum = 0f;
                    dist = seg;
                }
                accum = dist;
            }
        }
        else if (config.RopeStyle == RopeStyle.SolidMinimal)
        {
            Color ropeColor = ParseHexColor(config.CustomRopeColorHex, Color.FromArgb(255, 242, 139, 184));
            Color softEdge = Color.FromArgb(150, Math.Max(0, ropeColor.R - 90), Math.Max(0, ropeColor.G - 90), Math.Max(0, ropeColor.B - 70));
            float coreW = width + 0.8f;

            using var edgePen = new Pen(softEdge, coreW + 1.4f)
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round,
                LineJoin = LineJoin.Round
            };
            using var mainPen = new Pen(ropeColor, coreW)
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round,
                LineJoin = LineJoin.Round
            };
            var pts = _splinePoints.ToArray();
            g.DrawLines(edgePen, pts);
            g.DrawLines(mainPen, pts);
        }
    }

    private static Color ParseHexColor(string? hex, Color fallback)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(hex) && hex.StartsWith('#') && hex.Length == 7)
            {
                int r = Convert.ToInt32(hex.Substring(1, 2), 16);
                int g = Convert.ToInt32(hex.Substring(3, 2), 16);
                int b = Convert.ToInt32(hex.Substring(5, 2), 16);
                return Color.FromArgb(255, r, g, b);
            }
        }
        catch { }
        return fallback;
    }

    private static Color LerpGeminiColor(float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        Color c0 = Color.FromArgb(255, 110, 214, 255);
        Color c1 = Color.FromArgb(255, 146, 142, 255);
        Color c2 = Color.FromArgb(255, 240, 150, 232);

        if (t < 0.5f)
        {
            float u = t * 2f;
            return Color.FromArgb(255,
                (int)(c0.R + (c1.R - c0.R) * u),
                (int)(c0.G + (c1.G - c0.G) * u),
                (int)(c0.B + (c1.B - c0.B) * u));
        }
        else
        {
            float u = (t - 0.5f) * 2f;
            return Color.FromArgb(255,
                (int)(c1.R + (c2.R - c1.R) * u),
                (int)(c1.G + (c2.G - c1.G) * u),
                (int)(c1.B + (c2.B - c1.B) * u));
        }
    }

    private static void DrawParticles(Graphics g, ParticleSystem particles, int winLeft, int winTop)
    {
        var list = particles.Particles;
        for (int i = 0; i < list.Count; i++)
        {
            var p = list[i];
            float lifeFrac = (float)(p.Age / p.Lifetime);
            int alpha = (int)Math.Clamp((1.0f - Math.Pow(lifeFrac, 1.8)) * 255.0, 0, 255);
            if (alpha <= 10) continue;

            int lx = (int)Math.Round(p.Position.X - winLeft);
            int ly = (int)Math.Round(p.Position.Y - winTop);
            Color c = Color.FromArgb(alpha, p.Color.R, p.Color.G, p.Color.B);
            Color hi = Color.FromArgb(alpha, p.HighlightColor.R, p.HighlightColor.G, p.HighlightColor.B);

            switch (p.Kind)
            {
                case ParticleKind.GeminiStar:
                    int unit = lifeFrac < 0.25f ? p.BaseSize : Math.Max(1, (int)Math.Round(p.BaseSize * (1.0f - lifeFrac * 0.5f)));
                    DrawPixelStar4(g, lx, ly, unit, c, hi);
                    break;

                case ParticleKind.Heart:
                    DrawPixelHeart(g, lx, ly, p.BaseSize, c, hi);
                    break;

                case ParticleKind.SleepZ:
                    DrawPixelZ(g, lx, ly, p.BaseSize, c, hi);
                    break;
            }
        }
    }

    private static void DrawPixelStar4(Graphics g, int cx, int cy, int u, Color main, Color core)
    {
        using var mainBrush = new SolidBrush(main);
        using var coreBrush = new SolidBrush(core);

        // Sleek 4-point Gemini pixel star (sharp 1u tips + 3u diamond body + white core)
        g.FillRectangle(mainBrush, cx - u / 2, cy - u * 3, u, u * 7);
        g.FillRectangle(mainBrush, cx - u * 3, cy - u / 2, u * 7, u);
        g.FillRectangle(mainBrush, cx - u, cy - u, u * 3, u * 3);
        g.FillRectangle(coreBrush, cx - u / 2, cy - u / 2, u, u);
    }

    private static void DrawPixelHeart(Graphics g, int cx, int cy, int u, Color main, Color hi)
    {
        using var b = new SolidBrush(main);
        using var h = new SolidBrush(hi);
        g.FillRectangle(b, cx - 2 * u, cy - 2 * u, u, u);
        g.FillRectangle(b, cx + 1 * u, cy - 2 * u, u, u);
        g.FillRectangle(b, cx - 3 * u, cy - 1 * u, 6 * u, 2 * u);
        g.FillRectangle(b, cx - 2 * u, cy + 1 * u, 4 * u, u);
        g.FillRectangle(b, cx - 1 * u, cy + 2 * u, 2 * u, u);
        g.FillRectangle(h, cx - 2 * u, cy - 1 * u, u, u);
    }

    private static void DrawPixelZ(Graphics g, int cx, int cy, int u, Color main, Color outline)
    {
        using var ob = new SolidBrush(outline);
        using var b = new SolidBrush(main);

        void Rect(int rx, int ry, int rw, int rh)
        {
            g.FillRectangle(ob, cx + rx * u - 1, cy + ry * u - 1, rw * u + 2, rh * u + 2);
            g.FillRectangle(b, cx + rx * u, cy + ry * u, rw * u, rh * u);
        }

        Rect(-2, -2, 5, 1);
        Rect(1, -1, 1, 1);
        Rect(0, 0, 1, 1);
        Rect(-1, 1, 1, 1);
        Rect(-2, 2, 5, 1);
    }

    public void Dispose()
    {
        ReleaseDibBuffer();
        if (_memDc != IntPtr.Zero)
        {
            Win32.DeleteDC(_memDc);
            _memDc = IntPtr.Zero;
        }
        if (_screenDc != IntPtr.Zero)
        {
            Win32.ReleaseDC(IntPtr.Zero, _screenDc);
            _screenDc = IntPtr.Zero;
        }
        if (_hwnd != IntPtr.Zero)
        {
            Win32.DestroyWindow(_hwnd);
            _hwnd = IntPtr.Zero;
        }
    }
}
