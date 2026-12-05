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
    /// <summary>Region name as the leaderboard (speedrun.com) lists it, written to the splits metadata (e.g. "USA / NTSC").</summary>
    public string SrcRegion { get; init; } = "";
    /// <summary>Autosplitter settings that select this game version (e.g. SM64's gameVerUS/gameVerJP).</summary>
    public Dictionary<string, bool> AutoSplitterSettings { get; init; } = new();
}

/// <summary>A leaderboard variable the runner chooses for a category (e.g. SM64 16 Star "Route": No LBLJ / LBLJ).</summary>
public sealed record RunOption
{
    public required string Variable { get; init; }
    public string Label { get; init; } = "";
    public List<string> Values { get; init; } = new();
    public string Default { get; init; } = "";
    public string Notes { get; init; } = "";
}

public sealed record GameCategory
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public List<string> Splits { get; init; } = new();
    public string Notes { get; init; } = "";
    /// <summary>Fixed leaderboard variables of the category (added to <see cref="LiveSplitRunSettings.Variables"/>).</summary>
    public Dictionary<string, string> Variables { get; init; } = new();
    /// <summary>Variables the runner chooses (shown in the wizard).</summary>
    public List<RunOption> Options { get; init; } = new();
    /// <summary>Autosplitter settings for this category, on top of the game's and the region's.</summary>
    public Dictionary<string, bool> AutoSplitterSettings { get; init; } = new();
    /// <summary>How each split (same order as <see cref="Splits"/>) is triggered with the autosplitter, for the user.</summary>
    public List<string> SplitTriggers { get; init; } = new();
}

/// <summary>The game's LiveSplit autosplitter, as listed in LiveSplit's AutoSplitters.xml.</summary>
public sealed record AutoSplitterDefinition
{
    /// <summary>Game name LiveSplit matches against AutoSplitters.xml (the run's GameName must be exactly this).</summary>
    public required string Name { get; init; }
    public string Description { get; init; } = "";
    public string ScriptUrl { get; init; } = "";
    public bool Start { get; init; } = true;
    public bool Split { get; init; } = true;
    public bool Reset { get; init; } = true;
    /// <summary>The script's own settings (ids from its startup block) common to every region and category.</summary>
    public Dictionary<string, bool> Settings { get; init; } = new();
}

/// <summary>What the splits file must say so the leaderboard metadata and the autosplitter match the run.</summary>
public sealed record LiveSplitRunSettings
{
    public string Platform { get; init; } = "";
    public bool UsesEmulator { get; init; } = true;
    public Dictionary<string, string> Variables { get; init; } = new();
    public AutoSplitterDefinition? AutoSplitter { get; init; }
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
    public LiveSplitRunSettings LiveSplit { get; init; } = new();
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
