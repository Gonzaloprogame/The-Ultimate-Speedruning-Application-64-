namespace Tusa64.Input.Model;

/// <summary>
/// "Joystick Save File" (*.jsf) of Jabo's DirectInput7 1.6 / 1.6.1, the default input plugin of Project64 1.6.
///
/// Verified facts (see docs/RESEARCH.md): the plugin opens the file with "rb"/"w+b"; files are exactly 72 bytes with no
/// header: 18 little-endian 32-bit values in the order of the plugin's own button-name table (DigitalUp … C_Right).
/// For keyboard inputs each value is the DirectInput scan code (DIK_*): three real files from a Project64 1.6
/// distribution and a registry export of the same plugin decode to its documented default keys.
///
/// NOT verified: how the plugin encodes gamepad buttons/axes/POVs inside these values. Only keyboard bindings are
/// written; a profile with gamepad bindings is refused rather than guessed. Files made by BruceIV's 1.6.2 rebuild
/// (header "CP_1.7.1", different order) are a different format and are rejected.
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
                case BindingKind.Unassigned:
                    // No DIK_ constant has the value 0, so this input can never be pressed.
                    warnings.Add($"{N64ControlInfo.DisplayName(c)} queda sin asignar.");
                    break;
                case BindingKind.Key:
                    problems.Add($"{N64ControlInfo.DisplayName(c)}: código de tecla no válido ({b.Index}).");
                    break;
                default:
                    problems.Add($"{N64ControlInfo.DisplayName(c)} usa el mando ({b}).");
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
            else
            {
                bindings[c] = InputBinding.None;
                warnings.Add($"{N64ControlInfo.DisplayName(c)}: entrada de mando 0x{v:X8} (formato no verificado, no se importa).");
            }
        }
        return new ImportResult(bindings, warnings);
    }
}
