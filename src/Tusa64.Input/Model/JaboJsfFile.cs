namespace Tusa64.Input.Model;

/// <summary>
/// "Joystick Save File" (*.jsf) of Jabo's DirectInput7 1.6 / 1.6.1, the default input plugin of Project64 1.6.
///
/// Verified facts (see docs/RESEARCH.md): the plugin opens the file with "rb"/"w+b"; files are exactly 72 bytes with no
/// header: 18 little-endian 32-bit values in the order of the plugin's own button-name table (DigitalUp … C_Right).
/// For keyboard inputs each value is the DirectInput scan code (DIK_*): three real files from a Project64 1.6
/// distribution and a registry export of the same plugin decode to its documented default keys.
///
/// Gamepad inputs have bit 16 set (0x10000 | x). Evidence: three real gamepad .jsf files saved with the 1.6 plugin
/// (archive.org: "AJUSTES JOYSTICK.jsf" and two "Erika's PS3 CONTROLLER" profiles) plus the capture/label code of
/// BruceIV's unpacked 1.6.2 rebuild, whose 18 joystick labels (Joy Left, Joy Right, Joy Up, Joy Down, S-, S+,
/// Pov Left/Right/Up/Down, Rx-/+, Ry-/+, Rz-/+, Z-/+) are numbered 0x100..0x111. The 1.6 files use the same order in
/// steps of 0x10 (0x100..0x210): all 12 axis/POV values they contain decode to the direction of the slot that holds
/// them (e.g. AnalogUp = Pov Up, C-Up = Rz-, DigitalLeft = X-). Buttons are 0x10000 | button number.
/// Rx/Ry sit between verified entries of that table; POV 1-3 and sliders (whose index encoding is unknown) are refused.
/// Files made by BruceIV's 1.6.2 rebuild (header "CP_1.7.1", 0x100..0x111 numbering) are a different format.
/// </summary>
public static class JaboJsfFile
{
    public const int Size = 72;
    public const string Extension = ".jsf";

    /// <summary>Field order = the plugin's name table: DigitalUp, DigitalDown, DigitalLeft, DigitalRight, AnalogUp,
    /// AnalogDown, AnalogLeft, AnalogRight, A, B, Start, Z, L, R, C_Up, C_Down, C_Left, C_Right.</summary>
    public static readonly N64Control[] Order =
    {
        N64Control.DPadUp, N64Control.DPadDown, N64Control.DPadLeft, N64Control.DPadRight,
        N64Control.AnalogUp, N64Control.AnalogDown, N64Control.AnalogLeft, N64Control.AnalogRight,
        N64Control.A, N64Control.B, N64Control.Start, N64Control.Z, N64Control.L, N64Control.R,
        N64Control.CUp, N64Control.CDown, N64Control.CLeft, N64Control.CRight,
    };

    public sealed record ExportResult(byte[]? Data, IReadOnlyList<string> Problems, IReadOnlyList<string> Warnings);

    public sealed record ImportResult(Dictionary<N64Control, InputBinding> Bindings, IReadOnlyList<string> Warnings);

    /// <summary>Build the 72-byte file. Returns Data = null (with Problems) when the profile cannot be represented.</summary>
    public static ExportResult Export(ControllerProfile profile)
    {
        var problems = new List<string>();
        var warnings = new List<string>();
        var data = new byte[Size];
        for (var i = 0; i < Order.Length; i++)
        {
            var c = Order[i];
            var b = profile.Get(c);
            switch (b.Kind)
            {
                case BindingKind.Key when b.Index is > 0 and <= 0xFF:
                    BitConverter.TryWriteBytes(data.AsSpan(i * 4, 4), b.Index);
                    break;
                case BindingKind.JoyButton or BindingKind.JoyAxis or BindingKind.JoyPov or BindingKind.JoySlider:
                    if (EncodeGamepad(b) is uint v) BitConverter.TryWriteBytes(data.AsSpan(i * 4, 4), v);
                    else problems.Add($"{N64ControlInfo.DisplayName(c)}: {b} no se puede guardar en un .jsf de Jabo (solo POV 0, sin sliders, botones 0-31).");
                    break;
                case BindingKind.Unassigned:
                    // No DIK_ constant has the value 0, so this input can never be pressed.
                    warnings.Add($"{N64ControlInfo.DisplayName(c)} queda sin asignar.");
                    break;
                case BindingKind.Key:
                    problems.Add($"{N64ControlInfo.DisplayName(c)}: código de tecla no válido ({b.Index}).");
                    break;
                default:
                    problems.Add($"{N64ControlInfo.DisplayName(c)}: tipo de entrada no soportado ({b}).");
                    break;
            }
        }
        if (problems.Count > 0) return new ExportResult(null, problems, warnings);
        if (!BitConverter.IsLittleEndian) throw new PlatformNotSupportedException("Big-endian");
        return new ExportResult(data, problems, warnings);
    }

    public static ImportResult Import(ReadOnlySpan<byte> data)
    {
        if (data.Length >= 8 && data[..8].SequenceEqual("CP_1.7.1"u8))
            throw new InvalidDataException("Es un perfil del plugin 1.6.2 de BruceIV (cabecera CP_1.7.1), no de Jabo's DirectInput7 1.6/1.6.1.");
        if (data.Length != Size)
            throw new InvalidDataException($"Un .jsf de Jabo's DirectInput7 1.6 mide {Size} bytes; este mide {data.Length}.");
        var bindings = new Dictionary<N64Control, InputBinding>();
        var warnings = new List<string>();
        for (var i = 0; i < Order.Length; i++)
        {
            var v = BitConverter.ToUInt32(data.Slice(i * 4, 4));
            var c = Order[i];
            if (v == 0) bindings[c] = InputBinding.None;
            else if (v <= 0xFF) bindings[c] = InputBinding.KeyCode((int)v);
            else if (DecodeGamepad(v) is { } pad) bindings[c] = pad;
            else
            {
                bindings[c] = InputBinding.None;
                warnings.Add($"{N64ControlInfo.DisplayName(c)}: valor 0x{v:X8} desconocido, no se importa.");
            }
        }
        return new ImportResult(bindings, warnings);
    }

    private const uint JoyFlag = 0x10000;

    /// <summary>Axis/POV codes of the 1.6 plugin (low 16 bits), in the plugin's label-table order × 0x10.</summary>
    private static readonly (InputBinding Binding, uint Code)[] AxisCodes =
    {
        (InputBinding.Axis(0, AxisDirection.Low), 0x100), (InputBinding.Axis(0, AxisDirection.High), 0x110),
        (InputBinding.Axis(1, AxisDirection.Low), 0x120), (InputBinding.Axis(1, AxisDirection.High), 0x130),
        (InputBinding.Hat(0, PovDirection.Left), 0x160), (InputBinding.Hat(0, PovDirection.Right), 0x170),
        (InputBinding.Hat(0, PovDirection.Up), 0x180), (InputBinding.Hat(0, PovDirection.Down), 0x190),
        (InputBinding.Axis(3, AxisDirection.Low), 0x1A0), (InputBinding.Axis(3, AxisDirection.High), 0x1B0),
        (InputBinding.Axis(4, AxisDirection.Low), 0x1C0), (InputBinding.Axis(4, AxisDirection.High), 0x1D0),
        (InputBinding.Axis(5, AxisDirection.Low), 0x1E0), (InputBinding.Axis(5, AxisDirection.High), 0x1F0),
        (InputBinding.Axis(2, AxisDirection.Low), 0x200), (InputBinding.Axis(2, AxisDirection.High), 0x210),
    };

    public static uint? EncodeGamepad(InputBinding b)
    {
        if (b.Kind == BindingKind.JoyButton) return b.Index is >= 0 and < 32 ? JoyFlag | (uint)b.Index : null;
        foreach (var (binding, code) in AxisCodes)
            if (binding.Kind == b.Kind && binding.Index == b.Index &&
                (b.Kind == BindingKind.JoyPov ? binding.Pov == b.Pov : binding.Direction == b.Direction))
                return JoyFlag | code;
        return null;
    }

    public static InputBinding? DecodeGamepad(uint value)
    {
        if ((value & 0xFFFE0000) != 0 || (value & JoyFlag) == 0) return null;
        var lo = value & 0xFFFF;
        if (lo < 32) return InputBinding.Button((int)lo);
        foreach (var (binding, code) in AxisCodes) if (code == lo) return binding;
        return null;
    }
}
