using Tusa64.AutoStop.Engine;
using Tusa64.LiveSplit;

namespace Tusa64.Services;

/// <summary>Connects the AutoStop engine to LiveSplit.</summary>
public sealed class LiveSplitTimerAdapter : ITimerController
{
    private readonly LiveSplitClient _client;
    public LiveSplitTimerAdapter(LiveSplitClient client) => _client = client;

    public async Task<TimerPhase> GetPhaseAsync(CancellationToken ct)
    {
        try
        {
            return await _client.GetPhaseAsync(ct).ConfigureAwait(false) switch
            {
                LiveSplitPhase.NotRunning => TimerPhase.NotRunning,
                LiveSplitPhase.Running => TimerPhase.Running,
                LiveSplitPhase.Ended => TimerPhase.Ended,
                LiveSplitPhase.Paused => TimerPhase.Paused,
                _ => TimerPhase.Unknown,
            };
        }
        catch (Exception ex) when (ex is LiveSplitUnavailableException or TimeoutException)
        {
            return TimerPhase.Unknown;
        }
    }

    public async Task<bool> FinishRunAsync(CancellationToken ct)
    {
        try { return await _client.FinishRunAsync(ct).ConfigureAwait(false); }
        catch (Exception ex) when (ex is LiveSplitUnavailableException or TimeoutException) { return false; }
    }
}
