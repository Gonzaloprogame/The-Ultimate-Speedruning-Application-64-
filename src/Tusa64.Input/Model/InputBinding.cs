using System.Text.Json.Serialization;

namespace Tusa64.Input.Model;

/// <summary>Kinds mirror Project64-input BtnType (Source/Project64-input/Button.h).</summary>
public enum BindingKind
{
    Unassigned = 0,
    JoyButton = 1,
    JoyAxis = 2,
    JoyPov = 3,
    JoySlider = 4,
    Key = 5,
}

/// <summary>Raw-value direction of an axis. DirectInput axes report low values for up/left.</summary>
public enum AxisDirection
{
    /// <summary>Raw value toward the minimum (Project64: AI_AXE_POSITIVE = 0).</summary>
    Low = 0,
    /// <summary>Raw value toward the maximum (Project64: AI_AXE_NEGATIVE = 1).</summary>
    High = 1,
}

/// <summary>Project64-input AI_POV values (UP=0, RIGHT=1, DOWN=2, LEFT=3).</summary>
public enum PovDirection { Up = 0, Right = 1, Down = 2, Left = 3 }

/// <summary>
/// One physical input. Index meaning per kind:
///  JoyButton: button number; JoyAxis/JoySlider: DIJOYSTATE 32-bit slot (X=0,Y=1,Z=2,Rx=3,Ry=4,Rz=5,Slider0=6,Slider1=7);
///  JoyPov: POV number (0-3); Key: DirectInput scan code (DIK_*).
/// </summary>
public sealed record InputBinding
{
    public BindingKind Kind { get; init; }
    public int Index { get; init; }
    public AxisDirection Direction { get; init; }
    public PovDirection Pov { get; init; }

    public static InputBinding None { get; } = new() { Kind = BindingKind.Unassigned };
    public static InputBinding Button(int index) => new() { Kind = BindingKind.JoyButton, Index = index };
    public static InputBinding Axis(int slot, AxisDirection dir) => new() { Kind = slot >= 6 ? BindingKind.JoySlider : BindingKind.JoyAxis, Index = slot, Direction = dir };
    public static InputBinding Hat(int pov, PovDirection dir) => new() { Kind = BindingKind.JoyPov, Index = pov, Pov = dir };
    public static InputBinding KeyCode(int dik) => new() { Kind = BindingKind.Key, Index = dik };

    [JsonIgnore]
    public bool IsKeyboard => Kind == BindingKind.Key;

    public static readonly string[] AxisNames = { "X", "Y", "Z", "Rx", "Ry", "Rz", "Slider0", "Slider1" };

    public override string ToString() => Kind switch
    {
        BindingKind.Unassigned => "—",
        BindingKind.JoyButton => $"Button {Index}",
        BindingKind.JoyAxis or BindingKind.JoySlider => $"Axis {(Index < AxisNames.Length ? AxisNames[Index] : Index.ToString())}{(Direction == AxisDirection.Low ? "-" : "+")}",
        BindingKind.JoyPov => $"POV{Index} {Pov}",
        BindingKind.Key => $"Key {DirectInputKeys.Name(Index)}",
        _ => "?"
    };
}
