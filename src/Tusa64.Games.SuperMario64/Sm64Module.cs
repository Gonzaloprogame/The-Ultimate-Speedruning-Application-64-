using Tusa64.Sdk;

namespace Tusa64.Games.SuperMario64;

/// <summary>Built-in AutoStop module for Super Mario 64 (NTSC-U and NTSC-J).</summary>
public sealed class Sm64Module : IDetectorModule
{
    public const string Id = "sm64";

    private static readonly (string Id, string Name, short Stars)[] StarCategories =
    {
        ("0star", "0 Star", 0),
        ("1star", "1 Star", 1),
        ("16star", "16 Star", 16),
        ("70star", "70 Star", 70),
        ("120star", "120 Star", 120),
    };

    public string GameId => Id;
    public string GameName => "Super Mario 64";
    public Version ModuleVersion => new(1, 0, 0);

    public IReadOnlyList<GameVersionSignature> Versions { get; } = Sm64Addresses.All.Select(a => new GameVersionSignature
    {
        VersionId = a.VersionId,
        DisplayName = a.VersionId == "US" ? "Super Mario 64 (U)" : "Super Mario 64 (J)",
        RomCrc1 = a.RomCrc1,
        RomCrc2 = a.RomCrc2,
        RamTellAddress = a.TellAddress,
        RamTellValue = a.TellValue,
        Source = "STROOP RomVersionConfig.cs; Project64.rdb",
    }).ToList();

    public IReadOnlyList<CategoryDescriptor> Categories { get; } = StarCategories.Select(c => new CategoryDescriptor
    {
        Id = c.Id,
        Name = c.Name,
        Description = $"Beat Bowser in the Sky with at least {c.Stars} star(s).",
        FinishCondition = $"Mario touches the Grand Star: level == Bowser in the Sky fight (34) AND Mario action becomes " +
                          $"ACT_JUMBO_STAR_CUTSCENE (0x1909) AND star count >= {c.Stars}. Confirmed over consecutive samples.",
        DefaultSplits = DefaultSplitsFor(c.Id),
    }).ToList();

    public IFinishDetector CreateDetector(string categoryId, string versionId)
    {
        var cat = StarCategories.FirstOrDefault(c => c.Id.Equals(categoryId, StringComparison.OrdinalIgnoreCase));
        if (cat.Id is null) throw new ArgumentException($"Unknown SM64 category '{categoryId}'");
        var addr = Sm64Addresses.All.FirstOrDefault(a => a.VersionId.Equals(versionId, StringComparison.OrdinalIgnoreCase))
                   ?? throw new NotSupportedException($"SM64 version '{versionId}' is not supported (supported: US, JP)");
        return new GrandStarDetector(addr, cat.Stars);
    }

    private static IReadOnlyList<string> DefaultSplitsFor(string id) => id switch
    {
        "16star" => new[] { "Bowser in the Dark World", "Bowser in the Fire Sea", "Bowser in the Sky" },
        "70star" => new[] { "Bowser in the Dark World", "Basement", "Bowser in the Fire Sea", "Upstairs", "Bowser in the Sky" },
        "120star" => new[] { "Bowser in the Dark World", "Basement", "Bowser in the Fire Sea", "Upstairs", "Tippy", "Bowser in the Sky" },
        _ => new[] { "Bowser in the Dark World", "Bowser in the Fire Sea", "Bowser in the Sky" },
    };
}

/// <summary>
/// Detects the Grand Star grab. Requires a rising edge of the action (so attaching during the ending, or
/// re-loading a savestate in the cutscene, does not fire) and validates the version tell on every sample.
/// </summary>
public sealed class GrandStarDetector : IFinishDetector
{
    private readonly Sm64Addresses _a;
    private readonly short _minStars;
    private bool _sawNonFinishState;

    public GrandStarDetector(Sm64Addresses addresses, short minStars)
    {
        _a = addresses;
        _minStars = minStars;
    }

    public void Reset() => _sawNonFinishState = false;

    public DetectorSample Poll(IRdram r)
    {
        var tell = r.ReadU32(_a.TellAddress);
        if (tell != _a.TellValue)
            return DetectorSample.Invalid($"SM64 {_a.VersionId} not detected (tell 0x{tell:X8})");

        var level = r.ReadS16(_a.CurrLevelNum);
        var action = r.ReadU32(_a.MarioAction);
        var stars = r.ReadS16(_a.NumStars);

        if (stars < 0 || stars > 120 || level < 0 || level > 64)
            return DetectorSample.Invalid($"implausible values (level {level}, stars {stars})");

        bool inFinalFight = level == Sm64Addresses.LevelBowser3;
        bool grabbed = inFinalFight && action == Sm64Addresses.ActJumboStarCutscene;
        if (!grabbed)
        {
            _sawNonFinishState = true;
            return inFinalFight
                ? DetectorSample.Armed($"Bowser in the Sky fight, {stars} star(s)")
                : DetectorSample.Waiting($"level {level}, {stars} star(s)");
        }
        if (!_sawNonFinishState)
            return DetectorSample.Waiting("Grand Star cutscene already active when monitoring started; ignored");
        if (stars < _minStars)
            return DetectorSample.Waiting($"Grand Star grabbed with {stars} star(s) < {_minStars} required for this category; not stopping");
        return DetectorSample.Finished($"Grand Star grabbed (level {level}, action 0x{action:X}, {stars} star(s))");
    }
}
