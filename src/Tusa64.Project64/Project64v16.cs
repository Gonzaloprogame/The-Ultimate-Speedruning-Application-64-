using System.Text;
using Tusa64.Core.Platform;
using Tusa64.Input.Model;

namespace Tusa64.Project64;

/// <summary>A registry value Project64 1.6 reads, with the value wermi's guide asks for.</summary>
public sealed record Pj64v16Setting(string SubKey, string Name, RegValue Value, RegValue Pj64Default, string Label, string Source);

/// <summary>A per-ROM key in Project64.rdb with the value wermi's guide asks for.</summary>
public sealed record RdbSetting(string Key, string Value, string Label);

public enum Pj64v16PluginSlot { Graphics, Audio, Controller }

/// <summary>A plugin recommended by the guide for a slot, recognised by file name or by a text signature inside the DLL.</summary>
public sealed record GuidePlugin(Pj64v16PluginSlot Slot, string Name, string[] FileNames, string[] Signatures, string GuidePage);

/// <summary>
/// Project64 1.6 settings exactly as described by the official Super Mario 64 emulator guide
/// (wermi, https://wermi.neocities.org/emuguide/ — "Basic configuration" and "Setting up the plugins").
///
/// Storage verified in Project64.exe 1.6 (the copy inside wermi's build v7, unpacked from ASPack and disassembled):
/// <list type="bullet">
/// <item>Global settings: HKEY_CURRENT_USER\Software\N64 Emulation\Project64 Version 1.6, every value a REG_DWORD
/// (RegQueryValueExA checks type 4). When "Basic Mode" (Hide Advanced Settings) is non-zero the emulator skips
/// reading Limit FPS and the Advanced tab values and uses its defaults instead.</item>
/// <item>"Default RDRAM Size" holds bytes: 0x400000 (4 MB, default) or 0x800000 (8 MB) — the combo box item data.</item>
/// <item>CPU Type: 0 Interpreter, 1 Recompiler (default), 2 SyncCores. Self modifying code method: 1 None, 2 Cache,
/// 4 Change Memory, 6 Check Memory &amp; cache, 7 Check Memory Advance (default). Advanced Block Linking: 0 Off, 1 On.</item>
/// <item>Plugins: REG_SZ "Graphics Dll" / "Audio Dll" / "Controller Dll" under the "\Dll" sub key, bare file names
/// inside the Plugin folder (defaults Jabo_Direct3D8.dll, Jabo_Dsound.dll, Jabo_DInput.dll). There is no RSP value:
/// 1.6 always loads Plugin\RSP.dll, which is why PJ64 Fixups is installed by replacing RSP.dll and RSP.dat.</item>
/// <item>ROM settings: Project64.rdb section "%08X-%08X-C:%X" (CRC1, CRC2, country). Values written by the ROM
/// Settings tab: "RDRAM Size" 4/8/Default, "Counter Factor" 1-6/Default, "CPU Type" Interpreter/Recompiler/SyncCores/
/// Default, "Self-modifying code Method", "Save Type" (First Save Type/4kbit Eeprom/16kbit Eeprom/Sram/FlashRam),
/// "Linking" Global/On/Off, Yes/No flags. With "Always overwrite default settings with ones from ini?" checked the
/// "RDRAM Size" of the RDB is applied when the ROM opens.</item>
/// </list>
/// </summary>
public static class Project64v16
{
    public const string SubKey = @"Software\N64 Emulation\Project64 Version 1.6";
    public const string DllSubKey = SubKey + @"\Dll";
    public const string GuideUrl = "https://wermi.neocities.org/emuguide/";
    public const string BasicConfigUrl = "https://wermi.neocities.org/emuguide/basic_config/";
    public const string PluginSetupUrl = "https://wermi.neocities.org/emuguide/plugin_setup/";
    public const string RdbFileName = "Project64.rdb";

    /// <summary>Only 1.6.x uses this registry key ("Project64 Version 1.6" is hard-coded in the 1.6 executable).</summary>
    public static bool Applies(Project64Install install) => install.Version is { Major: 1, Minor: 6 };

    private const string Options = "Guía ▸ Options";
    private const string Advanced = "Guía ▸ Advanced";
    private const string Rules = "Reglas SM64 (speedrun.com)";

    /// <summary>Options + Advanced tabs as shown in the guide, plus Limit FPS (mandatory on the SM64 leaderboard).</summary>
    public static IReadOnlyList<Pj64v16Setting> GlobalSettings { get; } = new[]
    {
        new Pj64v16Setting(SubKey, "Basic Mode", RegValue.Dword(0), RegValue.Dword(1), "Hide Advanced Settings: desmarcado", Options),
        new Pj64v16Setting(SubKey, "Pause emulation when window is not active", RegValue.Dword(0), RegValue.Dword(1), "Pause emulation when window is not active: desmarcado", Options),
        new Pj64v16Setting(SubKey, "On open rom go full screen", RegValue.Dword(0), RegValue.Dword(0), "On loading a ROM go to full screen: desmarcado", Options),
        new Pj64v16Setting(SubKey, "Remember Cheats", RegValue.Dword(1), RegValue.Dword(0), "Remember selected cheats: marcado", Options),
        new Pj64v16Setting(SubKey, "CPU Type", RegValue.Dword(1), RegValue.Dword(1), "CPU core style: Recompiler", Advanced),
        new Pj64v16Setting(SubKey, "Self modifying code method", RegValue.Dword(7), RegValue.Dword(7), "Self-mod code method: Check Memory Advance", Advanced),
        new Pj64v16Setting(SubKey, "Default RDRAM Size", RegValue.Dword(0x800000), RegValue.Dword(0x400000), "Default Memory Size: 8 MB", Advanced),
        new Pj64v16Setting(SubKey, "Advanced Block Linking", RegValue.Dword(1), RegValue.Dword(1), "Advanced Block Linking: On", Advanced),
        new Pj64v16Setting(SubKey, "Start Emulation when rom is opened", RegValue.Dword(1), RegValue.Dword(1), "Start Emulation when rom is opened: marcado", Advanced),
        new Pj64v16Setting(SubKey, "Always overwrite default settings with ones from ini?", RegValue.Dword(1), RegValue.Dword(1), "Always overwrite default settings with ones from ini: marcado", Advanced),
        new Pj64v16Setting(SubKey, "Automatically compress instant saves", RegValue.Dword(1), RegValue.Dword(1), "Automatically compress instant saves: marcado", Advanced),
        new Pj64v16Setting(SubKey, "Limit FPS", RegValue.Dword(1), RegValue.Dword(1), "Limit FPS (F4): activado", Rules),
    };

    /// <summary>ROM Settings tab exactly as in the guide's screenshot (8 MB and Counter Factor 1 are the ones its text insists on).</summary>
    public static IReadOnlyList<RdbSetting> RomSettings { get; } = new[]
    {
        new RdbSetting("CPU Type", "Default", "CPU core style: Default"),
        new RdbSetting("Self-modifying code Method", "Cache", "Self-modifying code Method: Cache"),
        new RdbSetting("RDRAM Size", "8", "Memory Size: 8 MB"),
        new RdbSetting("Linking", "Global", "Advanced Block Linking: Default"),
        new RdbSetting("Save Type", "First Save Type", "Default Save type: Use First Used Save Type"),
        new RdbSetting("Counter Factor", "1", "Counter Factor: 1"),
        new RdbSetting("Use Large Buffer", "No", "Larger Compile Buffer: desmarcado"),
        new RdbSetting("Use TLB", "Yes", "Use TLB: marcado"),
        new RdbSetting("Reg Cache", "Yes", "Register caching: marcado"),
        new RdbSetting("Delay SI", "No", "Delay SI Interrupt: desmarcado"),
        new RdbSetting("SP Hack", "No", "SP Hack: desmarcado"),
        new RdbSetting("Audio Signal", "No", "RSP Audio Signal: desmarcado"),
    };

    /// <summary>Keys whose absence already means the guide's value (the emulator's reader defaults them to off).</summary>
    private static readonly HashSet<string> OptionalWhenMissing = new(StringComparer.OrdinalIgnoreCase) { "Audio Signal" };

    /// <summary>RDB section of a ROM, formatted like Project64 1.6 does ("%08X-%08X-C:%X").</summary>
    public static string RdbSection(RomHeader h) => $"{h.Crc1:X8}-{h.Crc2:X8}-C:{(int)h.CountryCode:X}";

    public static string RdbPath(Project64Install install) => Path.Combine(install.Directory, RdbFileName);

    public static RegValue EffectiveValue(IUserRegistry reg, Pj64v16Setting s) => reg.Get(s.SubKey, s.Name) ?? s.Pj64Default;

    /// <summary>Global settings that differ from the guide (missing values count as Project64's own default).</summary>
    public static IReadOnlyList<(Pj64v16Setting Setting, RegValue? Current)> GlobalDifferences(IUserRegistry reg) =>
        GlobalSettings
            .Select(s => (s, reg.Get(s.SubKey, s.Name)))
            .Where(x => (x.Item2 ?? x.s.Pj64Default) != x.s.Value)
            .Select(x => (x.s, x.Item2))
            .ToList();

    /// <summary>ROM keys that differ from the guide for <paramref name="romKey"/>.</summary>
    public static IReadOnlyList<(RdbSetting Setting, string? Current)> RomDifferences(RdbDocument rdb, string romKey) =>
        RomSettings
            .Select(s => (s, rdb.Get(romKey, s.Key)))
            .Where(x => x.Item2 is null ? !OptionalWhenMissing.Contains(x.s.Key) : !string.Equals(x.Item2.Trim(), x.s.Value, StringComparison.OrdinalIgnoreCase))
            .ToList();

    // ---------------------------------------------------------------- plugins

    public static string DllValueName(Pj64v16PluginSlot slot) => slot switch
    {
        Pj64v16PluginSlot.Graphics => "Graphics Dll",
        Pj64v16PluginSlot.Audio => "Audio Dll",
        _ => "Controller Dll",
    };

    public static string DefaultDll(Pj64v16PluginSlot slot) => slot switch
    {
        Pj64v16PluginSlot.Graphics => "Jabo_Direct3D8.dll",
        Pj64v16PluginSlot.Audio => "Jabo_Dsound.dll",
        _ => "Jabo_DInput.dll",
    };

    public static readonly GuidePlugin LinkGlideN64 = new(Pj64v16PluginSlot.Graphics, "LINK's GLideN64",
        new[] { "GLideN64_LINK_4.2.dll" }, new[] { "LINK's %s" }, "https://wermi.neocities.org/emuguide/gliden64_link/");
    public static readonly GuidePlugin Azimer = new(Pj64v16PluginSlot.Audio, "Azimer's HLE v0.70 WIP 10",
        new[] { "AziAudio.dll" }, new[] { "Azimer's Audio v0.70 WIP 10" }, "https://wermi.neocities.org/emuguide/azi/");
    public static readonly GuidePlugin Octomino = new(Pj64v16PluginSlot.Controller, "Octomino's SDL Input",
        new[] { "octomino-sdl-input.dll" }, Array.Empty<string>(), "https://wermi.neocities.org/emuguide/octomino/");
    public static readonly GuidePlugin OctominoWermi = new(Pj64v16PluginSlot.Controller, "Octomino's SDL Input (fork de wermi)",
        new[] { "octomino-sdl-input-wermi.dll" }, Array.Empty<string>(), "https://wermi.neocities.org/emuguide/octomino/");
    public static readonly GuidePlugin LunaDInput8 = new(Pj64v16PluginSlot.Controller, "Luna's DirectInput8",
        Array.Empty<string>(), Array.Empty<string>(), "https://wermi.neocities.org/emuguide/luna/");
    public static readonly GuidePlugin LinkDInput7 = new(Pj64v16PluginSlot.Controller, "LINK's DirectInput7 1.6.1",
        new[] { "KeyboardInput.dll" }, Array.Empty<string>(), "https://wermi.neocities.org/emuguide/keyboardinput/");
    public static readonly GuidePlugin NRage183 = new(Pj64v16PluginSlot.Controller, "N-Rage's Direct-Input8 V2 1.83",
        new[] { "NRage_DInput8_V2.dll" }, Array.Empty<string>(), "https://wermi.neocities.org/emuguide/nrage/");
    public static readonly GuidePlugin NRage24 = new(Pj64v16PluginSlot.Controller, "N-Rage Input Plugin V2 (fork)",
        new[] { "NRage_Input_V2.dll" }, Array.Empty<string>(), "https://wermi.neocities.org/emuguide/nrage/");

    /// <summary>Guide's controller plugin choice by controller type, best first.</summary>
    public static IReadOnlyList<GuidePlugin> ControllerPlugins(ControllerFamily family) => family switch
    {
        ControllerFamily.Keyboard => new[] { LunaDInput8, LinkDInput7 },
        ControllerFamily.Xbox360 or ControllerFamily.XboxOne or ControllerFamily.DualShock4 or ControllerFamily.DualSense
            or ControllerFamily.SwitchPro or ControllerFamily.JoyCon => new[] { Octomino, OctominoWermi },
        _ => new[] { NRage183, NRage24 },
    };

    public static IReadOnlyList<GuidePlugin> Recommended(Pj64v16PluginSlot slot, ControllerFamily family) => slot switch
    {
        Pj64v16PluginSlot.Graphics => new[] { LinkGlideN64 },
        Pj64v16PluginSlot.Audio => new[] { Azimer },
        _ => ControllerPlugins(family),
    };

    /// <summary>Does <paramref name="dllPath"/> look like <paramref name="plugin"/>? File name first, then text signatures.</summary>
    public static bool Matches(GuidePlugin plugin, string dllPath)
    {
        var name = Path.GetFileName(dllPath);
        if (plugin.FileNames.Any(f => f.Equals(name, StringComparison.OrdinalIgnoreCase))) return true;
        // Luna's plugin: the guide gives no file name, so match its name.
        if (ReferenceEquals(plugin, LunaDInput8) && name.Contains("Luna", StringComparison.OrdinalIgnoreCase)) return true;
        if (plugin.Signatures.Length == 0 || !File.Exists(dllPath)) return false;
        try
        {
            var info = new FileInfo(dllPath);
            if (info.Length > 64L * 1024 * 1024) return false;
            var text = Encoding.Latin1.GetString(File.ReadAllBytes(dllPath));
            return plugin.Signatures.All(s => text.Contains(s, StringComparison.Ordinal));
        }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }

    public static IReadOnlyList<string> PluginFiles(Project64Install install)
    {
        var dir = Path.Combine(install.Directory, "Plugin");
        return Directory.Exists(dir)
            ? Directory.EnumerateFiles(dir, "*.dll").OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList()
            : Array.Empty<string>();
    }

    /// <summary>First file in the Plugin folder matching the first available recommendation.</summary>
    public static (GuidePlugin Plugin, string FileName)? FindRecommended(Project64Install install, Pj64v16PluginSlot slot, ControllerFamily family)
    {
        var files = PluginFiles(install);
        foreach (var p in Recommended(slot, family))
            foreach (var f in files)
                if (Matches(p, f)) return (p, Path.GetFileName(f));
        return null;
    }

    public static string CurrentDll(IUserRegistry reg, Pj64v16PluginSlot slot) =>
        reg.Get(DllSubKey, DllValueName(slot)) is { Kind: RegValueKind.String or RegValueKind.ExpandString, Text: { Length: > 0 } t } ? t : DefaultDll(slot);

    /// <summary>
    /// PJ64 Fixups (guide's RSP choice) is installed by replacing Plugin\RSP.dll and adding RSP.dat; stock 1.6 ships no
    /// RSP.dat, so its presence is the tell-tale sign. When loaded, the window title reads "LINK's Project 64".
    /// </summary>
    public static bool FixupsLikelyInstalled(Project64Install install) =>
        File.Exists(Path.Combine(install.Directory, "Plugin", "RSP.dll")) && File.Exists(Path.Combine(install.Directory, "Plugin", "RSP.dat"));
}
