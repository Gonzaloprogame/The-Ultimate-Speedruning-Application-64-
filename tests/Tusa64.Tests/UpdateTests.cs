using Tusa64.Installer;

namespace Tusa64.Tests;

public class UpdateTests
{
    private static AppVersion V(string s) => AppVersion.TryParse(s)!;

    [Theory]
    [InlineData("0.1.0", "0.1.1", -1)]
    [InlineData("v0.2.0", "0.1.9", 1)]
    [InlineData("0.2.0-beta.1", "0.2.0", -1)]
    [InlineData("0.2.0-beta.2", "0.2.0-beta.10", -1)]
    [InlineData("0.1.1-win81", "0.1.1", 0)]
    [InlineData("0.1.1+abc123", "0.1.1", 0)]
    public void ComparesVersions(string a, string b, int sign) => Assert.Equal(sign, Math.Sign(V(a).CompareTo(V(b))));

    // Shape of GET /repos/{owner}/{repo}/releases (fields TUSA64 reads), as returned for v0.1.0.
    private const string Json = """
    [
      { "tag_name": "v0.2.0", "name": "TUSA64 0.2.0", "draft": true, "prerelease": false, "body": "", "html_url": "x", "assets": [] },
      { "tag_name": "v0.1.1", "name": "TUSA64 0.1.1", "draft": false, "prerelease": true, "body": "Novedades", "html_url": "https://github.com/r/releases/tag/v0.1.1",
        "published_at": "2026-12-05T10:00:00Z",
        "assets": [
          { "name": "SHA256SUMS.txt", "browser_download_url": "https://example/SHA256SUMS.txt", "size": 10 },
          { "name": "TUSA64-0.1.1-portable-win-x64.zip", "browser_download_url": "https://example/p.zip", "size": 10, "digest": "sha256:57bd27bcd2f57b1ec5ccc50b7e783189fb41baf7284d5a2db64e2da979a23c29" },
          { "name": "TUSA64-0.1.1-win81-portable-x64.zip", "browser_download_url": "https://example/w.zip", "size": 10 },
          { "name": "TUSA64-Setup-0.1.1.exe", "browser_download_url": "https://example/s.exe", "size": 10 } ] },
      { "tag_name": "v0.1.0", "name": "TUSA64 0.1.0", "draft": false, "prerelease": true, "body": "", "html_url": "y",
        "assets": [ { "name": "TUSA64-Setup-0.1.0.exe", "browser_download_url": "https://example/s0.exe", "size": 10 } ] }
    ]
    """;

    [Fact]
    public void PicksNewestPublishedReleaseWithTheRightFile()
    {
        var releases = UpdateService.ParseReleases(Json);
        Assert.Equal(2, releases.Count); // drafts ignored
        var check = UpdateService.Choose(V("0.1.0"), releases, InstallKind.Portable, includePreReleases: true);
        Assert.True(check.UpdateAvailable);
        Assert.Equal("TUSA64-0.1.1-portable-win-x64.zip", check.Asset!.Name);
        Assert.Equal("57bd27bcd2f57b1ec5ccc50b7e783189fb41baf7284d5a2db64e2da979a23c29", check.Asset.Sha256);
        Assert.Equal("TUSA64-Setup-0.1.1.exe", UpdateService.Choose(V("0.1.0"), releases, InstallKind.Installer, true).Asset!.Name);
        Assert.Equal("TUSA64-0.1.1-win81-portable-x64.zip", UpdateService.Choose(V("0.1.0-win81"), releases, InstallKind.PortableWin81, true).Asset!.Name);
        Assert.False(UpdateService.Choose(V("0.1.1"), releases, InstallKind.Portable, true).UpdateAvailable);
        Assert.Null(UpdateService.Choose(V("0.1.0"), releases, InstallKind.Portable, includePreReleases: false).Latest);
    }

    [Fact]
    public void ReadsChecksumFiles()
    {
        var text = "57bd27bcd2f57b1ec5ccc50b7e783189fb41baf7284d5a2db64e2da979a23c29  TUSA64-0.1.0-portable-win-x64.zip\r\n" +
                   "2474ED39D6B963EE736C8B6E222AFFA35D442D7CC85AAA60956AC20BBE6E2C6F  TUSA64-Setup-0.1.0.exe\r\n";
        Assert.Equal("2474ed39d6b963ee736c8b6e222affa35d442d7cc85aaa60956ac20bbe6e2c6f", UpdateService.ParseChecksums(text, "TUSA64-Setup-0.1.0.exe"));
        Assert.Null(UpdateService.ParseChecksums(text, "other.zip"));
    }

    [Fact]
    public void DetectsInstallKind()
    {
        using var t = new TempDir();
        Assert.Equal(InstallKind.Development, UpdateService.DetectKind(t.Path, false, singleFile: false));
        Assert.Equal(InstallKind.Portable, UpdateService.DetectKind(t.Path, false, true));
        File.WriteAllText(t.File("unins000.exe"), "");
        Assert.Equal(InstallKind.Installer, UpdateService.DetectKind(t.Path, false, true));
        File.WriteAllText(t.File("portable.txt"), "");
        Assert.Equal(InstallKind.PortableWin81, UpdateService.DetectKind(t.Path, true, true));
    }

    [Fact]
    public void PortableScriptKeepsUserDataAndQuotesPaths()
    {
        var s = UpdateService.PortableScript(@"C:\Users\O'Neil\stage", @"C:\Juegos\TUSA64", @"C:\Juegos\TUSA64\TUSA64.exe", 1234);
        Assert.Contains("'C:\\Users\\O''Neil\\stage'", s);
        Assert.Contains("Wait-Process -Id 1234", s);
        Assert.Contains("$_.Name -ne 'UserData'", s);
        Assert.Contains(".tusa64-previous", s);
    }
}
