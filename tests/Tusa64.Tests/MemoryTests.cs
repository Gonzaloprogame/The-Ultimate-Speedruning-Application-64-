using Tusa64.Memory.N64;
using Tusa64.Memory.Process;

namespace Tusa64.Tests;

public class RdramTests
{
    [Fact]
    public void HostLayoutMatchesProject64ByteOrder()
    {
        // Project64 stores RDRAM as little-endian 32-bit words: N64 bytes 12 34 56 78 at 0x100 => host 78 56 34 12.
        var raw = new byte[0x400000];
        raw[0x100] = 0x78; raw[0x101] = 0x56; raw[0x102] = 0x34; raw[0x103] = 0x12;
        var r = new BufferRdram(raw);
        Assert.Equal(0x12345678u, r.ReadU32(0x80000100));
        Assert.Equal(0x1234, r.ReadU16(0x80000100));
        Assert.Equal(0x5678, r.ReadU16(0x80000102));
        Assert.Equal(0x12, r.ReadU8(0x80000100));
        Assert.Equal(0x78, r.ReadU8(0x80000103));
        Assert.Equal(0x3456, r.ReadU16(0xA0000101)); // unaligned, KSEG1
    }

    [Fact]
    public void WritesAndReadsAreSymmetric()
    {
        var r = new BufferRdram();
        r.WriteU32(0x8033B17C, 0x00001909);
        r.WriteS16(0x8033B21A, 120);
        r.WriteS16(0x8032DDF8, -2);
        Assert.Equal(0x1909u, r.ReadU32(0x8033B17C));
        Assert.Equal(120, ((Tusa64.Sdk.IRdram)r).ReadS16(0x8033B21A));
        Assert.Equal(-2, ((Tusa64.Sdk.IRdram)r).ReadS16(0x8032DDF8));
    }

    [Fact]
    public void OutOfRangeThrows()
    {
        var r = new BufferRdram(0x400000);
        Assert.Throws<ArgumentOutOfRangeException>(() => r.ReadU32(0x80400000));
    }
}

public class RdramLocatorTests
{
    private static byte[] FakeRdram(uint memSize, uint tellValue)
    {
        var r = new BufferRdram((int)memSize);
        r.WriteU32(0x80000318, memSize);
        r.WriteU32(0x802F0000, tellValue);
        return r.RawData;
    }

    [Fact]
    public void FindsRdramByOsMemSizeAndValidator()
    {
        var p = new FakeProcessMemory();
        p.AddRegion(0x1000_0000, new byte[0x10000]);                         // too small
        p.AddRegion(0x2000_0000, new byte[0x800000]);                        // big but osMemSize = 0 (no game)
        p.AddRegion(0x3000_0000, FakeRdram(0x800000, 0xDEADBEEF));            // another game
        p.AddRegion(0x4000_0000, FakeRdram(0x800000, 0xC58400A4));            // SM64 US
        p.AddRegion(0x5000_0000, FakeRdram(0x800000, 0xC58400A4), PageProtection.ReadOnly); // not RW

        var all = RdramLocator.FindCandidates(p);
        Assert.Equal(new ulong[] { 0x3000_0000, 0x4000_0000 }, all.Select(c => c.HostAddress));

        var sm64 = RdramLocator.FindCandidates(p, r => r.ReadU32(0x802F0000) == 0xC58400A4);
        Assert.Single(sm64);
        Assert.Equal(0x4000_0000ul, sm64[0].HostAddress);
        Assert.Equal(0x800000, sm64[0].Size);
    }

    [Fact]
    public void ProcessRdramThrowsWhenProcessDies()
    {
        var p = new FakeProcessMemory();
        p.AddRegion(0x4000_0000, FakeRdram(0x400000, 1));
        var r = new ProcessRdram(p, 0x4000_0000, 0x400000);
        Assert.Equal(0x400000u, r.ReadU32(0x80000318));
        p.IsAlive = false;
        Assert.False(r.IsValid);
        Assert.Throws<Tusa64.Sdk.RdramUnavailableException>(() => r.ReadU32(0x80000318));
    }
}
