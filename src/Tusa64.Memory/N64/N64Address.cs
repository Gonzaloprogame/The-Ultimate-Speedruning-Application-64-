namespace Tusa64.Memory.N64;

/// <summary>
/// Address helpers for the RDRAM layout used by Project64 (and most PC N64 emulators):
/// RDRAM is stored as host-endian (little-endian) 32-bit words. Therefore, for a physical offset P:
///  - a 32-bit value is read directly at P (P aligned to 4),
///  - a 16-bit value is read at P ^ 2,
///  - a byte is read at P ^ 3.
/// Verified in Project64 source: Source/Project64-core/N64System/Mips/MemoryVirtualMem.cpp (m_RDRAM[addr ^ 3]).
/// </summary>
public static class N64Address
{
    /// <summary>Strip KSEG0 (0x80000000) / KSEG1 (0xA0000000) segment bits to obtain the physical address.</summary>
    public static uint ToPhysical(uint address) => address & 0x1FFF_FFFF;

    public static int ByteOffset(uint physical) => (int)(physical ^ 3);
    public static int HalfOffset(uint physical) => (int)(physical ^ 2);

    /// <summary>libultra boot parameter osMemSize (0x80000318), written by the boot code (lib/asm/parameters.s in the SM64 decomp).</summary>
    public const uint OsMemSizeAddress = 0x0000_0318;

    public const int Rdram4MB = 0x40_0000;
    public const int Rdram8MB = 0x80_0000;
}
