using System.Net.Http;
using System.Text.Json;

namespace GeminiMousePendant.Core;

public enum UpdateStatus
{
    UpToDate,
    UpdateAvailable,
    Error
}

public sealed record UpdateCheckResult(
    UpdateStatus Status,
    string CurrentVersion,
    string LatestVersion,
    string ReleaseUrl,
    string ReleaseTitle,
    string? ErrorMessage = null);

public static class UpdateChecker
{
    public const string CurrentVersion = "1.1.0";
    public const string ReleasesPageUrl = "https://github.com/RaidenMeiDes/GeminiMousePendant/releases/latest";
    private const string LatestApiUrl = "https://api.github.com/repos/RaidenMeiDes/GeminiMousePendant/releases/latest";

    private static readonly HttpClient Client = CreateHttpClient();

    private static HttpClient CreateHttpClient()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromSeconds(8) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd($"GeminiMousePendant/{CurrentVersion}");
        http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return http;
    }

    public static async Task<UpdateCheckResult> CheckAsync(CancellationToken ct = default)
    {
        try
        {
            using var resp = await Client.GetAsync(LatestApiUrl, ct).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
            {
                return new UpdateCheckResult(
                    UpdateStatus.Error,
                    CurrentVersion,
                    CurrentVersion,
                    ReleasesPageUrl,
                    "",
                    $"HTTP {(int)resp.StatusCode}");
            }

            string json = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            string tag = root.TryGetProperty("tag_name", out var tagEl) ? (tagEl.GetString() ?? "") : "";
            string htmlUrl = root.TryGetProperty("html_url", out var urlEl) ? (urlEl.GetString() ?? ReleasesPageUrl) : ReleasesPageUrl;
            string name = root.TryGetProperty("name", out var nameEl) ? (nameEl.GetString() ?? tag) : tag;

            string normalizedLatest = NormalizeVersionString(tag);
            if (TryParseSemVer(normalizedLatest, out var latestVer) &&
                TryParseSemVer(CurrentVersion, out var currentVer) &&
                latestVer > currentVer)
            {
                return new UpdateCheckResult(
                    UpdateStatus.UpdateAvailable,
                    CurrentVersion,
                    normalizedLatest,
                    string.IsNullOrWhiteSpace(htmlUrl) ? ReleasesPageUrl : htmlUrl,
                    string.IsNullOrWhiteSpace(name) ? $"v{normalizedLatest}" : name);
            }

            return new UpdateCheckResult(
                UpdateStatus.UpToDate,
                CurrentVersion,
                string.IsNullOrWhiteSpace(normalizedLatest) ? CurrentVersion : normalizedLatest,
                ReleasesPageUrl,
                name);
        }
        catch (Exception ex)
        {
            return new UpdateCheckResult(
                UpdateStatus.Error,
                CurrentVersion,
                CurrentVersion,
                ReleasesPageUrl,
                "",
                ex.Message);
        }
    }

    private static string NormalizeVersionString(string raw)
    {
        string s = raw.Trim();
        if (s.StartsWith('v') || s.StartsWith('V'))
            s = s[1..];
        int dash = s.IndexOf('-');
        if (dash > 0) s = s[..dash];
        return s.Trim();
    }

    private static bool TryParseSemVer(string s, out Version version)
    {
        if (Version.TryParse(s, out var parsed) && parsed != null)
        {
            version = new Version(
                Math.Max(0, parsed.Major),
                Math.Max(0, parsed.Minor),
                Math.Max(0, parsed.Build));
            return true;
        }
        version = new Version(0, 0, 0);
        return false;
    }
}
