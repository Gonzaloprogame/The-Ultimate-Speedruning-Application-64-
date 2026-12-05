using System.Buffers.Binary;
using System.Text;

namespace Tusa64.Games.SuperMario64;

/// <summary>
/// A tiny N64 ROM written from scratch by TUSA64 to test AutoStop inside a real emulator without a Super Mario 64 ROM.
/// It contains no Nintendo code and is not a game: it only puts SM64's RAM in the state AutoStop reads.
///
/// <para>Boot: Project64 1.x boots without a PIF ROM by copying ROM 0x40–0xFFF to SP DMEM and jumping to 0xA4000040
/// (InitalizeR4300iRegisters). It recognises the boot code by the 64-bit sum of its words (GetCicChipID), so the
/// unused part of the boot area is padded until the sum is the CIC-NUS-6102 one; the header CRCs are computed with
/// the standard 6102 seed, as Project64's RecalculateCRCs does. The boot code here only does what a game's boot does
/// that matters for AutoStop: a cartridge DMA (Project64 writes osMemSize on the first one: FirstDMA in Dma.c) of the
/// program to the entry point, then a jump to it.</para>
///
/// <para>Program (in RDRAM, like a game's code): writes the version tell, then loops forever copying a command block
/// at <see cref="CommandBlock"/> — written by the test harness — to the version's gCurrLevelNum (sh), numStars (sh)
/// and Mario's action (sw), and acknowledges each command. The values AutoStop reads are therefore stored by
/// emulated MIPS stores, in the emulator's own memory layout.</para>
/// </summary>
public static class Sm64TestRom
{
    public const int RomSize = 0x20_0000;
    public const uint EntryPoint = 0x8000_0400;
    public const uint CommandBlock = 0x8000_1000;
    public const int LevelOffset = 0x00, StarsOffset = 0x04, ActionOffset = 0x08, SequenceOffset = 0x0C, AckOffset = 0x10, HeartbeatOffset = 0x14;

    /// <summary>Sum of the 32-bit words of ROM 0x40–0xFFF that Project64 reads as CIC-NUS-6102 (Pif.c, GetCicChipID).</summary>
    public const ulong Cic6102BootSum = 0x0000_00D0_57C8_5244;
    public const uint Cic6102Seed = 0xF8CA_4DDC;

    /// <summary>Country code in the ROM header: 'E' (USA), 'J' (Japan) or 'P' (Europe).</summary>
    public static byte CountryCode(Sm64Addresses version) => version.VersionId switch
    {
        "EU" => (byte)'P',
        "JP" or "SH" => (byte)'J',
        _ => (byte)'E',
    };

    /// <summary>
    /// The scripted cycle: castle → Bowser in the Sky → Grand Star with too few stars (no stop) → Grand Star with
    /// enough stars (stop), then again. Durations in seconds of N64 time (CP0 Count).
    /// </summary>
    public static IReadOnlyList<ScriptStep> Script { get; } = new ScriptStep[]
    {
        new(6, 15, IdleAction, 1.5),                                 // castle grounds, idle
        new(Sm64Addresses.LevelBowser3, 15, IdleAction, 1.5),        // Bowser in the Sky
        new(Sm64Addresses.LevelBowser3, 15, Sm64Addresses.ActJumboStarCutscene, 2.5), // Grand Star, 15 stars: no stop in 16 Star
        new(Sm64Addresses.LevelBowser3, 16, IdleAction, 1.5),
        new(Sm64Addresses.LevelBowser3, 16, Sm64Addresses.ActJumboStarCutscene, 3.0), // Grand Star, 16 stars: stop
    };

    /// <summary>The stars the scripted run reaches; check it as a 16 Star run.</summary>
    public const short ScriptMinStars = 16;

    /// <summary>ACT_IDLE (include/sm64.h): any action other than the Grand Star cutscene works.</summary>
    public const uint IdleAction = 0x0C40_0201;

    /// <summary>CP0 Count rate: half the 93.75 MHz CPU clock.</summary>
    public const uint CountPerSecond = 46_875_000;

    /// <summary>Command block words in scripted mode: current step (1–5) and completed cycles.</summary>
    public const int ScriptStepOffset = 0x18, ScriptCycleOffset = 0x1C;

    public static byte[] Build(Sm64Addresses version) => Build(version, Sm64TestRomMode.Commanded);

    public static byte[] Build(Sm64Addresses version, Sm64TestRomMode mode, uint countPerSecond = CountPerSecond)
    {
        var rom = new byte[RomSize];
        var w = new Writer(rom);

        // Header.
        w.At(0x00).Word(0x8037_1240).Word(0x0000_000F).Word(EntryPoint).Word(0x0000_1444);
        var name = Encoding.ASCII.GetBytes($"TUSA64 {(mode == Sm64TestRomMode.Scripted ? "SELFTEST" : "TEST")} {version.VersionId}".PadRight(20));
        name.CopyTo(rom, 0x20);
        rom[0x3B] = (byte)'N';
        rom[0x3C] = (byte)'T';
        rom[0x3D] = (byte)'T';
        rom[0x3E] = CountryCode(version);

        // Boot code (runs from SP DMEM at 0xA4000040).
        const int programLength = 0x400;
        w.At(0x40)
            .Op(Lui(T0, 0xA460))
            .Op(Ori(T1, Zero, 0x0400)).Op(Sw(T1, T0, 0x0))            // PI_DRAM_ADDR = 0x400
            .Op(Lui(T1, 0x1000)).Op(Ori(T1, T1, 0x1000)).Op(Sw(T1, T0, 0x4)) // PI_CART_ADDR = 0x10001000
            .Op(Ori(T1, Zero, programLength - 1)).Op(Sw(T1, T0, 0xC))  // PI_WR_LEN: starts the DMA
            .Op(Lui(T0, Hi(EntryPoint))).Op(Ori(T0, T0, Lo(EntryPoint)))
            .Op(Jr(T0)).Op(Nop);
        PadBootSum(rom, w.Position);

        // Program (loaded at 0x80000400).
        w.At(0x1000)
            .Op(Lui(T2, Hi(version.TellAddress)))
            .Op(Lui(T1, (ushort)(version.TellValue >> 16))).Op(Ori(T1, T1, (ushort)version.TellValue))
            .Op(Sw(T1, T2, Lo(version.TellAddress)))
            .Op(Lui(T3, Hi(CommandBlock)))
            .Op(Lui(T7, Hi(version.CurrLevelNum)))
            .Op(Lui(S0, Hi(version.NumStars)))
            .Op(Lui(S1, Hi(version.MarioAction)));
        if (mode == Sm64TestRomMode.Scripted) WriteScript(w, version, countPerSecond);
        else WriteCommandLoop(w, version);
        if (w.Position > 0x1000 + programLength) throw new InvalidOperationException("Test program too long");

        var (crc1, crc2) = ComputeCrcs(rom, Cic6102Seed);
        BinaryPrimitives.WriteUInt32BigEndian(rom.AsSpan(0x10), crc1);
        BinaryPrimitives.WriteUInt32BigEndian(rom.AsSpan(0x14), crc2);
        return rom;
    }

    private static void WriteCommandLoop(Writer w, Sm64Addresses version)
    {
        int loop = w.Position;
        w.Op(Lw(T4, T3, Lo(CommandBlock + LevelOffset)))
            .Op(Lw(T5, T3, Lo(CommandBlock + StarsOffset)))
            .Op(Lw(T6, T3, Lo(CommandBlock + ActionOffset)))
            .Op(Sw(T6, S1, Lo(version.MarioAction)))           // action first, see WriteScript
            .Op(Sh(T4, T7, Lo(version.CurrLevelNum)))
            .Op(Sh(T5, S0, Lo(version.NumStars)))
            .Op(Lw(T8, T3, Lo(CommandBlock + SequenceOffset)))
            .Op(Sw(T8, T3, Lo(CommandBlock + AckOffset)))
            .Op(Lw(T9, T3, Lo(CommandBlock + HeartbeatOffset)))
            .Op(Addiu(T9, T9, 1))
            .Op(Sw(T9, T3, Lo(CommandBlock + HeartbeatOffset)));
        w.Op(Beq(Zero, Zero, (loop - (w.Position + 4)) / 4)).Op(Nop);
    }

    private static void WriteScript(Writer w, Sm64Addresses version, uint countPerSecond)
    {
        int tableOffset = 0x1000 + 0x200;                     // inside the DMA'd program, after the code
        uint table = EntryPoint + (uint)(tableOffset - 0x1000);
        w.Op(Ori(A1, Zero, Script.Count));
        int cycle = w.Position;
        w.Op(Lui(A0, Hi(table))).Op(Addiu(A0, A0, (short)Lo(table)))
            .Op(Ori(A2, Zero, 0));
        int step = w.Position;
        // The step number is published first, so a reader that sees the step's values always sees its number too.
        w.Op(Addiu(A2, A2, 1))
            .Op(Sw(A2, T3, Lo(CommandBlock + ScriptStepOffset)))
            .Op(Lw(T4, A0, 0)).Op(Lw(T5, A0, 4)).Op(Lw(T6, A0, 8)).Op(Lw(T8, A0, 12))
            // The action goes first: leaving the Grand Star cutscene before the star count changes means memory never
            // shows "new stars + old cutscene" (which would be a 16 Star finish that never happened).
            .Op(Sw(T6, S1, Lo(version.MarioAction)))
            .Op(Sh(T4, T7, Lo(version.CurrLevelNum)))
            .Op(Sh(T5, S0, Lo(version.NumStars)))
            .Op(Mfc0(T9, Cp0Count));
        int wait = w.Position;
        w.Op(Mfc0(V0, Cp0Count))
            .Op(Subu(V0, V0, T9))
            .Op(Sltu(V1, V0, T8));
        w.Op(Bne(V1, Zero, (wait - (w.Position + 4)) / 4)).Op(Nop)
            .Op(Addiu(A0, A0, 16));
        w.Op(Bne(A2, A1, (step - (w.Position + 4)) / 4)).Op(Nop)
            .Op(Lw(T0, T3, Lo(CommandBlock + ScriptCycleOffset)))
            .Op(Addiu(T0, T0, 1))
            .Op(Sw(T0, T3, Lo(CommandBlock + ScriptCycleOffset)));
        w.Op(Beq(Zero, Zero, (cycle - (w.Position + 4)) / 4)).Op(Nop);
        if (w.Position > tableOffset) throw new InvalidOperationException("Script code too long");

        w.At(tableOffset);
        foreach (var s in Script)
            w.Word(unchecked((ushort)s.Level)).Word(unchecked((ushort)s.Stars)).Word(s.Action).Word((uint)Math.Round(s.Seconds * countPerSecond));
    }

    /// <summary>Project64.rdb section name for the ROM ("CRC1-CRC2-C:country").</summary>
    public static string RdbKey(byte[] rom) =>
        $"{BinaryPrimitives.ReadUInt32BigEndian(rom.AsSpan(0x10)):X8}-{BinaryPrimitives.ReadUInt32BigEndian(rom.AsSpan(0x14)):X8}-C:{rom[0x3E]:X}";

    public static ulong BootSum(byte[] rom)
    {
        ulong sum = 0;
        for (int i = 0x40; i < 0x1000; i += 4) sum += BinaryPrimitives.ReadUInt32BigEndian(rom.AsSpan(i));
        return sum;
    }

    /// <summary>The checksum every N64 boot code checks (6101/6102 variant), over ROM 0x1000–0x100FFF.</summary>
    public static (uint Crc1, uint Crc2) ComputeCrcs(byte[] rom, uint seed)
    {
        uint t1 = seed, t2 = seed, t3 = seed, t4 = seed, t5 = seed, t6 = seed;
        for (int i = 0x1000; i < 0x101000; i += 4)
        {
            uint d = i + 4 <= rom.Length ? BinaryPrimitives.ReadUInt32BigEndian(rom.AsSpan(i)) : 0;
            if (t6 + d < t6) t4++;
            t6 += d;
            t3 ^= d;
            uint r = (d << (int)(d & 0x1F)) | (d >> (int)(32 - (d & 0x1F)));
            t5 += r;
            t2 ^= t2 > d ? r : t6 ^ d;
            t1 += t5 ^ d;
        }
        return (t6 ^ t4 ^ t3, t5 ^ t2 ^ t1);
    }

    private static void PadBootSum(byte[] rom, int codeEnd)
    {
        ulong missing = Cic6102BootSum - BootSum(rom);
        for (int i = 0xFFC; missing > 0; i -= 4)
        {
            if (i < codeEnd) throw new InvalidOperationException("Boot code too long to pad");
            uint v = (uint)Math.Min(missing, uint.MaxValue);
            BinaryPrimitives.WriteUInt32BigEndian(rom.AsSpan(i), v);
            missing -= v;
        }
    }

    // --- A few MIPS III instructions -------------------------------------------------------------------------
    private const int Zero = 0, V0 = 2, V1 = 3, A0 = 4, A1 = 5, A2 = 6, T0 = 8, T1 = 9, T2 = 10, T3 = 11, T4 = 12, T5 = 13, T6 = 14, T7 = 15, S0 = 16, S1 = 17, T8 = 24, T9 = 25;
    private const uint Nop = 0;

    /// <summary>%hi(): the upper half to load with lui so that adding the sign-extended %lo() gives the address.</summary>
    private static ushort Hi(uint address) => (ushort)((address + 0x8000) >> 16);
    private static ushort Lo(uint address) => unchecked((ushort)address);

    private static uint I(int op, int rs, int rt, ushort imm) => ((uint)op << 26) | ((uint)rs << 21) | ((uint)rt << 16) | imm;
    private static uint Lui(int rt, ushort imm) => I(0x0F, 0, rt, imm);
    private static uint Ori(int rt, int rs, ushort imm) => I(0x0D, rs, rt, imm);
    private static uint Ori(int rt, int rs, int imm) => Ori(rt, rs, (ushort)imm);
    private static uint Addiu(int rt, int rs, int imm) => Addiu(rt, rs, (short)imm);
    private static uint Addiu(int rt, int rs, short imm) => I(0x09, rs, rt, (ushort)imm);
    private static uint Lw(int rt, int @base, ushort offset) => I(0x23, @base, rt, offset);
    private static uint Sw(int rt, int @base, ushort offset) => I(0x2B, @base, rt, offset);
    private static uint Sw(int rt, int @base, int offset) => Sw(rt, @base, (ushort)offset);
    private static uint Sh(int rt, int @base, ushort offset) => I(0x29, @base, rt, offset);
    private static uint Beq(int rs, int rt, int offsetWords) => I(0x04, rs, rt, (ushort)(short)offsetWords);
    private static uint Jr(int rs) => ((uint)rs << 21) | 0x08;
    private static uint Bne(int rs, int rt, int offsetWords) => I(0x05, rs, rt, (ushort)(short)offsetWords);
    private static uint R(int rs, int rt, int rd, int funct) => ((uint)rs << 21) | ((uint)rt << 16) | ((uint)rd << 11) | (uint)funct;
    private static uint Subu(int rd, int rs, int rt) => R(rs, rt, rd, 0x23);
    private static uint Sltu(int rd, int rs, int rt) => R(rs, rt, rd, 0x2B);
    private const int Cp0Count = 9;
    private static uint Mfc0(int rt, int rd) => (0x10u << 26) | ((uint)rt << 16) | ((uint)rd << 11);

    private sealed class Writer
    {
        private readonly byte[] _rom;
        public Writer(byte[] rom) => _rom = rom;
        public int Position { get; private set; }
        public Writer At(int position) { Position = position; return this; }
        public Writer Word(uint value) { BinaryPrimitives.WriteUInt32BigEndian(_rom.AsSpan(Position), value); Position += 4; return this; }
        public Writer Op(uint instruction) => Word(instruction);
    }
}

public enum Sm64TestRomMode
{
    /// <summary>Copies a command block written by a test harness (CI) into SM64's RAM.</summary>
    Commanded,
    /// <summary>Plays <see cref="Sm64TestRom.Script"/> on its own, timed by CP0 Count; nothing writes to the emulator.</summary>
    Scripted,
}

public sealed record ScriptStep(short Level, short Stars, uint Action, double Seconds);
