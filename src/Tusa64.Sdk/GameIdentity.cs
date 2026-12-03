namespace Tusa64.Sdk;

/// <summary>
/// Identifies a ROM/version. A game is recognised by one or more of: ROM CRC pair from the cartridge
/// header (as listed in Project64.rdb), and/or a RAM "tell" — a 32-bit word at a fixed address that only
/// has a given value for that build of the game.
/// </summary>
public sealed record GameVersionSignature
{
    /// <summary>Stable id, e.g. "US", "JP".</summary>
    public required string VersionId { get; init; }
    public string DisplayName { get; init; } = "";
    /// <summary>CRC1 from the ROM header (Project64.rdb key part 1). Optional.</summary>
    public uint? RomCrc1 { get; init; }
    /// <summary>CRC2 from the ROM header (Project64.rdb key part 2). Optional.</summary>
    public uint? RomCrc2 { get; init; }
    /// <summary>N64 address of a 32-bit word that identifies this version in RAM. Optional.</summary>
    public uint? RamTellAddress { get; init; }
    public uint? RamTellValue { get; init; }
    /// <summary>Where these values were taken from (documentation / research trace).</summary>
    public string Source { get; init; } = "";
}

/// <summary>Result of matching the running game against the signatures declared by a module.</summary>
public sealed record GameMatch(string GameId, string VersionId, string Method);
