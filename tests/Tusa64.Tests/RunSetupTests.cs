using System.Xml.Linq;
using Tusa64.Core;
using Tusa64.Input.Model;
using Tusa64.LiveSplit;
using Tusa64.Profiles;
using Tusa64.Project64;
using Tusa64.Services;

namespace Tusa64.Tests;

public class RunSetupTests
{
    // Setting ids declared in the startup block of the SM64 autosplitter LiveSplit lists for "Super Mario 64"
    // (SporyTike/LiveSplit.AutoSplitters, LiveSplit.SM64.asl). Anything else in the game file would be silently ignored.
    private static readonly string[] AslSettingIds =
    {
        "settingsStart", "launchStart", "menuStart", "settingsSplit", "starSplitOption", "courseSplit", "starSplit", "tenthSplit",
        "toadMipsSplit", "secretSplit", "miscSplitOption", "keySplit", "switchSplit", "enterCastleSplit", "enterBitdwSplit",
        "enterBitfsSplit", "enterBitsSplit", "settingsReset", "gameResetReset", "fileChangeReset", "gameVersion", "gameVerJP",
        "gameVerShindou", "gameVerUS", "gameVerEU",
    };

    private static GameDefinition Sm64()
    {
        var lib = new GameLibrary(TestEnv.Log);
        lib.Load(System.IO.Path.Combine(TestEnv.DataDir, "games"));
        return lib.Find("sm64")!;
    }

    [Fact]
    public void GameDataIsConsistentWithTheAutosplitter()
    {
        var g = Sm64();
        Assert.Equal("Super Mario 64", g.LiveSplit.AutoSplitter!.Name);
        Assert.Equal("Nintendo 64", g.LiveSplit.Platform);
        Assert.Equal(new[] { "USA / NTSC", "JPN / NTSC", "JPN / NTSC", "EUR / PAL" }, g.Regions.Select(r => r.SrcRegion));
        Assert.Equal(new[] { "US", "JP", "SH", "EU" }, g.Regions.Select(r => r.VersionId));
        var ids = g.LiveSplit.AutoSplitter.Settings.Keys
            .Concat(g.Regions.SelectMany(r => r.AutoSplitterSettings.Keys))
            .Concat(g.Categories.SelectMany(c => c.AutoSplitterSettings.Keys));
        Assert.All(ids, id => Assert.Contains(id, AslSettingIds));
        foreach (var r in g.Regions) // exactly one game version selected (the script checks JP first)
            Assert.Single(r.AutoSplitterSettings, kv => kv.Key.StartsWith("gameVer") && kv.Value);
        foreach (var c in g.Categories)
        {
            Assert.Equal(c.Splits.Count, c.SplitTriggers.Count);
            Assert.Equal("EMU", c.Variables["Platform"]);
            Assert.EndsWith("Grand Star", c.SplitTriggers[^1]);
            Assert.True(c.AutoSplitterSettings["keySplit"]);
            // Never the DDD/BitFS entry: it also fires when entering DDD for its star.
            Assert.False(c.AutoSplitterSettings.GetValueOrDefault("enterBitfsSplit"));
        }
        Assert.Equal(new[] { "No LBLJ", "LBLJ" }, g.Categories.Single(c => c.Id == "16star").Options.Single().Values);
    }

    [Fact]
    public void BuildsMetadataAndAutosplitterPerRegionAndCategory()
    {
        var g = Sm64();
        var c16 = g.Categories.Single(c => c.Id == "16star");
        var us = g.Regions.Single(r => r.VersionId == "US");
        var jp = g.Regions.Single(r => r.VersionId == "JP");

        var s = RunSetupBuilder.Build(g, us, c16, new Dictionary<string, string> { ["Route"] = "LBLJ" }, useAutoSplitter: true);
        Assert.Equal("Super Mario 64", s.GameName);
        Assert.Equal("16 Star", s.CategoryName);
        Assert.Equal("USA / NTSC", s.Region);
        Assert.Equal("EMU", s.Variables["Platform"]);
        Assert.Equal("LBLJ", s.Variables["Route"]);
        var a = s.AutoSplitter!;
        Assert.True(a.Start && a.Split && a.Reset);
        Assert.True(a.Settings["gameVerUS"]);
        Assert.False(a.Settings["gameVerJP"]);
        Assert.True(a.Settings["keySplit"]);
        Assert.True(a.Settings["launchStart"]);
        Assert.True(a.Settings["gameResetReset"]);
        Assert.False(a.Settings["enterBitsSplit"]);

        var s70 = RunSetupBuilder.Build(g, jp, g.Categories.Single(c => c.Id == "70star"), null, true);
        Assert.Equal("JPN / NTSC", s70.Region);
        Assert.True(s70.AutoSplitter!.Settings["gameVerJP"]);

        // Shindou and PAL: speedrun.com region and the autosplitter's own version switch, exactly one version on.
        foreach (var (id, region, setting) in new[] { ("SH", "JPN / NTSC", "gameVerShindou"), ("EU", "EUR / PAL", "gameVerEU") })
        {
            var r = RunSetupBuilder.Build(g, g.Regions.Single(x => x.VersionId == id), c16, null, true);
            Assert.Equal(region, r.Region);
            Assert.True(r.AutoSplitter!.Settings[setting]);
            Assert.Single(r.AutoSplitter.Settings, kv => kv.Key.StartsWith("gameVer") && kv.Key != "gameVersion" && kv.Value);
        }
        Assert.False(s70.AutoSplitter.Settings["gameVerUS"]);
        Assert.True(s70.AutoSplitter.Settings["enterBitsSplit"]);
        Assert.False(s70.Variables.ContainsKey("Route"));

        // Unknown option values fall back to the default; the autosplitter can be left alone.
        var plain = RunSetupBuilder.Build(g, us, c16, new Dictionary<string, string> { ["Route"] = "???" }, useAutoSplitter: false);
        Assert.Equal("No LBLJ", plain.Variables["Route"]);
        Assert.Null(plain.AutoSplitter);

        Assert.Equal("Super Mario 64 - 16 Star.lss", RunSetupBuilder.SplitsFileName(g, c16, null));
        Assert.Equal("Super Mario 64 - 16 Star (LBLJ).lss", RunSetupBuilder.SplitsFileName(g, c16, new Dictionary<string, string> { ["Route"] = "LBLJ" }));
    }

    [Fact]
    public void NewSplitsFileCarriesTheAutosplitterSettingsLiveSplitReads()
    {
        using var t = new TempDir();
        var g = Sm64();
        var c = g.Categories.Single(x => x.Id == "0star");
        var setup = RunSetupBuilder.Build(g, g.Regions[0], c, null, true);
        var path = t.File("s.lss");
        SplitsFile.Save(SplitsFile.Create(setup, c.Splits), path);

        var run = XDocument.Load(path).Root!;
        Assert.Equal("Super Mario 64", run.Element("GameName")!.Value);
        Assert.Equal("True", run.Element("Metadata")!.Element("Platform")!.Attribute("usesEmulator")!.Value);
        var asl = run.Element("AutoSplitterSettings")!;
        // Element order of LiveSplit.ScriptableAutoSplit's ComponentSettings.GetSettings.
        Assert.Equal(new[] { "Version", "ScriptPath", "Start", "Reset", "Split", "CustomSettings" }, asl.Elements().Select(e => e.Name.LocalName));
        Assert.Equal("1.5", asl.Element("Version")!.Value);
        Assert.All(asl.Element("CustomSettings")!.Elements(), e => Assert.Equal("bool", e.Attribute("type")!.Value));

        var read = SplitsFile.ReadAutoSplitter(path)!;
        Assert.True(read.Settings["keySplit"] && read.Settings["gameVerUS"] && read.Start);
        Assert.Empty(SplitsFile.RunSetupDifferences(path, setup));
    }

    [Fact]
    public void UpdatingAnExistingFileKeepsTimesAndForeignSettings()
    {
        using var t = new TempDir();
        var g = Sm64();
        var c = g.Categories.Single(x => x.Id == "16star");
        var path = t.File("old.lss");
        // A file as an older tool/user left it: other game name, no region, an extra variable, a PB and an extra ASL setting.
        var doc = SplitsFile.Create("SM64", "16 Star", c.Splits, variables: new Dictionary<string, string> { ["Custom"] = "x" });
        var seg = doc.Root!.Element("Segments")!.Elements("Segment").First();
        seg.Element("SplitTimes")!.Element("SplitTime")!.Add(new XElement("RealTime", "00:05:30.1230000"));
        seg.Element("BestSegmentTime")!.Add(new XElement("RealTime", "00:05:20.0000000"));
        doc.Root.Element("AttemptCount")!.Value = "42";
        doc.Root.Element("AutoSplitterSettings")!.Add(new XElement("Version", "1.5"), new XElement("ScriptPath", @"C:\my.asl"),
            new XElement("CustomSettings", new XElement("Setting", new XAttribute("id", "myOwn"), new XAttribute("type", "bool"), "True")));
        SplitsFile.Save(doc, path);

        var setup = RunSetupBuilder.Build(g, g.Regions.Single(r => r.VersionId == "JP"), c, new Dictionary<string, string> { ["Route"] = "LBLJ" }, true);
        var diffs = SplitsFile.RunSetupDifferences(path, setup);
        Assert.Contains(diffs, d => d.Field == "Juego" && d.Current == "SM64" && d.Wanted == "Super Mario 64");
        Assert.Contains(diffs, d => d.Field == "Región" && d.Wanted == "JPN / NTSC");
        Assert.Contains(diffs, d => d.Field == "Variable Route" && d.Wanted == "LBLJ");
        Assert.DoesNotContain(diffs, d => d.Field == "Variable Custom");
        var before = File.ReadAllText(path);
        Assert.Equal(before, File.ReadAllText(path)); // computing differences does not write

        SplitsFile.ApplyRunSetup(path, setup);
        Assert.Empty(SplitsFile.RunSetupDifferences(path, setup));
        var after = XDocument.Load(path).Root!;
        Assert.Equal("42", after.Element("AttemptCount")!.Value);
        var first = after.Element("Segments")!.Elements("Segment").First();
        Assert.Equal("00:05:30.1230000", first.Element("SplitTimes")!.Element("SplitTime")!.Element("RealTime")!.Value);
        Assert.Equal("00:05:20.0000000", first.Element("BestSegmentTime")!.Element("RealTime")!.Value);
        Assert.Equal(c.Splits, SplitsFile.Read(path).Segments);
        Assert.Equal("x", after.Element("Metadata")!.Element("Variables")!.Elements().Single(v => (string?)v.Attribute("name") == "Custom").Value);
        Assert.Equal(@"C:\my.asl", after.Element("AutoSplitterSettings")!.Element("ScriptPath")!.Value);
        var asl = SplitsFile.ReadAutoSplitter(path)!;
        Assert.True(asl.Settings["myOwn"]);
        Assert.True(asl.Settings["gameVerJP"]);
        Assert.False(asl.Settings["gameVerUS"]);
    }

    [Fact]
    public void ActivatesTheAutosplitterInSettingsCfg()
    {
        using var t = new TempDir();
        var cfg = t.File("settings.cfg");
        Assert.Null(LiveSplitInstallation.IsAutoSplitterActive(cfg, "Super Mario 64"));
        File.WriteAllText(cfg, "<?xml version=\"1.0\" encoding=\"UTF-8\"?><Settings version=\"1.8.37\"><RefreshRate>40</RefreshRate>" +
                               "<ActiveAutoSplitters><AutoSplitter>Other Game</AutoSplitter></ActiveAutoSplitters></Settings>");
        Assert.False(LiveSplitInstallation.IsAutoSplitterActive(cfg, "Super Mario 64"));
        LiveSplitInstallation.ActivateAutoSplitter(cfg, "Super Mario 64");
        LiveSplitInstallation.ActivateAutoSplitter(cfg, "Super Mario 64");
        Assert.True(LiveSplitInstallation.IsAutoSplitterActive(cfg, "Super Mario 64"));
        var root = XDocument.Load(cfg).Root!;
        Assert.Equal(new[] { "Other Game", "Super Mario 64" }, root.Element("ActiveAutoSplitters")!.Elements("AutoSplitter").Select(e => e.Value));
        Assert.Equal("40", root.Element("RefreshRate")!.Value);
        Assert.Equal("1.8.37", root.Attribute("version")!.Value);
    }

    private static byte[] Rom(uint crc1, uint crc2)
    {
        var h = new byte[0x1000];
        h[0] = 0x80; h[1] = 0x37; h[2] = 0x12; h[3] = 0x40;
        void U32(int o, uint v) { h[o] = (byte)(v >> 24); h[o + 1] = (byte)(v >> 16); h[o + 2] = (byte)(v >> 8); h[o + 3] = (byte)v; }
        U32(0x10, crc1); U32(0x14, crc2);
        System.Text.Encoding.ASCII.GetBytes("SUPER MARIO 64      ").CopyTo(h, 0x20);
        h[0x3E] = (byte)'J';
        return h;
    }

    [Fact]
    public void IdentifiesTheRegionOfARomInAnyByteOrder()
    {
        using var t = new TempDir();
        var g = Sm64();
        var jp = t.File("jp.z64");
        File.WriteAllBytes(jp, Rom(0x4EAA3D0E, 0x74757C24));
        var m = RunSetupBuilder.Identify(new[] { g }, jp)!;
        Assert.Equal("JP", m.Region.VersionId);
        Assert.False(m.CleanDump); // a fake ROM: the CRC says JP but the MD5 is not the clean dump's

        var swapped = File.ReadAllBytes(jp);
        for (int i = 0; i + 1 < swapped.Length; i += 2) (swapped[i], swapped[i + 1]) = (swapped[i + 1], swapped[i]);
        var v64 = t.File("jp.v64");
        File.WriteAllBytes(v64, swapped);
        Assert.Equal("JP", RunSetupBuilder.Identify(new[] { g }, v64, checkMd5: false)!.Region.VersionId);

        foreach (var (id, crc1, crc2) in new[] { ("SH", 0xD6FBA4A8u, 0x6326AA2Cu), ("EU", 0xA03CF036u, 0xBCC1C5D2u) })
        {
            var f = t.File(id + ".z64");
            File.WriteAllBytes(f, Rom(crc1, crc2));
            Assert.Equal(id, RunSetupBuilder.Identify(new[] { g }, f, checkMd5: false)!.Region.VersionId);
        }

        var other = t.File("x.z64");
        File.WriteAllBytes(other, Rom(1, 2));
        Assert.Null(RunSetupBuilder.Identify(new[] { g }, other));
    }

    private sealed class Probe : ISystemProbe
    {
        public Project64Install? Pj { get; set; }
        public LiveSplitInstall? Ls { get; set; }
        public bool LiveSplitRunning { get; set; }
        public Project64Install? FindProject64(string? d) => Pj;
        public LiveSplitInstall? FindLiveSplit(string? d) => Ls;
        public bool IsProject64Running() => false;
        public bool IsLiveSplitRunning() => LiveSplitRunning;
    }

    [Fact]
    public async Task ConfigureEverythingWritesTheRunSetupAndActivatesTheAutosplitter()
    {
        using var t = new TempDir();
        var host = new AppHost(TestEnv.Paths(t));
        await using var _ = host;
        var pjDir = t.File("Project64 3.0");
        Directory.CreateDirectory(Path.Combine(pjDir, "Config"));
        File.WriteAllText(Path.Combine(pjDir, "Config", "Project64.cfg"), "");
        Directory.CreateDirectory(Path.Combine(pjDir, "Plugin", "Input"));
        File.WriteAllText(Path.Combine(pjDir, "Plugin", "Input", "Project64-Input.dll"), "");
        var lsDir = t.File("LiveSplit");
        Directory.CreateDirectory(lsDir);
        var cfg = Path.Combine(lsDir, "settings.cfg");
        const string original = "<?xml version=\"1.0\" encoding=\"UTF-8\"?><Settings><ActiveAutoSplitters /></Settings>";
        File.WriteAllText(cfg, original);
        var probe = new Probe
        {
            Pj = new Project64Install(pjDir, Path.Combine(pjDir, "Project64.exe"), new Version(3, 0, 1, 5664), Project64Flavor.V3),
            Ls = new LiveSplitInstall(lsDir, Path.Combine(lsDir, "LiveSplit.exe"), "1.8.37"),
        };
        var (profile, _) = new QuickProfileBuilder(host.Games, host.ControllerDb).Build("sm64", "16star", new ControllerChoice(ControllerFamily.Keyboard, "Teclado"), "JP");
        profile = profile with { LiveSplit = profile.LiveSplit with { RunOptions = new() { ["Route"] = "LBLJ" } } };
        var svc = new ConfigureEverythingService(host, probe);

        var plan = svc.Plan(profile);
        Assert.EndsWith("Super Mario 64 - 16 Star (LBLJ).lss", plan.SplitsPath);
        Assert.Contains(plan.FileChanges, f => f.FilePath == cfg);
        Assert.Contains(plan.Checks, c => c.Name == "Autosplitter" && c.Message.Contains("llave"));
        Assert.Equal(original, File.ReadAllText(cfg)); // planning is read-only

        var outcome = svc.Apply(plan);
        Assert.True(outcome.Ready, string.Join("\n", outcome.Checks.Select(c => $"{c.Status} {c.Name}: {c.Message}")));
        Assert.True(LiveSplitInstallation.IsAutoSplitterActive(cfg, "Super Mario 64"));
        Assert.Contains(outcome.Checks, c => c.Name == "Verificación" && c.Message.Contains("JPN / NTSC"));
        Assert.True(SplitsFile.ReadAutoSplitter(plan.SplitsPath)!.Settings["gameVerJP"]);

        // Second run: nothing left to change for LiveSplit.
        var again = svc.Plan(profile);
        Assert.DoesNotContain(again.FileChanges, f => f.FilePath == cfg || f.FilePath == plan.SplitsPath);

        // US ROM chosen later: only the metadata/version settings of the same file change, never while LiveSplit could overwrite settings.cfg.
        probe.LiveSplitRunning = true;
        LiveSplitInstallation_Deactivate(cfg);
        var us = svc.Plan(profile with { VersionId = "US" });
        var change = us.FileChanges.Single(f => f.FilePath == plan.SplitsPath);
        Assert.Contains(change.Preview, l => l.StartsWith("Región: JPN / NTSC → USA / NTSC"));
        Assert.Contains(change.Preview, l => l.StartsWith("Autosplitter gameVerUS: False → True"));
        Assert.DoesNotContain(us.FileChanges, f => f.FilePath == cfg);
        Assert.Contains(us.Checks, c => c.Name == "Autosplitter" && c.Status == CheckStatus.Warning && c.Message.Contains("Cierra LiveSplit"));
    }

    private static void LiveSplitInstallation_Deactivate(string cfg) =>
        File.WriteAllText(cfg, "<?xml version=\"1.0\" encoding=\"UTF-8\"?><Settings><ActiveAutoSplitters /></Settings>");
}
