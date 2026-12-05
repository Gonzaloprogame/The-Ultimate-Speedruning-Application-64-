using System.Runtime.Versioning;
using System.Text;
using Tusa64.AutoStop.Engine;
using Tusa64.Core.Logging;
using Tusa64.Games.SuperMario64;
using Tusa64.Memory.N64;
using Tusa64.Sdk;

namespace Tusa64.Services;

/// <summary>What <see cref="LiveGameReader"/> shows: the last values read and the running check.</summary>
public sealed record LiveReading(
    string Status,
    string? VersionId,
    string? VersionName,
    Sm64LiveSample? Sample,
    int Samples,
    int Implausible,
    IReadOnlyList<string> LevelsSeen,
    int DistinctActions,
    short MaxStars,
    bool LooksRight,
    string Verdict);

/// <summary>
/// "Comprobar con mi partida": reads, read-only and about 20 times a second, the level, star count and Mario action of
/// the SM64 running in the emulator, from the addresses of the version found by its RAM tell (the same attach and
/// addresses AutoStop uses), so the player can compare them with the game and confirm that version works.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class LiveGameReader : IAsyncDisposable
{
    public static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(50);

    private readonly EmulatorRdramSource _source;
    private readonly ILogger _log;
    private readonly Sm64LiveCheck _check = new();
    private CancellationTokenSource? _cts;
    private Task? _loop;
    private string? _version;

    public LiveGameReader(IReadOnlyList<string> processNames, ILogger log)
    {
        _log = log.ForCategory("LiveRead");
        _source = new EmulatorRdramSource(new Sm64Module(), processNames, log);
    }

    /// <summary>Raised on a background thread.</summary>
    public event Action<LiveReading>? Updated;
    public bool IsRunning => _loop is { IsCompleted: false };

    public void Start()
    {
        if (IsRunning) return;
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        _loop = Task.Run(() => LoopAsync(ct));
    }

    public async Task StopAsync()
    {
        if (_cts is null) return;
        _cts.Cancel();
        try { if (_loop is not null) await _loop.ConfigureAwait(false); } catch (OperationCanceledException) { }
        _source.Detach();
        _cts.Dispose();
        _cts = null;
    }

    public ValueTask DisposeAsync() => new(StopAsync());

    /// <summary>Start the check again (e.g. after loading another game).</summary>
    public void ResetCheck() => _resetRequested = true;
    private volatile bool _resetRequested;

    private async Task LoopAsync(CancellationToken ct)
    {
        IRdram? rdram = null;
        Sm64Addresses? addr = null;
        var nextAttach = DateTime.MinValue;
        while (!ct.IsCancellationRequested)
        {
            try
            {
                if (_resetRequested) { _check.Reset(); _resetRequested = false; }
                if (rdram is null || !rdram.IsValid)
                {
                    rdram = null;
                    if (DateTime.UtcNow >= nextAttach)
                    {
                        nextAttach = DateTime.UtcNow.AddSeconds(1);
                        rdram = _source.TryAttach(out var status);
                        var match = _source.CurrentMatch;
                        addr = match is null ? null : Sm64Addresses.All.FirstOrDefault(a => a.VersionId == match.VersionId);
                        if (rdram is null || addr is null)
                        {
                            rdram = null;
                            Publish(status, null);
                        }
                        else if (_version != addr.VersionId)
                        {
                            _check.Reset();
                            _version = addr.VersionId;
                            _log.Info($"Reading SM64 {addr.VersionId}: {status}");
                        }
                    }
                }
                if (rdram is not null && addr is not null)
                {
                    if (rdram.ReadU32(addr.TellAddress) != addr.TellValue)
                    {
                        // Another game (or a reset in progress): attach again, which re-identifies the version.
                        rdram = null;
                        Publish("La firma de SM64 ya no está en memoria (¿otro juego o reinicio?). Buscando de nuevo…", null);
                    }
                    else
                    {
                        var sample = Sm64LiveSample.Read(rdram, addr);
                        _check.Observe(sample);
                        Publish($"Leyendo SM64 {addr.DisplayName}", addr);
                    }
                }
            }
            catch (RdramUnavailableException ex)
            {
                rdram = null;
                Publish($"No se pudo leer la memoria: {ex.Message}", null);
            }
            catch (Exception ex)
            {
                rdram = null;
                _log.Warn($"Live read failed: {ex.Message}");
                Publish($"Error leyendo: {ex.Message}", null);
            }
            try { await Task.Delay(Interval, ct).ConfigureAwait(false); }
            catch (OperationCanceledException) { break; }
        }
    }

    private void Publish(string status, Sm64Addresses? addr)
    {
        var c = _check;
        Updated?.Invoke(new LiveReading(status, addr?.VersionId ?? _version, addr?.DisplayName,
            addr is null ? null : c.Last, c.Samples, c.Implausible,
            c.Levels.Select(Sm64Names.LevelName).ToList(), c.DistinctActions.Count, c.MaxStars, c.LooksRight, c.Verdict));
    }

    /// <summary>Plain-text report to share (no paths, no personal data).</summary>
    public static string Report(LiveReading r, string appVersion, string? emulator, IEnumerable<(string Question, bool Confirmed)> confirmations)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"TUSA64 {appVersion} — comprobación de lectura de SM64");
        sb.AppendLine($"Versión detectada: {r.VersionName ?? "?"} ({r.VersionId ?? "?"})");
        if (!string.IsNullOrEmpty(emulator)) sb.AppendLine($"Emulador: {emulator}");
        sb.AppendLine($"Lecturas: {r.Samples}, con valores imposibles: {r.Implausible}");
        sb.AppendLine($"Acciones distintas de Mario: {r.DistinctActions}; estrellas máximas vistas: {(r.MaxStars < 0 ? "—" : r.MaxStars)}");
        sb.AppendLine($"Niveles vistos: {(r.LevelsSeen.Count == 0 ? "—" : string.Join(" → ", r.LevelsSeen))}");
        foreach (var (q, ok) in confirmations) sb.AppendLine($"[{(ok ? "x" : " ")}] {q}");
        sb.AppendLine($"Resultado: {r.Verdict}");
        return sb.ToString();
    }
}
