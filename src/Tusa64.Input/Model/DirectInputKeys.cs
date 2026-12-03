namespace Tusa64.Input.Model;

/// <summary>DirectInput keyboard scan codes (dinput.h DIK_* constants) used by Project64 3.0.x for keyboard bindings.</summary>
public static class DirectInputKeys
{
    private static readonly Dictionary<int, string> Names = new()
    {
        [0x01] = "Esc", [0x02] = "1", [0x03] = "2", [0x04] = "3", [0x05] = "4", [0x06] = "5", [0x07] = "6", [0x08] = "7",
        [0x09] = "8", [0x0A] = "9", [0x0B] = "0", [0x0C] = "-", [0x0D] = "=", [0x0E] = "Backspace", [0x0F] = "Tab",
        [0x10] = "Q", [0x11] = "W", [0x12] = "E", [0x13] = "R", [0x14] = "T", [0x15] = "Y", [0x16] = "U", [0x17] = "I",
        [0x18] = "O", [0x19] = "P", [0x1A] = "[", [0x1B] = "]", [0x1C] = "Enter", [0x1D] = "LCtrl", [0x1E] = "A", [0x1F] = "S",
        [0x20] = "D", [0x21] = "F", [0x22] = "G", [0x23] = "H", [0x24] = "J", [0x25] = "K", [0x26] = "L", [0x27] = ";",
        [0x28] = "'", [0x29] = "`", [0x2A] = "LShift", [0x2B] = "\\", [0x2C] = "Z", [0x2D] = "X", [0x2E] = "C", [0x2F] = "V",
        [0x30] = "B", [0x31] = "N", [0x32] = "M", [0x33] = ",", [0x34] = ".", [0x35] = "/", [0x36] = "RShift", [0x37] = "Num*",
        [0x38] = "LAlt", [0x39] = "Space", [0x3A] = "CapsLock",
        [0x3B] = "F1", [0x3C] = "F2", [0x3D] = "F3", [0x3E] = "F4", [0x3F] = "F5", [0x40] = "F6", [0x41] = "F7", [0x42] = "F8", [0x43] = "F9", [0x44] = "F10",
        [0x47] = "Num7", [0x48] = "Num8", [0x49] = "Num9", [0x4A] = "Num-", [0x4B] = "Num4", [0x4C] = "Num5", [0x4D] = "Num6",
        [0x4E] = "Num+", [0x4F] = "Num1", [0x50] = "Num2", [0x51] = "Num3", [0x52] = "Num0", [0x53] = "Num.",
        [0x57] = "F11", [0x58] = "F12", [0x9C] = "NumEnter", [0x9D] = "RCtrl", [0xB5] = "Num/", [0xB8] = "RAlt",
        [0xC7] = "Home", [0xC8] = "Up", [0xC9] = "PageUp", [0xCB] = "Left", [0xCD] = "Right", [0xCF] = "End",
        [0xD0] = "Down", [0xD1] = "PageDown", [0xD2] = "Insert", [0xD3] = "Delete",
    };

    public static string Name(int code) => Names.TryGetValue(code, out var n) ? n : $"0x{code:X2}";
    public static IReadOnlyDictionary<int, string> All => Names;

    /// <summary>Map a WPF/WinForms virtual-key independent key name to a DIK code (used by the keyboard binder).</summary>
    public static int? FromName(string name) =>
        Names.FirstOrDefault(kv => kv.Value.Equals(name, StringComparison.OrdinalIgnoreCase)) is { Value: not null } kv ? kv.Key : null;
}
