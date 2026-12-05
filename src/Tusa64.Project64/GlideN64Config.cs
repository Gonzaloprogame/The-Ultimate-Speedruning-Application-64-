using System.Globalization;

namespace Tusa64.Project64;

/// <summary>One GLideN64 setting as the guide's screenshot shows it. <see cref="Group"/>/<see cref="Key"/> are QSettings names.</summary>
public sealed record GlideN64Setting(string Group, string Key, int Value, string Label, bool Required);

/// <summary>Which layout a GLideN64.ini uses.</summary>
public enum GlideN64Layout
{
    /// <summary>Pre-profile file (version &lt; 23): top-level groups such as [video]. LINK's GLideN64 reads these values once and migrates the file to the profile layout.</summary>
    Legacy,
    /// <summary>Profile layout (version ≥ 23): [General] holds version/profile and every value lives in [&lt;profile&gt;] as "group\key".</summary>
    Profiles,
}

/// <summary>
/// LINK's GLideN64 settings (Plugin\GLideN64.ini) set as in wermi's guide
/// (https://wermi.neocities.org/emuguide/gliden64_link/): frame buffer emulation off ("it increases latency"),
/// 720p ("recommended to avoid framebuffer artifacts") and the Emulation tab exactly as in the guide's screenshot.
///
/// Verified against the plugin shipped in wermi's build v7 (GLideN64_LINK_4.2.dll, Qt QSettings in IniFormat):
/// • the ini folder is the folder of the DLL itself (GetModuleFileNameW of the plugin module, last path part removed);
/// • a file whose top-level "version" is below 23 (CONFIG_WITH_PROFILES) is read from top-level groups and rewritten
///   in the profile layout; otherwise the group named by top-level "profile" (default "User") is read;
/// • every key used here appears among the DLL's strings, and its Settings.cpp reads them with these group names.
/// Frame buffer sub-options are left alone: the plugin greys them out (and ignores them) while emulation is off.
/// </summary>
public static class GlideN64Config
{
    public const string FileName = "GLideN64.ini";
    public const string GuidePage = "https://wermi.neocities.org/emuguide/gliden64_link/";
    public const int ConfigWithProfiles = 23;
    private const string TopLevel = "General";
    private const string DefaultProfile = "User";

    public static IReadOnlyList<GlideN64Setting> Settings { get; } = new GlideN64Setting[]
    {
        new("frameBufferEmulation", "enable", 0, "Frame buffer ▸ Emulate frame buffer: desmarcado (añade retraso)", true),
        new("video", "windowedWidth", 1280, "Video ▸ resolución en ventana 1280×720 (720p, recomendada por la guía)", false),
        new("video", "windowedHeight", 720, "Video ▸ resolución en ventana 1280×720 (720p, recomendada por la guía)", false),
        new("generalEmulation", "enableCustomSettings", 1, "Emulation ▸ Use per-game settings: marcado", false),
        new("generalEmulation", "enableLOD", 1, "Emulation ▸ Enable N64-style mip-mapping: marcado", false),
        new("generalEmulation", "enableNoise", 1, "Emulation ▸ Enable noise: marcado", false),
        new("generalEmulation", "enableHWLighting", 0, "Emulation ▸ Enable per-pixel lighting: desmarcado", false),
        new("generalEmulation", "enableShadersStorage", 1, "Emulation ▸ Store compiled shaders: marcado", false),
        new("gammaCorrection", "force", 0, "Emulation ▸ Custom gamma correction level: desmarcado", false),
        new("graphics2D", "enableNativeResTexrects", 0, "Emulation ▸ Render 2D elements in N64 resolution: desmarcado", false),
        new("graphics2D", "correctTexrectCoords", 0, "Emulation ▸ Fix black lines between 2D elements: Never", false),
        new("graphics2D", "bgMode", 1, "Emulation ▸ Backgrounds rendering mode: Stripped", false),
    };

    public static string IniPath(Project64Install install) => Path.Combine(install.Directory, "Plugin", FileName);

    public static GlideN64Layout LayoutOf(RdbDocument ini) =>
        int.TryParse(ini.Get(TopLevel, "version")?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) && v >= ConfigWithProfiles
            ? GlideN64Layout.Profiles
            : GlideN64Layout.Legacy;

    /// <summary>Section and key a setting lives at in this file, or null when the profile layout names a profile that is not there
    /// (the plugin would then discard it and write its defaults, so editing it would be pointless).</summary>
    public static (string Section, string Key)? Location(RdbDocument ini, GlideN64Setting s)
    {
        if (LayoutOf(ini) == GlideN64Layout.Legacy) return (s.Group, s.Key);
        var profile = ini.Get(TopLevel, "profile")?.Trim();
        if (string.IsNullOrEmpty(profile)) profile = DefaultProfile;
        return ini.HasSection(profile) ? (profile, $"{s.Group}\\{s.Key}") : null;
    }

    /// <summary>True when the file can be edited safely (known layout, active profile present).</summary>
    public static bool CanEdit(RdbDocument ini) => Location(ini, Settings[0]) is not null;

    /// <summary>Settings that differ from the guide. A missing key is reported too: TUSA64 writes it explicitly instead of
    /// relying on the plugin's built-in default.</summary>
    public static IReadOnlyList<(GlideN64Setting Setting, string? Current)> Differences(RdbDocument ini)
    {
        var list = new List<(GlideN64Setting, string?)>();
        foreach (var s in Settings)
        {
            if (Location(ini, s) is not { } at) continue;
            var cur = ini.Get(at.Section, at.Key)?.Trim();
            if (cur is null || !int.TryParse(cur, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) || v != s.Value)
                list.Add((s, cur));
        }
        return list;
    }

    public static void Apply(RdbDocument ini, IEnumerable<GlideN64Setting> settings)
    {
        foreach (var s in settings)
            if (Location(ini, s) is { } at)
                ini.Set(at.Section, at.Key, s.Value.ToString(CultureInfo.InvariantCulture));
    }
}
