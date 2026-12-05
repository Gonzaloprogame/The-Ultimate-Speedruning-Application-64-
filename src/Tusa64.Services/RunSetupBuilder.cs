using Tusa64.LiveSplit;
using Tusa64.Profiles;
using Tusa64.Project64;

namespace Tusa64.Services;

/// <summary>A ROM recognised from the game library by its header CRCs (read only; the ROM is never modified).</summary>
public sealed record RomMatch(GameDefinition Game, GameRegion Region, RomHeader Header, string? Md5)
{
    /// <summary>True/false when the library lists the clean dump's MD5 for this region; null when it does not.</summary>
    public bool? CleanDump => Region.RomMd5 is { Length: > 0 } expected && Md5 is not null
        ? string.Equals(Md5, expected, StringComparison.OrdinalIgnoreCase)
        : null;
}

/// <summary>
/// What LiveSplit needs for a game/region/category: the splits metadata the leaderboard uses (region, platform,
/// variables) and the settings of the game's autosplitter, all taken from the game library (data/games/*.game.json).
/// </summary>
public static class RunSetupBuilder
{
    /// <summary>Find the game and region of a ROM by its CRC pair; with <paramref name="checkMd5"/> also hash it to tell a clean dump.</summary>
    public static RomMatch? Identify(IEnumerable<GameDefinition> games, string romPath, bool checkMd5 = true)
    {
        var header = RomHeader.Read(romPath);
        foreach (var game in games)
            foreach (var region in game.Regions)
                if (region.RomCrc1 == header.Crc1 && region.RomCrc2 == header.Crc2)
                {
                    var md5 = checkMd5 && region.RomMd5 is { Length: > 0 } ? RomHeader.Md5BigEndian(romPath) : null;
                    return new RomMatch(game, region, header, md5);
                }
        return null;
    }

    /// <summary>The value of each run option: the profile's choice when it is one of the allowed values, else the default.</summary>
    public static IReadOnlyDictionary<string, string> ResolveOptions(GameCategory category, IReadOnlyDictionary<string, string>? chosen)
    {
        var result = new Dictionary<string, string>();
        foreach (var o in category.Options)
        {
            var value = chosen is not null && chosen.TryGetValue(o.Variable, out var v) && o.Values.Contains(v) ? v
                : !string.IsNullOrEmpty(o.Default) ? o.Default : o.Values.FirstOrDefault() ?? "";
            result[o.Variable] = value;
        }
        return result;
    }

    public static RunSetup Build(GameDefinition game, GameRegion? region, GameCategory category,
        IReadOnlyDictionary<string, string>? chosenOptions, bool useAutoSplitter)
    {
        var variables = new Dictionary<string, string>(game.LiveSplit.Variables);
        foreach (var (k, v) in category.Variables) variables[k] = v;
        foreach (var (k, v) in ResolveOptions(category, chosenOptions)) variables[k] = v;

        AutoSplitterSetup? autoSplitter = null;
        if (useAutoSplitter && game.LiveSplit.AutoSplitter is { } a)
        {
            // Game-wide settings, then the region's (game version), then the category's (which splits).
            var settings = new Dictionary<string, bool>(a.Settings);
            foreach (var (k, v) in region?.AutoSplitterSettings ?? new Dictionary<string, bool>()) settings[k] = v;
            foreach (var (k, v) in category.AutoSplitterSettings) settings[k] = v;
            autoSplitter = new AutoSplitterSetup(a.Start, a.Split, a.Reset, settings);
        }

        return new RunSetup
        {
            // The autosplitter is looked up by the run's game name, so it must be exactly the listed name.
            GameName = game.LiveSplit.AutoSplitter?.Name ?? game.Name,
            CategoryName = category.Name,
            Platform = game.LiveSplit.Platform,
            UsesEmulator = game.LiveSplit.UsesEmulator,
            Region = region?.SrcRegion ?? "",
            Variables = variables,
            AutoSplitter = autoSplitter,
        };
    }

    /// <summary>"Super Mario 64 - 16 Star" plus the options that differ from their default ("… (LBLJ)"), so each leaderboard keeps its own PB.</summary>
    public static string SplitsFileName(GameDefinition game, GameCategory category, IReadOnlyDictionary<string, string>? chosenOptions)
    {
        var values = ResolveOptions(category, chosenOptions);
        var extra = category.Options.Where(o => values[o.Variable] != (string.IsNullOrEmpty(o.Default) ? o.Values.FirstOrDefault() : o.Default))
            .Select(o => values[o.Variable]).ToList();
        var name = $"{game.Name} - {category.Name}" + (extra.Count > 0 ? $" ({string.Join(", ", extra)})" : "");
        foreach (var c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
        return name + ".lss";
    }

    /// <summary>One line per split: its name and how the autosplitter triggers it.</summary>
    public static IReadOnlyList<string> DescribeSplits(GameCategory category) =>
        category.Splits.Select((s, i) => i < category.SplitTriggers.Count ? $"{s} — {category.SplitTriggers[i]}" : s).ToList();
}
