using System.IO.Compression;
using System.Text;
using Tusa64.Core;
using Tusa64.Core.Config;
using Tusa64.Input.Model;
using Tusa64.Installer;
using Tusa64.LiveSplit;
using Tusa64.Profiles;
using Tusa64.Project64;
using Tusa64.Services;

namespace Tusa64.Tests;

public class RomHeaderTests
{
    private static byte[] Header(uint crc1, uint crc2, string name, char country)
    {
        var h = new byte[0x40];
        h[0] = 0x80; h[1] = 0x37; h[2] = 0x12; h[3] = 0x40;
        void U32(int o, uint v) { h[o] = (byte)(v >> 24); h[o + 1] = (byte)(v >> 16); h[o + 2] = (byte)(v >> 8); h[o + 3] = (byte)v; }
        U32(0x10, crc1); U32(0x14, crc2);
        Encoding.ASCII.GetBytes(name.PadRight(20)).CopyTo(h, 0x20);
        h[0x3E] = (byte)country;
        return h;
    }

    [Theory]
    [InlineData(RomByteOrder.BigEndian)]
    [InlineData(RomByteOrder.ByteSwapped)]
    [InlineData(RomByteOrder.LittleEndian)]
    public void ReadsAllByteOrders(RomByteOrder order)
    {
        using var t = new TempDir();
        var be = Header(0x635A2BFF, 0x8B022326, "SUPER MARIO 64", 'E');
        var data = (byte[])be.Clone();
        for (int i = 0; i < data.Length; i += 4)
        {
            if (order == RomByteOrder.ByteSwapped) { (data[i], data[i + 1], data[i + 2], data[i + 3]) = (be[i + 1], be[i], be[i + 3], be[i + 2]); }
            if (order == RomByteOrder.LittleEndian) { (data[i], data[i + 1], data[i + 2], data[i + 3]) = (be[i + 3], be[i + 2], be[i + 1], be[i]); }
        }
        File.WriteAllBytes(t.File("rom.bin"), data);
        var before = File.ReadAllBytes(t.File("rom.bin"));
        var h = RomHeader.Read(t.File("rom.bin"));
        Assert.Equal(order, h.ByteOrder);
        Assert.Equal("635A2BFF-8B022326-C:45", h.RdbKey);
        Assert.Equal("SUPER MARIO 64", h.InternalName);
        Assert.Equal(before, File.ReadAllBytes(t.File("rom.bin"))); // never modified
    }

    [Theory]
    [InlineData(RomByteOrder.ByteSwapped)]
    [InlineData(RomByteOrder.LittleEndian)]
    public void Md5IsComputedInZ64OrderForEveryByteOrder(RomByteOrder order)
    {
        using var t = new TempDir();
        var be = new byte[200_004];
        Header(0x635A2BFF, 0x8B022326, "SUPER MARIO 64", 'E').CopyTo(be, 0);
        new Random(7).NextBytes(be.AsSpan(0x40));
        var data = (byte[])be.Clone();
        for (int i = 0; i < data.Length; i += 4)
        {
            if (order == RomByteOrder.ByteSwapped) { (data[i], data[i + 1], data[i + 2], data[i + 3]) = (be[i + 1], be[i], be[i + 3], be[i + 2]); }
            if (order == RomByteOrder.LittleEndian) { (data[i], data[i + 1], data[i + 2], data[i + 3]) = (be[i + 3], be[i + 2], be[i + 1], be[i]); }
        }
        File.WriteAllBytes(t.File("a.z64"), be);
        File.WriteAllBytes(t.File("b.rom"), data);
        var expected = Convert.ToHexString(System.Security.Cryptography.MD5.HashData(be)).ToLowerInvariant();
        Assert.Equal(expected, RomHeader.Md5BigEndian(t.File("a.z64")));
        Assert.Equal(expected, RomHeader.Md5BigEndian(t.File("b.rom")));
    }

    [Fact]
    public void RejectsNonRom()
    {
        using var t = new TempDir();
        File.WriteAllBytes(t.File("x.bin"), new byte[0x40]);
        Assert.Throws<InvalidDataException>(() => RomHeader.Read(t.File("x.bin")));
    }
}

public class Project64InstallTests
{
    [Fact]
    public void FlavorFromVersion()
    {
        Assert.Equal(Project64Flavor.Legacy1x, Project64Installation.FlavorFor(new Version(1, 6)));
        Assert.Equal(Project64Flavor.V2, Project64Installation.FlavorFor(new Version(2, 3, 2)));
        Assert.Equal(Project64Flavor.V3, Project64Installation.FlavorFor(new Version(3, 0, 1, 5664)));
        Assert.Equal(Project64Flavor.V4Dev, Project64Installation.FlavorFor(new Version(4, 0)));
    }

    [Fact]
    public void PluginKeysAndListing()
    {
        using var t = new TempDir();
        Directory.CreateDirectory(Path.Combine(t.Path, "Plugin", "GFX"));
        File.WriteAllText(Path.Combine(t.Path, "Plugin", "GFX", "Jabo_Direct3D8.dll"), "");
        var install = new Project64Install(t.Path, Path.Combine(t.Path, "Project64.exe"), new Version(3, 0, 1), Project64Flavor.V3);
        Assert.Equal(new[] { @"GFX\Jabo_Direct3D8.dll" }, Project64Config.ListPlugins(install, PluginKind.Graphics));
        var cfg = new Project64Config(new IniDocument());
        Assert.Equal(@"Input\Project64-Input.dll", cfg.GetPlugin(PluginKind.Controller));
        cfg.SetPlugin(PluginKind.Graphics, @"GFX\Jabo_Direct3D8.dll", "test");
        Assert.Equal(@"GFX\Jabo_Direct3D8.dll", cfg.Document.Get("Plugin", "Graphics Dll"));
    }
}

public class ProfileStoreTests
{
    [Fact]
    public void CrudImportExport()
    {
        using var t = new TempDir();
        var store = new ProfileStore(t.File("profiles"), TestEnv.Log);
        var dev = Guid.NewGuid();
        var p = store.Save(new SpeedrunProfile
        {
            Name = "SM64 16", GameId = "sm64", VersionId = "US", CategoryId = "16star",
            Project64 = new Project64ProfileSettings { RomPath = @"C:\roms\sm64.z64" },
            Controller = ProfileFactory.KeyboardDefault() with { DeviceInstanceGuid = dev },
        });
        Assert.Single(store.List());
        var loaded = store.Get(p.Id)!;
        Assert.Equal(InputBinding.KeyCode(0x2D), loaded.Controller.Get(N64Control.A));

        store.Export(loaded, t.File("export" + ProfileStore.ExportExtension));
        var json = File.ReadAllText(t.File("export" + ProfileStore.ExportExtension));
        Assert.DoesNotContain("sm64.z64", json); // machine paths stripped
        var imported = store.Import(t.File("export" + ProfileStore.ExportExtension));
        Assert.NotEqual(p.Id, imported.Id);
        Assert.Null(imported.Controller.DeviceInstanceGuid);
        Assert.Equal(2, store.List().Count);

        store.Duplicate(p.Id, "copia");
        store.Delete(p.Id);
        Assert.Equal(2, store.List().Count);
        Assert.Throws<ArgumentException>(() => store.Get("../evil"));
    }
}

public class InstallerTests
{
    [Fact]
    public void ParsesGitHubReleaseWithDigest()
    {
        const string json = """
        { "tag_name": "1.8.37", "name": "LiveSplit 1.8.37", "html_url": "https://github.com/LiveSplit/LiveSplit/releases/tag/1.8.37",
          "assets": [
            { "name": "LiveSplit_1.8.37.zip", "browser_download_url": "https://github.com/LiveSplit/LiveSplit/releases/download/1.8.37/LiveSplit_1.8.37.zip", "size": 10, "digest": "sha256:abc123" },
            { "name": "source.tar.gz", "browser_download_url": "https://x/y", "size": 5 } ] }
        """;
        var r = GitHubReleaseResolver.Parse(json);
        var a = GitHubReleaseResolver.PickAsset(r, "^LiveSplit_[0-9.]+\\.zip$")!;
        Assert.Equal("LiveSplit_1.8.37.zip", a.Name);
        Assert.Equal("abc123", a.Sha256);
    }

    [Fact]
    public void VerificationRejectsMismatchAndDeletesFile()
    {
        using var t = new TempDir();
        var f = t.File("tool.zip");
        File.WriteAllText(f, "hello");
        const string sha = "2cf24dba5fb0a30e26e83b2ac5b9e29e1b161e5c1fa7425e73043362938b9824";
        Assert.True(InstallService.VerifyLocalFile(f, "sha256:" + sha, null).Verified);
        Assert.False(InstallService.VerifyLocalFile(f, null, null).Verified);
        Assert.Throws<DownloadVerificationException>(() => InstallService.VerifyLocalFile(f, "deadbeef", null));
        Assert.False(File.Exists(f));
    }

    [Fact]
    public void ExtractionIsSafe()
    {
        using var t = new TempDir();
        var zipPath = t.File("a.zip");
        using (var z = ZipFile.Open(zipPath, ZipArchiveMode.Create))
        {
            using (var w = new StreamWriter(z.CreateEntry("LiveSplit/LiveSplit.exe").Open())) w.Write("exe");
        }
        var svc = new InstallService(new HttpClient(), t.File("dl"), TestEnv.Log);
        svc.ExtractZip(zipPath, t.File("out"));
        Assert.True(File.Exists(Path.Combine(t.File("out"), "LiveSplit", "LiveSplit.exe")));
        Assert.Throws<IOException>(() => svc.ExtractZip(zipPath, t.File("out"))); // non-empty target

        var evil = t.File("evil.zip");
        using (var z = ZipFile.Open(evil, ZipArchiveMode.Create))
        {
            using (var w = new StreamWriter(z.CreateEntry("../escape.txt").Open())) w.Write("x");
        }
        Assert.Throws<IOException>(() => svc.ExtractZip(evil, t.File("out2")));
        Assert.False(File.Exists(t.File("escape.txt")));
    }

    [Fact]
    public async Task RefusesPlainHttp()
    {
        using var t = new TempDir();
        var svc = new InstallService(new HttpClient(), t.Path, TestEnv.Log);
        await Assert.ThrowsAsync<DownloadVerificationException>(() => svc.DownloadAsync("http://example.com/a.zip", "a.zip", null, null));
    }
}

public class ConfigureEverythingTests
{
    private sealed class FakeProbe : ISystemProbe
    {
        public Project64Install? Pj { get; set; }
        public LiveSplitInstall? Ls { get; set; }
        public bool Pj64Running { get; set; }
        public Project64Install? FindProject64(string? d) => Pj;
        public LiveSplitInstall? FindLiveSplit(string? d) => Ls;
        public bool IsProject64Running() => Pj64Running;
        public bool IsLiveSplitRunning() => false;
    }

    private static (AppHost host, FakeProbe probe, string cfg) Setup(TempDir t)
    {
        var host = new AppHost(TestEnv.Paths(t));
        var pjDir = t.File("Project64 3.0");
        Directory.CreateDirectory(Path.Combine(pjDir, "Config"));
        Directory.CreateDirectory(Path.Combine(pjDir, "Plugin", "Input"));
        File.WriteAllText(Path.Combine(pjDir, "Plugin", "Input", "Project64-Input.dll"), "");
        var cfg = Path.Combine(pjDir, "Config", "Project64.cfg");
        File.WriteAllText(cfg, "[Plugin]\r\nGraphics Dll=GFX\\Project64-Video.dll\r\n");
        var probe = new FakeProbe
        {
            Pj = new Project64Install(pjDir, Path.Combine(pjDir, "Project64.exe"), new Version(3, 0, 1, 5664), Project64Flavor.V3),
            Ls = new LiveSplitInstall(t.File("LiveSplit"), t.File("LiveSplit/LiveSplit.exe"), "1.8.37"),
        };
        return (host, probe, cfg);
    }

    [Fact]
    public async Task ThreeChoicesProduceAWorkingConfiguration()
    {
        using var t = new TempDir();
        var (host, probe, cfg) = Setup(t);
        await using var _ = host;
        var builder = new QuickProfileBuilder(host.Games, host.ControllerDb);
        var (profile, warnings) = builder.Build("sm64", "16star",
            new ControllerChoice(ControllerFamily.DualShock4, "Wireless Controller", Guid.NewGuid(), 0x054C, 0x09CC));
        Assert.Empty(warnings);

        var svc = new ConfigureEverythingService(host, probe);
        var plan = svc.Plan(profile);
        Assert.False(plan.HasErrors, string.Join("\n", plan.Checks.Select(c => $"{c.Status} {c.Name}: {c.Message}")));
        Assert.Contains(plan.Checks, c => c.Name == "Project64" && c.Status == CheckStatus.Warning); // 1.6 recommended for SM64
        Assert.Equal(2, plan.FileChanges.Count); // Project64.cfg + new splits
        Assert.Equal("[Plugin]\r\nGraphics Dll=GFX\\Project64-Video.dll\r\n", File.ReadAllText(cfg)); // plan is read-only

        var outcome = svc.Apply(plan);
        Assert.True(outcome.Ready, string.Join("\n", outcome.Checks.Select(c => $"{c.Status} {c.Name}: {c.Message}")));
        Assert.Contains(@"Controller Dll=Input\Project64-Input.dll", File.ReadAllText(cfg));
        Assert.Contains(@"[Input\Controller 1]", File.ReadAllText(cfg));
        Assert.Equal(3, SplitsFile.Read(plan.SplitsPath).Segments.Count);
        Assert.Contains(outcome.Checks, c => c.Name == "AutoStop" && c.Message.StartsWith("Simulación"));

        // Restore puts everything back.
        host.Backups.Restore(host.Backups.List().Single(b => b.Id == outcome.BackupId));
        Assert.Equal("[Plugin]\r\nGraphics Dll=GFX\\Project64-Video.dll\r\n", File.ReadAllText(cfg));
        Assert.False(File.Exists(plan.SplitsPath));
    }

    [Fact]
    public async Task RefusesWhileProject64IsRunningAndWithoutTools()
    {
        using var t = new TempDir();
        var (host, probe, cfg) = Setup(t);
        await using var _ = host;
        var (profile, _) = new QuickProfileBuilder(host.Games, host.ControllerDb)
            .Build("sm64", "70star", new ControllerChoice(ControllerFamily.Keyboard, "Teclado"));
        probe.Pj64Running = true;
        var svc = new ConfigureEverythingService(host, probe);
        var plan = svc.Plan(profile);
        Assert.True(plan.HasErrors);
        Assert.False(svc.Apply(plan).Ready);
        Assert.DoesNotContain("Input", File.ReadAllText(cfg));

        probe.Pj = null; probe.Ls = null; probe.Pj64Running = false;
        var plan2 = svc.Plan(profile);
        Assert.Contains(plan2.Checks, c => c.Name == "Project64" && c.Status == CheckStatus.Error);
        Assert.Contains(plan2.Checks, c => c.Name == "LiveSplit" && c.Status == CheckStatus.Error);
    }

    [Fact]
    public async Task LegacyProject64IsNeverModified()
    {
        using var t = new TempDir();
        var (host, probe, cfg) = Setup(t);
        await using var _ = host;
        probe.Pj = probe.Pj! with { Version = new Version(1, 6), Flavor = Project64Flavor.Legacy1x };
        var (profile, _) = new QuickProfileBuilder(host.Games, host.ControllerDb)
            .Build("sm64", "120star", new ControllerChoice(ControllerFamily.Keyboard, "Teclado"));
        var plan = new ConfigureEverythingService(host, probe).Plan(profile);
        Assert.DoesNotContain(plan.FileChanges, f => f.FilePath == cfg);
        Assert.Contains(plan.Checks, c => c.Name == "Controles" && c.Status == CheckStatus.Warning);
        Assert.DoesNotContain(plan.Checks, c => c.Name == "Project64" && c.Status == CheckStatus.Warning && c.Message.Contains("recomienda"));
    }

    [Fact]
    public async Task WrongRomIsRejected()
    {
        using var t = new TempDir();
        var (host, probe, _) = Setup(t);
        await using var __ = host;
        var rom = t.File("other.z64");
        var h = new byte[0x40]; h[0] = 0x80; h[1] = 0x37; h[2] = 0x12; h[3] = 0x40; h[0x10] = 1;
        File.WriteAllBytes(rom, h);
        var (profile, _) = new QuickProfileBuilder(host.Games, host.ControllerDb)
            .Build("sm64", "16star", new ControllerChoice(ControllerFamily.Keyboard, "Teclado"));
        profile = profile with { Project64 = profile.Project64 with { RomPath = rom } };
        var plan = new ConfigureEverythingService(host, probe).Plan(profile);
        Assert.Contains(plan.Checks, c => c.Name == "ROM" && c.Status == CheckStatus.Error);
    }
}
