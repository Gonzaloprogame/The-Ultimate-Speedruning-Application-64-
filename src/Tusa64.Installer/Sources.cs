using Tusa64.Core.Json;

namespace Tusa64.Installer;

public enum SourceKind
{
    /// <summary>Latest release of a GitHub repository (official project releases).</summary>
    GitHubRelease,
    /// <summary>No automatic download: TUSA64 opens the official page and installs from the file the user downloaded.</summary>
    Manual,
}

public sealed record ToolSource
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public SourceKind Kind { get; init; }
    public string Repository { get; init; } = "";
    public string AssetPattern { get; init; } = "";
    public string OfficialPage { get; init; } = "";
    public string Notes { get; init; } = "";
    /// <summary>Known-good SHA-256 hashes by file name (optional, community maintained).</summary>
    public Dictionary<string, string> KnownSha256 { get; init; } = new(StringComparer.OrdinalIgnoreCase);
}

public sealed record SourceManifest
{
    public List<ToolSource> Tools { get; init; } = new();
    public ToolSource? Find(string id) => Tools.FirstOrDefault(t => t.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
    public static SourceManifest Load(string path) => JsonDefaults.Load<SourceManifest>(path) ?? new SourceManifest();
}
