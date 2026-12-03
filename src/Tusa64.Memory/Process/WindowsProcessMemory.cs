using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Tusa64.Memory.Process;

/// <summary>
/// Windows implementation using OpenProcess / ReadProcessMemory / VirtualQueryEx.
/// Only PROCESS_VM_READ | PROCESS_QUERY_INFORMATION is requested: TUSA64 never writes into the emulator.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsProcessMemory : IProcessMemory
{
    private const uint PROCESS_VM_READ = 0x0010;
    private const uint PROCESS_QUERY_INFORMATION = 0x0400;
    private const uint STILL_ACTIVE = 259;

    private nint _handle;

    public WindowsProcessMemory(System.Diagnostics.Process process)
    {
        ProcessId = process.Id;
        ProcessName = process.ProcessName;
        _handle = OpenProcess(PROCESS_VM_READ | PROCESS_QUERY_INFORMATION, false, process.Id);
        if (_handle == 0) throw new Win32Exception(Marshal.GetLastWin32Error(), $"OpenProcess failed for {process.ProcessName} ({process.Id})");
    }

    public int ProcessId { get; }
    public string ProcessName { get; }

    public bool IsAlive => _handle != 0 && GetExitCodeProcess(_handle, out var code) && code == STILL_ACTIVE;

    public unsafe bool TryRead(ulong address, Span<byte> buffer)
    {
        if (_handle == 0) return false;
        fixed (byte* p = buffer)
        {
            return ReadProcessMemory(_handle, (nint)address, (nint)p, (nuint)buffer.Length, out var read) && read == (nuint)buffer.Length;
        }
    }

    public IEnumerable<MemoryRegionInfo> EnumerateRegions()
    {
        ulong address = 0;
        // 32-bit Project64 builds live below 4 GiB; 64-bit builds use the full user range (128 TiB).
        const ulong maxAddress = 0x7FFF_FFFF_FFFF;
        var size = (nuint)Marshal.SizeOf<MEMORY_BASIC_INFORMATION>();
        while (address < maxAddress)
        {
            if (VirtualQueryEx(_handle, (nint)address, out var mbi, size) == 0) yield break;
            var region = new MemoryRegionInfo((ulong)mbi.BaseAddress, (ulong)mbi.AllocationBase, (ulong)mbi.RegionSize,
                (RegionState)mbi.State, (PageProtection)mbi.Protect);
            yield return region;
            var next = (ulong)mbi.BaseAddress + (ulong)mbi.RegionSize;
            if (next <= address) yield break;
            address = next;
        }
    }

    public void Dispose()
    {
        if (_handle != 0) { CloseHandle(_handle); _handle = 0; }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MEMORY_BASIC_INFORMATION
    {
        public nint BaseAddress;
        public nint AllocationBase;
        public uint AllocationProtect;
        public ushort PartitionId;
        public nint RegionSize;
        public uint State;
        public uint Protect;
        public uint Type;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern nint OpenProcess(uint access, bool inherit, int pid);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool ReadProcessMemory(nint process, nint baseAddress, nint buffer, nuint size, out nuint read);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern nuint VirtualQueryEx(nint process, nint address, out MEMORY_BASIC_INFORMATION info, nuint length);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetExitCodeProcess(nint process, out uint exitCode);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(nint handle);
}
