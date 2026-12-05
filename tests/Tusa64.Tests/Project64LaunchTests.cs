using Tusa64.Project64;
using Xunit;

namespace Tusa64.Tests;

public class Project64LaunchTests
{
    private const string Rom = @"C:\Juegos\N64\Super Mario 64 (USA).z64";

    private static Project64Install Install(Version? v) =>
        new(@"C:\Emus\Project64 1.6", @"C:\Emus\Project64 1.6\Project64.exe", v, Project64Installation.FlavorFor(v));

    [Fact]
    public void Project64_16_GetsTheRawPathWithoutQuotes() =>
        Assert.Equal(Rom, Project64Installation.BuildArguments(Install(new Version(1, 6, 0, 0)), Rom));

    [Fact]
    public void UnknownVersionWithoutConfigFileIsTreatedLike16() =>
        Assert.Equal(Rom, Project64Installation.BuildArguments(Install(null), Rom));

    [Theory]
    [InlineData(1, 7)]
    [InlineData(2, 3)]
    [InlineData(3, 0)]
    [InlineData(4, 0)]
    public void NewerVersionsGetAQuotedPath(int major, int minor) =>
        Assert.Equal("\"" + Rom + "\"", Project64Installation.BuildArguments(Install(new Version(major, minor, 0, 0)), Rom));

    [Fact]
    public void PathWithoutSpacesIsNeverQuoted() =>
        Assert.Equal(@"C:\roms\sm64.z64", Project64Installation.BuildArguments(Install(new Version(3, 0, 1, 0)), @"C:\roms\sm64.z64"));

    [Fact]
    public void NoRomMeansNoArguments() =>
        Assert.Equal("", Project64Installation.BuildArguments(Install(new Version(1, 6, 0, 0)), null));

    [Fact]
    public void DetectsInstallsUnderProgramFiles()
    {
        var roots = new[] { "/pf", "/pf86" };
        Assert.True(Project64Installation.IsUnderProgramFiles("/pf86/Project64 1.6", roots));
        Assert.False(Project64Installation.IsUnderProgramFiles("/emus/Project64 1.6", roots));
        Assert.False(Project64Installation.IsUnderProgramFiles("/pf86x/Project64", roots));
    }

    [Fact]
    public void Project64_16WithoutVersionResourceIsIdentifiedByItsHash()
    {
        // The real 1.6 exe (ASPack, no VERSIONINFO) is checked in CI; here: the table and an unknown file.
        var v16 = Project64Installation.KnownExecutables["8D7D373D024206F7513721B320EF3359B885AA6EA73DC2C14B3A42F0C099BE2B"];
        Assert.True(Project64v16.Applies(Install(v16)));

        var dir = Path.Combine(Path.GetTempPath(), "tusa64-pj-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            File.WriteAllBytes(Path.Combine(dir, "Project64.exe"), new byte[] { 0x4D, 0x5A, 1, 2, 3 });
            var install = Project64Installation.FromDirectory(dir)!;
            Assert.Null(install.Version);
            Assert.False(Project64v16.Applies(install));
        }
        finally { Directory.Delete(dir, true); }
    }
}
