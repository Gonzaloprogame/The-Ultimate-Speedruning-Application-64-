using Tusa64.Input.Sdl;

namespace Tusa64.Input.Model;

/// <summary>Which gamepad element (SDL naming, positional Xbox layout) drives each N64 input.</summary>
public sealed record N64LayoutPreset(string Id, string Name, IReadOnlyDictionary<N64Control, string> Map)
{
    /// <summary>
    /// "Standard": A=south, B=west, Z=left trigger, R=right shoulder, L=left shoulder, C=right stick, stick=left stick.
    /// </summary>
    public static N64LayoutPreset Standard { get; } = new("standard", "Estándar (Z en gatillo izq., R en RB/R1)", new Dictionary<N64Control, string>
    {
        [N64Control.A] = "a", [N64Control.B] = "x", [N64Control.Start] = "start",
        [N64Control.Z] = "lefttrigger", [N64Control.R] = "rightshoulder", [N64Control.L] = "leftshoulder",
        [N64Control.CUp] = "-righty", [N64Control.CDown] = "+righty", [N64Control.CLeft] = "-rightx", [N64Control.CRight] = "+rightx",
        [N64Control.DPadUp] = "dpup", [N64Control.DPadDown] = "dpdown", [N64Control.DPadLeft] = "dpleft", [N64Control.DPadRight] = "dpright",
        [N64Control.AnalogUp] = "-lefty", [N64Control.AnalogDown] = "+lefty", [N64Control.AnalogLeft] = "-leftx", [N64Control.AnalogRight] = "+leftx",
    });

    /// <summary>"Triggers": R on the right trigger instead of the right shoulder.</summary>
    public static N64LayoutPreset Triggers { get; } = new("triggers", "Gatillos (Z en gatillo izq., R en gatillo der.)",
        new Dictionary<N64Control, string>(Standard.Map) { [N64Control.R] = "righttrigger" });

    public static IReadOnlyList<N64LayoutPreset> All { get; } = new[] { Standard, Triggers };
}

public sealed record ResolveResult(ControllerProfile Profile, IReadOnlyList<string> Warnings);

public static class ProfileFactory
{
    /// <summary>
    /// Project64 3.0.1 keyboard defaults (Source/Project64-input/InputSettings.cpp, tag 3.0.1-5664-2df3434):
    /// arrows = stick, X = A, C = B, Z = Z, A = L, S = R, Enter = Start, Home/End/PageDown/Delete = C, I/K/J/L = D-pad.
    /// </summary>
    public static ControllerProfile KeyboardDefault() => new()
    {
        Name = "Teclado (predeterminado Project64)",
        Family = ControllerFamily.Keyboard,
        DeviceName = "Keyboard",
        Bindings = new()
        {
            [N64Control.DPadUp] = InputBinding.KeyCode(0x17), [N64Control.DPadDown] = InputBinding.KeyCode(0x25),
            [N64Control.DPadLeft] = InputBinding.KeyCode(0x24), [N64Control.DPadRight] = InputBinding.KeyCode(0x26),
            [N64Control.A] = InputBinding.KeyCode(0x2D), [N64Control.B] = InputBinding.KeyCode(0x2E),
            [N64Control.CUp] = InputBinding.KeyCode(0xC7), [N64Control.CDown] = InputBinding.KeyCode(0xCF),
            [N64Control.CLeft] = InputBinding.KeyCode(0xD1), [N64Control.CRight] = InputBinding.KeyCode(0xD3),
            [N64Control.Start] = InputBinding.KeyCode(0x1C), [N64Control.Z] = InputBinding.KeyCode(0x2C),
            [N64Control.R] = InputBinding.KeyCode(0x1F), [N64Control.L] = InputBinding.KeyCode(0x1E),
            [N64Control.AnalogUp] = InputBinding.KeyCode(0xC8), [N64Control.AnalogDown] = InputBinding.KeyCode(0xD0),
            [N64Control.AnalogLeft] = InputBinding.KeyCode(0xCB), [N64Control.AnalogRight] = InputBinding.KeyCode(0xCD),
        },
    };

    /// <summary>
    /// Build a profile from an SDL mapping. <paramref name="presentAxisSlots"/> lists the DIJOYSTATE slots the device
    /// actually has, in offset order (SDL numbers DirectInput axes in that order); null assumes X,Y,Z,Rx,Ry,Rz,Slider0,Slider1.
    /// </summary>
    public static ResolveResult FromSdlMapping(SdlMapping mapping, N64LayoutPreset preset, ControllerFamily family,
        Guid? instanceGuid, IReadOnlyList<int>? presentAxisSlots = null)
    {
        var warnings = new List<string>();
        var bindings = new Dictionary<N64Control, InputBinding>();
        foreach (var (control, element) in preset.Map)
        {
            var b = Resolve(mapping, element, presentAxisSlots, out var warning);
            if (warning is not null) warnings.Add($"{N64ControlInfo.DisplayName(control)}: {warning}");
            bindings[control] = b;
        }
        var profile = new ControllerProfile
        {
            Name = $"{ControllerIdentification.DisplayName(family)} — {preset.Name}",
            Family = family,
            DeviceName = mapping.Name,
            DeviceInstanceGuid = instanceGuid,
            Bindings = bindings,
        };
        return new ResolveResult(profile, warnings);
    }

    /// <summary>Resolve "a", "lefttrigger", "-leftx", "+righty"... to a Project64 binding.</summary>
    public static InputBinding Resolve(SdlMapping m, string element, IReadOnlyList<int>? axisSlots, out string? warning)
    {
        warning = null;
        char half = '\0';
        var name = element;
        if (name[0] is '+' or '-') { half = name[0]; name = name[1..]; }

        // Half-axis outputs may be mapped explicitly (e.g. "-leftx:h0.8" on Joy-Cons).
        if (half != '\0' && m.Elements.TryGetValue(half + name, out var explicitHalf))
            return FromElement(explicitHalf, half, axisSlots, out warning);
        if (!m.Elements.TryGetValue(name, out var el))
        {
            warning = $"'{element}' not present in mapping '{m.Name}'";
            return InputBinding.None;
        }
        // Triggers rest at the axis minimum and are pressed toward the maximum.
        if (name is "lefttrigger" or "righttrigger" && half == '\0') half = '+';
        return FromElement(el, half, axisSlots, out warning);
    }

    private static InputBinding FromElement(SdlElement el, char outputHalf, IReadOnlyList<int>? axisSlots, out string? warning)
    {
        warning = null;
        switch (el.Type)
        {
            case 'b':
                return InputBinding.Button(el.Index);
            case 'h':
                var dir = el.HatMask switch { 1 => PovDirection.Up, 2 => PovDirection.Right, 4 => PovDirection.Down, 8 => PovDirection.Left, _ => (PovDirection?)null };
                if (dir is null) { warning = $"unsupported hat mask {el.HatMask}"; return InputBinding.None; }
                return InputBinding.Hat(el.Index, dir.Value);
            case 'a':
                int slot;
                if (axisSlots is null) slot = el.Index;
                else if (el.Index < axisSlots.Count) slot = axisSlots[el.Index];
                else { warning = $"axis a{el.Index} not found on device"; return InputBinding.None; }
                if (slot > 7) { warning = $"axis slot {slot} not supported by Project64"; return InputBinding.None; }
                // Which raw direction is requested?
                char raw = el.Half != '\0' ? el.Half : (outputHalf == '\0' ? '+' : outputHalf);
                if (el.Half == '\0' && el.Inverted) raw = raw == '+' ? '-' : '+';
                return InputBinding.Axis(slot, raw == '-' ? AxisDirection.Low : AxisDirection.High);
            default:
                warning = "unknown element";
                return InputBinding.None;
        }
    }
}
