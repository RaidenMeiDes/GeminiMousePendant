using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace GeminiMousePendant.Models;

public enum RopeStyle
{
    StarChain,
    GradientRibbon,
    RetroChain,
    SolidMinimal,
    Hidden
}

public enum PhysicsPreset
{
    BouncyKeychain,
    AiryRibbon,
    HeavyCharm,
    FloatingCompanion,
    Custom
}

public sealed class PendantConfig
{
    // Appearance
    public double DisplayScale { get; set; } = 2.25;
    public bool IntegerScaleSnap { get; set; } = false;
    public double Opacity { get; set; } = 1.0;
    public RopeStyle RopeStyle { get; set; } = RopeStyle.StarChain;
    public int RopeThickness { get; set; } = 1;
    public string CustomRopeColorHex { get; set; } = "#F28BB8";
    public bool EnableParticles { get; set; } = true;
    public double ParticleIntensity { get; set; } = 0.9;
    public bool EnableSquashStretch { get; set; } = true;
    public bool EnableStablePixelAngle { get; set; } = true;
    public int TargetFps { get; set; } = 0; // 0 = Auto VSync (DwmFlush)

    // Anchor & Offsets (normalized [0..1] for PendantAnchor, physical px for CursorOffset)
    public double CursorOffsetX { get; set; } = 6.0;
    public double CursorOffsetY { get; set; } = 14.0;
    public double PendantAnchorX { get; set; } = 0.50; // top center of head/scruff
    public double PendantAnchorY { get; set; } = 0.14;

    // Physics (balanced, calm & silky out-of-the-box)
    public PhysicsPreset ActivePreset { get; set; } = PhysicsPreset.BouncyKeychain;
    public double RopeLength { get; set; } = 68.0;
    public int RopeSegments { get; set; } = 10;
    public double Gravity { get; set; } = 1250.0;
    public double SpringStiffness { get; set; } = 0.62;
    public double AirDrag { get; set; } = 0.62; // 0.0 (zero drag) .. 1.0 (heavy drag)
    public double PendantMass { get; set; } = 1.6;
    public double MaxSwingAngle { get; set; } = 42.0;

    // State thresholds
    public double IdleSleepSeconds { get; set; } = 20.0;
    public double FlingSpeedThreshold { get; set; } = 2150.0;

    // Desktop & Controls
    public string Language { get; set; } = "auto"; // "auto" | "zh-CN" | "en-US"
    public bool AutoCheckUpdates { get; set; } = true;
    public string SkippedUpdateVersion { get; set; } = "";
    public bool AutoFadeOnTextCursor { get; set; } = true;
    public double TextCursorFadeOpacity { get; set; } = 0.35;
    public bool ClampToScreenEdges { get; set; } = true;
    public bool EnableIdlePowerSave { get; set; } = true;
    public bool HideInFullscreen { get; set; } = true;
    public bool EnableAltInteract { get; set; } = true;
    public bool StartWithWindows { get; set; } = false;
    public bool IsVisible { get; set; } = true;

    // Global Hotkey (Win32 MOD_* + VK_*)
    public uint HotkeyModifiers { get; set; } = 0x0001 | 0x0002; // MOD_ALT | MOD_CONTROL
    public uint HotkeyVirtualKey { get; set; } = 0x47; // 'G'

    private static string? _resolvedConfigPath;

    [JsonIgnore]
    public static string ConfigPath => _resolvedConfigPath ??= ResolveWritableConfigPath();

    private static string ResolveWritableConfigPath()
    {
        string portable = Path.Combine(AppContext.BaseDirectory, "config.json");
        try
        {
            // Prefer portable config next to exe if directory is writable; otherwise fall back to %APPDATA%
            string probe = Path.Combine(AppContext.BaseDirectory, ".write_probe.tmp");
            File.WriteAllText(probe, string.Empty);
            File.Delete(probe);
            return portable;
        }
        catch
        {
            string appData = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "GeminiMousePendant");
            try { Directory.CreateDirectory(appData); } catch { }
            return Path.Combine(appData, "config.json");
        }
    }

    public static string ResolveErrorLogPath()
    {
        string dir = Path.GetDirectoryName(ConfigPath) ?? AppContext.BaseDirectory;
        return Path.Combine(dir, "error.log");
    }

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public static PendantConfig Load()
    {
        try
        {
            if (File.Exists(ConfigPath))
            {
                string json = File.ReadAllText(ConfigPath);
                var cfg = JsonSerializer.Deserialize<PendantConfig>(json, JsonOptions);
                if (cfg != null)
                {
                    cfg.Clamp();
                    return cfg;
                }
            }
        }
        catch
        {
            // Fall back to default config cleanly
        }
        var def = new PendantConfig();
        def.Clamp();
        return def;
    }

    public void Save()
    {
        try
        {
            Clamp();
            string json = JsonSerializer.Serialize(this, JsonOptions);
            File.WriteAllText(ConfigPath, json);
        }
        catch
        {
            // Ignore write errors gracefully
        }
    }

    public void ApplyPreset(PhysicsPreset preset)
    {
        ActivePreset = preset;
        switch (preset)
        {
            case PhysicsPreset.BouncyKeychain:
                RopeLength = 68.0;
                RopeSegments = 10;
                Gravity = 1250.0;
                SpringStiffness = 0.62;
                AirDrag = 0.62;
                PendantMass = 1.6;
                MaxSwingAngle = 42.0;
                if (RopeStyle == RopeStyle.Hidden) RopeStyle = RopeStyle.StarChain;
                break;

            case PhysicsPreset.AiryRibbon:
                RopeLength = 92.0;
                RopeSegments = 14;
                Gravity = 920.0;
                SpringStiffness = 0.48;
                AirDrag = 0.66;
                PendantMass = 1.1;
                MaxSwingAngle = 54.0;
                if (RopeStyle == RopeStyle.Hidden) RopeStyle = RopeStyle.GradientRibbon;
                break;

            case PhysicsPreset.HeavyCharm:
                RopeLength = 62.0;
                RopeSegments = 8;
                Gravity = 2200.0;
                SpringStiffness = 0.88;
                AirDrag = 0.46;
                PendantMass = 2.6;
                MaxSwingAngle = 38.0;
                if (RopeStyle == RopeStyle.Hidden) RopeStyle = RopeStyle.RetroChain;
                break;

            case PhysicsPreset.FloatingCompanion:
                RopeLength = 56.0;
                RopeSegments = 7;
                Gravity = 240.0;
                SpringStiffness = 0.28;
                AirDrag = 0.68;
                PendantMass = 1.2;
                MaxSwingAngle = 22.0;
                RopeStyle = RopeStyle.Hidden;
                break;
        }
        Clamp();
    }

    public void Clamp()
    {
        DisplayScale = Math.Clamp(DisplayScale, 1.0, 5.0);
        Opacity = Math.Clamp(Opacity, 0.25, 1.0);
        RopeThickness = Math.Clamp(RopeThickness, 1, 5);
        ParticleIntensity = Math.Clamp(ParticleIntensity, 0.25, 2.0);
        TargetFps = TargetFps is 0 or 60 or 90 or 120 or 144 ? TargetFps : 0;

        CursorOffsetX = Math.Clamp(CursorOffsetX, -80.0, 80.0);
        CursorOffsetY = Math.Clamp(CursorOffsetY, -80.0, 80.0);
        PendantAnchorX = Math.Clamp(PendantAnchorX, 0.0, 1.0);
        PendantAnchorY = Math.Clamp(PendantAnchorY, 0.0, 1.0);

        RopeLength = Math.Clamp(RopeLength, 16.0, 260.0);
        RopeSegments = Math.Clamp(RopeSegments, 3, 22);
        Gravity = Math.Clamp(Gravity, 0.0, 4800.0);
        SpringStiffness = Math.Clamp(SpringStiffness, 0.12, 1.0);
        AirDrag = Math.Clamp(AirDrag, 0.05, 0.92);
        PendantMass = Math.Clamp(PendantMass, 0.5, 5.0);
        MaxSwingAngle = Math.Clamp(MaxSwingAngle, 5.0, 85.0);

        IdleSleepSeconds = Math.Clamp(IdleSleepSeconds, 0.0, 180.0);
        FlingSpeedThreshold = Math.Clamp(FlingSpeedThreshold, 600.0, 4500.0);
        TextCursorFadeOpacity = Math.Clamp(TextCursorFadeOpacity, 0.08, 0.85);
        if (HotkeyVirtualKey == 0 || HotkeyVirtualKey > 0xFE) HotkeyVirtualKey = 0x47;
        if (HotkeyModifiers == 0) HotkeyModifiers = 0x0001 | 0x0002;
        if (Language is not ("auto" or "zh-CN" or "en-US")) Language = "auto";
        if (string.IsNullOrWhiteSpace(CustomRopeColorHex) || !CustomRopeColorHex.StartsWith('#') || CustomRopeColorHex.Length != 7)
            CustomRopeColorHex = "#F28BB8";
    }

    public string FormatHotkeyDisplay()
    {
        var parts = new List<string>();
        if ((HotkeyModifiers & 0x0002) != 0) parts.Add("Ctrl");
        if ((HotkeyModifiers & 0x0001) != 0) parts.Add("Alt");
        if ((HotkeyModifiers & 0x0004) != 0) parts.Add("Shift");
        if ((HotkeyModifiers & 0x0008) != 0) parts.Add("Win");
        var key = System.Windows.Input.KeyInterop.KeyFromVirtualKey((int)HotkeyVirtualKey);
        parts.Add(key.ToString());
        return string.Join(" + ", parts);
    }
}
