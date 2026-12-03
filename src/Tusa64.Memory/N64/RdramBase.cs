using Tusa64.Sdk;

namespace Tusa64.Memory.N64;

/// <summary>Implements N64 typed reads on top of raw host-layout reads.</summary>
public abstract class RdramBase : IRdram
{
    public abstract int Size { get; }
    public abstract bool IsValid { get; }

    /// <summary>Read <paramref name="buffer"/>.Length bytes at the given host-layout offset.</summary>
    protected abstract void ReadRaw(int hostOffset, Span<byte> buffer);

    private uint Check(uint address, int width)
    {
        var p = N64Address.ToPhysical(address);
        if (p + (uint)width > (uint)Size)
            throw new ArgumentOutOfRangeException(nameof(address), $"Address 0x{address:X8} outside RDRAM (size 0x{Size:X})");
        return p;
    }

    public byte ReadU8(uint address)
    {
        var p = Check(address, 1);
        Span<byte> b = stackalloc byte[1];
        ReadRaw(N64Address.ByteOffset(p), b);
        return b[0];
    }

    public ushort ReadU16(uint address)
    {
        var p = Check(address, 2);
        if ((p & 1) != 0) return (ushort)((ReadU8(address) << 8) | ReadU8(address + 1));
        Span<byte> b = stackalloc byte[2];
        ReadRaw(N64Address.HalfOffset(p), b);
        return (ushort)(b[0] | (b[1] << 8));
    }

    public uint ReadU32(uint address)
    {
        var p = Check(address, 4);
        if ((p & 3) != 0) return ((uint)ReadU16(address) << 16) | ReadU16(address + 2);
        Span<byte> b = stackalloc byte[4];
        ReadRaw((int)p, b);
        return (uint)(b[0] | (b[1] << 8) | (b[2] << 16) | (b[3] << 24));
    }
}

/// <summary>RDRAM backed by a managed buffer in emulator (host) layout. Used for tests, simulation and replays.</summary>
public sealed class BufferRdram : RdramBase
{
    private readonly byte[] _data;
    public BufferRdram(int size = N64Address.Rdram8MB) { _data = new byte[size]; }
    public BufferRdram(byte[] hostLayoutData) { _data = hostLayoutData; }

    public override int Size => _data.Length;
    public override bool IsValid => true;
    public byte[] RawData => _data;

    protected override void ReadRaw(int hostOffset, Span<byte> buffer) => _data.AsSpan(hostOffset, buffer.Length).CopyTo(buffer);

    public void WriteU8(uint address, byte value) => _data[N64Address.ByteOffset(N64Address.ToPhysical(address))] = value;

    public void WriteU16(uint address, ushort value)
    {
        WriteU8(address, (byte)(value >> 8));
        WriteU8(address + 1, (byte)value);
    }

    public void WriteU32(uint address, uint value)
    {
        WriteU16(address, (ushort)(value >> 16));
        WriteU16(address + 2, (ushort)value);
    }

    public void WriteS16(uint address, short value) => WriteU16(address, unchecked((ushort)value));
}

/// <summary>RDRAM living inside another process (the emulator).</summary>
public sealed class ProcessRdram : RdramBase
{
    private readonly Process.IProcessMemory _process;
    private readonly ulong _base;
    private readonly int _size;

    public ProcessRdram(Process.IProcessMemory process, ulong hostBaseAddress, int size)
    {
        _process = process;
        _base = hostBaseAddress;
        _size = size;
    }

    public ulong HostBaseAddress => _base;
    public override int Size => _size;
    public override bool IsValid => _process.IsAlive;

    protected override void ReadRaw(int hostOffset, Span<byte> buffer)
    {
        if (!_process.TryRead(_base + (ulong)hostOffset, buffer))
            throw new RdramUnavailableException($"Could not read emulator memory at 0x{_base + (ulong)hostOffset:X} (process {_process.ProcessName} {_process.ProcessId})");
    }
}
