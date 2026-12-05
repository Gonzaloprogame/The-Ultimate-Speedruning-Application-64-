using System.Text;
using Tusa64.Core;
using Tusa64.Core.Platform;
using Tusa64.Input.Model;
using Tusa64.LiveSplit;
using Tusa64.Profiles;
using Tusa64.Project64;
using Tusa64.Services;

namespace Tusa64.Tests;

public class RdbDocumentTests
{
    // Same layout as the Project64.rdb shipped with Project64 1.6 (CRLF, Latin-1, comments, trailing spaces).
    internal const string Sample =
        "// ============ RDB v1.6 for PJ64 v1.6 GoodN64 v202b+ =====================\r\n" +
        "\r\n" +
        "[Meta] // Metadata: información\r\n" +
        "Author=Smiff\r\n" +
        "\r\n" +
        "[4EAA3D0E-74757C24-C:4A]\r\n" +
        "Good Name=Super Mario 64 (J) \r\n" +
        "Internal Name=SUPER MARIO 64\r\n" +
        "RDRAM Size=4\r\n" +
        "Counter Factor=2\r\n" +
        "Save Type=First Save Type\r\n" +
        "CPU Type=Recompiler\r\n" +
        "Self-modifying code Method=Cache\r\n" +
        "Use TLB=Yes\r\n" +
        "Linking=Global\r\n" +
        "Reg Cache=Yes\r\n" +
        "Use Large Buffer=No\r\n" +
        "Status=Compatible\r\n" +
        "Plugin Note=[video] missing dissolve effect (see GameFAQ)\r\n" +
        "Delay SI=No\r\n" +
        "SP Hack=No\r\n" +
        "Core Note=\r\n" +
        "\r\n" +
        "[635A2BFF-8B022326-C:45]\r\n" +
        "Good Name=Super Mario 64 (U) \r\n" +
        "Internal Name=SUPER MARIO 64\r\n" +
        "RDRAM Size=4\r\n" +
        "Counter Factor=2\r\n" +
        "Save Type=First Save Type\r\n" +
        "CPU Type=Recompiler\r\n" +
        "Self-modifying code Method=Cache\r\n" +
        "Use TLB=Yes\r\n" +
        "Linking=Global\r\n" +
        "Reg Cache=Yes\r\n" +
        "Use Large Buffer=No\r\n" +
        "Delay SI=No\r\n" +
        "SP Hack=No\r\n" +
        "Status=Compatible\r\n" +
        "Core Note=\r\n" +
        "\r\n";

    [Fact]
    public void RoundTripsByteForByte()
    {
        using var t = new TempDir();
        var bytes = Encoding.Latin1.GetBytes(Sample);
        File.WriteAllBytes(t.File("Project64.rdb"), bytes);
        RdbDocument.Load(t.File("Project64.rdb")).Save(t.File("out.rdb"));
        Assert.Equal(bytes, File.ReadAllBytes(t.File("out.rdb")));
    }

    [Fact]
    public void ChangesOnlyTheRequestedLines()
    {
        var doc = RdbDocument.Parse(Sample);
        Assert.Equal("Super Mario 64 (U)", doc.Get("635A2BFF-8B022326-C:45", "Good Name"));
        doc.Set("635A2BFF-8B022326-C:45", "Counter Factor", "1");
        doc.Set("635A2BFF-8B022326-C:45", "Audio Signal", "No");
        var expected = Sample
            .Replace("[635A2BFF-8B022326-C:45]\r\nGood Name=Super Mario 64 (U) \r\nInternal Name=SUPER MARIO 64\r\nRDRAM Size=4\r\nCounter Factor=2",
                     "[635A2BFF-8B022326-C:45]\r\nGood Name=Super Mario 64 (U) \r\nInternal Name=SUPER MARIO 64\r\nRDRAM Size=4\r\nCounter Factor=1")
            .Replace("Status=Compatible\r\nCore Note=\r\n\r\n", "Status=Compatible\r\nCore Note=\r\nAudio Signal=No\r\n\r\n");
        Assert.Equal(expected, doc.ToString());
        Assert.Equal("2", doc.Get("4EAA3D0E-74757C24-C:4A", "Counter Factor")); // other ROMs untouched
    }

    [Fact]
    public void AppendsMissingSections()
    {
        var doc = RdbDocument.Parse("[Meta]\r\nAuthor=x\r\n");
        doc.Set("11111111-22222222-C:45", "RDRAM Size", "8");
        Assert.Equal("[Meta]\r\nAuthor=x\r\n\r\n[11111111-22222222-C:45]\r\nRDRAM Size=8\r\n", doc.ToString());
    }
}

public class Project64v16Tests
{
    [Fact]
    public void FreshInstallDiffersFromTheGuideInFourSettings()
    {
        // Missing values use Project64 1.6's built-in defaults (verified in the executable): Basic Mode 1, Pause 1,
        // Remember Cheats 0, Default RDRAM Size 0x400000; everything else already matches the guide.
        var diffs = Project64v16.GlobalDifferences(new MemoryUserRegistry());
        Assert.Equal(new[] { "Basic Mode", "Pause emulation when window is not active", "Remember Cheats", "Default RDRAM Size" },
            diffs.Select(d => d.Setting.Name));
        Assert.Equal(0x800000, Project64v16.GlobalSettings.Single(s => s.Name == "Default RDRAM Size").Value.DWord);
    }

    [Fact]
    public void LimitFpsOffIsReported()
    {
        var reg = new MemoryUserRegistry();
        reg.Set(Project64v16.SubKey, "Limit FPS", RegValue.Dword(0));
        Assert.Contains(Project64v16.GlobalDifferences(reg), d => d.Setting.Name == "Limit FPS");
    }

    [Fact]
    public void RomDifferencesForStockSm64Entry()
    {
        var diffs = Project64v16.RomDifferences(RdbDocument.Parse(RdbDocumentTests.Sample), "635A2BFF-8B022326-C:45");
        Assert.Equal(new[] { "CPU Type", "RDRAM Size", "Counter Factor" }, diffs.Select(d => d.Setting.Key));
    }

    [Fact]
    public void RecognisesGuidePluginsByNameOrSignature()
    {
        using var t = new TempDir();
        File.WriteAllText(t.File("renamed.dll"), "MZ...GLideN64...LINK's %s v4.2...");
        File.WriteAllText(t.File("GLideN64.dll"), "MZ...GLideN64...");
        File.WriteAllText(t.File("audio.dll"), "LINK Azimer's Audio v0.70 WIP 10");
        Assert.True(Project64v16.Matches(Project64v16.LinkGlideN64, t.File("renamed.dll")));
        Assert.False(Project64v16.Matches(Project64v16.LinkGlideN64, t.File("GLideN64.dll")));
        Assert.True(Project64v16.Matches(Project64v16.Azimer, t.File("audio.dll")));
        Assert.Equal(Project64v16.Octomino, Project64v16.ControllerPlugins(ControllerFamily.DualSense)[0]);
        Assert.Equal(Project64v16.NRage183, Project64v16.ControllerPlugins(ControllerFamily.Generic)[0]);
        Assert.Equal(Project64v16.LunaDInput8, Project64v16.ControllerPlugins(ControllerFamily.Keyboard)[0]);
    }

    private sealed class Probe : ISystemProbe
    {
        public Project64Install? Pj { get; set; }
        public bool Running { get; set; }
        public Project64Install? FindProject64(string? d) => Pj;
        public LiveSplitInstall? FindLiveSplit(string? d) => null;
        public bool IsProject64Running() => Running;
        public bool IsLiveSplitRunning() => false;
    }

    private static string MakeRom(TempDir t)
    {
        var h = new byte[0x1000];
        h[0] = 0x80; h[1] = 0x37; h[2] = 0x12; h[3] = 0x40;
        new byte[] { 0x63, 0x5A, 0x2B, 0xFF, 0x8B, 0x02, 0x23, 0x26 }.CopyTo(h, 0x10);
        Encoding.ASCII.GetBytes("SUPER MARIO 64      ").CopyTo(h, 0x20);
        h[0x3E] = (byte)'E';
        var path = t.File("sm64.z64");
        File.WriteAllBytes(path, h);
        return path;
    }

    [Fact]
    public async Task ConfiguresProject64_16LikeTheGuideAndRestores()
    {
        using var t = new TempDir();
        var reg = new MemoryUserRegistry();
        var host = new AppHost(TestEnv.Paths(t), registry: reg);
        await using var _ = host;
        var dir = t.File("Project64 1.6");
        Directory.CreateDirectory(Path.Combine(dir, "Plugin"));
        foreach (var f in new[] { "GLideN64_LINK_4.2.dll", "AziAudio.dll", "octomino-sdl-input.dll", "octomino-sdl-input-wermi.dll", "Jabo_DInput.dll" })
            File.WriteAllText(Path.Combine(dir, "Plugin", f), "MZ");
        var gliPath = Path.Combine(dir, "Plugin", "GLideN64.ini");
        var gliBytes = Encoding.Latin1.GetBytes(GlideN64ConfigTests.WermiLegacy.Replace("[frameBufferEmulation]\r\nenable=0", "[frameBufferEmulation]\r\nenable=1"));
        File.WriteAllBytes(gliPath, gliBytes);
        var rdbPath = Path.Combine(dir, "Project64.rdb");
        var rdbBytes = Encoding.Latin1.GetBytes(RdbDocumentTests.Sample);
        File.WriteAllBytes(rdbPath, rdbBytes);
        reg.Set(Project64v16.DllSubKey, "Controller Dll", RegValue.Str("Jabo_DInput.dll"));
        var probe = new Probe { Pj = new Project64Install(dir, Path.Combine(dir, "Project64.exe"), new Version(1, 6), Project64Flavor.Legacy1x) };

        var (profile, _) = new QuickProfileBuilder(host.Games, host.ControllerDb)
            .Build("sm64", "16star", new ControllerChoice(ControllerFamily.DualSense, "DualSense", Guid.NewGuid(), 0x054C, 0x0CE6));
        profile = profile with { Project64 = profile.Project64 with { RomPath = MakeRom(t) } };
        var svc = new ConfigureEverythingService(host, probe);

        probe.Running = true;
        Assert.True(svc.Plan(profile).HasErrors); // never while Project64 is open
        probe.Running = false;

        var plan = svc.Plan(profile);
        Assert.DoesNotContain(plan.Checks, c => c.Name.StartsWith("Project64") && c.Status == CheckStatus.Error);
        Assert.Equal("635A2BFF-8B022326-C:45", plan.Pj64RomKey);
        var regChange = Assert.Single(plan.FileChanges, f => f.IsRegistry);
        Assert.Contains(regChange.Preview, l => l.StartsWith("Default RDRAM Size") && l.Contains("8388608"));
        Assert.Contains(regChange.Preview, l => l.Contains("Controller Dll") && l.Contains("octomino-sdl-input.dll"));
        Assert.Null(reg.Get(Project64v16.SubKey, "Basic Mode")); // plan is read-only
        Assert.Equal(rdbBytes, File.ReadAllBytes(rdbPath));
        var gliChange = Assert.Single(plan.FileChanges, f => f.FilePath == gliPath);
        Assert.Contains(gliChange.Preview, l => l.StartsWith("frameBufferEmulation\\enable: 1 → 0"));
        Assert.Equal(gliPath, plan.GlideN64IniPath);
        Assert.Equal(gliBytes, File.ReadAllBytes(gliPath));

        // Apply() also needs LiveSplit to report "Ready", so apply only the Project64 parts here (same backup call as Apply()).
        var backup = host.Backups.Create("test", new[] { rdbPath, gliPath }, plan.FileChanges.SelectMany(f => f.RegistryValues));
        foreach (var c in plan.FileChanges.Where(f => f.IsRegistry || f.FilePath == rdbPath || f.FilePath == gliPath)) c.Apply();

        Assert.Empty(Project64v16.GlobalDifferences(reg));
        Assert.Equal("GLideN64_LINK_4.2.dll", reg.Get(Project64v16.DllSubKey, "Graphics Dll")?.Text);
        Assert.Equal("AziAudio.dll", reg.Get(Project64v16.DllSubKey, "Audio Dll")?.Text);
        Assert.Equal("octomino-sdl-input.dll", reg.Get(Project64v16.DllSubKey, "Controller Dll")?.Text);
        var doc = RdbDocument.Load(rdbPath);
        Assert.Empty(Project64v16.RomDifferences(doc, "635A2BFF-8B022326-C:45"));
        Assert.Equal("8", doc.Get("635A2BFF-8B022326-C:45", "RDRAM Size"));
        Assert.Equal("1", doc.Get("635A2BFF-8B022326-C:45", "Counter Factor"));
        Assert.Equal("2", doc.Get("4EAA3D0E-74757C24-C:4A", "Counter Factor"));
        Assert.Empty(GlideN64Config.Differences(RdbDocument.Load(gliPath)));
        var verify = svc.Verify(plan).Where(r => r.Message.Contains("Project64") || r.Message.Contains("ROM") || r.Message.Contains("GLideN64")).ToList();
        Assert.Equal(3, verify.Count);
        Assert.All(verify, r => Assert.Equal(CheckStatus.Ok, r.Status));

        // Second plan: nothing left to change.
        var again = svc.Plan(profile);
        Assert.DoesNotContain(again.FileChanges, f => f.IsRegistry || f.FilePath == rdbPath || f.FilePath == gliPath);

        host.Backups.Restore(host.Backups.List().Single(b => b.Id == backup.Id));
        Assert.Equal(rdbBytes, File.ReadAllBytes(rdbPath));
        Assert.Equal(gliBytes, File.ReadAllBytes(gliPath));
        Assert.Null(reg.Get(Project64v16.SubKey, "Basic Mode"));
        Assert.Equal("Jabo_DInput.dll", reg.Get(Project64v16.DllSubKey, "Controller Dll")?.Text);
    }
}
