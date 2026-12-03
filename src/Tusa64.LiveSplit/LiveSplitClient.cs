using Tusa64.Core.Logging;

namespace Tusa64.LiveSplit;

/// <summary>LiveSplit's TimerPhase (src/LiveSplit.Core/Model/TimerPhase.cs) plus Unknown.</summary>
public enum LiveSplitPhase { Unknown, NotRunning, Running, Ended, Paused }

public sealed record LiveSplitStatus(bool Connected, string Transport, LiveSplitPhase Phase, int? SplitIndex, int? SplitCount, string? Version);

/// <summary>
/// High level, thread-safe client for LiveSplit's command server.
/// Tries the named pipe first, then TCP. All commands are serialized; queries have a timeout and a timed out
/// query drops the connection to avoid reading a late answer for the wrong command.
/// </summary>
public sealed class LiveSplitClient : IAsyncDisposable
{
    private readonly Func<IEnumerable<ILiveSplitTransport>> _transportFactory;
    private readonly ILogger _log;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private ILiveSplitTransport? _active;
    private readonly Dictionary<string, DateTimeOffset> _lastSent = new();

    public LiveSplitClient(ILogger log, Func<IEnumerable<ILiveSplitTransport>>? transports = null)
    {
        _log = log.ForCategory("LiveSplit");
        _transportFactory = transports ?? (() => new ILiveSplitTransport[] { new NamedPipeTransport(), new TcpTransport() });
    }

    public TimeSpan QueryTimeout { get; set; } = TimeSpan.FromMilliseconds(1500);
    /// <summary>Identical state-changing commands sent within this window are ignored (anti double-trigger).</summary>
    public TimeSpan DuplicateWindow { get; set; } = TimeSpan.FromMilliseconds(750);
    public string? ActiveTransport => _active?.Name;
    public bool IsConnected => _active?.IsConnected == true;

    private async Task<ILiveSplitTransport> EnsureConnectedAsync(CancellationToken ct)
    {
        if (_active is { IsConnected: true }) return _active;
        if (_active is not null) { await _active.DisposeAsync().ConfigureAwait(false); _active = null; }
        var errors = new List<string>();
        foreach (var t in _transportFactory())
        {
            try
            {
                await t.ConnectAsync(ct).ConfigureAwait(false);
                _active = t;
                _log.Info($"Connected to LiveSplit via {t.Name}");
                return t;
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                errors.Add($"{t.Name}: {ex.Message}");
                await t.DisposeAsync().ConfigureAwait(false);
            }
        }
        throw new LiveSplitUnavailableException("LiveSplit is not reachable (" + string.Join("; ", errors) + ")");
    }

    private async Task DropAsync()
    {
        if (_active is not null) { await _active.DisposeAsync().ConfigureAwait(false); _active = null; }
    }

    /// <summary>Send a query and wait for its one-line answer.</summary>
    public async Task<string> QueryAsync(string command, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var t = await EnsureConnectedAsync(ct).ConfigureAwait(false);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(QueryTimeout);
            try
            {
                await t.WriteLineAsync(command, timeout.Token).ConfigureAwait(false);
                var line = await t.ReadLineAsync(timeout.Token).ConfigureAwait(false);
                if (line is null) { await DropAsync().ConfigureAwait(false); throw new LiveSplitUnavailableException("LiveSplit closed the connection"); }
                return line.Trim();
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                await DropAsync().ConfigureAwait(false);
                throw new TimeoutException($"LiveSplit did not answer '{command}' (unsupported by this LiveSplit version?)");
            }
            catch (IOException ex)
            {
                await DropAsync().ConfigureAwait(false);
                throw new LiveSplitUnavailableException("Connection to LiveSplit lost: " + ex.Message, ex);
            }
        }
        finally { _gate.Release(); }
    }

    /// <summary>Send a command that has no answer. Returns false if it was suppressed as a duplicate.</summary>
    public async Task<bool> SendAsync(string command, bool allowDuplicate = false, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var now = DateTimeOffset.UtcNow;
            if (!allowDuplicate && _lastSent.TryGetValue(command, out var last) && now - last < DuplicateWindow)
            {
                _log.Warn($"Duplicate command '{command}' suppressed ({(now - last).TotalMilliseconds:0} ms after the previous one)");
                return false;
            }
            var t = await EnsureConnectedAsync(ct).ConfigureAwait(false);
            try { await t.WriteLineAsync(command, ct).ConfigureAwait(false); }
            catch (IOException ex)
            {
                await DropAsync().ConfigureAwait(false);
                throw new LiveSplitUnavailableException("Connection to LiveSplit lost: " + ex.Message, ex);
            }
            _lastSent[command] = now;
            _log.Debug($"-> {command}");
            return true;
        }
        finally { _gate.Release(); }
    }

    public async Task<LiveSplitPhase> GetPhaseAsync(CancellationToken ct = default)
    {
        var answer = await QueryAsync("getcurrenttimerphase", ct).ConfigureAwait(false);
        return Enum.TryParse<LiveSplitPhase>(answer, ignoreCase: true, out var phase) ? phase : LiveSplitPhase.Unknown;
    }

    public async Task<int?> TryQueryIntAsync(string command, CancellationToken ct = default)
    {
        try { return int.TryParse(await QueryAsync(command, ct).ConfigureAwait(false), out var v) ? v : null; }
        catch (TimeoutException) { return null; }
    }

    public async Task<string?> TryQueryAsync(string command, CancellationToken ct = default)
    {
        try { return await QueryAsync(command, ct).ConfigureAwait(false); }
        catch (TimeoutException) { return null; }
    }

    public async Task<LiveSplitStatus> GetStatusAsync(CancellationToken ct = default)
    {
        try
        {
            var phase = await GetPhaseAsync(ct).ConfigureAwait(false);
            var index = await TryQueryIntAsync("getsplitindex", ct).ConfigureAwait(false);
            var count = await TryQueryIntAsync("getsplitcount", ct).ConfigureAwait(false);
            var version = await TryQueryAsync("getlivesplitversion", ct).ConfigureAwait(false);
            return new LiveSplitStatus(true, ActiveTransport ?? "", phase, index, count, version);
        }
        catch (LiveSplitUnavailableException)
        {
            return new LiveSplitStatus(false, "", LiveSplitPhase.Unknown, null, null, null);
        }
    }

    /// <summary>Start the timer only if it is not running (never restarts a running attempt).</summary>
    public async Task<bool> StartIfStoppedAsync(CancellationToken ct = default)
    {
        if (await GetPhaseAsync(ct).ConfigureAwait(false) != LiveSplitPhase.NotRunning) return false;
        return await SendAsync("starttimer", ct: ct).ConfigureAwait(false);
    }

    public Task<bool> ResetAsync(CancellationToken ct = default) => SendAsync("reset", ct: ct);

    /// <summary>
    /// End the current attempt: when not on the last segment, skip forward to it ("skipsplit"),
    /// then "split". Verified by reading the phase back (must become Ended).
    /// Returns false without sending anything unless the timer is Running.
    /// </summary>
    public async Task<bool> FinishRunAsync(CancellationToken ct = default)
    {
        if (await GetPhaseAsync(ct).ConfigureAwait(false) != LiveSplitPhase.Running)
        {
            _log.Warn("FinishRun ignored: timer is not running");
            return false;
        }
        var index = await TryQueryIntAsync("getsplitindex", ct).ConfigureAwait(false);
        var count = await TryQueryIntAsync("getsplitcount", ct).ConfigureAwait(false);
        if (index is int i && count is int n && n > 0 && i < n - 1)
        {
            _log.Info($"Skipping {n - 1 - i} segment(s) to reach the final split");
            for (int k = i; k < n - 1; k++)
                await SendAsync("skipsplit", allowDuplicate: true, ct: ct).ConfigureAwait(false);
        }
        else if (count is null)
        {
            _log.Warn("This LiveSplit version does not report the split count; sending a single split");
        }
        if (!await SendAsync("split", ct: ct).ConfigureAwait(false)) return false;

        for (int attempt = 0; attempt < 10; attempt++)
        {
            await Task.Delay(50, ct).ConfigureAwait(false);
            if (await GetPhaseAsync(ct).ConfigureAwait(false) == LiveSplitPhase.Ended) return true;
        }
        _log.Warn("Split sent but LiveSplit did not report Ended (more splits left?)");
        return false;
    }

    public async Task<bool> PingAsync(CancellationToken ct = default)
    {
        try { await GetPhaseAsync(ct).ConfigureAwait(false); return true; }
        catch (Exception ex) when (ex is LiveSplitUnavailableException or TimeoutException) { return false; }
    }

    public async ValueTask DisposeAsync()
    {
        await DropAsync().ConfigureAwait(false);
        _gate.Dispose();
    }
}

public sealed class LiveSplitUnavailableException : Exception
{
    public LiveSplitUnavailableException(string message, Exception? inner = null) : base(message, inner) { }
}
