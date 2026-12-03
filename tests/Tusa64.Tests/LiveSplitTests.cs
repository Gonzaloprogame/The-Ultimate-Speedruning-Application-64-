using System.Net;
using System.Net.Sockets;
using Tusa64.LiveSplit;

namespace Tusa64.Tests;

/// <summary>Minimal re-implementation of LiveSplit's CommandServer behaviour for tests (line protocol, phases, splits).</summary>
public sealed class FakeLiveSplitServer : IAsyncDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _cts = new();
    public List<string> Received { get; } = new();
    public string Phase { get; set; } = "NotRunning";
    public int SplitIndex { get; set; } = -1;
    public int SplitCount { get; set; } = 3;
    public bool SupportsSplitCount { get; set; } = true;
    /// <summary>Behave like the released LiveSplit 1.8.37: unknown commands (getsplitcount, getlivesplitversion, switch*) get no answer.</summary>
    public bool Legacy1837 { get; set; }
    public int Connections;
    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    public FakeLiveSplitServer()
    {
        _listener.Start();
        _ = AcceptLoop();
    }

    private async Task AcceptLoop()
    {
        while (!_cts.IsCancellationRequested)
        {
            TcpClient c;
            try { c = await _listener.AcceptTcpClientAsync(_cts.Token); } catch { return; }
            Interlocked.Increment(ref Connections);
            _ = Serve(c);
        }
    }

    private async Task Serve(TcpClient c)
    {
        using var _ = c;
        var stream = c.GetStream();
        using var reader = new StreamReader(stream);
        await using var writer = new StreamWriter(stream) { NewLine = "\n", AutoFlush = true };
        while (!_cts.IsCancellationRequested)
        {
            string? line;
            try { line = await reader.ReadLineAsync().WaitAsync(_cts.Token); } catch { return; }
            if (line is null) return;
            lock (Received) Received.Add(line);
            string? response = null;
            switch (line)
            {
                case "getcurrenttimerphase": response = Phase; break;
                case "getsplitindex": response = SplitIndex.ToString(); break;
                case "ping": response = "pong"; break;
                case "getsplitcount": response = SupportsSplitCount && !Legacy1837 ? SplitCount.ToString() : null; break;
                case "getlivesplitversion": response = Legacy1837 ? null : "1.8.38"; break;
                case "starttimer": if (Phase == "NotRunning") { Phase = "Running"; SplitIndex = 0; } break;
                case "skipsplit": if (Phase == "Running" && SplitIndex < SplitCount - 1) SplitIndex++; break;
                case "split":
                    if (Phase == "Running") { SplitIndex++; if (SplitIndex >= SplitCount) Phase = "Ended"; }
                    break;
                case "reset": Phase = "NotRunning"; SplitIndex = -1; break;
            }
            if (response is not null) await writer.WriteLineAsync(response);
        }
    }

    public LiveSplitClient Client() => new(TestEnv.Log, () => new ILiveSplitTransport[] { new TcpTransport("127.0.0.1", Port) })
    { QueryTimeout = TimeSpan.FromMilliseconds(500) };

    public async ValueTask DisposeAsync()
    {
        _cts.Cancel();
        _listener.Stop();
        await Task.Yield();
    }
}

public class LiveSplitClientTests
{
    [Fact]
    public async Task QueriesPhaseAndStatus()
    {
        await using var server = new FakeLiveSplitServer();
        await using var client = server.Client();
        Assert.Equal(LiveSplitPhase.NotRunning, await client.GetPhaseAsync());
        var status = await client.GetStatusAsync();
        Assert.True(status.Connected);
        Assert.Equal("1.8.38", status.Version);
        Assert.Equal(3, status.SplitCount);
    }

    [Fact]
    public async Task FinishRunSkipsToLastSegmentAndEndsOnce()
    {
        await using var server = new FakeLiveSplitServer();
        await using var client = server.Client();
        Assert.True(await client.StartIfStoppedAsync());
        Assert.False(await client.StartIfStoppedAsync()); // never restarts a running attempt
        Assert.True(await client.FinishRunAsync());
        Assert.Equal("Ended", server.Phase);
        Assert.Equal(2, server.Received.Count(r => r == "skipsplit"));
        Assert.False(await client.FinishRunAsync()); // second call: timer no longer running -> nothing sent
        Assert.Equal(1, server.Received.Count(r => r == "split"));
    }

    [Fact]
    public async Task UnsupportedQueryTimesOutAndRecovers()
    {
        await using var server = new FakeLiveSplitServer { SupportsSplitCount = false, SplitCount = 1 };
        await using var client = server.Client();
        await client.StartIfStoppedAsync();
        Assert.Null(await client.TryQueryIntAsync("getsplitcount"));
        Assert.Equal(LiveSplitPhase.Running, await client.GetPhaseAsync()); // stream re-synchronised with ping
        Assert.True(await client.FinishRunAsync());
        Assert.Equal(1, server.Connections); // no reconnection loop
    }

    [Fact]
    public async Task Legacy1837StatusPollingKeepsOneConnectionAndDoesNotRepeatUnsupportedQueries()
    {
        await using var server = new FakeLiveSplitServer { Legacy1837 = true };
        await using var client = server.Client();
        for (int i = 0; i < 5; i++)
        {
            var st = await client.GetStatusAsync();
            Assert.True(st.Connected);
            Assert.Equal(LiveSplitPhase.NotRunning, st.Phase);
            Assert.Null(st.SplitCount);
            Assert.Null(st.Version);
        }
        Assert.Equal(1, server.Connections);
        Assert.Equal(1, server.Received.Count(r => r == "getsplitcount"));
        Assert.Equal(1, server.Received.Count(r => r == "getlivesplitversion"));
        Assert.Contains("getsplitcount", client.UnsupportedCommands);
    }

    [Fact]
    public async Task Legacy1837FinishRunSkipsUntilLastSegmentWithoutSplitCount()
    {
        await using var server = new FakeLiveSplitServer { Legacy1837 = true, SplitCount = 4 };
        await using var client = server.Client();
        Assert.True(await client.StartIfStoppedAsync());
        Assert.True(await client.FinishRunAsync());
        Assert.Equal("Ended", server.Phase);
        Assert.Equal(1, server.Received.Count(r => r == "split"));
        Assert.Equal(4, server.Received.Count(r => r == "skipsplit")); // 3 that advance + 1 no-op on the last segment
        Assert.Equal(1, server.Connections);
    }

    [Fact]
    public async Task DuplicateCommandsAreSuppressed()
    {
        await using var server = new FakeLiveSplitServer();
        await using var client = server.Client();
        Assert.True(await client.SendAsync("reset"));
        Assert.False(await client.SendAsync("reset"));
        await Task.Delay(100);
        Assert.Equal(1, server.Received.Count(r => r == "reset"));
    }

    [Fact]
    public async Task UnavailableServerThrowsTypedException()
    {
        int port;
        var l = new TcpListener(IPAddress.Loopback, 0);
        try { l.Start(); port = ((IPEndPoint)l.LocalEndpoint).Port; } finally { l.Stop(); }
        await using var client = new LiveSplitClient(TestEnv.Log, () => new ILiveSplitTransport[] { new TcpTransport("127.0.0.1", port) });
        await Assert.ThrowsAsync<LiveSplitUnavailableException>(() => client.GetPhaseAsync());
        Assert.False(await client.PingAsync());
    }

    [Theory]
    [InlineData("1.0.0+683cd60a9f3fe2dc31a5054c6d10f5d71f2e6ae1", null)]
    [InlineData("1.0.0.0", null)]
    [InlineData("1.8.38+abc", "1.8.38")]
    [InlineData(null, null)]
    public void InstallVersionDropsBuildMetadataAndPlaceholder(string? raw, string? expected) =>
        Assert.Equal(expected, LiveSplitInstallation.NormalizeVersion(raw));
}

public class LiveSplitFilesTests
{
    [Fact]
    public void SplitsFileRoundTrip()
    {
        using var t = new TempDir();
        var path = t.File("sm64.lss");
        SplitsFile.Save(SplitsFile.Create("Super Mario 64", "16 Star", new[] { "BitDW", "BitFS", "BitS" }, "NTSC-U"), path);
        var s = SplitsFile.Read(path);
        Assert.Equal("Super Mario 64", s.GameName);
        Assert.Equal(new[] { "BitDW", "BitFS", "BitS" }, s.Segments);
        var xml = File.ReadAllText(path);
        Assert.Contains("<Run version=\"1.7.0\">", xml);
        Assert.Contains("usesEmulator=\"True\"", xml);

        SplitsFile.ReplaceSegments(path, new[] { "BitDW", "Upstairs", "BitS" });
        Assert.Equal(new[] { "BitDW", "Upstairs", "BitS" }, SplitsFile.Read(path).Segments);
        SplitsFile.SetLayoutPath(path, @"C:\layouts\a.lsl");
        Assert.Equal(@"C:\layouts\a.lsl", SplitsFile.Read(path).LayoutPath);
    }

    private const string Layout = """
        <?xml version="1.0" encoding="UTF-8"?>
        <Layout version="1.6.1">
          <Mode>Vertical</Mode>
          <X>0</X><Y>0</Y><VerticalWidth>300</VerticalWidth><VerticalHeight>500</VerticalHeight>
          <HorizontalWidth>-1</HorizontalWidth><HorizontalHeight>-1</HorizontalHeight>
          <Settings><TextColor>FFFFFFFF</TextColor><AlwaysOnTop>False</AlwaysOnTop><TimerFont>AAEAAAD/////</TimerFont></Settings>
          <Components>
            <Component><Path>LiveSplit.Title.dll</Path><Settings /></Component>
            <Component><Path>LiveSplit.Splits.dll</Path><Settings /></Component>
            <Component><Path>LiveSplit.Timer.dll</Path><Settings /></Component>
          </Components>
        </Layout>
        """;

    [Fact]
    public void LayoutImportEditPreservesUnknownContent()
    {
        using var t = new TempDir();
        var src = t.File("mine.lsl");
        File.WriteAllText(src, Layout);
        var lib = new LayoutLibrary(t.File("lib"));
        var info = lib.Import(src, "SM64");
        Assert.Equal(3, info.Components.Count);
        LayoutLibrary.SetSetting(info.Path, "AlwaysOnTop", "True");
        LayoutLibrary.ReorderComponents(info.Path, new[] { 2, 1 });
        var after = LayoutLibrary.Read(info.Path);
        Assert.Equal(new[] { "LiveSplit.Timer.dll", "LiveSplit.Splits.dll" }, after.Components);
        var xml = File.ReadAllText(info.Path);
        Assert.Contains("<AlwaysOnTop>True</AlwaysOnTop>", xml);
        Assert.Contains("AAEAAAD/////", xml); // font blob untouched
        Assert.Single(lib.List());
        Assert.Throws<InvalidDataException>(() => LayoutLibrary.Read(t.File("lib") is var d ? WriteBad(d) : ""));
    }

    private static string WriteBad(string dir)
    {
        var p = Path.Combine(dir, "bad.xml");
        File.WriteAllText(p, "<Run/>");
        return p;
    }
}
