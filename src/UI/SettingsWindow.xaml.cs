using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using GeminiMousePendant.Core;
using GeminiMousePendant.Models;
using GeminiMousePendant.Native;

namespace GeminiMousePendant.UI;

public partial class SettingsWindow : Window
{
    private readonly PendantConfig _config;
    private readonly AssetManager _assets;
    private bool _isLoading = true;
    private bool _isRecordingHotkey;
    private DragTarget _dragTarget = DragTarget.None;

    private const double MockCursorX = 92.0;
    private const double MockCursorY = 18.0;
    private const double SpriteBoxX = 66.0;
    private const double SpriteBoxY = 94.0;
    private const double SpriteBoxSize = 96.0;

    private enum DragTarget { None, CursorOffset, PendantAnchor }

    private UpdateCheckResult? _latestUpdate;

    public event Action? ConfigChanged;
    public event Action<string>? LanguageChanged;
    public event Action<bool>? StartupRequested;
    public event Func<uint, uint, bool>? HotkeyChangeRequested;
    public event Action? TestImpulseRequested;
    public event Action? ReloadAssetsRequested;
    public event Action? ResetDefaultsRequested;
    public event Func<Task<UpdateCheckResult>>? CheckUpdateRequested;
    public event Action<string>? SkipUpdateRequested;

    public SettingsWindow(PendantConfig config, AssetManager assets)
    {
        InitializeComponent();
        _config = config;
        _assets = assets;

        SourceInitialized += (_, _) => ApplyWin11Chrome();
        ApplyLanguage();
        RefreshAllControls();
        RefreshAssetPreview();
    }

    public void ApplyLanguage()
    {
        Title = L10n.T("Gemini 鼠标挂件 · 设置", "Gemini Mouse Pendant · Settings");

        TxtAppTitle.Text = L10n.T("Gemini 鼠标挂件", "Gemini Pendant");
        TxtAppSub.Text = L10n.T($"桌面像素挂饰 · v{UpdateChecker.CurrentVersion}", $"Pixel Charm · v{UpdateChecker.CurrentVersion}");
        TxtNavAppearance.Text = L10n.T("外观与挂点", "Appearance & Anchor");
        TxtNavPhysics.Text = L10n.T("物理与手感", "Physics & Feel");
        TxtNavSystem.Text = L10n.T("系统与素材", "System & Assets");
        TxtQuickVisible.Text = L10n.T("桌面显示", "Show Pendant");
        BtnQuickFling.Content = L10n.T("甩一下试试", "Test Fling");

        // Tab 1
        HdrAppearance.Text = L10n.T("外观与挂点", "Appearance & Anchor");
        SubAppearance.Text = L10n.T("调整猫娘的显示尺寸、挂绳风格，或直接在画布中拖动连接点", "Adjust display size, rope style, or drag the anchor points directly");
        LblAnchorTitle.Text = L10n.T("挂点位置微调", "Anchor Position");
        LblAnchorDesc.Text = L10n.T("拖动左侧蓝点（指针端）或粉点（猫娘头顶），实时同步到桌面：", "Drag the blue dot (cursor end) or pink dot (pendant head) on the canvas:");
        LblCursorXY.Text = L10n.T("指针 X/Y", "Cursor X/Y");
        LblAnchorXY.Text = L10n.T("锚点 X/Y", "Anchor X/Y");
        BtnResetAnchor.Content = L10n.T("重置默认挂点", "Reset Anchor");
        CursorAnchorHandle.ToolTip = L10n.T("拖动调整指针挂点偏移", "Drag to adjust cursor anchor offset");
        PendantAnchorHandle.ToolTip = L10n.T("拖动调整猫娘头顶锚点", "Drag to adjust pendant attach anchor");

        LblScale.Text = L10n.T("挂件大小", "Pendant Size");
        DescScale.Text = L10n.T("调节猫娘在桌面上的显示尺寸", "Scale the pixel sprite size on your desktop");
        LblIntegerSnap.Text = L10n.T("整数倍像素锁定", "Integer Pixel Snap");
        DescIntegerSnap.Text = L10n.T("开启后仅按 1×/2×/3× 整倍放大，像素方块边角绝对整齐", "Lock scaling to 1×/2×/3× integers for perfectly uniform pixel blocks");
        LblOpacity.Text = L10n.T("整体不透明度", "Opacity");
        DescOpacity.Text = L10n.T("适当调低透明度，日常办公更轻盈不挡视野", "Lower opacity for a lighter, less obtrusive desktop presence");

        LblRopeStyle.Text = L10n.T("挂绳样式", "Rope Style");
        DescRopeStyle.Text = L10n.T("切换不同挂绳外观，或隐藏绳索作为浮空伴宠", "Switch rope aesthetics, or hide the rope for a floating companion");
        ItemRopeStar.Content = L10n.T("Gemini 像素星链", "Gemini Star Chain");
        ItemRopeRibbon.Content = L10n.T("紫蓝渐变丝带", "Gradient Ribbon");
        ItemRopeRetro.Content = L10n.T("复古金属链", "Retro Metal Chain");
        ItemRopeSolid.Content = L10n.T("极简纯色细绳", "Minimal Solid String");
        ItemRopeHidden.Content = L10n.T("隐藏绳索（浮空）", "Hidden (Floating)");
        LblRopeColor.Text = L10n.T("细绳颜色", "String Color");

        LblRopeThick.Text = L10n.T("挂绳粗细", "Rope Thickness");
        DescRopeThick.Text = L10n.T("调节绳索线条与链珠的像素宽度", "Adjust pixel width of the cord and chain beads");
        LblParticles.Text = L10n.T("星光与互动粒子", "Star & Interaction Particles");
        DescParticles.Text = L10n.T("点击迸发四芒星，甩动带出星屑，摸头冒出小爱心", "Sparkle bursts on click, star trails on fling, and hearts when petted");
        LblSquash.Text = L10n.T("Q 弹呼吸与挤压", "Mochi Squash & Breathing");
        DescSquash.Text = L10n.T("点击、摸头和落地时带软糯挤压回弹，待机时柔和呼吸", "Soft squishy bounce on clicks, petting, and landings, plus gentle idle breathing");
        LblStableAngle.Text = L10n.T("静止像素稳角", "Stable Pixel Angle");
        DescStableAngle.Text = L10n.T("停稳或微晃时平滑回正 0° 防斜锯齿，大甩动再自然倾斜", "Snap tiny resting angles cleanly to 0° to keep pixels crisp");
        LblFps.Text = L10n.T("刷新率同步", "Refresh Rate Sync");
        DescFps.Text = L10n.T("推荐「垂直同步」，自动锁死显示器原生刷新率最丝滑", "VSync locks directly to your monitor refresh rate via DWM");
        ItemFpsVsync.Content = L10n.T("垂直同步 (推荐)", "VSync (Recommended)");

        // Tab 2
        HdrPhysics.Text = L10n.T("物理与手感", "Physics & Feel");
        SubPhysics.Text = L10n.T("选择现成的物理手感预设，或逐项微调绳索长度、重力与惯性", "Pick a physics preset or fine-tune rope length, gravity, and momentum");
        LblPresets.Text = L10n.T("手感预设", "Physics Presets");
        DescPresets.Text = L10n.T("一键切换不同垂吊风格，套用后下方滑块依然可以自由精调", "Switch feel profiles in one click; sliders remain fully customizable");
        PresetBouncy.Content = L10n.T("Q弹挂饰", "Bouncy Keychain");
        PresetAiry.Content = L10n.T("轻盈丝带", "Airy Ribbon");
        PresetHeavy.Content = L10n.T("沉重吊坠", "Heavy Charm");
        PresetFloat.Content = L10n.T("浮空伴随", "Floating Companion");

        LblRopeLen.Text = L10n.T("挂绳长度", "Rope Length");
        DescRopeLen.Text = L10n.T("指针与猫娘之间的垂吊距离", "Hanging distance from cursor anchor to pendant");
        LblRopeSeg.Text = L10n.T("绳索柔顺度", "Rope Segments");
        DescRopeSeg.Text = L10n.T("物理分段越多，甩动弧线越柔软弯曲", "More segments produce a softer, curvier swinging arc");
        LblGravity.Text = L10n.T("重力大小", "Gravity");
        DescGravity.Text = L10n.T("偏小更轻盈飘逸，偏大下坠更利落", "Lower feels floaty and dreamy; higher drops crisply");
        LblStiffness.Text = L10n.T("弹性张力", "Spring Tension");
        DescStiffness.Text = L10n.T("偏低像柔软皮筋，偏高像紧绷挂绳", "Lower stretches like elastic; higher stays taut like a keychain");
        LblAirDrag.Text = L10n.T("空气阻力", "Air Drag");
        DescAirDrag.Text = L10n.T("越大越快晃停，越小惯性摆动越久", "Higher settles quickly; lower swings freely for longer");
        LblMass.Text = L10n.T("挂件重量", "Pendant Mass");
        DescMass.Text = L10n.T("偏重时摆动更有垂坠惯性", "Heavier mass carries stronger pendulum momentum");
        LblMaxAngle.Text = L10n.T("最大摆角", "Max Swing Angle");
        DescMaxAngle.Text = L10n.T("限制高速甩动时的倾斜角度上限", "Maximum sprite tilt angle during fast swings");
        LblSleepSec.Text = L10n.T("自动打瞌睡", "Auto-Sleep Timeout");
        DescSleepSec.Text = L10n.T("鼠标静止超过设定时长后眯眼瞌睡（0 为关闭）", "Fall asleep after cursor stays idle (0 disables sleep)");
        BtnPhysicsFling.Content = L10n.T("甩一下试试", "Test Fling");
        BtnResetAll.Content = L10n.T("恢复全部默认", "Reset Defaults");

        // Tab 3
        HdrSystem.Text = L10n.T("系统与素材", "System & Assets");
        SubSystem.Text = L10n.T("管理界面语言、桌面避让规则、互动方式与本地像素素材", "Configure language, smart auto-hide rules, shortcuts, and local sprites");
        LblLanguage.Text = L10n.T("界面语言 / Language", "Language / 界面语言");
        DescLanguage.Text = L10n.T("即时切换中文或英文界面，无需重启程序", "Switch between Chinese and English live with no restart");
        ItemLangAuto.Content = L10n.T("跟随系统 (Auto)", "Auto (System)");
        LblAutoUpdate.Text = L10n.T("启动时自动检查更新", "Auto-Check for Updates");
        DescAutoUpdate.Text = L10n.T("后台静默检查 GitHub 新版本并通过托盘气泡提醒", "Silently check GitHub Releases on startup and notify in tray");
        LblVersionRow.Text = L10n.T("版本与更新", "Version & Updates");
        BtnCheckUpdate.Content = L10n.T("检查更新", "Check Now");
        BtnDownloadUpdate.Content = L10n.T("前往下载", "Download");
        BtnSkipUpdate.Content = L10n.T("跳过此版本", "Skip");
        ApplyUpdateVisuals(_latestUpdate);

        LblAutoFade.Text = L10n.T("打字区域自动淡出", "Auto-Fade on Text Cursor");
        DescAutoFade.Text = L10n.T("鼠标变为 I 型文本输入光标时柔和淡化至 35%，写文档看代码不挡字", "Smoothly fades to 35% opacity over text areas (I-beam cursor) so text stays readable");
        LblClampEdges.Text = L10n.T("屏幕边缘软着陆", "Screen-Edge Soft Landing");
        DescClampEdges.Text = L10n.T("贴近任务栏或屏幕底边时软萌蹲坐，不会半截掉出视野", "Softly sits on the bottom screen edge/taskbar instead of clipping off-screen");
        LblAltInteract.Text = L10n.T("按住 Alt 互动模式", "Hold Alt to Interact");
        DescAltInteract.Text = L10n.T("按住 Alt 钉住挂绳顶端，可直接点击或轻蹭猫娘摸头，也可左键抓起甩飞", "Hold Alt to pin the rope top, then click/rub to pet her or drag to fling");
        LblFullscreen.Text = L10n.T("全屏应用自动隐藏", "Auto-Hide in Fullscreen");
        DescFullscreen.Text = L10n.T("全屏玩游戏或看全屏视频时自动暂隐，移至副屏或退出全屏自动恢复", "Automatically hides over fullscreen games/videos on the active monitor");
        LblPowerSave.Text = L10n.T("静止智能节能", "Idle Power Saving");
        DescPowerSave.Text = L10n.T("猫娘停稳后自动降低后台重绘频率省电，移动鼠标瞬间恢复满帧", "Reduces idle redraw rate when settled and wakes instantly on movement");
        LblStartup.Text = L10n.T("开机自动启动", "Launch at Windows Startup");
        DescStartup.Text = L10n.T("登录 Windows 后自动在右下角托盘静默启动", "Start silently in the system tray when signing in to Windows");
        LblHotkey.Text = L10n.T("全局显隐快捷键", "Global Toggle Hotkey");
        if (!_isRecordingHotkey)
        {
            TxtHotkeyStatus.Text = L10n.T("随时一键显示或隐藏桌面挂件", "Show or hide the pendant from anywhere");
            BtnRecordHotkey.Content = L10n.T("修改", "Change");
        }

        LblAssets.Text = L10n.T("本地像素素材", "Local Pixel Assets");
        DescAssets.Text = L10n.T("在 assets 目录下替换任意状态的 PNG 序列帧或动画 GIF，点击热重载即刻生效。", "Drop custom PNG frames or animated GIFs into assets/ and hot-reload anytime.");
        BtnOpenAssets.Content = L10n.T("打开素材目录", "Open Assets Folder");
        BtnReloadAssets.Content = L10n.T("热重载素材", "Reload Assets");

        UpdateValueLabels();
        UpdateRopeColorRow();
        RefreshAssetPreview();
    }

    private void ApplyWin11Chrome()
    {
        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        int corner = Win32.DWMWCP_ROUND;
        Win32.DwmSetWindowAttribute(hwnd, Win32.DWMWA_WINDOW_CORNER_PREFERENCE, ref corner, sizeof(int));
    }

    public void RefreshAllControls()
    {
        _isLoading = true;
        try
        {
            QuickVisibleToggle.IsChecked = _config.IsVisible;

            SliderScale.Value = _config.DisplayScale;
            ToggleIntegerSnap.IsChecked = _config.IntegerScaleSnap;
            SliderOpacity.Value = _config.Opacity;
            SliderRopeThickness.Value = _config.RopeThickness;
            ToggleParticles.IsChecked = _config.EnableParticles;
            ToggleSquashStretch.IsChecked = _config.EnableSquashStretch;
            ToggleStableAngle.IsChecked = _config.EnableStablePixelAngle;

            SelectComboByTag(ComboRopeStyle, _config.RopeStyle.ToString());
            SelectComboByTag(ComboFps, _config.TargetFps.ToString());
            SelectComboByTag(ComboLanguage, _config.Language);
            UpdateRopeColorRow();

            SliderCursorOffX.Value = _config.CursorOffsetX;
            SliderCursorOffY.Value = _config.CursorOffsetY;
            SliderAnchorX.Value = _config.PendantAnchorX;
            SliderAnchorY.Value = _config.PendantAnchorY;

            SliderRopeLength.Value = _config.RopeLength;
            SliderRopeSegments.Value = _config.RopeSegments;
            SliderGravity.Value = _config.Gravity;
            SliderStiffness.Value = _config.SpringStiffness;
            SliderAirDrag.Value = _config.AirDrag;
            SliderMass.Value = _config.PendantMass;
            SliderMaxAngle.Value = _config.MaxSwingAngle;
            SliderSleepSec.Value = _config.IdleSleepSeconds;

            PresetBouncy.IsChecked = _config.ActivePreset == PhysicsPreset.BouncyKeychain;
            PresetAiry.IsChecked = _config.ActivePreset == PhysicsPreset.AiryRibbon;
            PresetHeavy.IsChecked = _config.ActivePreset == PhysicsPreset.HeavyCharm;
            PresetFloat.IsChecked = _config.ActivePreset == PhysicsPreset.FloatingCompanion;

            ToggleAutoUpdate.IsChecked = _config.AutoCheckUpdates;
            ToggleAutoFadeText.IsChecked = _config.AutoFadeOnTextCursor;
            ToggleClampEdges.IsChecked = _config.ClampToScreenEdges;
            ToggleIdlePowerSave.IsChecked = _config.EnableIdlePowerSave;
            ToggleFullscreenHide.IsChecked = _config.HideInFullscreen;
            ToggleAltInteract.IsChecked = _config.EnableAltInteract;
            ToggleStartup.IsChecked = _config.StartWithWindows;
            TxtHotkeyValue.Text = _config.FormatHotkeyDisplay();

            UpdateValueLabels();
            UpdateAnchorCanvasVisuals();
        }
        finally
        {
            _isLoading = false;
        }
    }

    public void RefreshAssetPreview()
    {
        var img = _assets.CreatePreviewBitmapSource(PendantState.Idle);
        NavAvatarImage.Source = img;
        AnchorSpriteImage.Source = img;

        string Describe(string zh, string en, PendantState st)
        {
            string label = L10n.T(zh, en);
            int n = _assets.GetLoadedCount(st);
            string kind = _assets.IsGifState(st) ? "GIF" : "PNG";
            return n > 0
                ? L10n.T($"{label}: {n}帧({kind})", $"{label}: {n}f ({kind})")
                : L10n.T($"{label}: 沿用待机", $"{label}: Idle");
        }

        TxtAssetsSummary.Text =
            $"{L10n.T("目录：", "Path: ")}{_assets.AssetsDirectory}\n" +
            string.Join("  ·  ", new[]
            {
                Describe("待机", "Idle", PendantState.Idle),
                Describe("左移", "Left", PendantState.MoveLeft),
                Describe("右移", "Right", PendantState.MoveRight),
                Describe("点击", "Click", PendantState.Click),
                Describe("甩动", "Fling", PendantState.Fling),
                Describe("瞌睡", "Sleep", PendantState.Sleep),
                Describe("摸头", "Pet", PendantState.Pet)
            });
    }

    private void UpdateValueLabels()
    {
        double effScale = _config.IntegerScaleSnap ? Math.Max(1.0, Math.Round(_config.DisplayScale)) : _config.DisplayScale;
        int effPx = (int)Math.Round(_assets.SpriteLogicalWidth * effScale);
        ValScale.Text = $"{effScale:0.0}× · {effPx}px";
        ValOpacity.Text = $"{Math.Round(_config.Opacity * 100)}%";
        ValRopeThickness.Text = $"{_config.RopeThickness} px";

        ValRopeLength.Text = $"{Math.Round(_config.RopeLength)} px";
        ValRopeSegments.Text = L10n.T($"{_config.RopeSegments} 段", $"{_config.RopeSegments} seg");
        ValGravity.Text = $"{Math.Round(_config.Gravity)}";
        ValStiffness.Text = $"{Math.Round(_config.SpringStiffness * 100)}%";
        ValAirDrag.Text = $"{Math.Round(_config.AirDrag * 100)}%";
        ValMass.Text = $"{_config.PendantMass:0.0}×";
        ValMaxAngle.Text = $"{Math.Round(_config.MaxSwingAngle)}°";
        ValSleepSec.Text = _config.IdleSleepSeconds < 1
            ? L10n.T("关闭", "Off")
            : L10n.T($"{Math.Round(_config.IdleSleepSeconds)} 秒", $"{Math.Round(_config.IdleSleepSeconds)}s");

        TxtCursorOffset.Text = L10n.T(
            $"指针偏移: ({Math.Round(_config.CursorOffsetX)}, {Math.Round(_config.CursorOffsetY)}) px",
            $"Cursor Offset: ({Math.Round(_config.CursorOffsetX)}, {Math.Round(_config.CursorOffsetY)}) px");
        TxtPendantAnchor.Text = L10n.T(
            $"头顶锚点: ({Math.Round(_config.PendantAnchorX * 100)}%, {Math.Round(_config.PendantAnchorY * 100)}%)",
            $"Head Anchor: ({Math.Round(_config.PendantAnchorX * 100)}%, {Math.Round(_config.PendantAnchorY * 100)}%)");
    }

    private void UpdateAnchorCanvasVisuals()
    {
        double cx = Math.Clamp(MockCursorX + _config.CursorOffsetX, 12, AnchorCanvas.Width - 12);
        double cy = Math.Clamp(MockCursorY + _config.CursorOffsetY, 12, AnchorCanvas.Height - 12);

        double px = SpriteBoxX + _config.PendantAnchorX * SpriteBoxSize;
        double py = SpriteBoxY + _config.PendantAnchorY * SpriteBoxSize;

        Canvas.SetLeft(CursorAnchorHandle, cx - CursorAnchorHandle.Width / 2);
        Canvas.SetTop(CursorAnchorHandle, cy - CursorAnchorHandle.Height / 2);

        Canvas.SetLeft(PendantAnchorHandle, px - PendantAnchorHandle.Width / 2);
        Canvas.SetTop(PendantAnchorHandle, py - PendantAnchorHandle.Height / 2);

        PreviewRopeLine.X1 = cx;
        PreviewRopeLine.Y1 = cy;
        PreviewRopeLine.X2 = px;
        PreviewRopeLine.Y2 = py;
        PreviewRopeLine.Visibility = _config.RopeStyle == RopeStyle.Hidden ? Visibility.Collapsed : Visibility.Visible;
    }

    private void Nav_Checked(object sender, RoutedEventArgs e)
    {
        if (_isLoading || PanelAppearance == null || PanelPhysics == null || PanelSystem == null) return;
        PanelAppearance.Visibility = NavAppearance.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PanelPhysics.Visibility = NavPhysics.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PanelSystem.Visibility = NavSystem.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ConfigControl_Changed(object sender, RoutedEventArgs e)
    {
        if (_isLoading) return;
        ApplyUiToConfig(markCustomPhysics: false);
    }

    private void PhysicsSlider_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_isLoading) return;
        ApplyUiToConfig(markCustomPhysics: true);
    }

    private void ApplyUiToConfig(bool markCustomPhysics)
    {
        _config.DisplayScale = SliderScale.Value;
        _config.IntegerScaleSnap = ToggleIntegerSnap.IsChecked == true;
        _config.Opacity = SliderOpacity.Value;
        _config.RopeThickness = (int)Math.Round(SliderRopeThickness.Value);
        _config.EnableParticles = ToggleParticles.IsChecked == true;
        _config.EnableSquashStretch = ToggleSquashStretch.IsChecked == true;
        _config.EnableStablePixelAngle = ToggleStableAngle.IsChecked == true;

        if (ComboRopeStyle.SelectedItem is ComboBoxItem ropeItem &&
            Enum.TryParse<RopeStyle>(ropeItem.Tag?.ToString(), out var ropeStyle))
        {
            _config.RopeStyle = ropeStyle;
        }
        UpdateRopeColorRow();

        if (ComboFps.SelectedItem is ComboBoxItem fpsItem &&
            int.TryParse(fpsItem.Tag?.ToString(), out int fps))
        {
            _config.TargetFps = fps;
        }

        _config.CursorOffsetX = Math.Round(SliderCursorOffX.Value);
        _config.CursorOffsetY = Math.Round(SliderCursorOffY.Value);
        _config.PendantAnchorX = SliderAnchorX.Value;
        _config.PendantAnchorY = SliderAnchorY.Value;

        _config.RopeLength = SliderRopeLength.Value;
        _config.RopeSegments = (int)Math.Round(SliderRopeSegments.Value);
        _config.Gravity = SliderGravity.Value;
        _config.SpringStiffness = SliderStiffness.Value;
        _config.AirDrag = SliderAirDrag.Value;
        _config.PendantMass = SliderMass.Value;
        _config.MaxSwingAngle = SliderMaxAngle.Value;
        _config.IdleSleepSeconds = SliderSleepSec.Value;

        _config.AutoCheckUpdates = ToggleAutoUpdate.IsChecked == true;
        _config.AutoFadeOnTextCursor = ToggleAutoFadeText.IsChecked == true;
        _config.ClampToScreenEdges = ToggleClampEdges.IsChecked == true;
        _config.EnableIdlePowerSave = ToggleIdlePowerSave.IsChecked == true;
        _config.HideInFullscreen = ToggleFullscreenHide.IsChecked == true;
        _config.EnableAltInteract = ToggleAltInteract.IsChecked == true;

        if (markCustomPhysics)
        {
            _config.ActivePreset = PhysicsPreset.Custom;
            _isLoading = true;
            PresetBouncy.IsChecked = false;
            PresetAiry.IsChecked = false;
            PresetHeavy.IsChecked = false;
            PresetFloat.IsChecked = false;
            _isLoading = false;
        }

        _config.Clamp();
        UpdateValueLabels();
        UpdateAnchorCanvasVisuals();
        ConfigChanged?.Invoke();
    }

    private void PresetChip_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.RadioButton rb && Enum.TryParse<PhysicsPreset>(rb.Tag?.ToString(), out var preset))
        {
            _config.ApplyPreset(preset);
            RefreshAllControls();
            ConfigChanged?.Invoke();
        }
    }

    private void QuickVisibleToggle_Click(object sender, RoutedEventArgs e)
    {
        if (_isLoading) return;
        _config.IsVisible = QuickVisibleToggle.IsChecked == true;
        ConfigChanged?.Invoke();
    }

    private void StartupToggle_Click(object sender, RoutedEventArgs e)
    {
        if (_isLoading) return;
        StartupRequested?.Invoke(ToggleStartup.IsChecked == true);
    }

    private void TestImpulse_Click(object sender, RoutedEventArgs e) => TestImpulseRequested?.Invoke();

    private void RopeColorSwatch_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button btn && btn.Tag is string hex)
        {
            _config.CustomRopeColorHex = hex;
            UpdateRopeColorRow();
            ConfigChanged?.Invoke();
        }
    }

    private void ComboLanguage_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isLoading) return;
        if (ComboLanguage.SelectedItem is ComboBoxItem item && item.Tag is string lang)
        {
            LanguageChanged?.Invoke(lang);
        }
    }

    private void UpdateRopeColorRow()
    {
        RowRopeColor.Visibility = _config.RopeStyle == RopeStyle.SolidMinimal ? Visibility.Visible : Visibility.Collapsed;
        TxtRopeColorHex.Text = L10n.T($"当前色值: {_config.CustomRopeColorHex}", $"Color: {_config.CustomRopeColorHex}");

        if (SwatchContainer != null)
        {
            foreach (var child in SwatchContainer.Children)
            {
                if (child is System.Windows.Controls.Button btn && btn.Tag is string hex)
                {
                    bool selected = string.Equals(hex, _config.CustomRopeColorHex, StringComparison.OrdinalIgnoreCase);
                    btn.Opacity = selected ? 1.0 : 0.78;
                    btn.RenderTransform = selected ? new ScaleTransform(1.12, 1.12, 12, 12) : Transform.Identity;
                }
            }
        }
    }

    private void ResetAnchor_Click(object sender, RoutedEventArgs e)
    {
        _config.CursorOffsetX = 6.0;
        _config.CursorOffsetY = 14.0;
        _config.PendantAnchorX = 0.50;
        _config.PendantAnchorY = 0.14;
        RefreshAllControls();
        ConfigChanged?.Invoke();
    }

    private void ResetAll_Click(object sender, RoutedEventArgs e)
    {
        ResetDefaultsRequested?.Invoke();
        RefreshAllControls();
    }

    private void OpenAssets_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(_assets.AssetsDirectory);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{_assets.AssetsDirectory}\"") { UseShellExecute = true });
        }
        catch { }
    }

    public void ApplyUpdateVisuals(UpdateCheckResult? result)
    {
        _latestUpdate = result;
        bool hasNew = result != null &&
                      result.Status == UpdateStatus.UpdateAvailable &&
                      !string.Equals(result.LatestVersion, _config.SkippedUpdateVersion, StringComparison.OrdinalIgnoreCase);

        BannerUpdate.Visibility = hasNew ? Visibility.Visible : Visibility.Collapsed;
        NavUpdateDot.Visibility = hasNew ? Visibility.Visible : Visibility.Collapsed;

        if (hasNew && result != null)
        {
            TxtUpdateBannerTitle.Text = L10n.T(
                $"发现新版本 v{result.LatestVersion}",
                $"New version v{result.LatestVersion} available");
            TxtUpdateBannerDesc.Text = L10n.T(
                $"当前版本 v{UpdateChecker.CurrentVersion}，点击右侧直接前往 GitHub Releases 下载更新",
                $"Current v{UpdateChecker.CurrentVersion}. Click Download to open GitHub Releases.");
            TxtUpdateStatus.Text = L10n.T(
                $"当前 v{UpdateChecker.CurrentVersion} · 最新版 v{result.LatestVersion}",
                $"Current v{UpdateChecker.CurrentVersion} · Latest v{result.LatestVersion}");
        }
        else if (result?.Status == UpdateStatus.UpToDate)
        {
            TxtUpdateStatus.Text = L10n.T(
                $"已是最新版本 (v{UpdateChecker.CurrentVersion})",
                $"Up to date (v{UpdateChecker.CurrentVersion})");
        }
        else if (result?.Status == UpdateStatus.Error)
        {
            TxtUpdateStatus.Text = L10n.T(
                $"当前 v{UpdateChecker.CurrentVersion} · 暂无法连接 GitHub，请稍后再试",
                $"Current v{UpdateChecker.CurrentVersion} · Could not reach GitHub");
        }
        else
        {
            TxtUpdateStatus.Text = L10n.T(
                $"当前版本 v{UpdateChecker.CurrentVersion}",
                $"Current version v{UpdateChecker.CurrentVersion}");
        }
    }

    private async void BtnCheckUpdate_Click(object sender, RoutedEventArgs e)
    {
        if (CheckUpdateRequested == null) return;
        BtnCheckUpdate.IsEnabled = false;
        TxtUpdateStatus.Text = L10n.T("正在检查 GitHub 最新版本...", "Checking GitHub Releases...");
        try
        {
            var res = await CheckUpdateRequested.Invoke();
            ApplyUpdateVisuals(res);
        }
        finally
        {
            BtnCheckUpdate.IsEnabled = true;
            BtnCheckUpdate.Content = L10n.T("检查更新", "Check Now");
        }
    }

    private void BtnDownloadUpdate_Click(object sender, RoutedEventArgs e)
    {
        string url = _latestUpdate?.ReleaseUrl ?? UpdateChecker.ReleasesPageUrl;
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
    }

    private void BtnSkipUpdate_Click(object sender, RoutedEventArgs e)
    {
        if (_latestUpdate == null) return;
        SkipUpdateRequested?.Invoke(_latestUpdate.LatestVersion);
        ApplyUpdateVisuals(_latestUpdate);
    }

    private void ReloadAssets_Click(object sender, RoutedEventArgs e)
    {
        ReloadAssetsRequested?.Invoke();
        RefreshAssetPreview();
    }

    // Visual Anchor Canvas Dragging
    private void AnchorCanvas_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        var pt = e.GetPosition(AnchorCanvas);
        double cx = MockCursorX + _config.CursorOffsetX;
        double cy = MockCursorY + _config.CursorOffsetY;
        double px = SpriteBoxX + _config.PendantAnchorX * SpriteBoxSize;
        double py = SpriteBoxY + _config.PendantAnchorY * SpriteBoxSize;

        double distC = double.Hypot(pt.X - cx, pt.Y - cy);
        double distP = double.Hypot(pt.X - px, pt.Y - py);

        if (distC <= 22 && distC <= distP)
            _dragTarget = DragTarget.CursorOffset;
        else if (distP <= 26 || (pt.X >= SpriteBoxX && pt.X <= SpriteBoxX + SpriteBoxSize && pt.Y >= SpriteBoxY && pt.Y <= SpriteBoxY + SpriteBoxSize))
            _dragTarget = DragTarget.PendantAnchor;
        else
            _dragTarget = DragTarget.CursorOffset;

        AnchorCanvas.CaptureMouse();
        HandleAnchorDrag(pt);
    }

    private void AnchorCanvas_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (_dragTarget == DragTarget.None || e.LeftButton != MouseButtonState.Pressed) return;
        HandleAnchorDrag(e.GetPosition(AnchorCanvas));
    }

    private void AnchorCanvas_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_dragTarget != DragTarget.None)
        {
            _dragTarget = DragTarget.None;
            AnchorCanvas.ReleaseMouseCapture();
        }
    }

    private void HandleAnchorDrag(System.Windows.Point pt)
    {
        _isLoading = true;
        try
        {
            if (_dragTarget == DragTarget.CursorOffset)
            {
                _config.CursorOffsetX = Math.Clamp(Math.Round(pt.X - MockCursorX), -50, 50);
                _config.CursorOffsetY = Math.Clamp(Math.Round(pt.Y - MockCursorY), -50, 50);
                SliderCursorOffX.Value = _config.CursorOffsetX;
                SliderCursorOffY.Value = _config.CursorOffsetY;
            }
            else if (_dragTarget == DragTarget.PendantAnchor)
            {
                _config.PendantAnchorX = Math.Clamp((pt.X - SpriteBoxX) / SpriteBoxSize, 0.0, 1.0);
                _config.PendantAnchorY = Math.Clamp((pt.Y - SpriteBoxY) / SpriteBoxSize, 0.0, 1.0);
                SliderAnchorX.Value = _config.PendantAnchorX;
                SliderAnchorY.Value = _config.PendantAnchorY;
            }
            UpdateValueLabels();
            UpdateAnchorCanvasVisuals();
        }
        finally
        {
            _isLoading = false;
        }
        ConfigChanged?.Invoke();
    }

    // Global Hotkey Recorder
    private void BtnRecordHotkey_Click(object sender, RoutedEventArgs e)
    {
        _isRecordingHotkey = !_isRecordingHotkey;
        BtnRecordHotkey.Content = _isRecordingHotkey
            ? L10n.T("按下组合键 (Esc取消)", "Press keys (Esc)")
            : L10n.T("修改", "Change");
        TxtHotkeyStatus.Text = _isRecordingHotkey
            ? L10n.T("请按至少一个修饰键 (Ctrl / Alt / Shift) + 按键", "Press Ctrl / Alt / Shift + any key")
            : L10n.T("随时一键显示或隐藏桌面挂件", "Show or hide the pendant from anywhere");
    }

    private void Window_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (!_isRecordingHotkey) return;
        e.Handled = true;

        Key key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key == Key.Escape)
        {
            _isRecordingHotkey = false;
            BtnRecordHotkey.Content = L10n.T("修改", "Change");
            TxtHotkeyStatus.Text = L10n.T("已取消修改", "Canceled");
            return;
        }

        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin)
            return;

        uint mods = 0;
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) mods |= Win32.MOD_CONTROL;
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Alt)) mods |= Win32.MOD_ALT;
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) mods |= Win32.MOD_SHIFT;
        if (mods == 0)
        {
            TxtHotkeyStatus.Text = L10n.T("请至少配合 Ctrl / Alt / Shift 之一使用", "Include at least one modifier (Ctrl / Alt / Shift)");
            return;
        }

        uint vk = (uint)KeyInterop.VirtualKeyFromKey(key);
        bool ok = HotkeyChangeRequested?.Invoke(mods, vk) ?? false;

        _isRecordingHotkey = false;
        BtnRecordHotkey.Content = L10n.T("修改", "Change");
        TxtHotkeyValue.Text = _config.FormatHotkeyDisplay();
        TxtHotkeyStatus.Text = ok
            ? L10n.T("全局快捷键已更新生效", "Global hotkey updated")
            : L10n.T("该快捷键已被其他程序占用，请换一个组合", "Shortcut is already in use by another app");
    }

    private static void SelectComboByTag(System.Windows.Controls.ComboBox combo, string tag)
    {
        foreach (var item in combo.Items)
        {
            if (item is ComboBoxItem cbi && string.Equals(cbi.Tag?.ToString(), tag, StringComparison.OrdinalIgnoreCase))
            {
                combo.SelectedItem = cbi;
                return;
            }
        }
    }
}
