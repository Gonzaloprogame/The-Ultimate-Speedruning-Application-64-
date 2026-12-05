namespace Tusa64.LiveSplit.Design;

/// <summary>
/// An image as LiveSplit stores it in splits (segment icons, game icon) and layouts (background image): a
/// <c>System.Drawing.Bitmap</c> serialized with .NET's BinaryFormatter (MS-NRBF), base64 in a CDATA section.
/// A Bitmap serializes a single member, "Data", holding the PNG bytes, so the stream is a fixed 161-byte prefix,
/// the PNG and the MessageEnd byte:
/// <list type="bullet">
/// <item>SerializationHeader (17 bytes): root id 1, header id -1, version 1.0;</item>
/// <item>BinaryLibrary (87): id 2, "System.Drawing, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b03f5f7f11d50a3a";</item>
/// <item>ClassWithMembersAndTypes (42): id 1, "System.Drawing.Bitmap", 1 member "Data", PrimitiveArray of Byte, library 2;</item>
/// <item>MemberReference (5): id 3;</item>
/// <item>ArraySinglePrimitive (10): id 3, length = PNG size, Byte; then the PNG;</item>
/// <item>MessageEnd (1): 0x0B.</item>
/// </list>
/// .NET LiveSplit reads it with BinaryFormatter (SettingsHelper.GetImageFromElement for layouts; the .lss icons go
/// through livesplit-core). livesplit-core does not run BinaryFormatter: it skips the first 212 base64 characters
/// (159 bytes), drops 2 more bytes and the last one (helper.rs, <c>image()</c>) — which is exactly this layout,
/// so the PNG must start at byte 161.
/// </summary>
public static class LiveSplitImage
{
    public const int PrefixLength = 161;

    private static readonly byte[] Prefix = BuildPrefix();

    private static byte[] BuildPrefix()
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms, System.Text.Encoding.UTF8);
        // SerializationHeaderRecord
        w.Write((byte)0x00); w.Write(1); w.Write(-1); w.Write(1); w.Write(0);
        // BinaryLibrary
        w.Write((byte)0x0C); w.Write(2);
        w.Write("System.Drawing, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b03f5f7f11d50a3a");
        // ClassWithMembersAndTypes
        w.Write((byte)0x05); w.Write(1);
        w.Write("System.Drawing.Bitmap");
        w.Write(1);                // member count
        w.Write("Data");
        w.Write((byte)0x07);       // BinaryTypeEnum.PrimitiveArray
        w.Write((byte)0x02);       // PrimitiveTypeEnum.Byte
        w.Write(2);                // library id
        // MemberReference to the array
        w.Write((byte)0x09); w.Write(3);
        // ArraySinglePrimitive header (the length is written per image)
        w.Write((byte)0x0F); w.Write(3);
        w.Flush();
        var head = ms.ToArray();      // 156 bytes; length (4) + primitive type (1) follow
        if (head.Length != PrefixLength - 5) throw new InvalidOperationException("Bitmap template has the wrong size");
        return head;
    }

    public static byte[] Serialize(byte[] png)
    {
        if (PngWriter.ReadSize(png) is null) throw new ArgumentException("Not a PNG", nameof(png));
        var result = new byte[PrefixLength + png.Length + 1];
        Prefix.CopyTo(result, 0);
        BitConverter.TryWriteBytes(result.AsSpan(Prefix.Length, 4), png.Length); // little-endian on every .NET platform we run on
        result[Prefix.Length + 4] = 0x02; // PrimitiveTypeEnum.Byte
        png.CopyTo(result, PrefixLength);
        result[^1] = 0x0B; // MessageEnd
        return result;
    }

    public static string ToBase64(byte[] png) => Convert.ToBase64String(Serialize(png));

    /// <summary>
    /// The PNG inside an image element's text, extracted the way livesplit-core does it (skip 212 base64 characters,
    /// drop 2 bytes and the last one); null when the element is empty or holds something else.
    /// </summary>
    public static byte[]? ExtractPng(string? base64)
    {
        if (string.IsNullOrWhiteSpace(base64)) return null;
        var text = base64.Trim();
        if (text.Length < 216) return null;
        byte[] decoded;
        try { decoded = Convert.FromBase64String(text[212..]); }
        catch (FormatException) { return null; }
        if (decoded.Length < 3) return null;
        var png = decoded[2..^1];
        return PngWriter.ReadSize(png) is null ? null : png;
    }
}
