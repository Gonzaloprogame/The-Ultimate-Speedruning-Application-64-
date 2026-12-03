using Tusa64.Core.Config;
using Tusa64.Input.Model;

namespace Tusa64.Project64;

public enum PluginKind { Graphics, Audio, Controller, Rsp }

public sealed record ConfigChange(string Section, string Key, string? OldValue, string NewValue, string Reason);

/// <summary>
/// Reads and edits Config\Project64.cfg (Project64 2.x/3.x). All keys verified in
/// Source/Project64-core/Settings.cpp: section [Plugin] keys "Graphics Dll", "Audio Dll", "Controller Dll", "RSP Dll".
/// Edits are computed as a change list first (preview), then applied.
/// </summary>
public sealed class Project64Config
{
    private readonly IniDocument _ini;
    public Project64Config(IniDocument ini) => _ini = ini;
    public static Project64Config Load(string path) => new(IniDocument.Load(path));
    public IniDocument Document => _ini;

    public static string PluginKey(PluginKind k) => k switch
    {
        PluginKind.Graphics => "Graphics Dll",
        PluginKind.Audio => "Audio Dll",
        PluginKind.Controller => "Controller Dll",
        PluginKind.Rsp => "RSP Dll",
        _ => throw new ArgumentOutOfRangeException(nameof(k))
    };

    public static string PluginFolder(PluginKind k) => k switch
    {
        PluginKind.Graphics => "GFX", PluginKind.Audio => "Audio", PluginKind.Controller => "Input", PluginKind.Rsp => "RSP",
        _ => throw new ArgumentOutOfRangeException(nameof(k))
    };

    /// <summary>Current plugin (relative to the plugin directory), or Project64's built-in default when unset.</summary>
    public string GetPlugin(PluginKind k) => _ini.Get("Plugin", PluginKey(k)) ?? k switch
    {
        PluginKind.Graphics => @"GFX\Project64-Video.dll",
        PluginKind.Audio => @"Audio\Project64-Audio.dll",
        PluginKind.Controller => @"Input\Project64-Input.dll",
        _ => @"RSP\Project64-RSP.dll",
    };

    public ConfigChange SetPlugin(PluginKind k, string relativeDll, string reason)
    {
        var key = PluginKey(k);
        var old = _ini.Get("Plugin", key);
        _ini.Set("Plugin", key, relativeDll);
        return new ConfigChange("Plugin", key, old, relativeDll, reason);
    }

    public static string PluginDirectory(Project64Install install) => Path.Combine(install.Directory, "Plugin");

    /// <summary>Absolute path of a plugin given as stored in Project64.cfg (Windows separators).</summary>
    public static string PluginFile(Project64Install install, string relativeDll) =>
        Path.Combine(PluginDirectory(install), relativeDll.Replace('\\', Path.DirectorySeparatorChar));

    public static IReadOnlyList<string> ListPlugins(Project64Install install, PluginKind kind)
    {
        var dir = Path.Combine(PluginDirectory(install), PluginFolder(kind));
        if (!Directory.Exists(dir)) return Array.Empty<string>();
        return Directory.EnumerateFiles(dir, "*.dll")
            .Select(f => PluginFolder(kind) + "\\" + Path.GetFileName(f))
            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public ConfigChange Set(string section, string key, string value, string reason)
    {
        var old = _ini.Get(section, key);
        _ini.Set(section, key, value);
        return new ConfigChange(section, key, old, value, reason);
    }

    public void Save(string path) => _ini.Save(path);
}

/// <summary>
/// Writes/reads controller bindings in the format of the Project64-Input plugin shipped with Project64 3.0.x
/// (tag 3.0.1-5664-2df3434, Source/Project64-input/InputSettings.cpp):
///   section  [Input\Controller N]
///   value    "{DEVICE-GUID} OFFSET(%02X) AXISID(%u) BTNTYPE(%u)"
/// Keyboard bindings use GUID_SysKeyboard {6F1D2B61-D5A0-11CF-BFC7-444553540000} and DIK scan codes.
/// </summary>
public static class Pj64InputConfig
{
    public static readonly Guid SysKeyboardGuid = new("6F1D2B61-D5A0-11CF-BFC7-444553540000");
    public static string Section(int port) => $@"Input\Controller {port}";

    public static string Format(InputBinding b, Guid? deviceGuid)
    {
        if (b.Kind == BindingKind.Unassigned) return FormatRaw(Guid.Empty, 0, 0, 0);
        var guid = b.Kind == BindingKind.Key ? SysKeyboardGuid : deviceGuid ?? Guid.Empty;
        int axisId = b.Kind switch
        {
            BindingKind.JoyAxis or BindingKind.JoySlider => (int)b.Direction,
            BindingKind.JoyPov => (int)b.Pov,
            _ => 0
        };
        // POV offset: Project64 stores the DIJOYSTATE dword index (rgdwPOV[0] is index 8).
        int offset = b.Kind == BindingKind.JoyPov ? 8 + b.Index : b.Index;
        return FormatRaw(guid, offset, axisId, (int)b.Kind);
    }

    private static string FormatRaw(Guid g, int offset, int axis, int type) =>
        $"{g.ToString("B").ToUpperInvariant()} {offset:X2} {axis} {type}";

    public static (InputBinding Binding, Guid Device) Parse(string value)
    {
        var parts = value.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 4 || !Guid.TryParse(parts[0], out var guid))
            throw new FormatException($"Unrecognised Project64-Input binding '{value}'");
        int offset = Convert.ToInt32(parts[1], 16);
        int axis = int.Parse(parts[2]);
        var kind = (BindingKind)int.Parse(parts[3]);
        var binding = kind switch
        {
            BindingKind.Unassigned => InputBinding.None,
            BindingKind.JoyButton => InputBinding.Button(offset),
            BindingKind.JoyAxis or BindingKind.JoySlider => InputBinding.Axis(offset, (AxisDirection)axis),
            BindingKind.JoyPov => InputBinding.Hat(offset - 8, (PovDirection)axis),
            BindingKind.Key => InputBinding.KeyCode(offset),
            _ => throw new FormatException($"Unsupported binding type {kind} (mouse bindings are not managed by TUSA64)"),
        };
        return (binding, guid);
    }

    public static IReadOnlyList<ConfigChange> Apply(IniDocument ini, ControllerProfile profile, int port = 1)
    {
        if (port is < 1 or > 4) throw new ArgumentOutOfRangeException(nameof(port));
        var section = Section(port);
        var changes = new List<ConfigChange>();
        void Set(string key, string value)
        {
            var old = ini.Get(section, key);
            if (old == value) return;
            ini.Set(section, key, value);
            changes.Add(new ConfigChange(section, key, old, value, $"Controller profile '{profile.Name}'"));
        }
        Set("Present", "1");
        Set("Plugin", profile.Pak.ToString());
        Set("Range", profile.Range.ToString());
        Set("Deadzone", profile.Deadzone.ToString());
        Set("RealN64Range", profile.RealN64Range ? "1" : "0");
        Set("Remove Duplicate", profile.RemoveDuplicate ? "1" : "0");
        foreach (var c in N64ControlInfo.All)
            Set(N64ControlInfo.Pj64Key(c), Format(profile.Get(c), profile.DeviceInstanceGuid));
        return changes;
    }

    /// <summary>Import the current Project64 controller configuration as a TUSA64 profile.</summary>
    public static ControllerProfile Read(IniDocument ini, int port = 1, string name = "Importado de Project64")
    {
        var section = ini.GetSection(Section(port));
        var bindings = new Dictionary<N64Control, InputBinding>();
        Guid? device = null;
        bool keyboardOnly = true;
        foreach (var c in N64ControlInfo.All)
        {
            if (!section.TryGetValue(N64ControlInfo.Pj64Key(c), out var raw)) continue;
            try
            {
                var (b, g) = Parse(raw);
                bindings[c] = b;
                if (b.Kind is not BindingKind.Unassigned and not BindingKind.Key) { device ??= g; keyboardOnly = false; }
            }
            catch (FormatException) { bindings[c] = InputBinding.None; }
        }
        int Int(string k, int d) => section.TryGetValue(k, out var v) && int.TryParse(v, out var i) ? i : d;
        return new ControllerProfile
        {
            Name = name,
            Family = keyboardOnly ? ControllerFamily.Keyboard : ControllerFamily.Unknown,
            DeviceInstanceGuid = device,
            Bindings = bindings,
            Range = Int("Range", 100),
            Deadzone = Int("Deadzone", 25),
            RealN64Range = Int("RealN64Range", 1) != 0,
            RemoveDuplicate = Int("Remove Duplicate", 1) != 0,
            Pak = Int("Plugin", 2),
        };
    }
}
