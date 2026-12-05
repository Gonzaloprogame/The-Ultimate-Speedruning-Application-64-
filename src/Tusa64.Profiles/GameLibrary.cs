using Tusa64.Core.Json;
using Tusa64.Core.Logging;

namespace Tusa64.Profiles;

public sealed record GameRegion
{
    public required string VersionId { get; init; }
    public string Name { get; init; } = "";
    public uint? RomCrc1 { get; init; }
    public uint? RomCrc2 { get; init; }
    /// <summary>MD5 of the clean dump in .z64 byte order (when a trusted source lists one).</summary>
    public string? RomMd5 { get; init; }
}

public sealed record GameCategory
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public List<string> Splits { get; init; } = new();
    public string Notes { get; init; } = "";
}

/// <summary>A recommended Project64.cfg value, with the reason shown to the user before applying it.</summary>
public sealed record SettingRecommendation
{
    public required string Section { get; init; }
    public required string Key { get; init; }
    public required string Value { get; init; }
    public string Reason { get; init; } = "";
}

public sealed record EmulatorRecommendation
{
    /// <summary>Project64 versions accepted/recommended by the game's leaderboard, most preferred first.</summary>
    public List<string> Project64Versions { get; init; } = new();
    public string Notes { get; init; } = "";
    public string RulesUrl { get; init; } = "";
    public List<SettingRecommendation> Project64Settings { get; init; } = new();
}

/// <summary>Game library entry (data/games/*.game.json). Users and modules can add their own files.</summary>
public sealed record GameDefinition
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    /// <summary>Id of the AutoStop detector module (defaults to <see cref="Id"/>).</summary>
    public string? DetectorModule { get; init; }
    public List<GameRegion> Regions { get; init; } = new();
    public List<GameCategory> Categories { get; init; } = new();
    public EmulatorRecommendation Emulator { get; init; } = new();
    public string SourceFile { get; set; } = "";

    public string ModuleId => DetectorModule ?? Id;
}

public sealed class GameLibrary
{
    private readonly Dictionary<string, GameDefinition> _games = new(StringComparer.OrdinalIgnoreCase);
    private readonly ILogger _log;

    public GameLibrary(ILogger log) => _log = log.ForCategory("Games");

    public IReadOnlyCollection<GameDefinition> Games => _games.Values.OrderBy(g => g.Name).ToList();
    public GameDefinition? Find(string id) => _games.TryGetValue(id, out var g) ? g : null;

    /// <summary>Load *.game.json from the given folders; later folders override earlier ones (user overrides bundled).</summary>
    public void Load(params string[] directories)
    {
        foreach (var dir in directories.Where(Directory.Exists))
            foreach (var file in Directory.EnumerateFiles(dir, "*.game.json", SearchOption.AllDirectories))
            {
                try
                {
                    var g = JsonDefaults.Load<GameDefinition>(file);
                    if (g is null) continue;
                    g.SourceFile = file;
                    _games[g.Id] = g;
                }
                catch (Exception ex) { _log.Error($"Invalid game file {file}", ex); }
            }
        _log.Info($"Game library: {_games.Count} game(s)");
    }

    public void Add(GameDefinition g) => _games[g.Id] = g;
}
