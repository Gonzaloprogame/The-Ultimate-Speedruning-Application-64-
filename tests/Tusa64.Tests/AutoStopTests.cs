using Tusa64.AutoStop.Declarative;
using Tusa64.AutoStop.Engine;
using Tusa64.AutoStop.Modules;
using Tusa64.AutoStop.Simulation;
using Tusa64.Games.SuperMario64;
using Tusa64.Memory.N64;
using Tusa64.Sdk;

namespace Tusa64.Tests;

public class Sm64DetectorTests
{
    private static BufferRdram Us(short level, short stars, uint action)
    {
        var r = new BufferRdram();
        r.WriteU32(0x802F0000, 0xC58400A4);
        r.WriteS16(0x8032DDF8, level);
        r.WriteS16(0x8033B21A, stars);
        r.WriteU32(0x8033B17C, action);
        return r;
    }

    [Theory]
    [InlineData("16star", 16, true)]
    [InlineData("16star", 15, false)]
    [InlineData("70star", 70, true)]
    [InlineData("70star", 69, false)]
    [InlineData("120star", 120, true)]
    [InlineData("120star", 119, false)]
    [InlineData("0star", 0, true)]
    public void GrandStarRequiresStarThreshold(string category, short stars, bool expected)
    {
        var d = new Sm64Module().CreateDetector(category, "US");
        Assert.Equal(DetectorState.Armed, d.Poll(Us(34, stars, 0x0C400201)).State);
        var s = d.Poll(Us(34, stars, 0x1909));
        Assert.Equal(expected ? DetectorState.Finished : DetectorState.Waiting, s.State);
    }

    [Fact]
    public void NeedsRisingEdge()
    {
        var d = new Sm64Module().CreateDetector("16star", "US");
        Assert.Equal(DetectorState.Waiting, d.Poll(Us(34, 16, 0x1909)).State);   // attached mid-cutscene
        Assert.Equal(DetectorState.Armed, d.Poll(Us(34, 16, 0)).State);
        Assert.Equal(DetectorState.Finished, d.Poll(Us(34, 16, 0x1909)).State);
        d.Reset();
        Assert.Equal(DetectorState.Waiting, d.Poll(Us(34, 16, 0x1909)).State);
    }

    [Fact]
    public void SameActionInOtherLevelIsNotAFinish()
    {
        var d = new Sm64Module().CreateDetector("16star", "US");
        d.Poll(Us(16, 16, 0));
        Assert.NotEqual(DetectorState.Finished, d.Poll(Us(16, 16, 0x1909)).State);
        Assert.NotEqual(DetectorState.Finished, d.Poll(Us(33, 16, 0x1909)).State); // Bowser 2
    }

    [Fact]
    public void WrongVersionIsInvalid()
    {
        var jp = new Sm64Module().CreateDetector("16star", "JP");
        Assert.Equal(DetectorState.Invalid, jp.Poll(Us(34, 16, 0x1909)).State);
        Assert.Equal(DetectorState.Invalid, jp.Poll(new BufferRdram()).State);
    }

    /// <summary>Writes a game state for any version using its addresses (tell, level, stars, action).</summary>
    private static BufferRdram State(Sm64Addresses a, short level, short stars, uint action)
    {
        var r = new BufferRdram();
        r.WriteU32(a.TellAddress, a.TellValue);
        r.WriteS16(a.CurrLevelNum, level);
        r.WriteS16(a.NumStars, stars);
        r.WriteU32(a.MarioAction, action);
        return r;
    }

    [Theory]
    [InlineData("SH")]
    [InlineData("EU")]
    public void ShindouAndPalStopOnTheGrandStar(string version)
    {
        var a = Sm64Addresses.All.Single(x => x.VersionId == version);
        var d = new Sm64Module().CreateDetector("16star", version);
        Assert.Equal(DetectorState.Armed, d.Poll(State(a, 34, 16, 0x0C400201)).State);
        Assert.Equal(DetectorState.Finished, d.Poll(State(a, 34, 16, 0x1909)).State);

        var e = new Sm64Module().CreateDetector("70star", version);
        e.Poll(State(a, 34, 69, 0));
        Assert.Equal(DetectorState.Waiting, e.Poll(State(a, 34, 69, 0x1909)).State); // not enough stars
    }

    [Fact]
    public void EveryVersionRejectsTheMemoryOfTheOthers()
    {
        foreach (var mine in Sm64Addresses.All)
            foreach (var other in Sm64Addresses.All.Where(o => o != mine))
            {
                var d = new Sm64Module().CreateDetector("16star", mine.VersionId);
                d.Poll(State(other, 34, 16, 0));
                Assert.NotEqual(DetectorState.Finished, d.Poll(State(other, 34, 16, 0x1909)).State);
            }
        Assert.Equal(4, Sm64Addresses.All.Select(a => a.TellValue).Distinct().Count());
    }

    /// <summary>
    /// The addresses against their independent sources (docs/RESEARCH.md). Project64 keeps RDRAM in host-order 32-bit
    /// words, so the ASL's byte offsets are address ^ 3 and its halfword offsets address ^ 2.
    /// </summary>
    [Theory]
    //         version  ASL mapID  ASL animation  ASL starNumber  ASL fileSelected  STROOP Mario  STROOP tell   STROOP swim  STROOP file
    [InlineData("US", 0x32DDFAu, 0x33B17Cu, 0x33B218u, 0x32DDF6u, 0x8033B170u, 0xC58400A4u, 0x8032DD34u, 0x8032DDF4u)]
    [InlineData("JP", 0x32CE9Au, 0x339E0Cu, 0x339EA8u, 0x32CE96u, 0x80339E00u, 0x27BD0020u, 0x8032CDD4u, 0x8032CE94u)]
    [InlineData("SH", 0x30D52Au, 0x31D9CCu, 0x31DA68u, 0x30D526u, 0x8031D9C0u, 0x8F250004u, 0x8030D464u, 0x8030D524u)]
    [InlineData("EU", 0x2F9FCAu, 0x30943Cu, 0x3094D8u, 0x2F9FC6u, 0x80309430u, 0x0C0BD4ACu, 0x802F9F04u, 0u)]
    public void AddressesMatchTheirSources(string version, uint aslMap, uint aslAnimation, uint aslStars, uint aslFile,
        uint stroopMario, uint stroopTell, uint stroopSwim, uint stroopFile)
    {
        var a = Sm64Addresses.All.Single(x => x.VersionId == version);
        // SporyTike's LiveSplit.SM64.asl (RDRAM offsets as Project64 stores them).
        Assert.Equal(a.CurrLevelNum + 1, 0x80000000 | (aslMap ^ 3));           // low byte of the s16
        Assert.Equal(a.MarioAction, 0x80000000 | aslAnimation);                 // low half of the u32 (word aligned)
        Assert.Equal(a.NumStars, 0x80000000 | (aslStars ^ 2));
        Assert.Equal(a.CurrLevelNum - 4, 0x80000000 | ((aslFile ^ 3) - 1));     // gCurrSaveFileNum, just before (area.c)
        // STROOP.
        Assert.Equal(stroopMario, a.MarioStruct);
        Assert.Equal(stroopTell, a.TellValue);
        Assert.Equal(a.CurrLevelNum, stroopSwim + 0xC4);
        if (stroopFile != 0) Assert.Equal(a.CurrLevelNum, stroopFile + 4);
        // James S' Kingdom RAM map (PAL): level number 802F9FC8, stars 803094DA.
        if (version == "EU")
        {
            Assert.Equal(0x802F9FC8u, a.CurrLevelNum);
            Assert.Equal(0x803094DAu, a.NumStars);
        }
    }

    [Fact]
    public void ModuleMetadataIsConsistentWithGameLibrary()
    {
        var m = new Sm64Module();
        var lib = new Tusa64.Profiles.GameLibrary(TestEnv.Log);
        lib.Load(Path.Combine(TestEnv.DataDir, "games"));
        var game = lib.Find("sm64")!;
        Assert.Equal(game.Categories.Select(c => c.Id).OrderBy(x => x), m.Categories.Select(c => c.Id).OrderBy(x => x));
        foreach (var r in game.Regions)
        {
            var v = m.Versions.Single(x => x.VersionId == r.VersionId);
            Assert.Equal(r.RomCrc1, v.RomCrc1);
            Assert.Equal(r.RomCrc2, v.RomCrc2);
        }
    }
}

public class EngineTests
{
    private sealed class ScriptedDetector : IFinishDetector
    {
        public DetectorState Next = DetectorState.Waiting;
        public int Resets;
        public void Reset() => Resets++;
        public DetectorSample Poll(IRdram rdram) => new(Next, Next.ToString());
    }

    private static (AutoStopEngine, ScriptedDetector, SimulatedTimer, SimulatedRdramSource) Create(int confirm = 2, bool dryRun = false)
    {
        var d = new ScriptedDetector();
        var t = new SimulatedTimer { Phase = TimerPhase.Running };
        var src = new SimulatedRdramSource(new BufferRdram(0x400000));
        var e = new AutoStopEngine(d, src, t, new AutoStopOptions
        {
            ConfirmSamples = confirm, TimerPhaseInterval = TimeSpan.Zero, ReattachInterval = TimeSpan.Zero, DryRun = dryRun
        }, TestEnv.Log);
        return (e, d, t, src);
    }

    private DateTimeOffset _clock = DateTimeOffset.UnixEpoch;

    private async Task Ticks(AutoStopEngine e, int n)
    {
        for (int i = 0; i < n; i++) { _clock = _clock.AddMilliseconds(16); await e.TickAsync(_clock); }
    }

    [Fact]
    public async Task StopsOnceAfterConfirmation()
    {
        var (e, d, t, _) = Create(confirm: 3);
        await Ticks(e, 3);
        d.Next = DetectorState.Finished;
        await Ticks(e, 2);
        Assert.Equal(0, t.FinishCommands);
        await Ticks(e, 1);
        Assert.Equal(1, t.FinishCommands);
        await Ticks(e, 50);
        Assert.Equal(1, t.FinishCommands);
        Assert.True(e.IsLatched);
    }

    [Fact]
    public async Task GlitchSampleDoesNotStop()
    {
        var (e, d, t, _) = Create(confirm: 2);
        d.Next = DetectorState.Finished; await Ticks(e, 1);
        d.Next = DetectorState.Waiting; await Ticks(e, 1);
        d.Next = DetectorState.Finished; await Ticks(e, 1);
        d.Next = DetectorState.Invalid; await Ticks(e, 1);
        Assert.Equal(0, t.FinishCommands);
    }

    [Fact]
    public async Task DoesNotStopWhenTimerNotRunningAndRearmsOnReset()
    {
        var (e, d, t, _) = Create(confirm: 1);
        t.Phase = TimerPhase.NotRunning;
        d.Next = DetectorState.Finished;
        await Ticks(e, 5);
        Assert.Equal(0, t.FinishCommands);
        Assert.True(e.IsLatched);
        t.Phase = TimerPhase.Running; d.Next = DetectorState.Waiting;
        await Ticks(e, 1);
        Assert.False(e.IsLatched);
        d.Next = DetectorState.Finished;
        await Ticks(e, 1);
        Assert.Equal(1, t.FinishCommands);
    }

    [Fact]
    public async Task EmulatorClosingIsNeverAFinish()
    {
        var (e, d, t, src) = Create(confirm: 1);
        await Ticks(e, 2);
        src.Available = false;
        d.Next = DetectorState.Finished; // would be finished if read, but memory is gone
        await Ticks(e, 10);
        Assert.Equal(0, t.FinishCommands);
        Assert.Equal(EngineStatus.WaitingForEmulator, e.Snapshot.Status);
    }

    [Fact]
    public async Task DryRunNeverSendsCommands()
    {
        var (e, d, t, _) = Create(confirm: 1, dryRun: true);
        FinishEvent? ev = null;
        e.Finished += f => ev = f;
        d.Next = DetectorState.Finished;
        await Ticks(e, 3);
        Assert.Equal(0, t.FinishCommands);
        Assert.NotNull(ev);
        Assert.False(ev!.TimerStopped);
    }

    [Fact]
    public async Task BackgroundLoopRunsAndStops()
    {
        var (e, d, t, _) = Create(confirm: 2);
        d.Next = DetectorState.Finished;
        var done = new TaskCompletionSource();
        e.Finished += _ => done.TrySetResult();
        e.Start();
        await done.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await e.StopAsync();
        Assert.Equal(1, t.FinishCommands);
        Assert.Equal(EngineStatus.Stopped, e.Snapshot.Status);
    }
}

public class SimulationScenarioTests
{
    public static IEnumerable<object[]> Scenarios() =>
        Directory.EnumerateFiles(Path.Combine(TestEnv.DataDir, "simulations"), "*.json").Select(f => new object[] { Path.GetFileName(f) });

    [Theory]
    [MemberData(nameof(Scenarios))]
    public async Task BundledScenarioPasses(string file)
    {
        var s = SimulationScenario.Load(Path.Combine(TestEnv.DataDir, "simulations", file));
        var detector = new Sm64Module().CreateDetector(s.CategoryId, s.VersionId);
        var result = await SimulationRunner.RunAsync(s, detector, TestEnv.Log);
        Assert.True(result.Passed, string.Join(Environment.NewLine, result.Trace));
    }
}

public class DeclarativeModuleTests
{
    private static string ExamplePath =>
        Path.Combine(AppContext.BaseDirectory, "Examples", "sm64-declarative.detector.json");

    [Fact]
    public async Task DeclarativeSm64BehavesLikeCompiledModule()
    {
        var module = DeclarativeModule.Load(ExamplePath);
        foreach (var file in Directory.EnumerateFiles(Path.Combine(TestEnv.DataDir, "simulations"), "*.json"))
        {
            var s = SimulationScenario.Load(file);
            if (!module.Categories.Any(c => c.Id == s.CategoryId) || !module.Versions.Any(v => v.VersionId == s.VersionId)) continue;
            var r = await SimulationRunner.RunAsync(s, module.CreateDetector(s.CategoryId, s.VersionId), TestEnv.Log);
            Assert.True(r.Passed, file + Environment.NewLine + string.Join(Environment.NewLine, r.Trace));
        }
    }

    [Fact]
    public void RegistryLoadsJsonModulesFromFolder()
    {
        using var t = new TempDir();
        File.Copy(ExamplePath, t.File("x.detector.json"));
        File.WriteAllText(t.File("broken.detector.json"), "{ \"gameId\": \"\" }");
        var reg = new DetectorRegistry(TestEnv.Log);
        reg.LoadFromDirectory(t.Path);
        Assert.NotNull(reg.Find("sm64-declarative"));
        Assert.Single(reg.LoadErrors);
    }

    [Fact]
    public void ConditionOperators()
    {
        var r = new BufferRdram();
        r.WriteU32(0x80000400, 0x00001909);
        MemoryCondition C(CompareOp op, string v) => new() { Address = 0x80000400, Type = Tusa64.AutoStop.Declarative.ValueType.U32, Op = op, Value = v };
        Assert.True(C(CompareOp.Eq, "0x1909").Evaluate(r, out _));
        Assert.True(C(CompareOp.Gt, "6408").Evaluate(r, out _));
        Assert.True(C(CompareOp.MaskAll, "0x1900").Evaluate(r, out _));
        Assert.True(C(CompareOp.MaskNone, "0x20000").Evaluate(r, out _));
        Assert.False(C(CompareOp.Lt, "10").Evaluate(r, out _));
    }
}
