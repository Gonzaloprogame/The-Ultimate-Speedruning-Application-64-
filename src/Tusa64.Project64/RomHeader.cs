using System.Text;

namespace Tusa64.Project64;

public enum RomByteOrder { BigEndian /* .z64 */, ByteSwapped /* .v64 */, LittleEndian /* .n64 */ }

/// <summary>
/// Reads (never writes) an N64 ROM header: CRC1 @0x10, CRC2 @0x14, internal name @0x20 (20 bytes),
/// country code @0x3E. Handles the three common dump byte orders. Used to check that the ROM chosen by the user
/// matches the game/region of the profile (CRC pair as listed in Project64.rdb).
/// </summary>
public sealed record RomHeader(string Path, RomByteOrder ByteOrder, uint Crc1, uint Crc2, string InternalName, char CountryCode, long FileSize)
{
    public string RdbKey => $"{Crc1:X8}-{Crc2:X8}-C:{(int)CountryCode:X2}";

    public static RomHeader Read(string path)
    {
        var buf = new byte[0x40];
        long size;
        using (var fs = File.OpenRead(path))
        {
            size = fs.Length;
            if (fs.Read(buf, 0, buf.Length) != buf.Length) throw new InvalidDataException("File too small to be an N64 ROM");
        }
        var order = (buf[0], buf[1], buf[2], buf[3]) switch
        {
            (0x80, 0x37, 0x12, 0x40) => RomByteOrder.BigEndian,
            (0x37, 0x80, 0x40, 0x12) => RomByteOrder.ByteSwapped,
            (0x40, 0x12, 0x37, 0x80) => RomByteOrder.LittleEndian,
            _ => throw new InvalidDataException("Unknown ROM format (not a .z64/.v64/.n64 N64 ROM)"),
        };
        var be = ToBigEndian(buf, order);
        uint U32(int o) => (uint)(be[o] << 24 | be[o + 1] << 16 | be[o + 2] << 8 | be[o + 3]);
        var name = Encoding.ASCII.GetString(be, 0x20, 20).TrimEnd('\0', ' ');
        return new RomHeader(path, order, U32(0x10), U32(0x14), name, (char)be[0x3E], size);
    }

    /// <summary>
    /// MD5 of the ROM in big-endian (.z64) byte order, whatever the file's order. Checksum lists such as the one in
    /// wermi's emulator guide are given for .z64 files ("….n64 or .v64 files will have different checksums").
    /// </summary>
    public static string Md5BigEndian(string path)
    {
        using var fs = File.OpenRead(path);
        var first = new byte[4];
        if (fs.Read(first, 0, 4) != 4) throw new InvalidDataException("File too small to be an N64 ROM");
        var order = (first[0], first[1], first[2], first[3]) switch
        {
            (0x80, 0x37, 0x12, 0x40) => RomByteOrder.BigEndian,
            (0x37, 0x80, 0x40, 0x12) => RomByteOrder.ByteSwapped,
            (0x40, 0x12, 0x37, 0x80) => RomByteOrder.LittleEndian,
            _ => throw new InvalidDataException("Unknown ROM format (not a .z64/.v64/.n64 N64 ROM)"),
        };
        fs.Position = 0;
        using var md5 = System.Security.Cryptography.MD5.Create();
        var buf = new byte[1 << 16];
        int n;
        while ((n = ReadFull(fs, buf)) > 0)
        {
            var chunk = order == RomByteOrder.BigEndian ? buf : ToBigEndian(buf, order);
            md5.TransformBlock(chunk, 0, n, null, 0);
        }
        md5.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
        return Convert.ToHexString(md5.Hash!).ToLowerInvariant();
    }

    private static int ReadFull(Stream s, byte[] buf)
    {
        int total = 0, n;
        while (total < buf.Length && (n = s.Read(buf, total, buf.Length - total)) > 0) total += n;
        return total;
    }

    private static byte[] ToBigEndian(byte[] src, RomByteOrder order)
    {
        var d = (byte[])src.Clone();
        for (int i = 0; i + 3 < d.Length; i += 4)
        {
            switch (order)
            {
                case RomByteOrder.ByteSwapped:
                    (d[i], d[i + 1]) = (src[i + 1], src[i]);
                    (d[i + 2], d[i + 3]) = (src[i + 3], src[i + 2]);
                    break;
                case RomByteOrder.LittleEndian:
                    d[i] = src[i + 3]; d[i + 1] = src[i + 2]; d[i + 2] = src[i + 1]; d[i + 3] = src[i];
                    break;
            }
        }
        return d;
    }
}
