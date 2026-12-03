using System.Runtime.InteropServices;
using System.Windows.Input;

namespace Tusa64.App.Infrastructure;

/// <summary>
/// Converts WPF keys to DirectInput key codes (DIK_*). DIK codes are PC set-1 scan codes, with extended (E0-prefixed)
/// keys mapped to code | 0x80 (e.g. DIK_UP = 0xC8 = 0x48 | 0x80). MapVirtualKey(MAPVK_VK_TO_VSC_EX) returns 0xE0xx
/// for extended keys on Windows Vista and later.
/// </summary>
public static class KeyboardScanCodes
{
    private const uint MAPVK_VK_TO_VSC_EX = 4;

    [DllImport("user32.dll")]
    private static extern uint MapVirtualKeyW(uint uCode, uint uMapType);

    public static int? ToDik(Key key)
    {
        if (key == Key.None) return null;
        var vk = KeyInterop.VirtualKeyFromKey(key);
        if (vk == 0) return null;
        var sc = MapVirtualKeyW((uint)vk, MAPVK_VK_TO_VSC_EX);
        if (sc == 0) return null;
        var code = (int)(sc & 0xFF);
        if ((sc & 0xFF00) is 0xE000 or 0xE100) code |= 0x80;
        return code;
    }
}
