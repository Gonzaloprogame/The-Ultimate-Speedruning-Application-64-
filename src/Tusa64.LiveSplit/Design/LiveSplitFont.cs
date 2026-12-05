namespace Tusa64.LiveSplit.Design;

[Flags]
public enum FontWeightStyle { Regular = 0, Bold = 1, Italic = 2 }

/// <summary>
/// A font as LiveSplit stores it in layouts: a <c>System.Drawing.Font</c> serialized with .NET's BinaryFormatter
/// (MS-NRBF), base64 in a CDATA section (SettingsHelper.CreateSetting(…, Font)). The record layout is fixed: a class
/// record "System.Drawing.Font" with members Name (string), Size (float), Style (FontStyle enum, int32) and
/// Unit (GraphicsUnit enum, int32). Only the name and the three values vary, so the bytes are produced from that
/// fixed template; <see cref="Serialize"/> reproduces byte for byte the three fonts of LiveSplit 1.8.37's own
/// DefaultLayout.lsl (checked in the tests).
/// </summary>
public sealed record LiveSplitFont(string Name, float SizePixels, FontWeightStyle Style = FontWeightStyle.Regular)
{
    /// <summary>GraphicsUnit.Pixel, the unit LiveSplit uses for every font it creates.</summary>
    private const int UnitPixel = 2;

    private static readonly byte[] Head = Convert.FromBase64String(
        "AAEAAAD/////AQAAAAAAAAAMAgAAAFFTeXN0ZW0uRHJhd2luZywgVmVyc2lvbj00LjAuMC4wLCBDdWx0dXJlPW5ldXRyYWwsIFB1YmxpY0tleVRva2VuPWIwM2Y1ZjdmMTFkNTBhM2EFAQAAABNTeXN0ZW0uRHJhd2luZy5Gb250BAAAAAROYW1lBFNpemUFU3R5bGUEVW5pdAEABAQLGFN5c3RlbS5EcmF3aW5nLkZvbnRTdHlsZQIAAAAbU3lzdGVtLkRyYXdpbmcuR3JhcGhpY3NVbml0AgAAAAIAAAAGAwAAAA==");

    // 05 FCFFFFFF "System.Drawing.FontStyle" 1 member "value__" (primitive int32) library 2
    private static readonly byte[] StyleRecord = Convert.FromHexString(
        "05fcffffff1853797374656d2e44726177696e672e466f6e745374796c65010000000776616c75655f5f000802000000");

    // 05 FBFFFFFF "System.Drawing.GraphicsUnit" 1 member "value__" (primitive int32) library 2
    private static readonly byte[] UnitRecord = Convert.FromHexString(
        "05fbffffff1b53797374656d2e44726177696e672e4772617068696373556e6974010000000776616c75655f5f000802000000");

    public byte[] Serialize()
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms, System.Text.Encoding.UTF8);
        w.Write(Head);
        // LengthPrefixedString: 7-bit encoded length, then UTF-8 bytes (BinaryWriter.Write(string) does exactly this).
        w.Write(Name);
        w.Write(SizePixels);
        w.Write(StyleRecord);
        w.Write((int)Style);
        w.Write(UnitRecord);
        w.Write(UnitPixel);
        w.Write((byte)0x0B); // MessageEnd
        w.Flush();
        return ms.ToArray();
    }

    public string ToBase64() => Convert.ToBase64String(Serialize());
}
