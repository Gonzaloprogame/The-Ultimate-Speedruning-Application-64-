using System.IO.Pipes;
using System.Net.Sockets;
using System.Text;
using System.Threading.Channels;

namespace Tusa64.LiveSplit;

/// <summary>
/// Line-based transport to LiveSplit's command server (src/LiveSplit.Core/Server/CommandServer.cs):
/// each command is one line ("\n"/"\r\n"); query commands answer with exactly one line.
/// </summary>
public interface ILiveSplitTransport : IAsyncDisposable
{
    string Name { get; }
    bool IsConnected { get; }
    Task ConnectAsync(CancellationToken ct);
    Task WriteLineAsync(string line, CancellationToken ct);
    /// <summary>Reads one response line; returns null on disconnect.</summary>
    Task<string?> ReadLineAsync(CancellationToken ct);
}

/// <summary>
/// Stream based transport. A single background loop reads lines into a channel; callers wait on the channel with
/// their own timeout. (Cancelling a pending StreamReader.ReadLineAsync leaves the reader unusable, which would make
/// it impossible to recover from a query that LiveSplit never answers.)
/// </summary>
public abstract class StreamTransport : ILiveSplitTransport
{
    private Stream? _stream;
    private StreamReader? _reader;
    private StreamWriter? _writer;
    private Channel<string>? _lines;
    private Task? _pump;

    public abstract string Name { get; }
    public abstract bool IsConnected { get; }

    protected abstract Task<Stream> OpenAsync(CancellationToken ct);

    public async Task ConnectAsync(CancellationToken ct)
    {
        await DisposeStreamsAsync().ConfigureAwait(false);
        _stream = await OpenAsync(ct).ConfigureAwait(false);
        _reader = new StreamReader(_stream, new UTF8Encoding(false), false, 1024, leaveOpen: true);
        _writer = new StreamWriter(_stream, new UTF8Encoding(false), 1024, leaveOpen: true) { NewLine = "\r\n", AutoFlush = true };
        var lines = Channel.CreateUnbounded<string>(new UnboundedChannelOptions { SingleReader = true, SingleWriter = true });
        _lines = lines;
        var reader = _reader;
        _pump = Task.Run(async () =>
        {
            try
            {
                while (true)
                {
                    var line = await reader.ReadLineAsync().ConfigureAwait(false);
                    if (line is null) break;
                    await lines.Writer.WriteAsync(line).ConfigureAwait(false);
                }
            }
            catch { /* stream closed */ }
            finally { lines.Writer.TryComplete(); }
        });
    }

    public async Task WriteLineAsync(string line, CancellationToken ct)
    {
        if (_writer is null) throw new IOException("Not connected");
        await _writer.WriteLineAsync(line.AsMemory(), ct).ConfigureAwait(false);
        await _writer.FlushAsync(ct).ConfigureAwait(false);
    }

    public async Task<string?> ReadLineAsync(CancellationToken ct)
    {
        if (_lines is null) throw new IOException("Not connected");
        try { return await _lines.Reader.ReadAsync(ct).ConfigureAwait(false); }
        catch (ChannelClosedException) { return null; }
    }

    private async Task DisposeStreamsAsync()
    {
        if (_writer is not null) { try { await _writer.DisposeAsync().ConfigureAwait(false); } catch { } }
        if (_stream is not null) { try { await _stream.DisposeAsync().ConfigureAwait(false); } catch { } }
        if (_pump is not null) { try { await _pump.WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false); } catch { } }
        _reader?.Dispose();
        _reader = null; _writer = null; _stream = null; _lines = null; _pump = null;
        OnClosed();
    }

    protected virtual void OnClosed() { }

    public async ValueTask DisposeAsync() => await DisposeStreamsAsync().ConfigureAwait(false);
}

/// <summary>Named pipe "\\.\pipe\LiveSplit" — always started by current LiveSplit builds (TimerForm: Server.StartNamedPipe()).</summary>
public sealed class NamedPipeTransport : StreamTransport
{
    private NamedPipeClientStream? _pipe;
    private readonly string _pipeName;
    private readonly TimeSpan _timeout;

    public NamedPipeTransport(string pipeName = "LiveSplit", TimeSpan? timeout = null)
    {
        _pipeName = pipeName;
        _timeout = timeout ?? TimeSpan.FromSeconds(1);
    }

    public override string Name => $"pipe \\\\.\\pipe\\{_pipeName}";
    public override bool IsConnected => _pipe?.IsConnected == true;

    protected override async Task<Stream> OpenAsync(CancellationToken ct)
    {
        _pipe = new NamedPipeClientStream(".", _pipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
        await _pipe.ConnectAsync((int)_timeout.TotalMilliseconds, ct).ConfigureAwait(false);
        return _pipe;
    }

    protected override void OnClosed() => _pipe = null;
}

/// <summary>TCP server (Control ▸ Start TCP Server, default port 16834 — StandardSettingsFactory.ServerPort).</summary>
public sealed class TcpTransport : StreamTransport
{
    private TcpClient? _client;
    private readonly string _host;
    private readonly int _port;

    public TcpTransport(string host = "127.0.0.1", int port = 16834) { _host = host; _port = port; }

    public override string Name => $"tcp {_host}:{_port}";
    public override bool IsConnected => _client?.Connected == true;

    protected override async Task<Stream> OpenAsync(CancellationToken ct)
    {
        _client = new TcpClient { NoDelay = true };
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(1));
        await _client.ConnectAsync(_host, _port, timeout.Token).ConfigureAwait(false);
        return _client.GetStream();
    }

    protected override void OnClosed()
    {
        _client?.Dispose();
        _client = null;
    }
}
