using Tusa64.Project64;

namespace Tusa64.Tests;

public class GlideN64ConfigTests
{
    // Excerpt of Plugin\GLideN64.ini as shipped in wermi's build v7 (pre-profile layout, version=16).
    internal const string WermiLegacy =
        "[General]\r\nversion=16\r\ntranslation=\r\n\r\n" +
        "[video]\r\nfullscreenWidth=640\r\nfullscreenHeight=480\r\nwindowedWidth=640\r\nwindowedHeight=480\r\nfullscreenRefresh=60\r\nmultisampling=0\r\n\r\n" +
        "[generalEmulation]\r\nenableNoise=1\r\nenableLOD=1\r\nenableHWLighting=0\r\nenableShadersStorage=1\r\nenableCustomSettings=1\r\ncorrectTexrectCoords=0\r\nenableNativeResTexrects=0\r\n\r\n" +
        "[frameBufferEmulation]\r\nenable=0\r\naspect=1\r\nnativeResFactor=0\r\n\r\n" +
        "[font]\r\nname=arial.ttf\r\ncolor=@Variant(\\0\\0\\0\\x43\\x1\\xff\\xff\\xb5\\xb5\\xe6\\xe6\\x1d\\x1d\\0\\0)\r\n\r\n" +
        "[gammaCorrection]\r\nforce=0\r\nlevel=@Variant(\\0\\0\\0\\x87@\\0\\0\\0)\r\n";

    // Layout written by LINK's GLideN64 4.2 once it has migrated the file (QSettings: nested groups become "group\key").
    private const string Profiles =
        "[General]\r\nprofile=User\r\ntranslation=\r\nversion=26\r\n\r\n" +
        "[User]\r\nframeBufferEmulation\\aspect=1\r\nframeBufferEmulation\\enable=1\r\ngammaCorrection\\force=0\r\n" +
        "generalEmulation\\enableCustomSettings=1\r\ngeneralEmulation\\enableHWLighting=0\r\ngeneralEmulation\\enableLOD=1\r\n" +
        "generalEmulation\\enableNoise=1\r\ngeneralEmulation\\enableShadersStorage=1\r\ngraphics2D\\bgMode=1\r\n" +
        "graphics2D\\correctTexrectCoords=2\r\ngraphics2D\\enableNativeResTexrects=0\r\nversion=26\r\n" +
        "video\\windowedHeight=720\r\nvideo\\windowedWidth=1280\r\n";

    [Fact]
    public void WermiFileNeeds720pAndExplicit2DSettings()
    {
        var ini = RdbDocument.Parse(WermiLegacy);
        Assert.Equal(GlideN64Layout.Legacy, GlideN64Config.LayoutOf(ini));
        Assert.True(GlideN64Config.CanEdit(ini));
        var diffs = GlideN64Config.Differences(ini);
        // Frame buffer is already off in wermi's build; graphics2D keys are missing (4.2 reads them from [graphics2D]).
        Assert.Equal(new[] { "windowedWidth", "windowedHeight", "enableNativeResTexrects", "correctTexrectCoords", "bgMode" },
            diffs.Select(d => d.Setting.Key));

        GlideN64Config.Apply(ini, diffs.Select(d => d.Setting));
        Assert.Empty(GlideN64Config.Differences(ini));
        Assert.Equal("1280", ini.Get("video", "windowedWidth"));
        Assert.Equal("640", ini.Get("video", "fullscreenWidth")); // fullscreen mode is the monitor's business
        Assert.Equal("1", ini.Get("graphics2D", "bgMode"));
        // Everything else (Qt @Variant values included) is kept byte for byte.
        Assert.Contains("level=@Variant(\\0\\0\\0\\x87@\\0\\0\\0)\r\n", ini.ToString());
        Assert.StartsWith("[General]\r\nversion=16\r\n", ini.ToString());
    }

    [Fact]
    public void ProfileLayoutIsEditedInsideTheActiveProfile()
    {
        var ini = RdbDocument.Parse(Profiles);
        Assert.Equal(GlideN64Layout.Profiles, GlideN64Config.LayoutOf(ini));
        var diffs = GlideN64Config.Differences(ini);
        Assert.Equal(new[] { "enable", "correctTexrectCoords" }, diffs.Select(d => d.Setting.Key));
        Assert.True(diffs[0].Setting.Required);

        GlideN64Config.Apply(ini, diffs.Select(d => d.Setting));
        Assert.Equal("0", ini.Get("User", "frameBufferEmulation\\enable"));
        Assert.Equal("0", ini.Get("User", "graphics2D\\correctTexrectCoords"));
        Assert.False(ini.HasSection("frameBufferEmulation")); // never written at top level in this layout
        Assert.Equal(Profiles.Replace("frameBufferEmulation\\enable=1", "frameBufferEmulation\\enable=0")
            .Replace("graphics2D\\correctTexrectCoords=2", "graphics2D\\correctTexrectCoords=0"), ini.ToString());
    }

    [Fact]
    public void MissingActiveProfileIsNotTouched()
    {
        var ini = RdbDocument.Parse("[General]\r\nprofile=Speedrun\r\nversion=26\r\n\r\n[User]\r\nframeBufferEmulation\\enable=1\r\n");
        Assert.False(GlideN64Config.CanEdit(ini));
        Assert.Empty(GlideN64Config.Differences(ini));
    }
}
