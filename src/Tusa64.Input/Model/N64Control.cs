namespace Tusa64.Input.Model;

/// <summary>The 18 inputs configurable in Project64's input plugin (Source/Project64-input/InputSettings.cpp).</summary>
public enum N64Control
{
    DPadUp, DPadDown, DPadLeft, DPadRight,
    A, B,
    CUp, CDown, CLeft, CRight,
    Start, Z, R, L,
    AnalogUp, AnalogDown, AnalogLeft, AnalogRight,
}

public static class N64ControlInfo
{
    /// <summary>Key names used in Project64.cfg, section [Input\Controller N].</summary>
    public static string Pj64Key(N64Control c) => c switch
    {
        N64Control.DPadUp => "DPadUp",
        N64Control.DPadDown => "DPadDown",
        N64Control.DPadLeft => "DPadLeft",
        N64Control.DPadRight => "DPadRight",
        N64Control.A => "ButtonA",
        N64Control.B => "ButtonB",
        N64Control.CUp => "CButtonUp",
        N64Control.CDown => "CButtonDown",
        N64Control.CLeft => "CButtonLeft",
        N64Control.CRight => "CButtonRight",
        N64Control.Start => "ButtonStart",
        N64Control.Z => "ButtonZ",
        N64Control.R => "ButtonR",
        N64Control.L => "ButtonL",
        N64Control.AnalogUp => "AnalogUp",
        N64Control.AnalogDown => "AnalogDown",
        N64Control.AnalogLeft => "AnalogLeft",
        N64Control.AnalogRight => "AnalogRight",
        _ => throw new ArgumentOutOfRangeException(nameof(c))
    };

    public static string DisplayName(N64Control c) => c switch
    {
        N64Control.DPadUp => "D-Pad ↑", N64Control.DPadDown => "D-Pad ↓",
        N64Control.DPadLeft => "D-Pad ←", N64Control.DPadRight => "D-Pad →",
        N64Control.CUp => "C ↑", N64Control.CDown => "C ↓", N64Control.CLeft => "C ←", N64Control.CRight => "C →",
        N64Control.AnalogUp => "Stick ↑", N64Control.AnalogDown => "Stick ↓",
        N64Control.AnalogLeft => "Stick ←", N64Control.AnalogRight => "Stick →",
        _ => c.ToString()
    };

    public static IReadOnlyList<N64Control> All { get; } = Enum.GetValues<N64Control>();
}
