using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;
using Tusa64.AutoStop.Engine;
using Tusa64.Core.Backup;
using Tusa64.Core.Logging;
using Tusa64.Core.Platform;
using Tusa64.Games.SuperMario64;
using Tusa64.LiveSplit;
using Tusa64.Memory.N64;
using Tusa64.Memory.Process;
using Tusa64.Project64;
using Tusa64.Services;

// CI check: TUSA64's AutoStop against the real Project64 1.6, driven by TUSA64's own test ROM (Sm64TestRom: no
// Nintendo code, it only stores SM64's RAM values with MIPS instructions). For each scenario it
//  1. writes a Project64.rdb entry for the test ROM (memory size and self-modifying-code method) and starts
//     Project64.exe with the ROM, like TUSA64 does;
//  2. checks that RdramLocator finds RDRAM by osMemSize (written by Project64 itself) and the version tell;
//  3. runs the real AutoStopEngine (EmulatorRdramSource + GrandStarDetector) while the ROM, on the harness' commands,
//     walks to Bowser in the Sky and grabs the Grand Star first with too few stars (must NOT stop) and then with
//     enough (must stop exactly once);
//  4. with --livesplit, uses the running LiveSplit through its command server and checks that it ends the run.
// This only proves that TUSA64 reads Project64 1.6's memory correctly; the SM64 addresses themselves are checked
// against their sources in the unit tests (docs/RESEARCH.md).

if (args.Length < 2)
{
    Console.Error.WriteLine("Usage: Pj64AutoStopCheck <Project64 1.6 folder> <output folder> [--livesplit]");
    return 2;
}
var pj64Dir = Path.GetFullPath(args[0]);
var outDir = Path.GetFullPath(args[1]);
bool useLiveSplit = args.Contains("--livesplit");
Directory.CreateDirectory(outDir);

var hub = new LogHub("check") { MinimumLevel = LogLevel.Info };
hub.AddSink(new ConsoleSink());
var report = new StringBuilder("# AutoStop con Project64 1.6 real\n\n| Escenario | RDRAM | Regiones | Localizador anterior | 15 estrellas | 16 estrellas | Paradas | LiveSplit |\n|---|---|---|---|---|---|---|---|\n");

var scenarios = new[]
{
    new Scenario(Sm64Addresses.US, 8, "Cache"),                 // as wermi's guide sets SM64
    new Scenario(Sm64Addresses.JP, 4, "Check Memory Advance"),
    new Scenario(Sm64Addresses.SH, 8, "Protected Memory"),      // compiled code pages become read-only
    new Scenario(Sm64Addresses.EU, 8, "Cache"),
};

ConfigureProject64(pj64Dir);
await using var liveSplit = useLiveSplit ? new LiveSplitClient(hub) : null;
int failures = 0;
foreach (var s in scenarios)
{
    Console.WriteLine($"\n=== {s.Name} ===");
    try { report.AppendLine(await RunScenario(s)); }
    catch (Exception ex)
    {
        failures++;
        Console.WriteLine($"FAILED: {ex.Message}");
        Screenshot(Path.Combine(outDir, $"failed-{s.Version.VersionId}.png"));
        report.AppendLine($"| {s.Name} | ❌ {ex.Message.Replace('|', '/')} | | | | | | |");
    }
    finally { KillProject64(); }
}
// The in-app "Probar AutoStop con mi Project64" (AutoStopSelfTest), exactly as the app runs it, and proof that it
// leaves Project64's registry and files as they were.
Console.WriteLine("\n=== In-app self-test ===");
report.AppendLine("\n## «Probar AutoStop con mi Project64» (prueba de la app)\n");
try { report.AppendLine(await RunSelfTest()); }
catch (Exception ex)
{
    failures++;
    Console.WriteLine($"FAILED: {ex.Message}");
    Screenshot(Path.Combine(outDir, "failed-selftest.png"));
    report.AppendLine($"❌ {ex.Message}");
}
finally { KillProject64(); }

// "Comprobar con mi partida" (LiveGameReader) against the scripted test ROM in the real Project64 1.6.
Console.WriteLine("\n=== Live reading ===");
report.AppendLine("\n## «Comprobar con mi partida» (lectura en vivo)\n");
try { report.AppendLine(await RunLiveReading()); }
catch (Exception ex)
{
    failures++;
    Console.WriteLine($"FAILED: {ex.Message}");
    Screenshot(Path.Combine(outDir, "failed-live.png"));
    report.AppendLine($"❌ {ex.Message}");
}
finally { KillProject64(); }

File.WriteAllText(Path.Combine(outDir, "pj64-autostop.md"), report.ToString());
Console.WriteLine("\n" + report);
return failures == 0 ? 0 : 1;

async Task<string> RunLiveReading()
{
    var a = Sm64Addresses.EU;
    // The self-test before put back "pause when not active" = 1 (set on purpose to check the restore).
    new WindowsUserRegistry().Set(Project64v16.SubKey, "Pause emulation when window is not active", RegValue.Dword(0));
    var romPath = Path.Combine(outDir, "tusa64-live-EU.z64");
    File.WriteAllBytes(romPath, Sm64TestRom.Build(a, Sm64TestRomMode.Scripted));
    var install = Project64Installation.FromDirectory(pj64Dir) ?? throw new InvalidOperationException("No Project64");
    using var proc = Project64Installation.Launch(install, romPath) ?? throw new InvalidOperationException("Project64.exe did not start");
    LiveReading? last = null;
    await using var reader = new LiveGameReader(new[] { "Project64" }, hub);
    reader.Updated += r => last = r;
    reader.Start();
    // Two script cycles (10 s each) after the game is found.
    var deadline = DateTime.UtcNow.AddSeconds(60);
    while (DateTime.UtcNow < deadline && (last is null || last.Samples < 400 || last.LevelsSeen.Count < 2)) await Task.Delay(200);
    await reader.StopAsync();
    if (last is null || last.Samples == 0) throw new InvalidOperationException($"No readings: {last?.Status}");
    Console.WriteLine($"{last.Samples} readings, {last.Implausible} implausible, levels {string.Join(" -> ", last.LevelsSeen)}, {last.DistinctActions} actions");
    if (last.VersionId != a.VersionId) throw new InvalidOperationException($"Version {last.VersionId}, expected {a.VersionId}");
    if (last.Implausible != 0) throw new InvalidOperationException($"{last.Implausible} implausible readings: {last.Verdict}");
    foreach (var level in new[] { Sm64Names.LevelName(6), Sm64Names.LevelName(Sm64Addresses.LevelBowser3) })
        if (!last.LevelsSeen.Contains(level)) throw new InvalidOperationException($"Level {level} never read (saw {string.Join(", ", last.LevelsSeen)})");
    if (last.MaxStars != 16) throw new InvalidOperationException($"Max stars {last.MaxStars}, expected 16");
    // The test ROM only has 2 actions (idle, Grand Star), so the verdict must still ask the player to move.
    if (last.LooksRight) throw new InvalidOperationException("LooksRight with only the test ROM's two actions");
    return $"- ✅ ROM de prueba PAL (EU) con guion en Project64 1.6: {last.Samples} lecturas, 0 imposibles; versión {last.VersionName}; " +
           $"niveles {string.Join(" → ", last.LevelsSeen)}; {last.DistinctActions} acciones; máximo {last.MaxStars} estrellas. " +
           "El veredicto sigue pidiendo moverse, como debe con solo dos acciones.";
}

async Task<string> RunSelfTest()
{
    var registry = new WindowsUserRegistry();
    // Something to restore: a value the test changes (pause on focus loss) and one PJ64 rewrites (recent ROMs).
    registry.Set(Project64v16.SubKey, "Pause emulation when window is not active", RegValue.Dword(1));
    registry.Set(Project64v16.SubKey, "Start Emulation when rom is opened", RegValue.Dword(1));
    var before = AutoStopSelfTest.RegistryTrees.Select(t => RegistryTreeSnapshot.Capture(registry, t)).ToList();
    var hashes = Directory.EnumerateFiles(pj64Dir, "*", SearchOption.AllDirectories)
        .ToDictionary(f => f, f => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(f))));

    var backups = new BackupService(Path.Combine(outDir, "selftest-backups"), hub, registry);
    var test = new AutoStopSelfTest(backups, registry, Path.Combine(outDir, "selftest-work"), hub);
    var install = Project64Installation.FromDirectory(pj64Dir) ?? throw new InvalidOperationException("No Project64");
    var result = await test.RunAsync(install, progress: new Progress<SelfTestStep>(st => Console.WriteLine($"  [{st.Status}] {st.Title}: {st.Detail}")));
    var sb = new StringBuilder();
    foreach (var st in result.Steps)
        sb.AppendLine($"- {(st.Status switch { SelfTestStepStatus.Ok => "✅", SelfTestStepStatus.Failed => "❌", SelfTestStepStatus.Warning => "⚠️", _ => "•" })} **{st.Title}**: {st.Detail}");
    if (!result.Passed) throw new InvalidOperationException(result.Summary + "\n" + sb);

    // Everything back as it was: registry trees, every file, no backup or ROM left behind.
    var problems = new List<string>();
    foreach (var snap in before)
    {
        var now = RegistryTreeSnapshot.Capture(registry, snap.Root);
        var a = snap.Keys.SelectMany(k => k.Values.Select(v => $"{k.SubKey}\\{v.Name}={v.Value}")).OrderBy(x => x).ToList();
        var b = now.Keys.SelectMany(k => k.Values.Select(v => $"{k.SubKey}\\{v.Name}={v.Value}")).OrderBy(x => x).ToList();
        if (!a.SequenceEqual(b) || snap.Keys.Count != now.Keys.Count)
            problems.Add($"HKCU\\{snap.Root} differs: -{string.Join(", ", a.Except(b))} +{string.Join(", ", b.Except(a))}");
    }
    var after = Directory.EnumerateFiles(pj64Dir, "*", SearchOption.AllDirectories).ToList();
    foreach (var f in after.Except(hashes.Keys)) problems.Add($"new file {f}");
    foreach (var (f, h) in hashes)
        if (!File.Exists(f)) problems.Add($"missing {f}");
        else if (Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(f))) != h) problems.Add($"changed {f}");
    if (backups.List().Count != 0) problems.Add("backup left behind");
    if (Directory.Exists(Path.Combine(outDir, "selftest-work")) && Directory.EnumerateFiles(Path.Combine(outDir, "selftest-work")).Any()) problems.Add("test ROM left behind");
    if (problems.Count > 0) throw new InvalidOperationException("Not restored: " + string.Join("; ", problems));
    sb.AppendLine($"- ✅ **Comprobado por CI**: registro (HKCU\\{string.Join(", HKCU\\", AutoStopSelfTest.RegistryTrees)}) y los {hashes.Count} archivos de la carpeta de Project64 idénticos a antes (SHA-256); sin copias ni ROM sobrantes.");
    return sb.ToString();
}

async Task<string> RunScenario(Scenario s)
{
    var a = s.Version;
    var rom = Sm64TestRom.Build(a);
    var romPath = Path.Combine(outDir, $"tusa64-autostop-test-{a.VersionId}.z64");
    File.WriteAllBytes(romPath, rom);
    WriteRdbEntry(pj64Dir, rom, s);

    // Started by TUSA64's own launcher (Project64 1.6 takes the raw, unquoted path).
    var install = Project64Installation.FromDirectory(pj64Dir) ?? throw new InvalidOperationException($"No Project64 in {pj64Dir}");
    if (!Project64v16.Applies(install)) throw new InvalidOperationException($"Expected Project64 1.6, detected {install.DisplayVersion}");
    var proc = Project64Installation.Launch(install, romPath) ?? throw new InvalidOperationException("Project64.exe did not start");

    // 1. RDRAM, found the way AutoStop finds it.
    RdramCandidate? found = null;
    List<MemoryRegionInfo> regions = new();
    var deadline = DateTime.UtcNow.AddSeconds(60);
    while (found is null && DateTime.UtcNow < deadline)
    {
        if (proc.HasExited) throw new InvalidOperationException($"Project64 exited (code {proc.ExitCode})");
        await Task.Delay(500);
        if (Win32.ConfirmLanguageDialog(proc.Id)) Console.WriteLine("Confirmed Project64's first-run language dialog");
        using var mem = new WindowsProcessMemory(proc);
        regions = mem.EnumerateRegions().ToList();
        found = RdramLocator.FindCandidates(mem, r => r.ReadU32(a.TellAddress) == a.TellValue).FirstOrDefault();
    }
    if (found is null)
    {
        DumpWindows(proc.Id);
        DumpRegions(regions);
        throw new InvalidOperationException("RDRAM with the test ROM's version tell not found within 60 s");
    }
    int expectedSize = s.RdramMb * 0x100000;
    if (found.Size != expectedSize) throw new InvalidOperationException($"osMemSize 0x{found.Size:X}, expected 0x{expectedSize:X}");
    int regionCount = regions.Count(r => r.BaseAddress >= found.HostAddress && r.BaseAddress < found.HostAddress + (ulong)found.Size);
    bool legacyFinds = regions.Any(r => r.BaseAddress == found.HostAddress && r.IsReadWrite && r.Size >= (ulong)expectedSize);
    Console.WriteLine($"RDRAM at 0x{found.HostAddress:X}: {found.Reason}; {regionCount} region(s); previous locator: {(legacyFinds ? "found it" : "would NOT have found it")}");

    // 2. Engine + timer.
    using var writer = new RdramWriter(proc.Id, found.HostAddress);
    uint seq = 0;
    async Task Command(short level, short stars, uint action)
    {
        // Action first: the ROM may copy a half-written block, and "new stars + old Grand Star action" must never appear.
        writer.Write(Sm64TestRom.ActionOffset, action);
        writer.Write(Sm64TestRom.LevelOffset, (ushort)level);
        writer.Write(Sm64TestRom.StarsOffset, (ushort)stars);
        writer.Write(Sm64TestRom.SequenceOffset, ++seq);
        var until = DateTime.UtcNow.AddSeconds(10);
        while (writer.Read(Sm64TestRom.AckOffset) != seq)
        {
            if (DateTime.UtcNow > until) throw new InvalidOperationException($"The test ROM did not acknowledge command {seq} (is emulation running?)");
            await Task.Delay(20);
        }
        await Task.Delay(700); // ~40 AutoStop samples
    }

    ITimerController timer;
    if (liveSplit is not null)
    {
        await liveSplit.SendAsync("reset", allowDuplicate: true);
        await Task.Delay(300);
        await liveSplit.SendAsync("starttimer", allowDuplicate: true);
        await Task.Delay(300);
        var phase = await liveSplit.GetPhaseAsync();
        if (phase != LiveSplitPhase.Running) throw new InvalidOperationException($"LiveSplit did not start (phase {phase})");
        timer = new LiveSplitTimerAdapter(liveSplit);
    }
    else timer = new FakeTimer();

    var finishes = new List<FinishEvent>();
    await using var engine = new AutoStopEngine(new GrandStarDetector(a, 16),
        new EmulatorRdramSource(new Sm64Module(), new[] { "Project64" }, hub), timer, new AutoStopOptions(), hub);
    engine.Finished += e => { lock (finishes) finishes.Add(e); };

    await Command(6, 15, 0x0C40_0201);          // castle grounds, idle
    engine.Start();
    var attachDeadline = DateTime.UtcNow.AddSeconds(15);
    while (engine.Snapshot.Status is not (EngineStatus.Monitoring or EngineStatus.Armed))
    {
        if (DateTime.UtcNow > attachDeadline) throw new InvalidOperationException($"AutoStop did not attach: {engine.Snapshot.Status} {engine.Snapshot.Detail}");
        await Task.Delay(100);
    }

    await Command(34, 15, 0x0C40_0201);         // Bowser in the Sky, 15 stars
    await Command(34, 15, Sm64Addresses.ActJumboStarCutscene);
    int afterFifteen = finishes.Count;
    if (afterFifteen != 0) throw new InvalidOperationException("AutoStop stopped with 15 stars in a 16 Star run");

    await Command(34, 16, 0x0C40_0201);
    await Command(34, 16, Sm64Addresses.ActJumboStarCutscene);
    await Task.Delay(1500);                     // the cutscene keeps going: still one stop
    await engine.StopAsync();
    if (finishes.Count != 1) throw new InvalidOperationException($"{finishes.Count} stops with 16 stars, expected exactly 1");
    var finish = finishes[0];
    if (!finish.TimerStopped) throw new InvalidOperationException($"finish detected but the timer was not stopped: {finish.Outcome}");

    string ls = "—";
    if (liveSplit is not null)
    {
        var phase = await liveSplit.GetPhaseAsync();
        if (phase != LiveSplitPhase.Ended) throw new InvalidOperationException($"LiveSplit phase {phase} after the stop, expected Ended");
        ls = "Ended ✅";
    }
    Console.WriteLine($"OK: {finish.Detail} -> {finish.Outcome}");
    return $"| {s.Name} | 0x{found.Size:X} ✅ | {regionCount} | {(legacyFinds ? "sí" : "**no**")} | no para ✅ | para ✅ | {finishes.Count} | {ls} |";
}

static void ConfigureProject64(string dir)
{
    // Project64 1.6 reads these from the registry (see Project64v16.cs). Only the CI runner's own settings change.
    using var key = Registry.CurrentUser.CreateSubKey(@"Software\N64 Emulation\Project64 Version 1.6");
    key.SetValue("Basic Mode", 0, RegistryValueKind.DWord);
    key.SetValue("Pause emulation when window is not active", 0, RegistryValueKind.DWord);
    key.SetValue("On open rom go full screen", 0, RegistryValueKind.DWord);
    key.SetValue("Start Emulation when rom is opened", 1, RegistryValueKind.DWord);
    key.SetValue("Always overwrite default settings with ones from ini?", 1, RegistryValueKind.DWord);
    // First run asks "Please Select Language". 1.6 stores the choice as "Language" = the name in the .pj.Lang file
    // ("English"; Project64-Legacy Language.cpp, string "Language" next to "%s*.pj.Lang" in the 1.6 executable).
    key.SetValue("Language", "English", RegistryValueKind.String);
    using var dll = key.CreateSubKey("Dll");
    dll.SetValue("Graphics Dll", "Jabo_Direct3D8.dll");
    dll.SetValue("Audio Dll", "No Sound.dll");          // the runner has no sound card
    dll.SetValue("Controller Dll", "Jabo_DInput.dll");
    foreach (var name in new[] { "Jabo_Direct3D8.dll", "No Sound.dll", "Jabo_DInput.dll", "RSP.dll" })
        if (!File.Exists(Path.Combine(dir, "Plugin", name))) throw new FileNotFoundException($"Plugin\\{name} missing in {dir}");
}

static void WriteRdbEntry(string dir, byte[] rom, Scenario s)
{
    var path = Path.Combine(dir, "Project64.rdb");
    var latin1 = Encoding.Latin1;
    var lines = File.ReadAllLines(path, latin1).ToList();
    // Drop the sections a previous scenario added.
    for (int i = 0; i < lines.Count;)
    {
        if (lines[i].StartsWith("[") && i + 1 < lines.Count && lines[i + 1].StartsWith("Good Name=TUSA64 AutoStop test"))
        {
            int end = i + 1;
            while (end < lines.Count && !lines[end].StartsWith("[")) end++;
            lines.RemoveRange(i, end - i);
        }
        else i++;
    }
    lines.AddRange(new[]
    {
        $"[{Sm64TestRom.RdbKey(rom)}]",
        $"Good Name=TUSA64 AutoStop test ({s.Version.VersionId})",
        $"Internal Name=TUSA64 TEST {s.Version.VersionId}",
        $"RDRAM Size={s.RdramMb}",
        "Counter Factor=1",
        "CPU Type=Recompiler",
        $"Self-modifying code Method={s.SelfMod}",
        "Save Type=First Save Type",
        "",
    });
    File.WriteAllLines(path, lines, latin1);
}

static void Screenshot(string path)
{
    // Desktop capture with PowerShell (System.Drawing is not part of .NET 8), to see any Project64 dialog.
    var script = "Add-Type -AssemblyName System.Windows.Forms,System.Drawing; " +
                 "$b=[System.Windows.Forms.Screen]::PrimaryScreen.Bounds; $i=New-Object System.Drawing.Bitmap $b.Width,$b.Height; " +
                 "$g=[System.Drawing.Graphics]::FromImage($i); $g.CopyFromScreen($b.Location,[System.Drawing.Point]::Empty,$b.Size); " +
                 $"$i.Save('{path.Replace("'", "''")}')";
    try
    {
        using var p = Process.Start(new ProcessStartInfo("powershell", $"-NoProfile -Command \"{script}\"") { UseShellExecute = false });
        p?.WaitForExit(30000);
    }
    catch (Exception ex) { Console.WriteLine($"Screenshot failed: {ex.Message}"); }
}

static void KillProject64()
{
    foreach (var p in Process.GetProcessesByName("Project64"))
    {
        try { p.Kill(); p.WaitForExit(10000); } catch { }
    }
}

static void DumpRegions(List<MemoryRegionInfo> regions)
{
    Console.WriteLine("Committed regions of 1 MiB or more:");
    foreach (var r in regions.Where(r => r.State == RegionState.Commit && r.Size >= 0x100000))
        Console.WriteLine($"  0x{r.BaseAddress:X8} alloc 0x{r.AllocationBase:X8} size 0x{r.Size:X} {r.Protection}");
}

static void DumpWindows(int pid)
{
    Win32.EnumWindows((h, _) =>
    {
        Win32.GetWindowThreadProcessId(h, out var owner);
        if (owner != pid) return true;
        Console.WriteLine($"Window '{Win32.Text(h)}' ({Win32.Class(h)}) visible={Win32.IsWindowVisible(h)}");
        Win32.EnumChildWindows(h, (c, _) =>
        {
            var t = Win32.Text(c);
            if (t.Length > 0) Console.WriteLine($"    {Win32.Class(c)}: {t}");
            return true;
        }, 0);
        return true;
    }, 0);
}

record Scenario(Sm64Addresses Version, int RdramMb, string SelfMod)
{
    public string Name => $"{Version.VersionId}, {RdramMb} MB, {SelfMod}";
}

sealed class FakeTimer : ITimerController
{
    private TimerPhase _phase = TimerPhase.Running;
    public Task<TimerPhase> GetPhaseAsync(CancellationToken ct) => Task.FromResult(_phase);
    public Task<bool> FinishRunAsync(CancellationToken ct)
    {
        _phase = TimerPhase.Ended;
        return Task.FromResult(true);
    }
}

sealed class ConsoleSink : ILogSink
{
    public void Write(LogEntry entry) => Console.WriteLine($"  [{entry.Level}] {entry.Category}: {entry.Message}");
}

/// <summary>The harness' write access to the test ROM's command block (TUSA64 itself only ever reads).</summary>
sealed class RdramWriter : IDisposable
{
    private readonly nint _handle;
    private readonly ulong _block;

    public RdramWriter(int pid, ulong rdramBase)
    {
        _handle = Win32.OpenProcess(0x0008 | 0x0010 | 0x0020, false, pid); // VM_OPERATION | VM_READ | VM_WRITE
        if (_handle == 0) throw new InvalidOperationException($"OpenProcess for writing failed ({Marshal.GetLastWin32Error()})");
        _block = rdramBase + (Sm64TestRom.CommandBlock & 0x1FFF_FFFF);
    }

    // Aligned 32-bit words sit in host order at their own offset (see N64Address).
    public unsafe void Write(int offset, uint value)
    {
        if (!Win32.WriteProcessMemory(_handle, (nint)(_block + (ulong)offset), (nint)(&value), 4, out _))
            throw new InvalidOperationException($"WriteProcessMemory failed ({Marshal.GetLastWin32Error()})");
    }

    public unsafe uint Read(int offset)
    {
        uint value = 0;
        Win32.ReadProcessMemory(_handle, (nint)(_block + (ulong)offset), (nint)(&value), 4, out _);
        return value;
    }

    public void Dispose() => Win32.CloseHandle(_handle);
}

static class Win32
{
    public delegate bool EnumProc(nint hwnd, nint lParam);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc cb, nint lParam);
    [DllImport("user32.dll")] public static extern bool EnumChildWindows(nint parent, EnumProc cb, nint lParam);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(nint hwnd, out int pid);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(nint hwnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(nint hwnd, StringBuilder s, int max);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(nint hwnd, StringBuilder s, int max);
    [DllImport("kernel32.dll", SetLastError = true)] public static extern nint OpenProcess(uint access, bool inherit, int pid);
    [DllImport("kernel32.dll", SetLastError = true)] public static extern bool WriteProcessMemory(nint h, nint address, nint buffer, nuint size, out nuint written);
    [DllImport("kernel32.dll", SetLastError = true)] public static extern bool ReadProcessMemory(nint h, nint address, nint buffer, nuint size, out nuint read);
    [DllImport("kernel32.dll")] public static extern bool CloseHandle(nint h);

    [DllImport("user32.dll")] private static extern nint SendMessage(nint hwnd, uint msg, nint w, nint l);

    /// <summary>Presses OK on Project64's first-run "Welcome to / Please Select Language" dialog (English preselected). Nothing else.</summary>
    public static bool ConfirmLanguageDialog(int pid)
    {
        bool done = false;
        EnumWindows((h, _) =>
        {
            GetWindowThreadProcessId(h, out var owner);
            if (owner != pid || Class(h) != "#32770" || !Text(h).StartsWith("Welcome to")) return true;
            bool isLanguage = false;
            nint ok = 0;
            EnumChildWindows(h, (c, _) =>
            {
                var t = Text(c);
                if (t.Contains("Select Language")) isLanguage = true;
                if (Class(c) == "Button" && t == "OK") ok = c;
                return true;
            }, 0);
            if (isLanguage && ok != 0) { SendMessage(ok, 0x00F5 /* BM_CLICK */, 0, 0); done = true; }
            return true;
        }, 0);
        return done;
    }

    public static string Text(nint h) { var sb = new StringBuilder(512); GetWindowText(h, sb, sb.Capacity); return sb.ToString(); }
    public static string Class(nint h) { var sb = new StringBuilder(256); GetClassName(h, sb, sb.Capacity); return sb.ToString(); }
}
