using System.Collections.Concurrent;
using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using GeminiMousePendant.Core;
using GeminiMousePendant.Models;
using GeminiMousePendant.Native;
using GeminiMousePendant.Rendering;
using GeminiMousePendant.UI;

namespace GeminiMousePendant;

public partial class App : System.Windows.Application
{
    private const int HotkeyId = 0x474D; // "GM"

    [DllImport("winmm.dll")]
    private static extern uint timeBeginPeriod(uint uPeriod);

    [DllImport("winmm.dll")]
    private static extern uint timeEndPeriod(uint uPeriod);

    private Mutex? _singleInstanceMutex;
    private EventWaitHandle? _showSettingsEvent;
    private Thread? _showSettingsListener;
    private PendantConfig _config = null!;
    private AssetManager _assets = null!;
    private GlobalMouseHook _mouseHook = null!;
    private TrayManager _tray = null!;
    private SettingsWindow? _settingsWindow;
    private HwndSource? _hotkeySource;
    private DispatcherTimer _saveDebounceTimer = null!;
    private UpdateCheckResult? _lastUpdateResult;

    // Dedicated high-resolution render thread state
    private Thread? _renderThread;
    private volatile bool _running;
    private readonly ConcurrentQueue<Action<PhysicsEngine, PendantStateMachine, ParticleSystem>> _renderQueue = new();

    // Lock-free hitbox telemetry updated every render frame for instant WH_MOUSE_LL Alt-click check
    private volatile float _hitCenterX;
    private volatile float _hitCenterY;
    private volatile float _hitRadius;
    private volatile bool _effectivelyVisible;
    private volatile bool _altInteractEnabled;

    // Alt-interact click/drag/pet tracking (UI hook thread -> render thread)
    private Vector2 _altDownPos;
    private double _altDownTime;
    private Vector2 _lastPetRubPos;
    private double _petRubAccum;
    private readonly Stopwatch _uiClock = Stopwatch.StartNew();

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        DispatcherUnhandledException += (_, exArgs) =>
        {
            try { System.IO.File.WriteAllText(PendantConfig.ResolveErrorLogPath(), exArgs.Exception.ToString()); } catch { }
        };
        AppDomain.CurrentDomain.UnhandledException += (_, exArgs) =>
        {
            try { System.IO.File.WriteAllText(PendantConfig.ResolveErrorLogPath(), exArgs.ExceptionObject?.ToString() ?? "Unknown fatal error"); } catch { }
        };

        _singleInstanceMutex = new Mutex(true, "Local\\GeminiMousePendant_SingleInstance_v1", out bool isNew);
        if (!isNew)
        {
            // Signal the running instance to pop open its Settings window cleanly
            try
            {
                using var evt = EventWaitHandle.OpenExisting("Local\\GeminiMousePendant_ShowSettings_v1");
                evt.Set();
            }
            catch { }
            Shutdown();
            return;
        }

        _showSettingsEvent = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\GeminiMousePendant_ShowSettings_v1");
        _showSettingsListener = new Thread(() =>
        {
            while (_running && _showSettingsEvent != null)
            {
                if (_showSettingsEvent.WaitOne(500) && _running)
                {
                    Dispatcher.BeginInvoke(OpenSettings);
                }
            }
        })
        { IsBackground = true, Name = "GeminiShowSettingsListener" };

        timeBeginPeriod(1);

        _config = PendantConfig.Load();
        L10n.Apply(_config.Language);
        _config.StartWithWindows = StartupManager.IsEnabled();
        _altInteractEnabled = _config.EnableAltInteract;

        _assets = new AssetManager();

        // Install global low-level mouse hook on UI thread
        _mouseHook = new GlobalMouseHook();
        _mouseHook.GlobalMouseClick += OnGlobalMouseClick;
        _mouseHook.OnAltLeftDown = OnAltLeftDown;
        _mouseHook.OnAltLeftUp += OnAltLeftUp;
        _mouseHook.OnAltMouseMove += OnAltMouseMove;
        _mouseHook.Install();

        // System tray
        _tray = new TrayManager(_config, _assets);
        _tray.ToggleVisibleRequested += ToggleVisible;
        _tray.OpenSettingsRequested += OpenSettings;
        _tray.PresetSelected += preset =>
        {
            _config.ApplyPreset(preset);
            OnConfigMutated();
            _settingsWindow?.RefreshAllControls();
        };
        _tray.RopeStyleSelected += style =>
        {
            _config.RopeStyle = style;
            OnConfigMutated();
            _settingsWindow?.RefreshAllControls();
        };
        _tray.LanguageSelected += ApplyLanguageChange;
        _tray.StartupToggled += SetStartup;
        _tray.ReloadAssetsRequested += ReloadAssets;
        _tray.CheckUpdateRequested += () => _ = CheckUpdatesAsync(isManual: true);
        _tray.ExitRequested += ExitApp;

        // Global hotkey host
        SetupHotkeyWindow();
        RegisterConfiguredHotkey();

        // Debounced config saver
        _saveDebounceTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
        _saveDebounceTimer.Tick += (_, _) =>
        {
            _saveDebounceTimer.Stop();
            _config.Save();
        };

        // Start dedicated high-FPS Win32 layered overlay & physics thread (zero WM_TIMER stutter!)
        _running = true;
        _showSettingsListener?.Start();
        _renderThread = new Thread(RenderLoop)
        {
            Name = "GeminiPendantRenderThread",
            IsBackground = true,
            Priority = ThreadPriority.AboveNormal
        };
        _renderThread.SetApartmentState(ApartmentState.STA);
        _renderThread.Start();

        _tray.ShowBalloon(
            L10n.T("Gemini 像素猫娘已挂上鼠标！", "Gemini Pixel Catgirl is now on your cursor!"),
            L10n.T(
                $"快捷键 {_config.FormatHotkeyDisplay()} 显隐，双击托盘图标可调参数；按住 Alt 可抓她玩或摸头~",
                $"Press {_config.FormatHotkeyDisplay()} to toggle, double-click tray icon for settings, hold Alt to pet or fling!"));

        if (e.Args.Any(a => string.Equals(a, "--settings", StringComparison.OrdinalIgnoreCase)))
        {
            OpenSettings();
        }

        // Trim startup working-set memory once initialization settles
        var trimTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3.0) };
        trimTimer.Tick += (_, _) =>
        {
            trimTimer.Stop();
            TrimWorkingSet();
            if (_config.AutoCheckUpdates)
            {
                _ = CheckUpdatesAsync(isManual: false);
            }
        };
        trimTimer.Start();
    }

    private async Task<UpdateCheckResult> CheckUpdatesAsync(bool isManual)
    {
        var result = await UpdateChecker.CheckAsync();
        await Dispatcher.InvokeAsync(() =>
        {
            _lastUpdateResult = result;
            if (isManual && result.Status == UpdateStatus.UpdateAvailable)
            {
                // Manual check clears a previously skipped tag so user can download it
                _config.SkippedUpdateVersion = "";
                OnConfigMutated();
            }

            bool notifyAvailable =
                result.Status == UpdateStatus.UpdateAvailable &&
                !string.Equals(result.LatestVersion, _config.SkippedUpdateVersion, StringComparison.OrdinalIgnoreCase);

            _tray.SetAvailableUpdate(notifyAvailable ? result : null);
            _settingsWindow?.ApplyUpdateVisuals(result);

            if (notifyAvailable)
            {
                _tray.ShowBalloon(
                    L10n.T($"发现新版本 v{result.LatestVersion}！", $"Update Available: v{result.LatestVersion}!"),
                    L10n.T("点击此通知前往 GitHub Releases 下载更新", "Click to open GitHub Releases and download."),
                    result.ReleaseUrl);
            }
            else if (isManual && _settingsWindow == null)
            {
                if (result.Status == UpdateStatus.UpToDate)
                {
                    _tray.ShowBalloon(
                        L10n.T("已是最新版本", "Up to Date"),
                        L10n.T($"当前已运行最新版 v{UpdateChecker.CurrentVersion}", $"You are on the latest version v{UpdateChecker.CurrentVersion}."));
                }
                else
                {
                    _tray.ShowBalloon(
                        L10n.T("检查更新失败", "Update Check Failed"),
                        L10n.T("暂无法连接到 GitHub，请稍后再试", "Could not reach GitHub Releases. Please try again later."));
                }
            }
        });
        return result;
    }

    private void RenderLoop()
    {
        IntPtr waitTimer = Win32.CreateWaitableTimerEx(
            IntPtr.Zero, null,
            Win32.CREATE_WAITABLE_TIMER_HIGH_RESOLUTION,
            Win32.TIMER_ALL_ACCESS);

        using var overlay = new OverlayWindow();
        var physics = new PhysicsEngine();
        var stateMachine = new PendantStateMachine();
        var particles = new ParticleSystem();

        Win32.GetCursorPos(out var initPt);
        physics.EnsureInitialized(new Vector2(initPt.X, initPt.Y), _config);
        overlay.SetVisible(_config.IsVisible);

        var sw = Stopwatch.StartNew();
        double lastTime = sw.Elapsed.TotalSeconds;
        double fullscreenAccum = 0;
        bool hiddenByFullscreen = false;

        // Idle power-save & text-cursor auto-fade tracking
        double idleRenderAccum = 0;
        double textCursorCheckAccum = 0;
        double ibeamRefreshAccum = 0;
        IntPtr ibeamHandle = Win32.LoadCursor(IntPtr.Zero, (IntPtr)Win32.IDC_IBEAM);
        bool isTextCursor = false;
        double fadeMultiplier = 1.0;

        PendantState lastRenderedState = PendantState.Idle;
        int lastRenderedFrame = -1;
        Vector2 lastPolledCursor = new(initPt.X, initPt.Y);

        try
        {
            while (_running)
            {
                double frameStart = sw.Elapsed.TotalSeconds;
                double dt = Math.Clamp(frameStart - lastTime, 0.001, 0.05);
                lastTime = frameStart;

                overlay.PumpMessages();

                bool hadCommand = false;
                while (_renderQueue.TryDequeue(out var cmd))
                {
                    cmd(physics, stateMachine, particles);
                    hadCommand = true;
                }

                Win32.GetCursorPos(out var pt);
                var cursorPos = new Vector2(pt.X, pt.Y);

                // Periodic fullscreen check (~400ms, multi-monitor aware!)
                fullscreenAccum += dt;
                if (fullscreenAccum >= 0.40)
                {
                    fullscreenAccum = 0;
                    hiddenByFullscreen = _config.HideInFullscreen && FullscreenDetector.IsForegroundFullscreenOnCursorMonitor(cursorPos);
                }

                // Periodic text-cursor (IDC_IBEAM) check (~60ms) for smooth reading/typing auto-fade
                ibeamRefreshAccum += dt;
                if (ibeamRefreshAccum >= 5.0)
                {
                    ibeamRefreshAccum = 0;
                    ibeamHandle = Win32.LoadCursor(IntPtr.Zero, (IntPtr)Win32.IDC_IBEAM);
                }

                textCursorCheckAccum += dt;
                if (textCursorCheckAccum >= 0.06)
                {
                    textCursorCheckAccum = 0;
                    if (_config.AutoFadeOnTextCursor && ibeamHandle != IntPtr.Zero)
                    {
                        var ci = new Win32.CURSORINFO { cbSize = Marshal.SizeOf<Win32.CURSORINFO>() };
                        isTextCursor = Win32.GetCursorInfo(ref ci) &&
                                       (ci.flags & Win32.CURSOR_SHOWING) != 0 &&
                                       ci.hCursor == ibeamHandle;
                    }
                    else
                    {
                        isTextCursor = false;
                    }
                }

                double targetFade = (_config.AutoFadeOnTextCursor && isTextCursor && !physics.IsAltPinned && !physics.IsGrabbed)
                    ? _config.TextCursorFadeOpacity
                    : 1.0;
                double fadeAlpha = 1.0 - Math.Exp(-dt * 12.0);
                fadeMultiplier += (targetFade - fadeMultiplier) * fadeAlpha;
                bool isFading = Math.Abs(fadeMultiplier - targetFade) > 0.008;
                if (!isFading) fadeMultiplier = targetFade;

                bool show = _config.IsVisible && !hiddenByFullscreen;
                _effectivelyVisible = show;
                overlay.SetVisible(show);

                bool usedPowerSave = false;

                if (show)
                {
                    bool cursorMoved = Vector2.DistanceSquared(cursorPos, lastPolledCursor) > 0.25f;
                    lastPolledCursor = cursorPos;

                    bool altHeld = _config.EnableAltInteract && Win32.IsAltPressed();
                    physics.SetAltPinned(altHeld, cursorPos, _config);

                    int spriteW, spriteH;
                    lock (_assets.SyncRoot)
                    {
                        spriteW = _assets.SpriteLogicalWidth;
                        spriteH = _assets.SpriteLogicalHeight;

                        physics.Step(dt, cursorPos, _config, spriteW, spriteH, stateMachine.CurrentState == PendantState.Sleep);
                        particles.Update(dt);

                        var (center, head, hitR) = ComputeKeyPoints(physics, _config, spriteW, spriteH);
                        _hitCenterX = center.X;
                        _hitCenterY = center.Y;
                        _hitRadius = hitR;

                        bool altHovering = altHeld && Vector2.Distance(cursorPos, center) <= hitR;
                        stateMachine.Update(dt, physics, _config, _assets, particles, center, head);

                        bool isPassiveState = stateMachine.CurrentState is PendantState.Idle or PendantState.Sleep;
                        bool canPowerSave =
                            _config.EnableIdlePowerSave &&
                            !cursorMoved &&
                            !hadCommand &&
                            !altHeld &&
                            !isFading &&
                            isPassiveState &&
                            physics.IsSettled &&
                            particles.Particles.Count == 0;

                        bool frameChanged =
                            stateMachine.CurrentState != lastRenderedState ||
                            stateMachine.CurrentFrameIndex != lastRenderedFrame;

                        idleRenderAccum += dt;
                        double idleRenderInterval = _config.EnableSquashStretch ? (1.0 / 20.0) : 0.25;
                        bool shouldRender = !canPowerSave || frameChanged || idleRenderAccum >= idleRenderInterval;

                        if (shouldRender)
                        {
                            var frames = _assets.GetFrames(stateMachine.CurrentState);
                            var frame = frames[stateMachine.CurrentFrameIndex % frames.Count];
                            overlay.Render(dt, physics, _config, frame.Bitmap, particles, altHovering, _config.Opacity * fadeMultiplier);
                            lastRenderedState = stateMachine.CurrentState;
                            lastRenderedFrame = stateMachine.CurrentFrameIndex;
                            idleRenderAccum = 0;
                        }

                        usedPowerSave = canPowerSave;
                    }
                }
                else
                {
                    particles.Clear();
                }

                // Adaptive pacing: zero-spin idle polling vs full DWM VSync when active!
                int targetFps = _config.TargetFps;
                if (!show)
                {
                    WaitRemainder(waitTimer, sw, frameStart, 0.05, allowSpin: false);
                }
                else if (usedPowerSave)
                {
                    WaitRemainder(waitTimer, sw, frameStart, 1.0 / 60.0, allowSpin: false);
                }
                else if (targetFps == 0)
                {
                    double beforeFlush = sw.Elapsed.TotalSeconds;
                    int hr = Win32.DwmFlush();
                    double flushDur = sw.Elapsed.TotalSeconds - beforeFlush;
                    if (hr != 0 || flushDur < 0.0015)
                    {
                        WaitRemainder(waitTimer, sw, frameStart, 1.0 / 120.0, allowSpin: true);
                    }
                }
                else
                {
                    double targetPeriod = 1.0 / Math.Clamp(targetFps, 30, 165);
                    WaitRemainder(waitTimer, sw, frameStart, targetPeriod, allowSpin: true);
                }
            }
        }
        catch (Exception ex)
        {
            try { System.IO.File.WriteAllText(PendantConfig.ResolveErrorLogPath(), ex.ToString()); } catch { }
        }
        finally
        {
            if (waitTimer != IntPtr.Zero)
                Win32.CloseHandle(waitTimer);
        }
    }

    private void WaitRemainder(IntPtr waitTimer, Stopwatch sw, double frameStart, double targetPeriod, bool allowSpin)
    {
        double remain = targetPeriod - (sw.Elapsed.TotalSeconds - frameStart);
        if (remain > 0.0012)
        {
            if (waitTimer != IntPtr.Zero)
            {
                double lead = allowSpin ? 0.0004 : 0.0;
                long due100ns = -(long)((remain - lead) * 10_000_000.0);
                if (due100ns < -1000)
                {
                    Win32.SetWaitableTimer(waitTimer, ref due100ns, 0, IntPtr.Zero, IntPtr.Zero, false);
                    Win32.WaitForSingleObject(waitTimer, 60);
                }
            }
            else
            {
                int sleepMs = (int)((remain - (allowSpin ? 0.001 : 0.0)) * 1000.0);
                if (sleepMs >= 1) Thread.Sleep(sleepMs);
            }
        }

        if (allowSpin)
        {
            while ((sw.Elapsed.TotalSeconds - frameStart) < targetPeriod && _running)
            {
                Thread.SpinWait(64);
            }
        }
    }

    private static (Vector2 center, Vector2 head, float hitRadius) ComputeKeyPoints(
        PhysicsEngine physics, PendantConfig config, int spriteW, int spriteH)
    {
        double scale = config.IntegerScaleSnap
            ? Math.Max(1.0, Math.Round(config.DisplayScale))
            : config.DisplayScale;

        double sizeW = spriteW * scale;
        double sizeH = spriteH * scale;
        double rad = physics.GetRenderedAngleDeg(config) * Math.PI / 180.0;
        double cos = Math.Cos(rad);
        double sin = Math.Sin(rad);
        Vector2 attach = physics.PendantAttachPos;

        Vector2 LocalToScreen(double normX, double normY)
        {
            double dx = (normX - config.PendantAnchorX) * sizeW;
            double dy = (normY - config.PendantAnchorY) * sizeH;
            return new Vector2(
                attach.X + (float)(dx * cos - dy * sin),
                attach.Y + (float)(dx * sin + dy * cos));
        }

        return (LocalToScreen(0.50, 0.50), LocalToScreen(0.50, 0.22), Math.Max(46f, (float)(Math.Max(sizeW, sizeH) * 0.56)));
    }

    private bool IsHitLockFree(Vector2 pt)
    {
        if (!_effectivelyVisible) return false;
        float dx = pt.X - _hitCenterX;
        float dy = pt.Y - _hitCenterY;
        float r = _hitRadius;
        return (dx * dx + dy * dy) <= (r * r);
    }

    private void OnGlobalMouseClick(Vector2 pt)
    {
        if (!_effectivelyVisible) return;
        _renderQueue.Enqueue((physics, sm, particles) =>
        {
            var (center, _, _) = ComputeKeyPoints(physics, _config, _assets.SpriteLogicalWidth, _assets.SpriteLogicalHeight);
            sm.NotifyGlobalClick(center, _config, particles, physics);
        });
    }

    private bool OnAltLeftDown(Vector2 pt)
    {
        if (!_altInteractEnabled || !IsHitLockFree(pt))
            return false;

        _altDownPos = pt;
        _altDownTime = _uiClock.Elapsed.TotalSeconds;
        _renderQueue.Enqueue((physics, _, _) => physics.BeginGrab(pt));
        return true;
    }

    private void OnAltLeftUp(Vector2 pt)
    {
        double heldSec = _uiClock.Elapsed.TotalSeconds - _altDownTime;
        float dragDist = Vector2.Distance(pt, _altDownPos);

        _renderQueue.Enqueue((physics, sm, particles) =>
        {
            if (!physics.IsGrabbed) return;
            physics.ReleaseGrab();
            var (center, head, _) = ComputeKeyPoints(physics, _config, _assets.SpriteLogicalWidth, _assets.SpriteLogicalHeight);

            if (heldSec < 0.24 && dragDist < 10f)
                sm.NotifyPet(head, _config, particles, physics);
            else if (physics.PendantSpeed > 520.0)
                sm.NotifyFlingRelease(center, _config, particles, physics);
        });
    }

    private void OnAltMouseMove(Vector2 pt)
    {
        if (!_altInteractEnabled || !_effectivelyVisible)
            return;

        if (IsHitLockFree(pt))
        {
            float step = Vector2.Distance(pt, _lastPetRubPos);
            if (step < 120f)
                _petRubAccum += step;

            if (_petRubAccum >= 48.0)
            {
                _petRubAccum = 0;
                _renderQueue.Enqueue((physics, sm, particles) =>
                {
                    if (physics.IsGrabbed) return;
                    var (_, head, _) = ComputeKeyPoints(physics, _config, _assets.SpriteLogicalWidth, _assets.SpriteLogicalHeight);
                    sm.NotifyPet(head, _config, particles, physics);
                });
            }
        }
        else
        {
            _petRubAccum = 0;
        }
        _lastPetRubPos = pt;
    }

    private void ToggleVisible()
    {
        _config.IsVisible = !_config.IsVisible;
        OnConfigMutated();
        _settingsWindow?.RefreshAllControls();
    }

    private void OpenSettings()
    {
        if (_settingsWindow == null)
        {
            _settingsWindow = new SettingsWindow(_config, _assets);
            _settingsWindow.ConfigChanged += OnConfigMutated;
            _settingsWindow.LanguageChanged += ApplyLanguageChange;
            _settingsWindow.StartupRequested += SetStartup;
            _settingsWindow.HotkeyChangeRequested += UpdateHotkey;
            _settingsWindow.TestImpulseRequested += () => _renderQueue.Enqueue((physics, _, _) => physics.TriggerTestImpulse());
            _settingsWindow.ReloadAssetsRequested += ReloadAssets;
            _settingsWindow.CheckUpdateRequested += () => CheckUpdatesAsync(isManual: true);
            _settingsWindow.SkipUpdateRequested += ver =>
            {
                _config.SkippedUpdateVersion = ver;
                _tray.SetAvailableUpdate(null);
                OnConfigMutated();
            };
            _settingsWindow.ResetDefaultsRequested += () =>
            {
                bool keepStartup = _config.StartWithWindows;
                string keepLang = _config.Language;
                var def = new PendantConfig { StartWithWindows = keepStartup, Language = keepLang };
                CopyConfig(def, _config);
                RegisterConfiguredHotkey();
                OnConfigMutated();
            };
            _settingsWindow.ApplyUpdateVisuals(_lastUpdateResult);
            _settingsWindow.Closed += (_, _) =>
            {
                _settingsWindow = null;
                TrimWorkingSet();
            };
            _settingsWindow.Show();
        }
        else
        {
            _settingsWindow.RefreshAllControls();
            if (_settingsWindow.WindowState == WindowState.Minimized)
                _settingsWindow.WindowState = WindowState.Normal;
            _settingsWindow.Activate();
        }
    }

    private void ApplyLanguageChange(string lang)
    {
        _config.Language = lang;
        L10n.Apply(lang);
        OnConfigMutated();
        _settingsWindow?.ApplyLanguage();
        _settingsWindow?.RefreshAllControls();
    }

    private void OnConfigMutated()
    {
        _altInteractEnabled = _config.EnableAltInteract;
        _tray.SyncState(_config);

        _saveDebounceTimer.Stop();
        _saveDebounceTimer.Start();
    }

    private void SetStartup(bool enabled)
    {
        if (StartupManager.SetEnabled(enabled))
        {
            _config.StartWithWindows = enabled;
            OnConfigMutated();
            _settingsWindow?.RefreshAllControls();
        }
    }

    private void ReloadAssets()
    {
        _assets.Reload();
        _tray.RefreshIcon(_assets.IconPath);
        _settingsWindow?.RefreshAssetPreview();
    }

    private void SetupHotkeyWindow()
    {
        var p = new HwndSourceParameters("GeminiPendantHotkeyHost")
        {
            Width = 0,
            Height = 0,
            PositionX = 0,
            PositionY = 0,
            WindowStyle = 0
        };
        _hotkeySource = new HwndSource(p);
        _hotkeySource.AddHook(HotkeyWndProc);
    }

    private bool RegisterConfiguredHotkey()
    {
        if (_hotkeySource == null) return false;
        Win32.UnregisterHotKey(_hotkeySource.Handle, HotkeyId);
        return Win32.RegisterHotKey(
            _hotkeySource.Handle,
            HotkeyId,
            _config.HotkeyModifiers | Win32.MOD_NOREPEAT,
            _config.HotkeyVirtualKey);
    }

    private bool UpdateHotkey(uint mods, uint vk)
    {
        uint oldMods = _config.HotkeyModifiers;
        uint oldVk = _config.HotkeyVirtualKey;
        _config.HotkeyModifiers = mods;
        _config.HotkeyVirtualKey = vk;

        if (RegisterConfiguredHotkey())
        {
            OnConfigMutated();
            return true;
        }

        _config.HotkeyModifiers = oldMods;
        _config.HotkeyVirtualKey = oldVk;
        RegisterConfiguredHotkey();
        return false;
    }

    private IntPtr HotkeyWndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == Win32.WM_HOTKEY && wParam.ToInt32() == HotkeyId)
        {
            ToggleVisible();
            handled = true;
        }
        return IntPtr.Zero;
    }

    private static void CopyConfig(PendantConfig src, PendantConfig dst)
    {
        dst.DisplayScale = src.DisplayScale;
        dst.IntegerScaleSnap = src.IntegerScaleSnap;
        dst.Opacity = src.Opacity;
        dst.RopeStyle = src.RopeStyle;
        dst.RopeThickness = src.RopeThickness;
        dst.CustomRopeColorHex = src.CustomRopeColorHex;
        dst.EnableParticles = src.EnableParticles;
        dst.ParticleIntensity = src.ParticleIntensity;
        dst.EnableSquashStretch = src.EnableSquashStretch;
        dst.EnableStablePixelAngle = src.EnableStablePixelAngle;
        dst.TargetFps = src.TargetFps;
        dst.CursorOffsetX = src.CursorOffsetX;
        dst.CursorOffsetY = src.CursorOffsetY;
        dst.PendantAnchorX = src.PendantAnchorX;
        dst.PendantAnchorY = src.PendantAnchorY;
        dst.ActivePreset = src.ActivePreset;
        dst.RopeLength = src.RopeLength;
        dst.RopeSegments = src.RopeSegments;
        dst.Gravity = src.Gravity;
        dst.SpringStiffness = src.SpringStiffness;
        dst.AirDrag = src.AirDrag;
        dst.PendantMass = src.PendantMass;
        dst.MaxSwingAngle = src.MaxSwingAngle;
        dst.IdleSleepSeconds = src.IdleSleepSeconds;
        dst.FlingSpeedThreshold = src.FlingSpeedThreshold;
        dst.Language = src.Language;
        dst.AutoCheckUpdates = src.AutoCheckUpdates;
        dst.SkippedUpdateVersion = src.SkippedUpdateVersion;
        dst.AutoFadeOnTextCursor = src.AutoFadeOnTextCursor;
        dst.TextCursorFadeOpacity = src.TextCursorFadeOpacity;
        dst.ClampToScreenEdges = src.ClampToScreenEdges;
        dst.EnableIdlePowerSave = src.EnableIdlePowerSave;
        dst.HideInFullscreen = src.HideInFullscreen;
        dst.EnableAltInteract = src.EnableAltInteract;
        dst.HotkeyModifiers = src.HotkeyModifiers;
        dst.HotkeyVirtualKey = src.HotkeyVirtualKey;
    }

    private static void TrimWorkingSet()
    {
        try
        {
            GC.Collect(2, GCCollectionMode.Optimized, blocking: false);
            Win32.SetProcessWorkingSetSize(Win32.GetCurrentProcess(), (IntPtr)(-1), (IntPtr)(-1));
        }
        catch { }
    }

    private void ExitApp()
    {
        _config.Save();
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _running = false;
        _showSettingsEvent?.Set();
        _renderThread?.Join(1200);
        _showSettingsListener?.Join(600);
        _showSettingsEvent?.Dispose();

        _saveDebounceTimer?.Stop();

        if (_hotkeySource != null)
        {
            Win32.UnregisterHotKey(_hotkeySource.Handle, HotkeyId);
            _hotkeySource.Dispose();
        }

        _mouseHook?.Dispose();
        _tray?.Dispose();
        _assets?.Dispose();
        _singleInstanceMutex?.Dispose();
        timeEndPeriod(1);

        base.OnExit(e);
    }
}
