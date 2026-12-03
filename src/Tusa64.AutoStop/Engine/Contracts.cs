using Tusa64.Sdk;

namespace Tusa64.AutoStop.Engine;

/// <summary>Timer phases, mirroring LiveSplit's TimerPhase enum (src/LiveSplit.Core/Model/TimerPhase.cs).</summary>
public enum TimerPhase { Unknown, NotRunning, Running, Ended, Paused }

/// <summary>Abstraction over the timer (LiveSplit) used by the engine.</summary>
public interface ITimerController
{
    Task<TimerPhase> GetPhaseAsync(CancellationToken ct);
    /// <summary>End the run (last split). Must be idempotent-safe: implementations check the phase before acting.</summary>
    Task<bool> FinishRunAsync(CancellationToken ct);
}

/// <summary>Provides the emulator RDRAM, (re)attaching as needed.</summary>
public interface IRdramSource
{
    /// <summary>Try to obtain RDRAM. Returns null when the emulator/game is not available.</summary>
    IRdram? TryAttach(out string status);
    void Detach();
    /// <summary>Game/version match from the last successful attach, if any.</summary>
    GameMatch? CurrentMatch { get; }
}

public enum EngineStatus
{
    Stopped,
    WaitingForEmulator,
    WaitingForTimer,
    Monitoring,
    Armed,
    Confirming,
    Finished,
    InvalidGame,
    Error,
}

public sealed record EngineSnapshot(
    EngineStatus Status,
    DetectorState LastDetectorState,
    string Detail,
    TimerPhase TimerPhase,
    DateTimeOffset Timestamp);

public sealed record FinishEvent(DateTimeOffset DetectedAt, string Detail, bool TimerStopped, string Outcome);

public sealed class AutoStopOptions
{
    /// <summary>Delay between memory samples. 16 ms ≈ 60 Hz, faster than the 30 Hz game logic of most N64 titles.</summary>
    public TimeSpan PollInterval { get; set; } = TimeSpan.FromMilliseconds(16);
    /// <summary>Number of consecutive "Finished" samples required before stopping (anti false positive).</summary>
    public int ConfirmSamples { get; set; } = 2;
    /// <summary>How often LiveSplit's phase is queried.</summary>
    public TimeSpan TimerPhaseInterval { get; set; } = TimeSpan.FromMilliseconds(250);
    /// <summary>Delay between attach attempts while the emulator is not available.</summary>
    public TimeSpan ReattachInterval { get; set; } = TimeSpan.FromSeconds(1);
    /// <summary>Only stop the timer when LiveSplit reports Running (recommended). If false, also acts when phase is Unknown.</summary>
    public bool RequireRunningTimer { get; set; } = true;
    /// <summary>Simulation mode: detect and report, but never send commands to the timer.</summary>
    public bool DryRun { get; set; }
}
