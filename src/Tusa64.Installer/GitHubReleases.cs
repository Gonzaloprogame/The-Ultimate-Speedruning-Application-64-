using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Tusa64.Installer;

public sealed record ReleaseAsset(string Name, string DownloadUrl, long Size, string? Sha256);
public sealed record ReleaseInfo(string Tag, string Name, IReadOnlyList<ReleaseAsset> Assets, string HtmlUrl);

/// <summary>Resolves the latest release of a GitHub repository through the public REST API.</summary>
public sealed class GitHubReleaseResolver
{
    private readonly HttpClient _http;
    public GitHubReleaseResolver(HttpClient http) => _http = http;

    public async Task<ReleaseInfo> GetLatestAsync(string repository, CancellationToken ct = default)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, $"https://api.github.com/repos/{repository}/releases/latest");
        req.Headers.UserAgent.Add(new ProductInfoHeaderValue("TUSA64", "0.1"));
        req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        using var resp = await _http.SendAsync(req, ct).ConfigureAwait(false);
        resp.EnsureSuccessStatusCode();
        var json = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        return Parse(json);
    }

    /// <summary>Parse the GitHub "release" JSON. Asset "digest" ("sha256:…") is used for verification when GitHub provides it.</summary>
    public static ReleaseInfo Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var assets = new List<ReleaseAsset>();
        if (root.TryGetProperty("assets", out var arr))
            foreach (var a in arr.EnumerateArray())
            {
                string? digest = a.TryGetProperty("digest", out var d) && d.ValueKind == JsonValueKind.String ? d.GetString() : null;
                string? sha = digest is not null && digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase) ? digest[7..] : null;
                assets.Add(new ReleaseAsset(
                    a.GetProperty("name").GetString() ?? "",
                    a.GetProperty("browser_download_url").GetString() ?? "",
                    a.TryGetProperty("size", out var s) ? s.GetInt64() : 0,
                    sha));
            }
        return new ReleaseInfo(
            root.TryGetProperty("tag_name", out var t) ? t.GetString() ?? "" : "",
            root.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "",
            assets,
            root.TryGetProperty("html_url", out var h) ? h.GetString() ?? "" : "");
    }

    public static ReleaseAsset? PickAsset(ReleaseInfo release, string pattern) =>
        release.Assets.FirstOrDefault(a => Regex.IsMatch(a.Name, pattern, RegexOptions.IgnoreCase));
}
