namespace Tusa64.Games.SuperMario64;

/// <summary>
/// Per-version RAM layout. Every value below was cross-checked against public research sources:
///  - STROOP (SM64-TAS-ABC/STROOP): Structs/Configurations/RomVersionConfig.cs (version tells),
///    MarioConfig.cs (Mario struct), Config/MiscData.xml ("Stage Index" = gCurrLevelNum).
///  - SM64 decompilation (n64decomp/sm64): include/types.h (MarioState: action @0x0C, numStars @0xAA),
///    include/sm64.h (ACT_JUMBO_STAR_CUTSCENE = 0x1909), levels/level_defines.h (LEVEL_BOWSER_3 = 34),
///    src/game/interaction.c (grand star => set_mario_action(m, ACT_JUMBO_STAR_CUTSCENE, 0)).
///  - Project64 Config/Project64.rdb (ROM CRCs).
/// EU and Shindou are not included because the current level address is not documented for them in STROOP.
/// </summary>
public sealed record Sm64Addresses(
    string VersionId,
    uint RomCrc1,
    uint RomCrc2,
    uint TellAddress,
    uint TellValue,
    uint MarioStruct,
    uint CurrLevelNum)
{
    public uint MarioAction => MarioStruct + 0x0C;
    public uint NumStars => MarioStruct + 0xAA;

    public const uint ActJumboStarCutscene = 0x0000_1909;
    public const short LevelBowser3 = 34;

    public static readonly Sm64Addresses US = new("US", 0x635A2BFF, 0x8B022326, 0x802F0000, 0xC58400A4, 0x8033B170, 0x8032DDF8);
    public static readonly Sm64Addresses JP = new("JP", 0x4EAA3D0E, 0x74757C24, 0x802F0000, 0x27BD0020, 0x80339E00, 0x8032CE98);

    public static IReadOnlyList<Sm64Addresses> All { get; } = new[] { US, JP };
}
