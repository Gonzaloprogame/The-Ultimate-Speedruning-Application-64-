namespace Tusa64.Memory.Process;

[Flags]
public enum PageProtection : uint
{
    NoAccess = 0x01, ReadOnly = 0x02, ReadWrite = 0x04, WriteCopy = 0x08,
    Execute = 0x10, ExecuteRead = 0x20, ExecuteReadWrite = 0x40, ExecuteWriteCopy = 0x80,
    Guard = 0x100, NoCache = 0x200, WriteCombine = 0x400,
}

public enum RegionState : uint { Commit = 0x1000, Reserve = 0x2000, Free = 0x10000 }

public readonly record struct MemoryRegionInfo(ulong BaseAddress, ulong AllocationBase, ulong Size, RegionState State, PageProtection Protection)
{
    public bool IsReadWrite =>
        State == RegionState.Commit &&
        (Protection & PageProtection.Guard) == 0 &&
        (Protection & (PageProtection.ReadWrite | PageProtection.ExecuteReadWrite | PageProtection.WriteCopy | PageProtection.ExecuteWriteCopy)) != 0;

    /// <summary>Committed and readable by ReadProcessMemory (read-only pages included, guard pages excluded).</summary>
    public bool IsReadable =>
        State == RegionState.Commit &&
        (Protection & PageProtection.Guard) == 0 &&
        (Protection & (PageProtection.ReadOnly | PageProtection.ReadWrite | PageProtection.WriteCopy |
                       PageProtection.ExecuteRead | PageProtection.ExecuteReadWrite | PageProtection.ExecuteWriteCopy)) != 0;
}

/// <summary>Read-only access to another process' memory.</summary>
public interface IProcessMemory : IDisposable
{
    int ProcessId { get; }
    string ProcessName { get; }
    bool IsAlive { get; }
    bool TryRead(ulong address, Span<byte> buffer);
    IEnumerable<MemoryRegionInfo> EnumerateRegions();
}
