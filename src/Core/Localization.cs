using System.Globalization;

namespace GeminiMousePendant.Core;

public static class L10n
{
    public static bool IsEnglish { get; private set; }

    public static void Apply(string? languageSetting)
    {
        IsEnglish = languageSetting?.ToLowerInvariant() switch
        {
            "en" or "en-us" => true,
            "zh" or "zh-cn" => false,
            _ => !CultureInfo.CurrentUICulture.Name.StartsWith("zh", StringComparison.OrdinalIgnoreCase)
        };
    }

    public static string T(string zh, string en) => IsEnglish ? en : zh;
}
