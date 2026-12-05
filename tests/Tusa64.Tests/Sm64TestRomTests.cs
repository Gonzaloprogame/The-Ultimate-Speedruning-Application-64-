using System.Buffers.Binary;
using Tusa64.Games.SuperMario64;
using Tusa64.Memory.N64;
using Tusa64.Sdk;

namespace Tusa64.Tests;

public class Sm64TestRomTests
{
    public static IEnumerable<object[]> Versions => Sm64Addresses.All.Select(a => new object[] { a.VersionId });
    private static Sm64Addresses Version(string id) => Sm64Addresses.All.Single(a => a.VersionId == id);

    [Theory]
    [MemberData(nameof(Versions))]
    public void HeaderBootSumAndCrcsAreWhatProject64Expects(string id)
    {
        var rom = Sm64TestRom.Build(Version(id));
        Assert.Equal(Sm64TestRom.RomSize, rom.Length);
        Assert.Equal(0x80371240u, BinaryPrimitives.ReadUInt32BigEndian(rom));
        Assert.Equal(Sm64TestRom.EntryPoint, BinaryPrimitives.ReadUInt32BigEndian(rom.AsSpan(8)));
        Assert.Equal(Sm64TestRom.Cic6102BootSum, Sm64TestRom.BootSum(rom));
        Assert.Equal(ReferenceCrc(rom), (BinaryPrimitives.ReadUInt32BigEndian(rom.AsSpan(0x10)), BinaryPrimitives.ReadUInt32BigEndian(rom.AsSpan(0x14))));
        Assert.Matches("^[0-9A-F]{8}-[0-9A-F]{8}-C:(45|4A|50)$", Sm64TestRom.RdbKey(rom));
        // Never mistaken for the real game: different CRCs from every SM64 version.
        Assert.DoesNotContain(Sm64Addresses.All, a => a.RomCrc1 == BinaryPrimitives.ReadUInt32BigEndian(rom.AsSpan(0x10)));
    }

    /// <summary>The usual N64 CRC (6101/6102) written independently, with a rotate instead of shifts.</summary>
    private static (uint, uint) ReferenceCrc(byte[] rom)
    {
        uint seed = 0xF8CA4DDC, t1 = seed, t2 = seed, t3 = seed, t4 = seed, t5 = seed, t6 = seed;
        for (int i = 0x1000; i < 0x101000; i += 4)
        {
            uint d = BinaryPrimitives.ReadUInt32BigEndian(rom.AsSpan(i));
            uint sum = unchecked(t6 + d);
            if (sum < t6) t4++;
            t6 = sum;
            t3 ^= d;
            uint r = System.Numerics.BitOperations.RotateLeft(d, (int)(d & 0x1F));
            t5 = unchecked(t5 + r);
            t2 = t2 > d ? t2 ^ r : t2 ^ t6 ^ d;
            t1 = unchecked(t1 + (t5 ^ d));
        }
        return (t6 ^ t4 ^ t3, t5 ^ t2 ^ t1);
    }

    [Theory]
    [MemberData(nameof(Versions))]
    public void RunningTheRomDrivesTheGrandStarDetector(string id)
    {
        var a = Version(id);
        var cpu = new MiniN64(Sm64TestRom.Build(a), rdramSize: 0x800000);
        cpu.Run(400);

        Assert.Equal(0x800000u, cpu.Rdram.ReadU32(0x80000318));   // written on the first cartridge DMA
        Assert.Equal(a.TellValue, cpu.Rdram.ReadU32(a.TellAddress));
        var heartbeat = cpu.Rdram.ReadU32(Sm64TestRom.CommandBlock + Sm64TestRom.HeartbeatOffset);
        Assert.True(heartbeat > 0);

        var detector = new GrandStarDetector(a, 16);
        void Command(short level, short stars, uint action, uint seq)
        {
            cpu.Rdram.WriteU32(Sm64TestRom.CommandBlock + Sm64TestRom.LevelOffset, (ushort)level);
            cpu.Rdram.WriteU32(Sm64TestRom.CommandBlock + Sm64TestRom.StarsOffset, (ushort)stars);
            cpu.Rdram.WriteU32(Sm64TestRom.CommandBlock + Sm64TestRom.ActionOffset, action);
            cpu.Rdram.WriteU32(Sm64TestRom.CommandBlock + Sm64TestRom.SequenceOffset, seq);
            cpu.Run(200);
            Assert.Equal(seq, cpu.Rdram.ReadU32(Sm64TestRom.CommandBlock + Sm64TestRom.AckOffset));
        }

        Command(6, 15, 0x0C400201, 1);
        Assert.Equal(DetectorState.Waiting, detector.Poll(cpu.Rdram).State);
        Assert.Equal((short)6, ((IRdram)cpu.Rdram).ReadS16(a.CurrLevelNum));
        Assert.Equal((short)15, ((IRdram)cpu.Rdram).ReadS16(a.NumStars));
        Assert.Equal(0x0C400201u, cpu.Rdram.ReadU32(a.MarioAction));

        Command(34, 15, 0x0C400201, 2);
        Assert.Equal(DetectorState.Armed, detector.Poll(cpu.Rdram).State);
        Command(34, 15, Sm64Addresses.ActJumboStarCutscene, 3);
        Assert.Equal(DetectorState.Waiting, detector.Poll(cpu.Rdram).State);   // 15 < 16 stars
        Command(34, 16, 0x0C400201, 4);
        Assert.Equal(DetectorState.Armed, detector.Poll(cpu.Rdram).State);
        Command(34, 16, Sm64Addresses.ActJumboStarCutscene, 5);
        Assert.Equal(DetectorState.Finished, detector.Poll(cpu.Rdram).State);
        Assert.True(cpu.Rdram.ReadU32(Sm64TestRom.CommandBlock + Sm64TestRom.HeartbeatOffset) > heartbeat);
    }

    [Theory]
    [MemberData(nameof(Versions))]
    public void ScriptedRomPlaysTheGrandStarCycleOnItsOwn(string id)
    {
        var a = Version(id);
        // 1 "second" = 500 Count ticks; the mini CPU adds one tick per instruction.
        var cpu = new MiniN64(Sm64TestRom.Build(a, Sm64TestRomMode.Scripted, countPerSecond: 500), rdramSize: 0x400000);
        var detector = new GrandStarDetector(a, Sm64TestRom.ScriptMinStars);
        var states = new List<DetectorState>();
        uint lastStep = 0, cycleOfFirstFinish = uint.MaxValue;
        for (int i = 0; i < 4000; i++)
        {
            cpu.Run(10);
            var step = cpu.Rdram.ReadU32(Sm64TestRom.CommandBlock + Sm64TestRom.ScriptStepOffset);
            if (step == 0) continue;
            Assert.True(step == lastStep || step == lastStep + 1 || (lastStep == 5 && step == 1), $"step {lastStep} -> {step}");
            lastStep = step;
            var state = detector.Poll(cpu.Rdram).State;
            if (state == DetectorState.Finished)
            {
                // Only the 16 Star grab finishes, never the 15 Star one (step 3). Step 1 can show step 5's values for a
                // few instructions: the number is published before the values.
                Assert.True(step is 5 or 1, $"Finished during step {step}");
                cycleOfFirstFinish = Math.Min(cycleOfFirstFinish, cpu.Rdram.ReadU32(Sm64TestRom.CommandBlock + Sm64TestRom.ScriptCycleOffset));
            }
            if (states.Count == 0 || states[^1] != state) states.Add(state);
        }
        Assert.Equal(0x400000u, cpu.Rdram.ReadU32(0x80000318));
        Assert.True(cpu.Rdram.ReadU32(Sm64TestRom.CommandBlock + Sm64TestRom.ScriptCycleOffset) >= 2);
        Assert.Equal(0u, cycleOfFirstFinish);
        Assert.Equal(new[]
        {
            DetectorState.Waiting, DetectorState.Armed, DetectorState.Waiting, DetectorState.Armed, DetectorState.Finished,
        }, states.Take(5));
        Assert.Equal(Sm64Addresses.LevelBowser3, ((IRdram)cpu.Rdram).ReadS16(a.CurrLevelNum));
    }

    /// <summary>
    /// Just enough of an N64 to run the test ROM the way Project64 1.x boots it without a PIF ROM: ROM 0x40–0xFFF in
    /// SP DMEM, PC = 0xA4000040, PI DMA from the cartridge, osMemSize written on the first DMA (Dma.c, FirstDMA).
    /// RDRAM uses the emulator's host layout (BufferRdram), like Project64.
    /// </summary>
    internal sealed class MiniN64
    {
        private readonly byte[] _rom;
        private readonly byte[] _dmem = new byte[0x1000];
        private readonly long[] _gpr = new long[32];
        private uint _pc = 0xA4000040, _piDram, _piCart, _count;
        private bool _dmaUsed;
        public BufferRdram Rdram { get; }

        public MiniN64(byte[] rom, int rdramSize)
        {
            _rom = rom;
            Rdram = new BufferRdram(rdramSize);
            Array.Copy(rom, 0x40, _dmem, 0x40, 0xFC0);
        }

        public void Run(int instructions)
        {
            for (int n = 0; n < instructions; n++) Step();
        }

        private void Step()
        {
            uint op = Fetch(_pc);
            uint next = _pc + 4;
            uint? target = Execute(op, _pc);
            if (target is { } t)
            {
                Execute(Fetch(next), next); // delay slot
                _pc = t;
            }
            else _pc = next;
            _gpr[0] = 0;
            _count += 1;
        }

        private uint Fetch(uint pc) => Load32(pc);

        private uint? Execute(uint op, uint pc)
        {
            int opcode = (int)(op >> 26), rs = (int)(op >> 21) & 31, rt = (int)(op >> 16) & 31;
            short imm = (short)op;
            uint ea = (uint)(_gpr[rs] + imm);
            switch (opcode)
            {
                case 0x00:
                {
                    if (op == 0) return null;
                    int rd = (int)(op >> 11) & 31;
                    switch (op & 0x3F)
                    {
                        case 0x08: return (uint)_gpr[rs];
                        case 0x23: _gpr[rd] = (int)((uint)_gpr[rs] - (uint)_gpr[rt]); return null;   // subu
                        case 0x2B: _gpr[rd] = (ulong)_gpr[rs] < (ulong)_gpr[rt] ? 1 : 0; return null; // sltu
                    }
                    break;
                }
                case 0x05: return _gpr[rs] != _gpr[rt] ? pc + 4 + (uint)(imm << 2) : null;
                case 0x10 when rs == 0 && ((op >> 11) & 31) == 9: _gpr[rt] = (int)_count; return null; // mfc0 Count
                case 0x04: return _gpr[rs] == _gpr[rt] ? pc + 4 + (uint)(imm << 2) : null;
                case 0x09: _gpr[rt] = (int)((int)_gpr[rs] + imm); return null;
                case 0x0D: _gpr[rt] = _gpr[rs] | (ushort)op; return null;
                case 0x0F: _gpr[rt] = (int)((uint)(ushort)op << 16); return null;
                case 0x23: _gpr[rt] = (int)Load32(ea); return null;
                case 0x29: Store16(ea, (ushort)_gpr[rt]); return null;
                case 0x2B: Store32(ea, (uint)_gpr[rt]); return null;
            }
            throw new InvalidOperationException($"Unexpected instruction 0x{op:X8} at 0x{pc:X8}");
        }

        private uint Load32(uint address)
        {
            uint p = address & 0x1FFFFFFF;
            if (p is >= 0x04000000 and < 0x04001000) return BinaryPrimitives.ReadUInt32BigEndian(_dmem.AsSpan((int)(p - 0x04000000)));
            return Rdram.ReadU32(address);
        }

        private void Store16(uint address, ushort value) => Rdram.WriteU16(address, value);

        private void Store32(uint address, uint value)
        {
            uint p = address & 0x1FFFFFFF;
            switch (p)
            {
                case 0x04600000: _piDram = value; return;
                case 0x04600004: _piCart = value; return;
                case 0x0460000C:
                    for (uint i = 0; i <= value; i++)
                        Rdram.WriteU8(_piDram + i, _rom[_piCart - 0x10000000 + i]);
                    if (!_dmaUsed) { _dmaUsed = true; Rdram.WriteU32(0x80000318, (uint)Rdram.Size); }
                    return;
            }
            if (p >= 0x04000000) throw new InvalidOperationException($"Unexpected store to 0x{address:X8}");
            Rdram.WriteU32(address, value);
        }
    }
}
