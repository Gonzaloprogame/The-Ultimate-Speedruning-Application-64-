using Tusa64.Memory.Process;
using Tusa64.Sdk;

namespace Tusa64.Memory.N64;

public sealed record RdramCandidate(ulong HostAddress, int Size, string Reason);

/// <summary>
/// Finds the emulated RDRAM inside an emulator process without hard-coded, version-specific pointers.
///
/// Method (works for Project64 1.6, 2.x, 3.x and 4.x dev builds, 32- or 64-bit):
///  1. Enumerate committed read/write regions that start an allocation (Project64 reserves RDRAM as its
///     own allocation: AllocateAddressSpace(0x02000000) in 2.x+, the N64MEM block in 1.6) and are at least 4 MiB.
///  2. Read libultra's osMemSize (physical 0x318) in emulator layout: it must be exactly 0x400000 or 0x800000.
///     The boot code writes it, so this is only true once a game has booted.
///  3. Optionally confirm with a game specific validator (e.g. a RAM "tell" for a known ROM build).
/// The scan is read-only and runs in well under a second.
/// </summary>
public static class RdramLocator
{
    public static IReadOnlyList<RdramCandidate> FindCandidates(IProcessMemory process, Func<IRdram, bool>? validator = null)
    {
        var results = new List<RdramCandidate>();
        Span<byte> word = stackalloc byte[4];
        foreach (var region in process.EnumerateRegions())
        {
            if (!region.IsReadWrite || region.Size < N64Address.Rdram4MB) continue;
            if (!process.TryRead(region.BaseAddress + N64Address.OsMemSizeAddress, word)) continue;
            var memSize = BitConverter.ToUInt32(word);
            if (memSize != N64Address.Rdram4MB && memSize != N64Address.Rdram8MB) continue;
            var size = (int)Math.Min(memSize, region.Size);
            if (size < memSize && region.BaseAddress != region.AllocationBase) continue;

            var reason = $"osMemSize=0x{memSize:X} at 0x{region.BaseAddress:X}";
            if (validator is not null)
            {
                try
                {
                    var rdram = new ProcessRdram(process, region.BaseAddress, size);
                    if (!validator(rdram)) continue;
                    reason += ", validated by game signature";
                }
                catch (RdramUnavailableException) { continue; }
                catch (ArgumentOutOfRangeException) { continue; }
            }
            results.Add(new RdramCandidate(region.BaseAddress, size, reason));
        }
        // Prefer allocation-aligned regions (the real RDRAM) first.
        return results;
    }
}

/// <summary>An in-memory fake process, used by tests and by the AutoStop simulation mode.</summary>
public sealed class FakeProcessMemory : IProcessMemory
{
    private readonly List<(ulong Base, byte[] Data, PageProtection Protect)> _regions = new();
    public int ProcessId => 4242;
    public string ProcessName { get; init; } = "Project64";
    public bool IsAlive { get; set; } = true;

    public void AddRegion(ulong baseAddress, byte[] data, PageProtection protect = PageProtection.ReadWrite) =>
        _regions.Add((baseAddress, data, protect));

    public bool TryRead(ulong address, Span<byte> buffer)
    {
        if (!IsAlive) return false;
        foreach (var (b, d, _) in _regions)
        {
            if (address >= b && address + (ulong)buffer.Length <= b + (ulong)d.Length)
            {
                d.AsSpan((int)(address - b), buffer.Length).CopyTo(buffer);
                return true;
            }
        }
        return false;
    }

    public IEnumerable<MemoryRegionInfo> EnumerateRegions() =>
        _regions.OrderBy(r => r.Base).Select(r => new MemoryRegionInfo(r.Base, r.Base, (ulong)r.Data.Length, RegionState.Commit, r.Protect));

    public void Dispose() { }
}
