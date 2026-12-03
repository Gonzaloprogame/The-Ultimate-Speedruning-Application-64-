namespace Tusa64.Sdk;

/// <summary>
/// Read-only view of the emulated Nintendo 64 RDRAM.
/// Addresses are N64 virtual addresses (KSEG0 0x80000000-based or KSEG1 0xA0000000-based) or
/// physical addresses (0x00000000-based). Implementations take care of the host byte order used by
/// the emulator, so callers always receive values exactly as the N64 CPU (big-endian) sees them.
/// </summary>
public interface IRdram
{
    /// <summary>Size of the RDRAM in bytes (0x400000 or 0x800000 with Expansion Pak).</summary>
    int Size { get; }

    /// <summary>True while the underlying memory is still readable (emulator alive, game loaded).</summary>
    bool IsValid { get; }

    byte ReadU8(uint address);
    ushort ReadU16(uint address);
    uint ReadU32(uint address);

    sbyte ReadS8(uint address) => unchecked((sbyte)ReadU8(address));
    short ReadS16(uint address) => unchecked((short)ReadU16(address));
    int ReadS32(uint address) => unchecked((int)ReadU32(address));
    float ReadF32(uint address) => BitConverter.Int32BitsToSingle(ReadS32(address));
}

/// <summary>Raised by <see cref="IRdram"/> implementations when memory can no longer be read.</summary>
public sealed class RdramUnavailableException : Exception
{
    public RdramUnavailableException(string message, Exception? inner = null) : base(message, inner) { }
}
