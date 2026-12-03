using Tusa64.Core.Json;
using Tusa64.Sdk;

namespace Tusa64.AutoStop.Declarative;

public sealed record DeclarativeCategory
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public string Description { get; init; } = "";
    public string FinishCondition { get; init; } = "";
    public List<string> DefaultSplits { get; init; } = new();
    /// <summary>Conditions per version id.</summary>
    public Dictionary<string, ConditionSet> PerVersion { get; init; } = new(StringComparer.OrdinalIgnoreCase);
}

public sealed record DeclarativeModuleDefinition
{
    public required string GameId { get; init; }
    public required string GameName { get; init; }
    public string ModuleVersion { get; init; } = "1.0.0";
    public string Author { get; init; } = "";
    public List<GameVersionSignature> Versions { get; init; } = new();
    public List<DeclarativeCategory> Categories { get; init; } = new();
}

/// <summary>A detector module defined entirely in JSON (file name: *.detector.json).</summary>
public sealed class DeclarativeModule : IDetectorModule
{
    private readonly DeclarativeModuleDefinition _def;

    public DeclarativeModule(DeclarativeModuleDefinition def)
    {
        _def = def;
        Validate(def);
    }

    public static DeclarativeModule Load(string path) =>
        new(JsonDefaults.Load<DeclarativeModuleDefinition>(path) ?? throw new InvalidDataException($"Empty module file {path}"));

    public string GameId => _def.GameId;
    public string GameName => _def.GameName;
    public Version ModuleVersion => Version.TryParse(_def.ModuleVersion, out var v) ? v : new Version(1, 0);
    public IReadOnlyList<GameVersionSignature> Versions => _def.Versions;
    public IReadOnlyList<CategoryDescriptor> Categories => _def.Categories.Select(c => new CategoryDescriptor
    {
        Id = c.Id, Name = c.Name, Description = c.Description, FinishCondition = c.FinishCondition, DefaultSplits = c.DefaultSplits
    }).ToList();

    public IFinishDetector CreateDetector(string categoryId, string versionId)
    {
        var cat = _def.Categories.FirstOrDefault(c => c.Id.Equals(categoryId, StringComparison.OrdinalIgnoreCase))
                  ?? throw new ArgumentException($"Unknown category '{categoryId}' for {GameId}");
        if (!cat.PerVersion.TryGetValue(versionId, out var set))
            throw new NotSupportedException($"Category '{categoryId}' has no conditions for version '{versionId}'");
        var version = _def.Versions.FirstOrDefault(v => v.VersionId.Equals(versionId, StringComparison.OrdinalIgnoreCase));
        return new ConditionDetector(set, version);
    }

    private static void Validate(DeclarativeModuleDefinition d)
    {
        if (string.IsNullOrWhiteSpace(d.GameId)) throw new InvalidDataException("gameId is required");
        foreach (var c in d.Categories)
            foreach (var (ver, set) in c.PerVersion)
            {
                if (set.Finish.Count == 0) throw new InvalidDataException($"{d.GameId}/{c.Id}/{ver}: at least one finish condition is required");
                if (!d.Versions.Any(v => v.VersionId.Equals(ver, StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidDataException($"{d.GameId}/{c.Id}: unknown version '{ver}'");
                foreach (var cond in set.Validate.Concat(set.Armed).Concat(set.Finish))
                    _ = cond.ParsedValue();
            }
    }
}
