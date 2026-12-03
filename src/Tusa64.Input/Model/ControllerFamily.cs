namespace Tusa64.Input.Model;

public enum ControllerFamily { Unknown, Xbox360, XboxOne, DualShock4, DualSense, SwitchPro, JoyCon, Keyboard, Generic }

/// <summary>Identifies controllers by USB vendor/product id. Every id below has an entry in SDL_GameControllerDB (mdqinc/SDL_GameControllerDB).</summary>
public static class ControllerIdentification
{
    public const ushort Sony = 0x054C, Microsoft = 0x045E, Nintendo = 0x057E;

    public static ControllerFamily Identify(ushort vendorId, ushort productId) => (vendorId, productId) switch
    {
        (Sony, 0x05C4 or 0x09CC or 0x0BA0) => ControllerFamily.DualShock4,
        (Sony, 0x0CE6 or 0x0DF2) => ControllerFamily.DualSense,
        (Microsoft, 0x028E or 0x0291 or 0x0719) => ControllerFamily.Xbox360,
        (Microsoft, 0x02D1 or 0x02DD or 0x02E3 or 0x02EA or 0x02FD or 0x0B00 or 0x0B05 or 0x0B12 or 0x0B13 or 0x0B20 or 0x0B22) => ControllerFamily.XboxOne,
        (Nintendo, 0x2009) => ControllerFamily.SwitchPro,
        (Nintendo, 0x2006 or 0x2007) => ControllerFamily.JoyCon,
        _ => ControllerFamily.Generic,
    };

    /// <summary>
    /// DirectInput encodes VID/PID in the product GUID: Data1 = (PID &lt;&lt; 16) | VID
    /// (e.g. {05C4054C-0000-0000-0000-504944564944} for a DualShock 4).
    /// </summary>
    public static (ushort Vid, ushort Pid) FromDirectInputProductGuid(Guid productGuid)
    {
        var bytes = productGuid.ToByteArray();
        uint data1 = BitConverter.ToUInt32(bytes, 0);
        return ((ushort)(data1 & 0xFFFF), (ushort)(data1 >> 16));
    }

    public static string DisplayName(ControllerFamily f) => f switch
    {
        ControllerFamily.Xbox360 => "Xbox 360",
        ControllerFamily.XboxOne => "Xbox One / Series",
        ControllerFamily.DualShock4 => "PS4 DualShock 4",
        ControllerFamily.DualSense => "PS5 DualSense",
        ControllerFamily.SwitchPro => "Nintendo Switch Pro",
        ControllerFamily.JoyCon => "Nintendo Joy-Con",
        ControllerFamily.Keyboard => "Teclado",
        ControllerFamily.Generic => "Mando genérico",
        _ => "Desconocido",
    };
}
