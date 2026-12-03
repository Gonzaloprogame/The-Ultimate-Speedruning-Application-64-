using Tusa64.Core.Logging;

namespace Tusa64.LiveSplit;

/// <summary>LiveSplit's TimerPhase (src/LiveSplit.Core/Model/TimerPhase.cs) plus Unknown.</summary>
public enum LiveSplitPhase { Unknown, NotRunning, Running, Ended, Paused }

public sealed record LiveSplitStatus(bool Connected, string Transport, LiveSplitPhase Phase, int? SplitIndex, int? SplitCount, string? Version);

/// <summary>
/// High level, thread-safe client for LiveSplit's command server.
/// Tries the named pipe first, then TCP. All commands are serialized and queries have a timeout.
/// <para>
/// LiveSplit silently ignores commands it does not know (CommandServer.ProcessMessage: "Invalid command" is only
/// logged). Released LiveSplit 1.8.37 for example has no "getsplitcount", "getlivesplitversion", "switchlayout" or
/// "switchsplits" (they exist only in later sources). A query that gets no answer is therefore marked as unsupported
/// for the current connection, and the stream is re-synchronised with "ping"/"pong" so that a late answer can never
/// be mistaken for the answer to the next query. The connection is only dropped if that re-synchronisation fails.
/// </para>
/// </summary>
public sealed class LiveSplitClient : IAsyncDisposable
{
    private readonly Func<IEnumerable<ILiveSplitTransport>> _transportFactory;
    private readonly ILogger _log;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private ILiveSplitTransport? _active;
    private readonly Dictionary<string, DateTimeOffset> _lastSent = new();
    private readonly HashSet<string> _unsupported = new(StringComparer.OrdinalIgnoreCase);

    public LiveSplitClient(ILogger log, Func<IEnumerable<ILiveSplitTransport>>? transports = null)
    {
        _log = log.ForCategory("LiveSplit");
        _transportFactory = transports ?? (() => new ILiveSplitTransport[] { new NamedPipeTransport(), new TcpTransport() });
    }

    /// <summary>Timeout for queries every LiveSplit version answers (phase, ping).</summary>
    public TimeSpan QueryTimeout { get; set; } = TimeSpan.FromMilliseconds(1500);
    /// <summary>Timeout for optional queries that older LiveSplit versions ignore (answers over a local pipe take a few ms).</summary>
    public TimeSpan OptionalQueryTimeout { get; set; } = TimeSpan.FromMilliseconds(400);
    /// <summary>Identical state-changing commands sent within this window are ignored (anti double-trigger).</summary>
    public TimeSpan DuplicateWindow { get; set; } = TimeSpan.FromMilliseconds(750);
    public string? ActiveTransport => _active?.Name;
    public bool IsConnected => _active?.IsConnected == true;

    /// <summary>Commands that went unanswered on the current connection.</summary>
    public IReadOnlyCollection<string> UnsupportedCommands { get { lock (_unsupported) return _unsupported.ToList(); } }
    public bool IsSupported(string command) { lock (_unsupported) return !_unsupported.Contains(command); }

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
                lock (_unsupported) _unsupported.Clear(); // may be a different LiveSplit version now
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

    /// <summary>Send a query and wait for its one-line answer. Throws <see cref="TimeoutException"/> if LiveSplit does not answer.</summary>
    public Task<string> QueryAsync(string command, CancellationToken ct = default) => QueryCoreAsync(command, QueryTimeout, ct);

    private async Task<string> QueryCoreAsync(string command, TimeSpan timeoutAfter, CancellationToken ct)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var t = await EnsureConnectedAsync(ct).ConfigureAwait(false);
            try
            {
                var line = await WriteAndReadAsync(t, command, timeoutAfter, ct).ConfigureAwait(false);
                if (line is not null) return line;
            }
            catch (IOException ex)
            {
                await DropAsync().ConfigureAwait(false);
                throw new LiveSplitUnavailableException("Connection to LiveSplit lost: " + ex.Message, ex);
            }

            // No answer: unknown command for this LiveSplit version, or LiveSplit is busy. Re-synchronise with ping.
            if (await ResyncAsync(t, ct).ConfigureAwait(false))
            {
                lock (_unsupported) _unsupported.Add(command);
                _log.Info($"LiveSplit did not answer '{command}': not supported by this LiveSplit version; it will not be asked again on this connection");
            }
            else
            {
                await DropAsync().ConfigureAwait(false);
                _log.Warn($"LiveSplit did not answer '{command}' nor 'ping'; connection reset");
            }
            throw new TimeoutException($"LiveSplit did not answer '{command}'");
        }
        finally { _gate.Release(); }
    }

    /// <summary>Returns the answer line, null on timeout; throws IOException / LiveSplitUnavailableException on disconnect.</summary>
    private async Task<string?> WriteAndReadAsync(ILiveSplitTransport t, string command, TimeSpan timeoutAfter, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(timeoutAfter);
        try
        {
            await t.WriteLineAsync(command, timeout.Token).ConfigureAwait(false);
            var line = await t.ReadLineAsync(timeout.Token).ConfigureAwait(false);
            if (line is null)
            {
                await DropAsync().ConfigureAwait(false);
                throw new LiveSplitUnavailableException("LiveSplit closed the connection");
            }
            return line.Trim();
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return null;
        }
    }

    /// <summary>Send "ping" and discard lines until "pong" arrives. True if the stream is in sync again.</summary>
    private async Task<bool> ResyncAsync(ILiveSplitTransport t, CancellationToken ct)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(QueryTimeout);
            await t.WriteLineAsync("ping", timeout.Token).ConfigureAwait(false);
            for (int i = 0; i < 16; i++)
            {
                var line = await t.ReadLineAsync(timeout.Token).ConfigureAwait(false);
                if (line is null) return false;
                if (line.Trim() == "pong") return true;
                _log.Debug($"Discarded late LiveSplit answer '{line.Trim()}'");
            }
            return false;
        }
        catch (Exception ex) when (ex is OperationCanceledException or IOException)
        {
            return false;
        }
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

    /// <summary>Optional integer query: null if this LiveSplit version does not support it.</summary>
    public async Task<int?> TryQueryIntAsync(string command, CancellationToken ct = default) =>
        int.TryParse(await TryQueryAsync(command, ct).ConfigureAwait(false), out var v) ? v : null;

    /// <summary>Optional query: null if this LiveSplit version does not answer it (remembered per connection).</summary>
    public async Task<string?> TryQueryAsync(string command, CancellationToken ct = default)
    {
        if (!IsSupported(command)) return null;
        try { return await QueryCoreAsync(command, OptionalQueryTimeout, ct).ConfigureAwait(false); }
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
        catch (Exception ex) when (ex is LiveSplitUnavailableException or TimeoutException)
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
    /// End the current attempt: move to the last segment with "skipsplit" (skipped segments get no time) and then
    /// "split". Works with every LiveSplit version that has the command server:
    /// with "getsplitcount" (newer builds) the number of skips is computed; without it (1.8.37) "skipsplit" is
    /// repeated until "getsplitindex" stops advancing, which in LiveSplit's TimerModel.SkipSplit happens exactly on
    /// the last segment. Verified by reading the phase back (must become Ended).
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
        if (index is int i && count is int n && n > 0)
        {
            if (i < n - 1) _log.Info($"Skipping {n - 1 - i} segment(s) to reach the final split");
            for (int k = i; k < n - 1; k++)
                await SendAsync("skipsplit", allowDuplicate: true, ct: ct).ConfigureAwait(false);
        }
        else if (index is int start)
        {
            int current = start, skipped = 0;
            for (int guard = 0; guard < 1000; guard++)
            {
                await SendAsync("skipsplit", allowDuplicate: true, ct: ct).ConfigureAwait(false);
                var next = await TryQueryIntAsync("getsplitindex", ct).ConfigureAwait(false);
                if (next is not int nx || nx <= current) break; // did not advance: already on the last segment
                current = nx;
                skipped++;
            }
            if (skipped > 0) _log.Info($"Skipped {skipped} segment(s) to reach the final split");
        }
        else _log.Warn("This LiveSplit version reports neither split index nor count; sending a single split");

        if (!await SendAsync("split", ct: ct).ConfigureAwait(false)) return false;

        for (int attempt = 0; attempt < 10; attempt++)
        {
            await Task.Delay(50, ct).ConfigureAwait(false);
            if (await GetPhaseAsync(ct).ConfigureAwait(false) == LiveSplitPhase.Ended) return true;
        }
        _log.Warn("Split sent but LiveSplit did not report Ended");
        return false;
    }

    public async Task<bool> PingAsync(CancellationToken ct = default)
    {
        try { return await QueryAsync("ping", ct).ConfigureAwait(false) == "pong"; }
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
