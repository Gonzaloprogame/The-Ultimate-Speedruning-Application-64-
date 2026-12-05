using Tusa64.Core.Backup;
using Tusa64.Core.Json;
using Tusa64.Core.Logging;
using Tusa64.Core.Platform;
using Tusa64.Services;

namespace Tusa64.Tests;

public class AutoStopSelfTestTests
{
    private const string Root = @"Software\N64 Emulation";

    private static MemoryUserRegistry Pj64Registry()
    {
        var reg = new MemoryUserRegistry();
        reg.Set(Root + @"\Project64 Version 1.6", "Basic Mode", RegValue.Dword(0));
        reg.Set(Root + @"\Project64 Version 1.6", "Recent Rom 0", RegValue.Str(@"C:\roms\sm64.z64"));
        reg.Set(Root + @"\Project64 Version 1.6\Dll", "Graphics Dll", RegValue.Str("GLideN64.dll"));
        reg.Set(Root + @"\Project64 Version 1.6\Rom Browser", "Widths", new RegValue(RegValueKind.Binary, Bytes: new byte[] { 1, 2, 3 }));
        reg.Set(@"Software\Other", "Keep", RegValue.Dword(7));
        return reg;
    }

    [Fact]
    public void RegistryTreeIsPutBackExactly()
    {
        var reg = Pj64Registry();
        var snap = RegistryTreeSnapshot.Capture(reg, Root);
        Assert.Equal(4, snap.ValueCount);

        // What a Project64 run does: recent ROM list, a changed setting, new keys.
        reg.Set(Root + @"\Project64 Version 1.6", "Recent Rom 0", RegValue.Str(@"C:\Temp\tusa64-autostop-selftest.z64"));
        reg.Set(Root + @"\Project64 Version 1.6", "Recent Rom 1", RegValue.Str(@"C:\roms\sm64.z64"));
        reg.Set(Root + @"\Project64 Version 1.6", "Basic Mode", RegValue.Str("wrong kind"));
        reg.Delete(Root + @"\Project64 Version 1.6\Dll", "Graphics Dll");
        reg.Set(Root + @"\Project64 Version 1.6\Rom Browser", "Widths", new RegValue(RegValueKind.Binary, Bytes: new byte[] { 9 }));
        reg.Set(Root + @"\Project64 Version 1.6\Cheats\TUSA64", "x", RegValue.Dword(1));
        reg.Set(@"Software\Other", "Keep", RegValue.Dword(8));   // outside the tree: not ours to restore

        var report = snap.Restore(reg);

        Assert.Equal(4, report.ValuesRestored);
        Assert.Equal(1, report.ValuesDeleted);
        Assert.Equal(1, report.KeysDeleted);
        Assert.Equal(RegValue.Dword(0), reg.Get(Root + @"\Project64 Version 1.6", "Basic Mode"));
        Assert.Equal(RegValue.Str(@"C:\roms\sm64.z64"), reg.Get(Root + @"\Project64 Version 1.6", "Recent Rom 0"));
        Assert.Null(reg.Get(Root + @"\Project64 Version 1.6", "Recent Rom 1"));
        Assert.Equal(RegValue.Str("GLideN64.dll"), reg.Get(Root + @"\Project64 Version 1.6\Dll", "Graphics Dll"));
        Assert.Equal(new byte[] { 1, 2, 3 }, reg.Get(Root + @"\Project64 Version 1.6\Rom Browser", "Widths")!.Bytes);
        Assert.DoesNotContain("Cheats", reg.GetSubKeyNames(Root + @"\Project64 Version 1.6"));
        Assert.Equal(RegValue.Dword(8), reg.Get(@"Software\Other", "Keep"));
        Assert.True(snap.Restore(reg).NothingChanged);
    }

    [Fact]
    public void ATreeThatDidNotExistIsRemovedAgain()
    {
        var reg = new MemoryUserRegistry();
        var snap = RegistryTreeSnapshot.Capture(reg, Root);
        Assert.False(snap.Existed);
        reg.Set(Root + @"\Project64 Version 1.6", "Language", RegValue.Str("English"));
        Assert.Equal(1, snap.Restore(reg).KeysDeleted);
        Assert.Null(reg.GetValueNames(Root));
    }

    [Fact]
    public void BackupWithRegistryTreesSurvivesTheManifestAndRestores()
    {
        var dir = Path.Combine(Path.GetTempPath(), "tusa64-selftest-" + Guid.NewGuid().ToString("N"));
        try
        {
            var reg = Pj64Registry();
            var pj64 = Path.Combine(dir, "pj64");
            Directory.CreateDirectory(pj64);
            var rdb = Path.Combine(pj64, "Project64.rdb");
            File.WriteAllText(rdb, "[original]");
            var backups = new BackupService(Path.Combine(dir, "backups"), new LogHub("t"), reg);
            var set = backups.Create(AutoStopSelfTest.BackupLabel, new[] { rdb }, Array.Empty<(string, string)>(), AutoStopSelfTest.RegistryTrees);

            File.WriteAllText(rdb, "[changed]");
            reg.Set(Root + @"\Project64 Version 1.6\Rom Browser", "Widths", RegValue.Dword(0));
            reg.Set(@"Software\JaboSoft\Project64 DLL\Direct3D8 1.6", "Resolution", RegValue.Dword(3));

            // As after a crash: the set comes back from its manifest on disk.
            var loaded = Assert.Single(backups.List());
            Assert.Equal(2, loaded.RegistryTrees.Count);
            backups.Restore(loaded);

            Assert.Equal("[original]", File.ReadAllText(rdb));
            Assert.Equal(new byte[] { 1, 2, 3 }, reg.Get(Root + @"\Project64 Version 1.6\Rom Browser", "Widths")!.Bytes);
            Assert.Null(reg.GetValueNames(@"Software\JaboSoft"));

            backups.Delete(loaded);
            Assert.Empty(backups.List());
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
    }

    [Fact]
    public void FolderGuardBacksUpConfigurationAndRemovesOnlyNewFiles()
    {
        var dir = Path.Combine(Path.GetTempPath(), "tusa64-guard-" + Guid.NewGuid().ToString("N"));
        try
        {
            string P(string rel) => Path.Combine(dir, rel.Replace('\\', Path.DirectorySeparatorChar));
            foreach (var f in new[] { "Project64.exe", "Project64.rdb", "Project64.cache", @"Config\Project64.cfg", @"Plugin\NRage.ini",
                                      @"Plugin\Jabo_Direct3D8.dll", @"Save\SUPER MARIO 64.eep", "my notes.txt" })
            {
                Directory.CreateDirectory(Path.GetDirectoryName(P(f))!);
                File.WriteAllText(P(f), f);
                File.SetCreationTimeUtc(P(f), DateTime.UtcNow.AddDays(-1));
            }
            var guard = Project64FolderGuard.Capture(dir);
            Assert.Equal(new[] { "Project64.cache", "Project64.rdb", @"Config\Project64.cfg", @"Plugin\NRage.ini" }.Select(P).OrderBy(x => x),
                         guard.FilesToBackUp.OrderBy(x => x));

            var start = DateTime.UtcNow;
            File.WriteAllText(P(@"Save\TUSA64 SELFTEST.eep"), "new");
            File.WriteAllText(P("my notes.txt"), "edited by the user meanwhile");
            File.SetLastWriteTimeUtc(P("my notes.txt"), DateTime.UtcNow.AddMinutes(1));   // coarse file system clocks
            var removed = guard.RemoveNewFiles(start);

            Assert.Equal(new[] { P(@"Save\TUSA64 SELFTEST.eep") }, removed);
            Assert.True(File.Exists(P(@"Save\SUPER MARIO 64.eep")));
            Assert.Equal(new[] { "my notes.txt" }, guard.ChangedFilesNotBackedUp());
            Assert.Equal("edited by the user meanwhile", File.ReadAllText(P("my notes.txt")));   // reported, never touched
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
    }

    [Fact]
    public void JudgePassesOnlyForASingleStopDuringTheSixteenStarGrab()
    {
        var j = new SelfTestJudge();
        j.Start();
        foreach (var step in new uint[] { 1, 2, 3, 3, 4, 5 }) Assert.Equal(SelfTestVerdict.Pending, j.Observe(step, 0));
        Assert.Equal(SelfTestVerdict.Passed, j.Observe(5, 1));
        Assert.Equal(SelfTestVerdict.Passed, j.Observe(1, 1));   // next cycle starting: still one stop
    }

    [Fact]
    public void JudgeFailsWhenItStopsWithFifteenStars()
    {
        var j = new SelfTestJudge();
        j.Start();
        j.Observe(2, 0);
        Assert.Equal(SelfTestVerdict.Failed, j.Observe(3, 1));
        Assert.Contains("15 estrellas", j.FailureMessage);
    }

    [Fact]
    public void JudgeFailsWhenItNeverStops()
    {
        var j = new SelfTestJudge();
        j.Start();
        foreach (var step in new uint[] { 2, 3, 4, 5 }) j.Observe(step, 0);
        Assert.Equal(SelfTestVerdict.Failed, j.Observe(1, 0));
        Assert.Contains("16 estrellas", j.FailureMessage);
    }

    [Fact]
    public void RegValuesOfEveryKindRoundTripThroughJson()
    {
        var values = new[]
        {
            RegValue.Dword(-1), RegValue.Str("x"), new RegValue(RegValueKind.ExpandString, Text: "%TEMP%"),
            new RegValue(RegValueKind.QWord, QWord: long.MaxValue), new RegValue(RegValueKind.Binary, Bytes: new byte[] { 0, 255 }),
            new RegValue(RegValueKind.MultiString, Lines: new[] { "a", "b" }),
        };
        var path = Path.Combine(Path.GetTempPath(), "tusa64-regvalues-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            JsonDefaults.Save(path, values);
            var back = JsonDefaults.Load<RegValue[]>(path)!;
            Assert.All(values.Zip(back), p => Assert.True(p.First.SameAs(p.Second), p.First.ToString()));
        }
        finally { File.Delete(path); }
    }
}
