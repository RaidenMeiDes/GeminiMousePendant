using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
using GeminiMousePendant.Core;
using GeminiMousePendant.Models;

namespace GeminiMousePendant.UI;

public sealed class TrayManager : IDisposable
{
    private readonly NotifyIcon _notifyIcon;
    private readonly ContextMenuStrip _menu;
    private readonly Font? _boldMenuFont;
    private readonly ToolStripMenuItem _toggleVisibleItem;
    private readonly ToolStripMenuItem _settingsItem;
    private readonly ToolStripMenuItem _presetMenu;
    private readonly ToolStripMenuItem _ropeMenu;
    private readonly ToolStripMenuItem _langMenu;
    private readonly ToolStripMenuItem _startupItem;
    private readonly ToolStripMenuItem _openAssetsItem;
    private readonly ToolStripMenuItem _reloadAssetsItem;
    private readonly ToolStripMenuItem _updateItem;
    private readonly ToolStripMenuItem _exitItem;

    private readonly Dictionary<PhysicsPreset, ToolStripMenuItem> _presetItems = new();
    private readonly Dictionary<RopeStyle, ToolStripMenuItem> _ropeItems = new();
    private readonly Dictionary<string, ToolStripMenuItem> _langItems = new();
    private Icon? _customIcon;
    private string? _pendingBalloonUrl;
    private UpdateCheckResult? _availableUpdate;

    public event Action? ToggleVisibleRequested;
    public event Action? OpenSettingsRequested;
    public event Action<PhysicsPreset>? PresetSelected;
    public event Action<RopeStyle>? RopeStyleSelected;
    public event Action<string>? LanguageSelected;
    public event Action<bool>? StartupToggled;
    public event Action? ReloadAssetsRequested;
    public event Action? CheckUpdateRequested;
    public event Action? ExitRequested;

    public TrayManager(PendantConfig config, AssetManager assets)
    {
        _notifyIcon = new NotifyIcon
        {
            Text = L10n.T("Gemini 像素猫娘鼠标挂件", "Gemini Pixel Mouse Pendant"),
            Icon = LoadTrayIcon(assets.IconPath),
            Visible = true
        };

        _menu = new ContextMenuStrip();
        var menu = _menu;

        _toggleVisibleItem = new ToolStripMenuItem("", null, (_, _) => ToggleVisibleRequested?.Invoke());
        menu.Items.Add(_toggleVisibleItem);

        _settingsItem = new ToolStripMenuItem("", null, (_, _) => OpenSettingsRequested?.Invoke());
        if (menu.Font != null)
        {
            _boldMenuFont = new Font(menu.Font, FontStyle.Bold);
            _settingsItem.Font = _boldMenuFont;
        }
        menu.Items.Add(_settingsItem);

        menu.Items.Add(new ToolStripSeparator());

        _presetMenu = new ToolStripMenuItem("");
        AddPresetItem(_presetMenu, PhysicsPreset.BouncyKeychain);
        AddPresetItem(_presetMenu, PhysicsPreset.AiryRibbon);
        AddPresetItem(_presetMenu, PhysicsPreset.HeavyCharm);
        AddPresetItem(_presetMenu, PhysicsPreset.FloatingCompanion);
        menu.Items.Add(_presetMenu);

        _ropeMenu = new ToolStripMenuItem("");
        AddRopeItem(_ropeMenu, RopeStyle.StarChain);
        AddRopeItem(_ropeMenu, RopeStyle.GradientRibbon);
        AddRopeItem(_ropeMenu, RopeStyle.RetroChain);
        AddRopeItem(_ropeMenu, RopeStyle.SolidMinimal);
        AddRopeItem(_ropeMenu, RopeStyle.Hidden);
        menu.Items.Add(_ropeMenu);

        _langMenu = new ToolStripMenuItem("");
        AddLangItem(_langMenu, "auto");
        AddLangItem(_langMenu, "zh-CN");
        AddLangItem(_langMenu, "en-US");
        menu.Items.Add(_langMenu);

        menu.Items.Add(new ToolStripSeparator());

        _startupItem = new ToolStripMenuItem("");
        _startupItem.Click += (_, _) => StartupToggled?.Invoke(!_startupItem.Checked);
        menu.Items.Add(_startupItem);

        _openAssetsItem = new ToolStripMenuItem("", null, (_, _) =>
        {
            try
            {
                Directory.CreateDirectory(assets.AssetsDirectory);
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{assets.AssetsDirectory}\"") { UseShellExecute = true });
            }
            catch { }
        });
        menu.Items.Add(_openAssetsItem);

        _reloadAssetsItem = new ToolStripMenuItem("", null, (_, _) => ReloadAssetsRequested?.Invoke());
        menu.Items.Add(_reloadAssetsItem);

        _updateItem = new ToolStripMenuItem("", null, (_, _) =>
        {
            if (_availableUpdate != null)
            {
                OpenUrl(_availableUpdate.ReleaseUrl);
            }
            else
            {
                CheckUpdateRequested?.Invoke();
            }
        });
        menu.Items.Add(_updateItem);

        menu.Items.Add(new ToolStripSeparator());
        _exitItem = new ToolStripMenuItem("", null, (_, _) => ExitRequested?.Invoke());
        menu.Items.Add(_exitItem);

        _notifyIcon.ContextMenuStrip = menu;
        _notifyIcon.DoubleClick += (_, _) => OpenSettingsRequested?.Invoke();
        _notifyIcon.BalloonTipClicked += (_, _) =>
        {
            if (!string.IsNullOrEmpty(_pendingBalloonUrl))
            {
                OpenUrl(_pendingBalloonUrl);
                _pendingBalloonUrl = null;
            }
        };

        SyncState(config);
    }

    private void AddPresetItem(ToolStripMenuItem parent, PhysicsPreset preset)
    {
        var item = new ToolStripMenuItem("", null, (_, _) => PresetSelected?.Invoke(preset));
        _presetItems[preset] = item;
        parent.DropDownItems.Add(item);
    }

    private void AddRopeItem(ToolStripMenuItem parent, RopeStyle style)
    {
        var item = new ToolStripMenuItem("", null, (_, _) => RopeStyleSelected?.Invoke(style));
        _ropeItems[style] = item;
        parent.DropDownItems.Add(item);
    }

    private void AddLangItem(ToolStripMenuItem parent, string lang)
    {
        var item = new ToolStripMenuItem("", null, (_, _) => LanguageSelected?.Invoke(lang));
        _langItems[lang] = item;
        parent.DropDownItems.Add(item);
    }

    public void SyncState(PendantConfig config)
    {
        _notifyIcon.Text = L10n.T("Gemini 像素猫娘鼠标挂件", "Gemini Pixel Mouse Pendant");

        string hk = config.FormatHotkeyDisplay();
        _toggleVisibleItem.Text = config.IsVisible
            ? L10n.T($"隐藏挂件 ({hk})", $"Hide Pendant ({hk})")
            : L10n.T($"显示挂件 ({hk})", $"Show Pendant ({hk})");

        _settingsItem.Text = L10n.T("打开微调面板...", "Open Settings...");
        _presetMenu.Text = L10n.T("物理手感预设", "Physics Presets");
        _ropeMenu.Text = L10n.T("挂绳样式", "Rope Style");
        _langMenu.Text = L10n.T("语言 / Language", "Language / 语言");
        _startupItem.Text = L10n.T("开机自动启动", "Launch at Startup");
        _openAssetsItem.Text = L10n.T("打开素材目录 (assets)", "Open Assets Folder");
        _reloadAssetsItem.Text = L10n.T("热重载像素素材", "Reload Pixel Assets");
        UpdateMenuLabel();
        _exitItem.Text = L10n.T("退出", "Exit");

        _presetItems[PhysicsPreset.BouncyKeychain].Text = L10n.T("Q弹挂饰（默认）", "Bouncy Keychain (Default)");
        _presetItems[PhysicsPreset.AiryRibbon].Text = L10n.T("轻盈丝带", "Airy Ribbon");
        _presetItems[PhysicsPreset.HeavyCharm].Text = L10n.T("沉重吊坠", "Heavy Charm");
        _presetItems[PhysicsPreset.FloatingCompanion].Text = L10n.T("浮空伴随", "Floating Companion");

        _ropeItems[RopeStyle.StarChain].Text = L10n.T("Gemini 像素星链", "Gemini Star Chain");
        _ropeItems[RopeStyle.GradientRibbon].Text = L10n.T("紫蓝渐变丝带", "Gradient Ribbon");
        _ropeItems[RopeStyle.RetroChain].Text = L10n.T("复古金属链", "Retro Metal Chain");
        _ropeItems[RopeStyle.SolidMinimal].Text = L10n.T("极简纯色细绳", "Minimal Solid String");
        _ropeItems[RopeStyle.Hidden].Text = L10n.T("隐藏绳索（浮空）", "Hidden (Floating)");

        _langItems["auto"].Text = L10n.T("跟随系统 (Auto)", "Auto (System)");
        _langItems["zh-CN"].Text = "简体中文";
        _langItems["en-US"].Text = "English";

        _startupItem.Checked = config.StartWithWindows;

        foreach (var (preset, item) in _presetItems)
            item.Checked = config.ActivePreset == preset;

        foreach (var (style, item) in _ropeItems)
            item.Checked = config.RopeStyle == style;

        foreach (var (lang, item) in _langItems)
            item.Checked = string.Equals(config.Language, lang, StringComparison.OrdinalIgnoreCase);
    }

    public void RefreshIcon(string? iconPath)
    {
        var old = _customIcon;
        _notifyIcon.Icon = LoadTrayIcon(iconPath);
        old?.Dispose();
    }

    public void SetAvailableUpdate(UpdateCheckResult? update)
    {
        _availableUpdate = update?.Status == UpdateStatus.UpdateAvailable ? update : null;
        UpdateMenuLabel();
    }

    private void UpdateMenuLabel()
    {
        if (_availableUpdate != null)
        {
            _updateItem.Text = L10n.T(
                $"发现新版本 v{_availableUpdate.LatestVersion}（前往下载）",
                $"Update Available: v{_availableUpdate.LatestVersion}");
            if (_boldMenuFont != null) _updateItem.Font = _boldMenuFont;
        }
        else
        {
            _updateItem.Text = L10n.T($"检查更新 (v{UpdateChecker.CurrentVersion})", $"Check for Updates (v{UpdateChecker.CurrentVersion})");
            _updateItem.Font = _menu.Font;
        }
    }

    public void ShowBalloon(string title, string text, string? clickUrl = null)
    {
        _pendingBalloonUrl = clickUrl;
        _notifyIcon.ShowBalloonTip(clickUrl != null ? 4500 : 2200, title, text, ToolTipIcon.None);
    }

    private static void OpenUrl(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch { }
    }

    private Icon LoadTrayIcon(string? iconPath)
    {
        try
        {
            if (!string.IsNullOrEmpty(iconPath) && File.Exists(iconPath))
            {
                _customIcon = new Icon(iconPath);
                return _customIcon;
            }
        }
        catch { }

        // Fallback to embedded default catgirl icon for zero-dependency standalone exe
        try
        {
            using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("GeminiMousePendant.EmbeddedAssets.app.ico");
            if (stream != null)
            {
                _customIcon = new Icon(stream);
                return _customIcon;
            }
        }
        catch { }

        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.Transparent);
            using var b = new SolidBrush(Color.FromArgb(255, 138, 128, 255));
            using var c = new SolidBrush(Color.White);
            g.FillPolygon(b, new[]
            {
                new Point(16, 2), new Point(20, 12), new Point(30, 16), new Point(20, 20),
                new Point(16, 30), new Point(12, 20), new Point(2, 16), new Point(12, 12)
            });
            g.FillEllipse(c, 13, 13, 6, 6);
        }
        IntPtr hIcon = bmp.GetHicon();
        try
        {
            using var temp = Icon.FromHandle(hIcon);
            _customIcon = (Icon)temp.Clone();
        }
        finally
        {
            Native.Win32.DestroyIcon(hIcon);
        }
        return _customIcon;
    }

    public void Dispose()
    {
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _menu.Dispose();
        _boldMenuFont?.Dispose();
        _customIcon?.Dispose();
    }
}
