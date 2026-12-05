using Tusa64.Games.SuperMario64;
using Tusa64.Memory.N64;
using Tusa64.Services;

namespace Tusa64.Tests;

public class Sm64LiveCheckTests
{
    [Fact]
    public void NamesAgreeWithTheAddressesAutoStopUses()
    {
        Assert.Equal("LEVEL_BOWSER_3", Sm64Names.LevelId(Sm64Addresses.LevelBowser3));
        Assert.Equal("ACT_JUMBO_STAR_CUTSCENE", Sm64Names.ActionName(Sm64Addresses.ActJumboStarCutscene));
        Assert.Equal("ACT_IDLE", Sm64Names.ActionName(Sm64TestRom.IdleAction));
        Assert.Equal("BOWSER IN THE FIRE SEA", Sm64Names.LevelName(19));
        Assert.Equal("LEVEL_DDD", Sm64Names.LevelId(23));
        Assert.Equal("CASTLE (INSIDE)", Sm64Names.LevelName(6));
        Assert.Equal(39, Sm64Names.LevelEnumCount);
        Assert.Equal(Sm64Names.LevelEnumCount, Sm64Names.LevelCount);       // every LevelNum value has an entry
        Assert.Equal(233, Sm64Names.ActionCount);
        Assert.False(Sm64Names.IsKnownLevel(39));
        Assert.False(Sm64Names.IsKnownAction(0x12345678));
    }

    [Fact]
    public void RealLookingReadingsPassAndGarbageFails()
    {
        var ok = new Sm64LiveCheck();
        var actions = new uint[] { 0x0C400201, 0x03000880, 0x04000440, 0x03000881, 0x0C400201, 0x00001909 }; // idle, jump, walking, double jump
        for (int i = 0; i < 120; i++)
            ok.Observe(new Sm64LiveSample(i < 60 ? (short)6 : (short)9, 12, actions[i % actions.Length]));
        Assert.Equal(0, ok.Implausible);
        Assert.True(ok.LooksRight, ok.Verdict);
        Assert.Equal(new short[] { 6, 9 }, ok.Levels);
        Assert.StartsWith("✔", ok.Verdict);

        var bad = new Sm64LiveCheck();
        var rnd = new Random(1);
        for (int i = 0; i < 120; i++) bad.Observe(new Sm64LiveSample((short)rnd.Next(), (short)rnd.Next(), (uint)rnd.Next()));
        Assert.False(bad.LooksRight);
        Assert.True(bad.Implausible > 100);
        Assert.StartsWith("✖", bad.Verdict);

        // Zeroed memory (wrong addresses over unused RAM) is "valid" (menu, no stars, uninitialized) but never enough.
        var zeros = new Sm64LiveCheck();
        for (int i = 0; i < 500; i++) zeros.Observe(new Sm64LiveSample(0, 0, 0));
        Assert.Equal(0, zeros.Implausible);
        Assert.False(zeros.LooksRight);
    }

    [Theory]
    [MemberData(nameof(Sm64TestRomTests.Versions), MemberType = typeof(Sm64TestRomTests))]
    public void TheScriptedTestRomReadsAsRealSm64Values(string id)
    {
        var a = Sm64Addresses.All.Single(x => x.VersionId == id);
        var cpu = new Sm64TestRomTests.MiniN64(Sm64TestRom.Build(a, Sm64TestRomMode.Scripted, countPerSecond: 500), rdramSize: 0x800000);
        var check = new Sm64LiveCheck();
        for (int i = 0; i < 2000; i++)
        {
            cpu.Run(10);
            if (cpu.Rdram.ReadU32(Sm64TestRom.CommandBlock + Sm64TestRom.ScriptStepOffset) != 0)
                check.Observe(Sm64LiveSample.Read(cpu.Rdram, a));
        }
        Assert.Equal(0, check.Implausible);
        // The very first reading can still be zeroed RAM (LEVEL_NONE, ACT_UNINITIALIZED): the step number is published first.
        Assert.Equal(new[] { "CASTLE (INSIDE)", "BOWSER 3 (SKY FIGHT)" }, check.Levels.Where(l => l != 0).Select(Sm64Names.LevelName));
        Assert.Equal(new uint[] { Sm64TestRom.IdleAction, Sm64Addresses.ActJumboStarCutscene }.OrderBy(x => x),
                     check.DistinctActions.Where(x => x != 0).OrderBy(x => x));
        Assert.Equal((short)16, check.MaxStars);
    }

    [Fact]
    public void ReportHasNoPathsAndListsConfirmations()
    {
        var r = new LiveReading("Leyendo", "EU", "PAL (EU)", new Sm64LiveSample(6, 3, 0x0C400201), 150, 0,
            new[] { "CASTLE (INSIDE)", "BOB-OMB BATTLEFIELD" }, 7, 3, true, "✔ ok");
        var text = LiveGameReader.Report(r, "0.6.0", "Project64 1.6.0", new[] { ("Las estrellas coinciden", true), ("Otra", false) });
        Assert.Contains("PAL (EU) (EU)", text);
        Assert.Contains("[x] Las estrellas coinciden", text);
        Assert.Contains("[ ] Otra", text);
        Assert.Contains("CASTLE (INSIDE) → BOB-OMB BATTLEFIELD", text);
        Assert.DoesNotContain(":\\", text);
    }
}
