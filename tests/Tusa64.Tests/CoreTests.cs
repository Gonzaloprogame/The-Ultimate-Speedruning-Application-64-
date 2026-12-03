using Tusa64.Core.Backup;
using Tusa64.Core.Config;
using Tusa64.Core.Json;

namespace Tusa64.Tests;

public class IniDocumentTests
{
    private const string Sample = "; comment\r\n[Settings]\r\nAuto Start=1\r\n\r\n[Plugin]\r\nGraphics Dll=GFX\\Jabo_Direct3D8.dll\r\n[Input\\Controller 1]\r\nButtonA={6F1D2B61-D5A0-11CF-BFC7-444553540000} 2D 0 5\r\n";

    [Fact]
    public void RoundTripIsLossless() => Assert.Equal(Sample, IniDocument.Parse(Sample).ToString());

    [Fact]
    public void GetIsCaseInsensitiveAndSupportsBackslashSections()
    {
        var ini = IniDocument.Parse(Sample);
        Assert.Equal(@"GFX\Jabo_Direct3D8.dll", ini.Get("plugin", "graphics dll"));
        Assert.StartsWith("{6F1D2B61", ini.Get(@"Input\Controller 1", "ButtonA"));
    }

    [Fact]
    public void SetOnlyTouchesTargetKey()
    {
        var ini = IniDocument.Parse(Sample);
        ini.Set("Plugin", "Controller Dll", @"Input\Project64-Input.dll");
        ini.Set("Settings", "Auto Start", "0");
        ini.Set("New Section", "Key", "V");
        var text = ini.ToString();
        Assert.Contains("; comment", text);
        Assert.Contains("Auto Start=0", text);
        Assert.Contains(@"Controller Dll=Input\Project64-Input.dll", text);
        Assert.Contains("[New Section]\r\nKey=V", text);
        // Inserted right after the last key of its section, before the next section.
        Assert.True(text.IndexOf("Controller Dll", StringComparison.Ordinal) < text.IndexOf(@"[Input\Controller 1]", StringComparison.Ordinal));
    }

    [Fact]
    public void PreservesUnixNewlines()
    {
        var ini = IniDocument.Parse("[A]\nx=1\n");
        ini.Set("A", "y", "2");
        Assert.Equal("[A]\nx=1\ny=2\n", ini.ToString());
    }
}

public class BackupServiceTests
{
    [Fact]
    public void BackupAndRestoreRecoversContentAndDeletesNewFiles()
    {
        using var t = new TempDir();
        var svc = new BackupService(t.File("backups"), TestEnv.Log);
        var existing = t.File("Project64.cfg");
        var created = t.File("new.lss");
        File.WriteAllText(existing, "original");
        var set = svc.Create("test", new[] { existing, created });

        File.WriteAllText(existing, "modified");
        File.WriteAllText(created, "new");
        svc.Restore(svc.List().Single());

        Assert.Equal("original", File.ReadAllText(existing));
        Assert.False(File.Exists(created));
        Assert.Equal(2, set.Entries.Count);
    }

    [Fact]
    public void CorruptedBackupIsRejected()
    {
        using var t = new TempDir();
        var svc = new BackupService(t.File("backups"), TestEnv.Log);
        var f = t.File("a.cfg");
        File.WriteAllText(f, "x");
        var set = svc.Create("c", new[] { f });
        File.WriteAllText(Path.Combine(set.Directory, set.Entries[0].BackupFile!), "tampered");
        Assert.Throws<InvalidDataException>(() => svc.Restore(set));
    }
}

public class JsonTests
{
    private sealed record Holder(uint Address, uint? Optional);

    [Fact]
    public void HexAddressesRoundTrip()
    {
        var json = JsonDefaults.Serialize(new Holder(0x8033B170, null));
        Assert.Contains("0x8033B170", json);
        var back = JsonDefaults.Deserialize<Holder>("{ \"address\": \"0x8032DDF8\", \"optional\": 5 }")!;
        Assert.Equal(0x8032DDF8u, back.Address);
        Assert.Equal(5u, back.Optional);
    }
}
