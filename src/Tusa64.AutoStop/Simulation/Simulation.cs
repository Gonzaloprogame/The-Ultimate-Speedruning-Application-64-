using Tusa64.AutoStop.Declarative;
using Tusa64.AutoStop.Engine;
using Tusa64.Core.Json;
using Tusa64.Memory.N64;
using Tusa64.Sdk;
using ValueType = Tusa64.AutoStop.Declarative.ValueType;

namespace Tusa64.AutoStop.Simulation;

/// <summary>RDRAM source backed by a <see cref="BufferRdram"/> (simulation mode and tests).</summary>
public sealed class SimulatedRdramSource : IRdramSource
{
    public SimulatedRdramSource(BufferRdram rdram, GameMatch? match = null)
    {
        Rdram = rdram;
        Match = match;
    }

    public BufferRdram Rdram { get; }
    public GameMatch? Match { get; }
    public bool Available { get; set; } = true;
    public GameMatch? CurrentMatch => Available ? Match : null;

    public IRdram? TryAttach(out string status)
    {
        status = Available ? "simulated RDRAM" : "simulated emulator closed";
        return Available ? new AvailabilityRdram(this) : null;
    }

    public void Detach() { }

    private sealed class AvailabilityRdram(SimulatedRdramSource owner) : IRdram
    {
        public int Size => owner.Rdram.Size;
        public bool IsValid => owner.Available;
        private void Check() { if (!owner.Available) throw new RdramUnavailableException("simulated emulator closed"); }
        public byte ReadU8(uint a) { Check(); return owner.Rdram.ReadU8(a); }
        public ushort ReadU16(uint a) { Check(); return owner.Rdram.ReadU16(a); }
        public uint ReadU32(uint a) { Check(); return owner.Rdram.ReadU32(a); }
    }
}

/// <summary>In-memory timer that mimics LiveSplit's phases; records every command received.</summary>
public sealed class SimulatedTimer : ITimerController
{
    public TimerPhase Phase { get; set; } = TimerPhase.NotRunning;
    public int FinishCommands { get; private set; }
    public List<string> Log { get; } = new();

    public Task<TimerPhase> GetPhaseAsync(CancellationToken ct) => Task.FromResult(Phase);

    public Task<bool> FinishRunAsync(CancellationToken ct)
    {
        FinishCommands++;
        Log.Add($"finish (phase was {Phase})");
        if (Phase != TimerPhase.Running) return Task.FromResult(false);
        Phase = TimerPhase.Ended;
        return Task.FromResult(true);
    }
}

public sealed record MemoryWrite
{
    public uint Address { get; init; }
    public ValueType Type { get; init; } = ValueType.U32;
    [System.Text.Json.Serialization.JsonConverter(typeof(FlexibleStringConverter))]
    public string Value { get; init; } = "0";
}

public sealed record SimulationStep
{
    public string Description { get; init; } = "";
    /// <summary>How many engine ticks to run after applying this step.</summary>
    public int Ticks { get; init; } = 5;
    public List<MemoryWrite> Writes { get; init; } = new();
    /// <summary>Optional timer phase change applied before the ticks (e.g. "running", "notRunning").</summary>
    public TimerPhase? SetTimer { get; init; }
    /// <summary>Optional emulator availability toggle (false = emulator closed).</summary>
    public bool? EmulatorAvailable { get; init; }
}

/// <summary>A scripted scenario used to test AutoStop without the emulator ("modo de simulación").</summary>
public sealed record SimulationScenario
{
    public required string Name { get; init; }
    public string GameId { get; init; } = "";
    public string CategoryId { get; init; } = "";
    public string VersionId { get; init; } = "";
    public string Description { get; init; } = "";
    /// <summary>Expected number of finish commands at the end (used by tests and the UI verdict).</summary>
    public int ExpectedFinishCommands { get; init; }
    public List<SimulationStep> Steps { get; init; } = new();

    public static SimulationScenario Load(string path) =>
        JsonDefaults.Load<SimulationScenario>(path) ?? throw new InvalidDataException(path);
}

public sealed record SimulationResult(int FinishCommands, bool Passed, IReadOnlyList<string> Trace);

public static class SimulationRunner
{
    public static void Apply(BufferRdram rdram, MemoryWrite w)
    {
        var cond = new MemoryCondition { Value = w.Value };
        var v = cond.ParsedValue();
        switch (w.Type)
        {
            case ValueType.U8: case ValueType.S8: rdram.WriteU8(w.Address, unchecked((byte)(long)v)); break;
            case ValueType.U16: case ValueType.S16: rdram.WriteU16(w.Address, unchecked((ushort)(long)v)); break;
            case ValueType.U32: case ValueType.S32: rdram.WriteU32(w.Address, unchecked((uint)(long)v)); break;
            case ValueType.F32: rdram.WriteU32(w.Address, (uint)BitConverter.SingleToInt32Bits((float)v)); break;
        }
    }

    /// <summary>Run a scenario deterministically (no real time involved).</summary>
    public static async Task<SimulationResult> RunAsync(SimulationScenario scenario, IFinishDetector detector,
        Tusa64.Core.Logging.ILogger log, Action<string>? progress = null, CancellationToken ct = default)
    {
        var rdram = new BufferRdram();
        var source = new SimulatedRdramSource(rdram);
        var timer = new SimulatedTimer();
        var options = new AutoStopOptions
        {
            PollInterval = TimeSpan.FromMilliseconds(16),
            TimerPhaseInterval = TimeSpan.Zero,
            ReattachInterval = TimeSpan.Zero,
        };
        var engine = new AutoStopEngine(detector, source, timer, options, log);
        var trace = new List<string>();
        void Note(string s) { trace.Add(s); progress?.Invoke(s); }
        engine.SnapshotChanged += s => Note($"  [{s.Status}] {s.Detail} (timer {s.TimerPhase})");
        engine.Finished += f => Note($"  >>> FINISH: {f.Outcome} — {f.Detail}");

        var now = DateTimeOffset.UnixEpoch;
        foreach (var step in scenario.Steps)
        {
            ct.ThrowIfCancellationRequested();
            Note($"STEP: {step.Description}");
            if (step.SetTimer is { } phase) timer.Phase = phase;
            if (step.EmulatorAvailable is { } avail) source.Available = avail;
            foreach (var w in step.Writes) Apply(rdram, w);
            for (int i = 0; i < step.Ticks; i++)
            {
                now += options.PollInterval;
                await engine.TickAsync(now, ct).ConfigureAwait(false);
            }
        }
        var passed = timer.FinishCommands == scenario.ExpectedFinishCommands;
        Note($"RESULT: {timer.FinishCommands} finish command(s), expected {scenario.ExpectedFinishCommands} -> {(passed ? "PASS" : "FAIL")}");
        return new SimulationResult(timer.FinishCommands, passed, trace);
    }
}
