namespace Tusa64.Games.SuperMario64;

/// <summary>
/// Per-version RAM layout. Every value is backed by at least two independent public sources (docs/RESEARCH.md has
/// the full table):
///  - STROOP (SM64-TAS-ABC/STROOP): Structs/Configurations/RomVersionConfig.cs (version tells for US/JP/SH/EU),
///    MarioConfig.cs (Mario struct for US/JP/SH/EU), Config/MiscData.xml ("Stage Index" = gCurrLevelNum, US/JP),
///    Config/FileData.xml ("Current File" = gCurrSaveFileNum, US/JP/SH), Config/MarioData.xml ("Swimming Strength",
///    US/JP/SH/EU).
///  - SporyTike's LiveSplit.SM64.asl (the SM64 autosplitter LiveSplit lists; Project64 1.6): RDRAM offsets of mapID
///    (low byte of gCurrLevelNum), animation (low half of Mario's action) and starNumber for Japanese, Shindou, USA
///    and Europe. Project64 stores RDRAM in host-order 32-bit words, so a byte at N is read at N ^ 3 and a halfword
///    at N ^ 2: e.g. US mapID 0x32DDFA = 0x32DDF9 ^ 3 → gCurrLevelNum 0x8032DDF8. Its USA/JP values match the
///    addresses below exactly, and so do its Europe/Shindou values.
///  - James S' Kingdom "SM64 N64 memory map": PAL level number 802F9FC8, PAL stars 803094DA (= Mario + 0xAA).
///  - SM64 decompilation (n64decomp/sm64): src/game/area.c (gCurrSaveFileNum and gCurrLevelNum are consecutive
///    s16s, no version conditionals), include/types.h (MarioState: action @0x0C, numStars @0xAA), include/sm64.h
///    (ACT_JUMBO_STAR_CUTSCENE = 0x1909), levels/level_defines.h (LEVEL_BOWSER_3 = 34) — one source for all versions.
///  - ROM header CRCs: Project64's Config/Project64.rdb and mupen64plus-core's data/mupen64plus.ini.
/// Cross-checks for the level number: it is "Current File" + 4 (US, JP; consecutive in area.c) and
/// "Swimming Strength" + 0xC4 (US, JP), which give 0x8030D528 for Shindou and 0x802F9FC8 for EU, as the ASL does.
/// </summary>
public sealed record Sm64Addresses(
    string VersionId,
    string DisplayName,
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

    public static readonly Sm64Addresses US = new("US", "Super Mario 64 (U)", 0x635A2BFF, 0x8B022326, 0x802F0000, 0xC58400A4, 0x8033B170, 0x8032DDF8);
    public static readonly Sm64Addresses JP = new("JP", "Super Mario 64 (J)", 0x4EAA3D0E, 0x74757C24, 0x802F0000, 0x27BD0020, 0x80339E00, 0x8032CE98);
    public static readonly Sm64Addresses SH = new("SH", "Super Mario 64 - Shindou Edition (J)", 0xD6FBA4A8, 0x6326AA2C, 0x802F0000, 0x8F250004, 0x8031D9C0, 0x8030D528);
    public static readonly Sm64Addresses EU = new("EU", "Super Mario 64 (E) (M3)", 0xA03CF036, 0xBCC1C5D2, 0x802F0000, 0x0C0BD4AC, 0x80309430, 0x802F9FC8);

    public static IReadOnlyList<Sm64Addresses> All { get; } = new[] { US, JP, SH, EU };
}
