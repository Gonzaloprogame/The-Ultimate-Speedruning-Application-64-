using Tusa64.Core.Json;
using Tusa64.Core.Logging;

namespace Tusa64.Profiles;

/// <summary>CRUD + import/export of <see cref="SpeedrunProfile"/> JSON files.</summary>
public sealed class ProfileStore
{
    public const string ExportExtension = ".tusa64profile.json";
    private readonly string _dir;
    private readonly ILogger _log;

    public ProfileStore(string directory, ILogger log)
    {
        _dir = directory;
        _log = log.ForCategory("Profiles");
        Directory.CreateDirectory(directory);
    }

    private string PathFor(string id)
    {
        if (id.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || id.Contains("..")) throw new ArgumentException("Invalid profile id");
        return Path.Combine(_dir, id + ".json");
    }

    public IReadOnlyList<SpeedrunProfile> List()
    {
        var list = new List<SpeedrunProfile>();
        foreach (var f in Directory.EnumerateFiles(_dir, "*.json"))
        {
            try { if (JsonDefaults.Load<SpeedrunProfile>(f) is { } p) list.Add(p); }
            catch (Exception ex) { _log.Warn($"Skipping unreadable profile {f}: {ex.Message}"); }
        }
        return list.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    public SpeedrunProfile? Get(string id) => File.Exists(PathFor(id)) ? JsonDefaults.Load<SpeedrunProfile>(PathFor(id)) : null;

    public SpeedrunProfile Save(SpeedrunProfile p)
    {
        var saved = p with { UpdatedAt = DateTimeOffset.Now };
        JsonDefaults.Save(PathFor(saved.Id), saved);
        _log.Info($"Profile '{saved.Name}' saved");
        return saved;
    }

    public void Delete(string id)
    {
        var path = PathFor(id);
        if (File.Exists(path)) File.Delete(path);
    }

    public SpeedrunProfile Duplicate(string id, string newName)
    {
        var p = Get(id) ?? throw new KeyNotFoundException(id);
        return Save(p with { Id = Guid.NewGuid().ToString("N"), Name = newName, CreatedAt = DateTimeOffset.Now });
    }

    /// <summary>Export a profile to a portable file. Machine-specific paths are kept but can be stripped.</summary>
    public void Export(SpeedrunProfile p, string file, bool stripMachinePaths = true)
    {
        var exported = stripMachinePaths
            ? p with
            {
                Project64 = p.Project64 with { InstallDirectory = "", RomPath = "" },
                LiveSplit = p.LiveSplit with { SplitsPath = "", LayoutPath = "" },
                Controller = p.Controller with { DeviceInstanceGuid = null },
            }
            : p;
        JsonDefaults.Save(file, exported);
    }

    /// <summary>Import a profile file; always gets a new id so it never overwrites an existing profile.</summary>
    public SpeedrunProfile Import(string file)
    {
        var p = JsonDefaults.Load<SpeedrunProfile>(file) ?? throw new InvalidDataException("Empty profile file");
        if (p.FormatVersion > 1) throw new NotSupportedException($"Profile format v{p.FormatVersion} is newer than this TUSA64 supports");
        return Save(p with { Id = Guid.NewGuid().ToString("N"), CreatedAt = DateTimeOffset.Now });
    }
}

/// <summary>Global application settings (settings.json).</summary>
public sealed record AppSettings
{
    public string Project64Directory { get; init; } = "";
    public string LiveSplitDirectory { get; init; } = "";
    public string LastProfileId { get; init; } = "";
    public List<string> EmulatorProcessNames { get; init; } = new() { "Project64", "Project64d" };
    public bool ConfirmBeforeModifying { get; init; } = true;
    public bool StartAutoStopOnLaunch { get; init; } = true;
    /// <summary>Look for a new TUSA64 version on GitHub Releases when the app starts.</summary>
    public bool CheckUpdatesOnStartup { get; init; } = true;
    /// <summary>Include pre-releases (TUSA64 is published as pre-releases while in 0.x).</summary>
    public bool IncludePreReleaseUpdates { get; init; } = true;
}
