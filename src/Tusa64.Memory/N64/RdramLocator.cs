using Tusa64.Memory.Process;
using Tusa64.Sdk;

namespace Tusa64.Memory.N64;

public sealed record RdramCandidate(ulong HostAddress, int Size, string Reason);

/// <summary>
/// Finds the emulated RDRAM inside an emulator process without hard-coded, version-specific pointers.
///
/// Method (works for Project64 1.6, 2.x, 3.x and 4.x dev builds, 32- or 64-bit):
///  1. Enumerate committed, readable memory and join adjacent regions of the same allocation into runs. Project64
///     reserves RDRAM as its own allocation (AllocateAddressSpace(0x02000000) in 2.x+; in 1.6 the N64MEM block,
///     VirtualAlloc(NULL, 0x20000000, MEM_RESERVE) with RDRAM committed at its start) and Windows reports it as one
///     region — unless pages inside it have a different protection: with the "Protected Memory" self-modifying-code
///     method Project64 1.x marks every RDRAM page that holds compiled code PAGE_READONLY
///     (VirtualProtect(N64MEM + Addr, 4, PAGE_READONLY) in "Recompiler CPU.c"), which splits RDRAM into several
///     regions, the first one often read-only. ReadProcessMemory reads read-only pages too, so a run counts as long as
///     it is contiguous, readable, at least 4 MiB and writable somewhere (real RDRAM is never read-only as a whole).
///  2. Read libultra's osMemSize (physical 0x318) in emulator layout: it must be exactly 0x400000 or 0x800000.
///     The boot code writes it (Project64 1.x: FirstDMA() in Dma.c, on the game's first cartridge DMA), so this is
///     only true once a game has booted.
///  3. Optionally confirm with a game specific validator (e.g. a RAM "tell" for a known ROM build).
/// The scan is read-only and runs in well under a second.
/// </summary>
public static class RdramLocator
{
    public static IReadOnlyList<RdramCandidate> FindCandidates(IProcessMemory process, Func<IRdram, bool>? validator = null)
    {
        var regions = process.EnumerateRegions().ToList();
        int n = regions.Count;
        // span[i]: readable bytes from regions[i] onwards, contiguous and inside the same allocation; writable[i]: any of them writable.
        var span = new ulong[n];
        var writable = new bool[n];
        for (int i = n - 1; i >= 0; i--)
        {
            var r = regions[i];
            if (!r.IsReadable) continue;
            span[i] = r.Size;
            writable[i] = r.IsReadWrite;
            if (i + 1 < n && span[i + 1] > 0 &&
                regions[i + 1].BaseAddress == r.BaseAddress + r.Size &&
                regions[i + 1].AllocationBase == r.AllocationBase)
            {
                span[i] += span[i + 1];
                writable[i] |= writable[i + 1];
            }
        }

        var results = new List<RdramCandidate>();
        Span<byte> word = stackalloc byte[4];
        for (int i = 0; i < n; i++)
        {
            var region = regions[i];
            if (span[i] < N64Address.Rdram4MB || !writable[i]) continue;
            if (!process.TryRead(region.BaseAddress + N64Address.OsMemSizeAddress, word)) continue;
            var memSize = BitConverter.ToUInt32(word);
            if (memSize != N64Address.Rdram4MB && memSize != N64Address.Rdram8MB) continue;
            var size = (int)Math.Min(memSize, span[i]);
            if (size < memSize && region.BaseAddress != region.AllocationBase) continue;

            var reason = $"osMemSize=0x{memSize:X} at 0x{region.BaseAddress:X}";
            if (span[i] > region.Size) reason += $", {CountRegions(regions, i, size)} regions";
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
        return results
            .OrderByDescending(c => regions.Any(r => r.BaseAddress == c.HostAddress && r.AllocationBase == c.HostAddress))
            .ToList();
    }

    private static int CountRegions(List<MemoryRegionInfo> regions, int first, int size)
    {
        ulong end = regions[first].BaseAddress + (ulong)size;
        int count = 0;
        for (int i = first; i < regions.Count && regions[i].BaseAddress < end; i++) count++;
        return count;
    }
}

/// <summary>An in-memory fake process, used by tests and by the AutoStop simulation mode.</summary>
public sealed class FakeProcessMemory : IProcessMemory
{
    private readonly List<(ulong Base, byte[] Data, PageProtection Protect, ulong AllocationBase)> _regions = new();
    public int ProcessId => 4242;
    public string ProcessName { get; init; } = "Project64";
    public bool IsAlive { get; set; } = true;

    public void AddRegion(ulong baseAddress, byte[] data, PageProtection protect = PageProtection.ReadWrite, ulong? allocationBase = null) =>
        _regions.Add((baseAddress, data, protect, allocationBase ?? baseAddress));

    /// <summary>Adds one allocation split into regions by protection, like VirtualQueryEx reports it.</summary>
    public void AddAllocation(ulong baseAddress, byte[] data, params (int Offset, int Length, PageProtection Protect)[] parts)
    {
        foreach (var (offset, length, protect) in parts)
            AddRegion(baseAddress + (ulong)offset, data.AsSpan(offset, length).ToArray(), protect, baseAddress);
    }

    public bool TryRead(ulong address, Span<byte> buffer)
    {
        if (!IsAlive) return false;
        // Like ReadProcessMemory: the range may span several adjacent regions, all of them readable.
        int done = 0;
        while (done < buffer.Length)
        {
            ulong at = address + (ulong)done;
            var hit = _regions.FirstOrDefault(r => at >= r.Base && at < r.Base + (ulong)r.Data.Length);
            if (hit.Data is null || (hit.Protect & (PageProtection.NoAccess | PageProtection.Guard)) != 0) return false;
            int offset = (int)(at - hit.Base);
            int count = Math.Min(buffer.Length - done, hit.Data.Length - offset);
            hit.Data.AsSpan(offset, count).CopyTo(buffer[done..]);
            done += count;
        }
        return true;
    }

    public IEnumerable<MemoryRegionInfo> EnumerateRegions() =>
        _regions.OrderBy(r => r.Base).Select(r => new MemoryRegionInfo(r.Base, r.AllocationBase, (ulong)r.Data.Length, RegionState.Commit, r.Protect));

    public void Dispose() { }
}
