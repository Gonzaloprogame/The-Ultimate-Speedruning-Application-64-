using Tusa64.Core.Logging;
using Tusa64.Sdk;

namespace Tusa64.AutoStop.Engine;

/// <summary>
/// Polls the emulator memory through an <see cref="IFinishDetector"/> and ends the LiveSplit run exactly once
/// when the finish condition has been confirmed.
///
/// Safety rules (to avoid invalid or duplicated stops):
///  - a stop needs <see cref="AutoStopOptions.ConfirmSamples"/> consecutive Finished samples;
///  - Invalid samples (wrong game/version, unreadable memory) reset the confirmation counter and never stop;
///  - the timer must be Running (by default) at the moment of stopping;
///  - after a stop the engine is latched until LiveSplit is reset (phase NotRunning) or a new run starts;
///  - closing the emulator only detaches; it never counts as a finish.
/// </summary>
public sealed class AutoStopEngine : IAsyncDisposable
{
    private readonly IRdramSource _source;
    private readonly ITimerController _timer;
    private readonly ILogger _log;
    private readonly AutoStopOptions _options;
    private IFinishDetector _detector;

    private IRdram? _rdram;
    private DateTimeOffset _nextAttach = DateTimeOffset.MinValue;
    private DateTimeOffset _nextPhaseQuery = DateTimeOffset.MinValue;
    private TimerPhase _phase = TimerPhase.Unknown;
    private TimerPhase _previousPhase = TimerPhase.Unknown;
    private int _consecutiveFinished;
    private bool _latched;
    private CancellationTokenSource? _cts;
    private Task? _loop;

    public AutoStopEngine(IFinishDetector detector, IRdramSource source, ITimerController timer, AutoStopOptions options, ILogger log)
    {
        _detector = detector;
        _source = source;
        _timer = timer;
        _options = options;
        _log = log.ForCategory("AutoStop");
        Snapshot = new EngineSnapshot(EngineStatus.Stopped, DetectorState.Waiting, "", TimerPhase.Unknown, DateTimeOffset.Now);
    }

    public EngineSnapshot Snapshot { get; private set; }
    public bool IsLatched => _latched;
    public bool IsRunning => _loop is { IsCompleted: false };
    public event Action<EngineSnapshot>? SnapshotChanged;
    public event Action<FinishEvent>? Finished;

    public void ReplaceDetector(IFinishDetector detector)
    {
        _detector = detector;
        Rearm("detector replaced");
    }

    /// <summary>Manually re-arm (also done automatically when the timer is reset).</summary>
    public void Rearm(string reason = "manual")
    {
        _latched = false;
        _consecutiveFinished = 0;
        _detector.Reset();
        _log.Info($"Engine re-armed ({reason})");
    }

    public void Start()
    {
        if (IsRunning) return;
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        _detector.Reset();
        _loop = Task.Run(async () =>
        {
            using var timer = new PeriodicTimer(_options.PollInterval);
            _log.Info($"AutoStop started (poll {_options.PollInterval.TotalMilliseconds:0} ms, confirm {_options.ConfirmSamples} samples{(_options.DryRun ? ", DRY RUN" : "")})");
            try
            {
                while (await timer.WaitForNextTickAsync(ct).ConfigureAwait(false))
                {
                    try { await TickAsync(DateTimeOffset.Now, ct).ConfigureAwait(false); }
                    catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
                    catch (Exception ex)
                    {
                        _log.Error("AutoStop tick failed", ex);
                        Publish(EngineStatus.Error, DetectorState.Invalid, ex.Message);
                        await Task.Delay(500, ct).ConfigureAwait(false);
                    }
                }
            }
            catch (OperationCanceledException) { }
            finally
            {
                _source.Detach();
                _rdram = null;
                Publish(EngineStatus.Stopped, DetectorState.Waiting, "stopped");
                _log.Info("AutoStop stopped");
            }
        }, ct);
    }

    public async Task StopAsync()
    {
        if (_cts is null) return;
        _cts.Cancel();
        try { if (_loop is not null) await _loop.ConfigureAwait(false); } catch (OperationCanceledException) { }
        _cts.Dispose();
        _cts = null;
    }

    public ValueTask DisposeAsync() => new(StopAsync());

    /// <summary>One engine step. Public so tests and the simulator can drive the engine deterministically.</summary>
    public async Task TickAsync(DateTimeOffset now, CancellationToken ct = default)
    {
        // 1. Timer phase (throttled).
        if (now >= _nextPhaseQuery)
        {
            _nextPhaseQuery = now + _options.TimerPhaseInterval;
            TimerPhase phase;
            try { phase = await _timer.GetPhaseAsync(ct).ConfigureAwait(false); }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _log.Debug($"Timer phase query failed: {ex.Message}");
                phase = TimerPhase.Unknown;
            }
            UpdatePhase(phase);
        }

        // 2. Emulator memory.
        if (_rdram is null || !_rdram.IsValid)
        {
            if (_rdram is not null)
            {
                _log.Warn("Emulator memory became unavailable; detaching (this is NOT treated as a finish)");
                _source.Detach();
                _rdram = null;
                _consecutiveFinished = 0;
            }
            if (now < _nextAttach) return;
            _nextAttach = now + _options.ReattachInterval;
            _rdram = _source.TryAttach(out var status);
            if (_rdram is null)
            {
                Publish(EngineStatus.WaitingForEmulator, DetectorState.Waiting, status);
                return;
            }
            _log.Info($"Attached to emulator memory: {status}");
            _detector.Reset();
        }

        DetectorSample sample;
        try
        {
            sample = _detector.Poll(_rdram);
        }
        catch (RdramUnavailableException ex)
        {
            _log.Warn($"Memory read failed: {ex.Message}");
            _source.Detach();
            _rdram = null;
            _consecutiveFinished = 0;
            Publish(EngineStatus.WaitingForEmulator, DetectorState.Invalid, ex.Message);
            return;
        }

        switch (sample.State)
        {
            case DetectorState.Invalid:
                _consecutiveFinished = 0;
                Publish(EngineStatus.InvalidGame, sample.State, sample.Detail);
                return;
            case DetectorState.Waiting:
            case DetectorState.Armed:
                _consecutiveFinished = 0;
                if (_latched) { Publish(EngineStatus.Finished, sample.State, "run finished; waiting for LiveSplit reset"); return; }
                Publish(sample.State == DetectorState.Armed ? EngineStatus.Armed : (_phase is TimerPhase.Running or TimerPhase.Paused ? EngineStatus.Monitoring : EngineStatus.WaitingForTimer), sample.State, sample.Detail);
                return;
            case DetectorState.Finished:
                if (_latched) { Publish(EngineStatus.Finished, sample.State, "already stopped for this attempt"); return; }
                _consecutiveFinished++;
                if (_consecutiveFinished < _options.ConfirmSamples)
                {
                    Publish(EngineStatus.Confirming, sample.State, $"{sample.Detail} (confirming {_consecutiveFinished}/{_options.ConfirmSamples})");
                    return;
                }
                await HandleConfirmedFinishAsync(now, sample, ct).ConfigureAwait(false);
                return;
        }
    }

    private async Task HandleConfirmedFinishAsync(DateTimeOffset now, DetectorSample sample, CancellationToken ct)
    {
        _latched = true; // latch first: no second command can ever be sent for this attempt.
        // Fresh phase read right before acting.
        TimerPhase phase;
        try { phase = await _timer.GetPhaseAsync(ct).ConfigureAwait(false); }
        catch (Exception ex) when (ex is not OperationCanceledException) { phase = TimerPhase.Unknown; _log.Warn($"Timer phase query failed before stop: {ex.Message}"); }
        UpdatePhase(phase, fromFinish: true);

        string outcome;
        bool stopped = false;
        if (_options.DryRun)
        {
            outcome = "simulation: the timer would have been stopped";
        }
        else if (phase == TimerPhase.Running || (!_options.RequireRunningTimer && phase == TimerPhase.Unknown))
        {
            stopped = await _timer.FinishRunAsync(ct).ConfigureAwait(false);
            outcome = stopped ? "LiveSplit run finished" : "LiveSplit did not confirm the stop";
        }
        else
        {
            outcome = $"finish detected but the timer is {phase}; no command sent";
        }

        _log.Info($"FINISH detected: {sample.Detail} -> {outcome}");
        var ev = new FinishEvent(now, sample.Detail, stopped, outcome);
        Publish(EngineStatus.Finished, DetectorState.Finished, outcome);
        Finished?.Invoke(ev);
    }

    private void UpdatePhase(TimerPhase phase, bool fromFinish = false)
    {
        _previousPhase = _phase;
        _phase = phase;
        if (fromFinish || _previousPhase == phase) return;
        // Re-arm when LiveSplit is reset, or a new attempt starts after the previous one ended.
        if (_latched && (phase == TimerPhase.NotRunning ||
                         (phase == TimerPhase.Running && _previousPhase is TimerPhase.NotRunning or TimerPhase.Ended)))
        {
            Rearm($"timer phase {_previousPhase} -> {phase}");
        }
        else if (!_latched && phase == TimerPhase.Running && _previousPhase == TimerPhase.NotRunning)
        {
            _detector.Reset();
            _consecutiveFinished = 0;
        }
    }

    private void Publish(EngineStatus status, DetectorState state, string detail)
    {
        var snap = new EngineSnapshot(status, state, detail, _phase, DateTimeOffset.Now);
        var changed = snap.Status != Snapshot.Status || snap.Detail != Snapshot.Detail || snap.TimerPhase != Snapshot.TimerPhase;
        Snapshot = snap;
        if (changed) SnapshotChanged?.Invoke(snap);
    }
}
