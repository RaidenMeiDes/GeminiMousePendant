using System.Numerics;
using System.Runtime.InteropServices;
using GeminiMousePendant.Models;
using GeminiMousePendant.Native;

namespace GeminiMousePendant.Core;

public sealed class PhysicsEngine
{
    private const double FixedDt = 1.0 / 240.0;
    private double _elapsedTime;

    private Vector2[] _nodes = Array.Empty<Vector2>();
    private Vector2[] _prevNodes = Array.Empty<Vector2>();
    private int _segmentCount = -1;

    private Vector2 _lastCursorPos;
    private bool _initialized;

    // Alt-interact pinning & grab state
    public bool IsAltPinned { get; private set; }
    public bool IsGrabbed { get; private set; }
    private Vector2 _pinnedAnchorPos;
    private Vector2 _grabOffset;
    private Vector2 _grabVelocity;

    // Screen-edge soft landing telemetry
    public bool IsGrounded { get; private set; }
    private double _landingSquashCooldown;

    // Mochi Squash & Stretch damped harmonic oscillator + breathing
    private double _squash;
    private double _squashVel;
    public double ScaleX { get; private set; } = 1.0;
    public double ScaleY { get; private set; } = 1.0;
    public double SquashSpeed => Math.Abs(_squashVel) + Math.Abs(_squash);

    // Cached current monitor & virtual desktop bounds (refreshed periodically)
    private double _boundsRefreshAccum = 1.0;
    private float _boundMinX = -10000f;
    private float _boundMaxX = 10000f;
    private float _boundMinY = -10000f;
    private float _boundMaxY = 10000f;

    // Telemetry exposed to state machine & renderer
    public Vector2 CursorPos { get; private set; }
    public Vector2 AnchorPos => _nodes.Length > 0 ? _nodes[0] : CursorPos;
    public Vector2 PendantAttachPos => _nodes.Length > 0 ? _nodes[^1] : CursorPos;
    public Vector2 SmoothedCursorVelocity { get; private set; }
    public Vector2 PendantVelocity { get; private set; }
    public double InstantCursorSpeed { get; private set; }
    public double PendantSpeed => PendantVelocity.Length();
    public double TimeSinceCursorMove { get; private set; }

    public double PendantAngleDeg { get; private set; }
    public double AngularVelocityDeg { get; private set; }

    public ReadOnlySpan<Vector2> Nodes => _nodes;

    public bool IsSettled =>
        !IsGrabbed &&
        !IsAltPinned &&
        TimeSinceCursorMove > 0.65 &&
        PendantSpeed < 3.5 &&
        Math.Abs(AngularVelocityDeg) < 1.5 &&
        SquashSpeed < 0.008;

    public void EnsureInitialized(Vector2 cursorPos, PendantConfig config)
    {
        if (!_initialized || _segmentCount != config.RopeSegments)
        {
            RebuildChain(cursorPos, config);
            _initialized = true;
        }
    }

    private void RebuildChain(Vector2 cursorPos, PendantConfig config)
    {
        int oldLen = _nodes.Length;
        Vector2 oldEnd = oldLen > 0
            ? _nodes[^1]
            : cursorPos + new Vector2((float)config.CursorOffsetX, (float)(config.CursorOffsetY + config.RopeLength));
        Vector2 anchor = IsAltPinned
            ? _pinnedAnchorPos
            : cursorPos + new Vector2((float)config.CursorOffsetX, (float)config.CursorOffsetY);

        _segmentCount = Math.Clamp(config.RopeSegments, 3, 22);
        int count = _segmentCount + 1;
        _nodes = new Vector2[count];
        _prevNodes = new Vector2[count];

        for (int i = 0; i < count; i++)
        {
            float t = (float)i / _segmentCount;
            Vector2 p = oldLen > 0
                ? Vector2.Lerp(anchor, oldEnd, t)
                : anchor + new Vector2(0, (float)(config.RopeLength * t));
            _nodes[i] = p;
            _prevNodes[i] = p;
        }

        _lastCursorPos = cursorPos;
        CursorPos = cursorPos;
    }

    public void TriggerSquash(double impulse)
    {
        // Positive impulse = mochi squish (wider X, shorter Y), rebounds softly!
        _squashVel = Math.Clamp(_squashVel + impulse * 14.0, -4.5, 4.5);
        _squash = Math.Clamp(_squash + impulse * 0.35, -0.20, 0.24);
    }

    public void SetAltPinned(bool pinned, Vector2 cursorPos, PendantConfig config)
    {
        if (pinned && !IsAltPinned)
        {
            IsAltPinned = true;
            _pinnedAnchorPos = _nodes.Length > 0
                ? _nodes[0]
                : cursorPos + new Vector2((float)config.CursorOffsetX, (float)config.CursorOffsetY);
        }
        else if (!pinned && IsAltPinned)
        {
            IsAltPinned = false;
            if (IsGrabbed)
            {
                ReleaseGrab();
            }
        }
    }

    public void BeginGrab(Vector2 cursorPos)
    {
        if (_nodes.Length == 0) return;
        IsGrabbed = true;
        _grabOffset = _nodes[^1] - cursorPos;
        _grabVelocity = Vector2.Zero;
        TriggerSquash(-0.08); // tiny vertical tug stretch when picked up!
    }

    public void ReleaseGrab()
    {
        if (!IsGrabbed) return;
        IsGrabbed = false;
        if (_nodes.Length > 0)
        {
            Vector2 clampedVel = _grabVelocity * 1.25f;
            float maxFling = 4200f;
            if (clampedVel.Length() > maxFling)
                clampedVel = Vector2.Normalize(clampedVel) * maxFling;

            _prevNodes[^1] = _nodes[^1] - clampedVel * (float)FixedDt;
            AngularVelocityDeg += Math.Clamp(-clampedVel.X * 0.16, -420.0, 420.0);
            TriggerSquash(0.12);
        }
    }

    public void TriggerTestImpulse()
    {
        if (_nodes.Length < 2) return;
        float dir = Random.Shared.Next(2) == 0 ? 1f : -1f;
        Vector2 impulse = new(dir * 1700f, -450f);
        _prevNodes[^1] = _nodes[^1] - impulse * (float)FixedDt;
        AngularVelocityDeg += dir * 320.0;
        TriggerSquash(-0.10);
        TimeSinceCursorMove = 0;
    }

    public void Step(double dt, Vector2 rawCursorPos, PendantConfig config, int spriteLogicalW = 40, int spriteLogicalH = 40, bool isSleeping = false)
    {
        dt = Math.Clamp(dt, 0.001, 0.05);
        EnsureInitialized(rawCursorPos, config);
        _elapsedTime += dt;
        _landingSquashCooldown = Math.Max(0, _landingSquashCooldown - dt);

        if (config.ClampToScreenEdges)
        {
            _boundsRefreshAccum += dt;
            if (_boundsRefreshAccum >= 0.12)
            {
                _boundsRefreshAccum = 0;
                RefreshScreenBounds(rawCursorPos);
            }
        }

        Vector2 startCursor = _lastCursorPos;
        Vector2 deltaCursor = rawCursorPos - startCursor;
        float moveDist = deltaCursor.Length();
        if (moveDist > 1.0f)
            TimeSinceCursorMove = 0;
        else
            TimeSinceCursorMove += dt;

        bool teleported = moveDist > 800f;
        Vector2 instVel = teleported ? Vector2.Zero : deltaCursor / (float)dt;
        InstantCursorSpeed = instVel.Length();

        float emaAlpha = (float)(1.0 - Math.Exp(-dt * 16.0));
        SmoothedCursorVelocity = Vector2.Lerp(SmoothedCursorVelocity, instVel, emaAlpha);

        if (IsGrabbed)
        {
            _grabVelocity = Vector2.Lerp(_grabVelocity, instVel, (float)(1.0 - Math.Exp(-dt * 22.0)));
        }

        // Compute pixel footprint for soft screen-edge landing
        double scale = config.IntegerScaleSnap
            ? Math.Max(1.0, Math.Round(config.DisplayScale))
            : config.DisplayScale;
        float drawW = (float)(spriteLogicalW * scale);
        float drawH = (float)(spriteLogicalH * scale);

        int substeps = Math.Clamp((int)Math.Ceiling(dt / FixedDt), 1, 10);
        double subDt = dt / substeps;

        IsGrounded = false;
        for (int s = 1; s <= substeps; s++)
        {
            float frac = (float)s / substeps;
            Vector2 interpCursor = teleported ? rawCursorPos : Vector2.Lerp(startCursor, rawCursorPos, frac);
            Substep(subDt, interpCursor, config, drawW, drawH);
        }

        UpdateSquashAndBreath(dt, config, isSleeping);

        _lastCursorPos = rawCursorPos;
        CursorPos = rawCursorPos;
    }

    private void RefreshScreenBounds(Vector2 cursorPos)
    {
        var pt = new Win32.POINT((int)Math.Round(cursorPos.X), (int)Math.Round(cursorPos.Y));
        IntPtr mon = Win32.MonitorFromPoint(pt, Win32.MONITOR_DEFAULTTONEAREST);
        if (mon != IntPtr.Zero)
        {
            var info = new Win32.MONITORINFO { cbSize = (uint)Marshal.SizeOf<Win32.MONITORINFO>() };
            if (Win32.GetMonitorInfo(mon, ref info))
            {
                // Use full virtual X range so crossing between dual monitors never hits a false wall,
                // while Y stays cleanly inside the active monitor's top/bottom edges!
                int vx = Win32.GetSystemMetrics(Win32.SM_XVIRTUALSCREEN);
                int vw = Win32.GetSystemMetrics(Win32.SM_CXVIRTUALSCREEN);
                _boundMinX = vw > 0 ? vx : info.rcMonitor.Left;
                _boundMaxX = vw > 0 ? vx + vw : info.rcMonitor.Right;
                _boundMinY = info.rcMonitor.Top;
                _boundMaxY = info.rcMonitor.Bottom;
            }
        }
    }

    private void Substep(double dt, Vector2 cursorPos, PendantConfig config, float drawW, float drawH)
    {
        int count = _nodes.Length;
        if (count < 2) return;

        Vector2 anchorTarget = IsAltPinned
            ? _pinnedAnchorPos
            : cursorPos + new Vector2((float)config.CursorOffsetX, (float)config.CursorOffsetY);

        if (!IsAltPinned && Vector2.Distance(_nodes[0], anchorTarget) > 450f)
        {
            Vector2 shift = anchorTarget - _nodes[0];
            for (int i = 0; i < count; i++)
            {
                _nodes[i] += shift * 0.90f;
                _prevNodes[i] += shift * 0.90f;
            }
        }
        _nodes[0] = anchorTarget;
        _prevNodes[0] = anchorTarget;

        double dragRate = 0.42 + config.AirDrag * 6.5;
        float stepDamp = (float)Math.Exp(-dragRate * dt);
        float gravityY = (float)config.Gravity;
        float dtF = (float)dt;
        float dtSq = dtF * dtF;

        float floatBobY = config.Gravity < 450.0
            ? (float)(Math.Sin(_elapsedTime * 3.1) * 95.0)
            : 0f;

        for (int i = 1; i < count; i++)
        {
            if (IsGrabbed && i == count - 1)
            {
                Vector2 target = cursorPos + _grabOffset;
                _prevNodes[i] = _nodes[i];
                _nodes[i] = target;
                continue;
            }

            Vector2 current = _nodes[i];
            Vector2 vel = (current - _prevNodes[i]) * stepDamp;

            float maxStepDisp = 36f;
            float vLen = vel.Length();
            if (vLen > maxStepDisp)
                vel = vel / vLen * maxStepDisp;

            _prevNodes[i] = current;

            float massFactor = (i == count - 1) ? 1.0f : 0.88f;
            Vector2 accel = new(0f, (gravityY * massFactor) + (i == count - 1 ? floatBobY : 0f));

            if (config.Gravity < 950.0 && i == count - 1)
            {
                accel.X += (float)(Math.Sin(_elapsedTime * 2.1) * 35.0);
            }

            _nodes[i] = current + vel + accel * dtSq;
        }

        // Bidirectional pure-Verlet distance constraints
        float segLen = (float)(config.RopeLength / _segmentCount);
        float stiffness = (float)Math.Clamp(config.SpringStiffness, 0.15, 1.0);
        int iterations = stiffness > 0.65f ? 16 : 12;
        float invMassEnd = (float)(1.0 / Math.Clamp(config.PendantMass, 0.5, 5.0));

        // Footprints for screen-edge soft landing
        float halfW = drawW * 0.42f;
        float topExtent = (float)(config.PendantAnchorY * drawH);
        float bottomExtent = (float)(Math.Max(0.25, 0.90 - config.PendantAnchorY) * drawH);
        float minX = _boundMinX + halfW;
        float maxX = _boundMaxX - halfW;
        float minY = _boundMinY + topExtent;
        float maxY = _boundMaxY - bottomExtent;

        for (int iter = 0; iter < iterations; iter++)
        {
            _nodes[0] = anchorTarget;
            if (IsGrabbed)
                _nodes[count - 1] = cursorPos + _grabOffset;

            bool reverse = (iter & 1) == 1;
            int start = reverse ? count - 2 : 0;
            int end = reverse ? -1 : count - 1;
            int step = reverse ? -1 : 1;

            for (int i = start; i != end; i += step)
            {
                Vector2 p1 = _nodes[i];
                Vector2 p2 = _nodes[i + 1];
                Vector2 delta = p2 - p1;
                float dist = delta.Length();
                if (dist < 0.0001f) continue;

                float diff = (dist - segLen) / dist;
                float relax = IsGrabbed ? stiffness * 0.45f : stiffness;

                float w1 = (i == 0) ? 0f : 1.0f;
                float w2 = (IsGrabbed && i + 1 == count - 1)
                    ? 0f
                    : (i + 1 == count - 1 ? invMassEnd : 1.0f);

                float wSum = w1 + w2;
                if (wSum <= 0.0001f) continue;

                Vector2 correction = delta * diff * relax;
                _nodes[i] = p1 + correction * (w1 / wSum);
                _nodes[i + 1] = p2 - correction * (w2 / wSum);
            }

            // Keep pendant & rope gently inside screen bounds during constraint passes so she sits cleanly on bottom edge
            if (config.ClampToScreenEdges && !IsGrabbed && maxY > minY && maxX > minX)
            {
                for (int i = 1; i < count - 1; i++)
                {
                    if (_nodes[i].Y > _boundMaxY - 6f) _nodes[i].Y = _boundMaxY - 6f;
                }

                ref Vector2 bob = ref _nodes[count - 1];
                if (bob.Y > maxY) bob.Y = maxY;
                if (bob.Y < minY) bob.Y = minY;
                if (bob.X < minX) bob.X = minX;
                if (bob.X > maxX) bob.X = maxX;
            }
        }

        // Apply soft elastic landing bounce & floor friction on the end node
        if (config.ClampToScreenEdges && !IsGrabbed && maxY > minY && maxX > minX)
        {
            Vector2 bob = _nodes[count - 1];
            Vector2 prev = _prevNodes[count - 1];
            Vector2 v = bob - prev;

            if (bob.Y >= maxY - 0.5f)
            {
                IsGrounded = true;
                float downSpeed = v.Y / dtF;
                if (downSpeed > 220f && _landingSquashCooldown <= 0)
                {
                    TriggerSquash(Math.Clamp(downSpeed / 1600.0, 0.08, 0.16));
                    _landingSquashCooldown = 0.28;
                }
                // Soft plushie bounce + gentle horizontal sliding friction
                float bounceVy = v.Y > 0.4f ? -v.Y * 0.22f : 0f;
                _nodes[count - 1].Y = maxY;
                _prevNodes[count - 1] = new Vector2(bob.X - v.X * 0.86f, maxY - bounceVy);
            }
            else if (bob.X <= minX + 0.5f || bob.X >= maxX - 0.5f)
            {
                float bounceVx = -v.X * 0.25f;
                _prevNodes[count - 1] = new Vector2(bob.X - bounceVx, prev.Y);
            }
        }

        _nodes[0] = anchorTarget;

        PendantVelocity = (_nodes[count - 1] - _prevNodes[count - 1]) / dtF;

        // Smooth damped angular pendulum
        double targetAngleDeg;
        if (IsGrounded)
        {
            // Sit adorably upright on the screen bottom / taskbar!
            targetAngleDeg = Math.Clamp(-PendantVelocity.X * 0.015, -14.0, 14.0);
        }
        else if (config.RopeStyle == RopeStyle.Hidden && config.Gravity < 500.0)
        {
            targetAngleDeg = Math.Clamp(-PendantVelocity.X * 0.020, -config.MaxSwingAngle, config.MaxSwingAngle);
        }
        else
        {
            int refIdx = Math.Max(0, count - 4);
            Vector2 dir = _nodes[count - 1] - _nodes[refIdx];
            if (dir.LengthSquared() > 1.0f)
            {
                double rawDeg = Math.Atan2(-dir.X, dir.Y) * (180.0 / Math.PI);
                double maxA = Math.Max(5.0, config.MaxSwingAngle);
                targetAngleDeg = maxA * Math.Tanh(rawDeg / maxA);
            }
            else
            {
                targetAngleDeg = 0;
            }
        }

        double omega = 13.0 / Math.Sqrt(Math.Clamp(config.PendantMass, 0.5, 5.0));
        double zeta = 0.44 + config.AirDrag * 0.42;
        double angAccel = (targetAngleDeg - PendantAngleDeg) * (omega * omega)
                        - AngularVelocityDeg * (2.0 * zeta * omega);

        AngularVelocityDeg += angAccel * dt;
        PendantAngleDeg += AngularVelocityDeg * dt;

        if (Math.Abs(PendantAngleDeg) > config.MaxSwingAngle)
        {
            PendantAngleDeg = Math.Sign(PendantAngleDeg) * config.MaxSwingAngle;
            AngularVelocityDeg *= -0.2;
        }
    }

    private void UpdateSquashAndBreath(double dt, PendantConfig config, bool isSleeping)
    {
        if (!config.EnableSquashStretch)
        {
            _squash = 0;
            _squashVel = 0;
            ScaleX = 1.0;
            ScaleY = 1.0;
            return;
        }

        // Damped harmonic spring for juicy mochi squash & rebound
        const double k = 210.0;
        const double damp = 14.5;
        double accel = -k * _squash - damp * _squashVel;
        _squashVel += accel * dt;
        _squash = Math.Clamp(_squash + _squashVel * dt, -0.22, 0.24);

        // Subtle living breathing wave (slower & softer when sleeping)
        double breathFreq = isSleeping ? 2.1 : 3.2;
        double breathAmp = isSleeping ? 0.024 : 0.016;
        double breath = Math.Sin(_elapsedTime * breathFreq) * breathAmp;

        // Gentle vertical stretch when whipping fast
        double speedStretch = Math.Clamp(PendantSpeed / 4500.0, 0.0, 0.065);

        double combined = _squash - speedStretch;
        ScaleX = Math.Clamp(1.0 + combined - breath * 0.65, 0.80, 1.24);
        ScaleY = Math.Clamp(1.0 - combined + breath, 0.80, 1.24);
    }

    public double GetRenderedAngleDeg(PendantConfig config)
    {
        if (!config.EnableStablePixelAngle)
            return PendantAngleDeg;

        // Smooth deadzone: keeps pixel art 100% razor-sharp axis-aligned (0 deg) during rest & gentle drifts,
        // then smoothly blends into natural tilt on wider swings!
        double absA = Math.Abs(PendantAngleDeg);
        const double deadLow = 3.5;
        const double deadHigh = 9.0;
        if (absA <= deadLow) return 0.0;
        if (absA >= deadHigh) return PendantAngleDeg;

        double t = (absA - deadLow) / (deadHigh - deadLow);
        double smoothT = t * t * (3.0 - 2.0 * t); // smoothstep
        return PendantAngleDeg * smoothT;
    }

    public bool IsPointOverPendant(Vector2 screenPoint, PendantConfig config, double spriteLogicalSize = 40.0)
    {
        double scale = config.IntegerScaleSnap
            ? Math.Max(1.0, Math.Round(config.DisplayScale))
            : config.DisplayScale;

        double size = spriteLogicalSize * scale;
        Vector2 attach = PendantAttachPos;

        double dx = (0.5 - config.PendantAnchorX) * size;
        double dy = (0.5 - config.PendantAnchorY) * size;
        double rad = GetRenderedAngleDeg(config) * Math.PI / 180.0;
        double cos = Math.Cos(rad);
        double sin = Math.Sin(rad);
        Vector2 center = new(
            attach.X + (float)(dx * cos - dy * sin),
            attach.Y + (float)(dx * sin + dy * cos));

        float hitRadius = (float)(size * 0.48);
        return Vector2.Distance(screenPoint, center) <= hitRadius;
    }
}
