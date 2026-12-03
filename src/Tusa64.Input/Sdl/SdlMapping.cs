namespace Tusa64.Input.Sdl;

/// <summary>Physical element referenced by an SDL mapping ("b3", "a2", "+a2", "-a2", "a2~", "h0.4").</summary>
public sealed record SdlElement
{
    public char Type { get; init; }          // 'b' button, 'a' axis, 'h' hat
    public int Index { get; init; }
    public int HatMask { get; init; }        // 1 up, 2 right, 4 down, 8 left
    public char Half { get; init; }          // '+', '-' or '\0' (full axis)
    public bool Inverted { get; init; }

    public static SdlElement? Parse(string s)
    {
        s = s.Trim();
        if (s.Length < 2) return null;
        char half = '\0';
        if (s[0] is '+' or '-') { half = s[0]; s = s[1..]; }
        bool inverted = s.EndsWith('~');
        if (inverted) s = s[..^1];
        switch (s[0])
        {
            case 'b' when int.TryParse(s[1..], out var b):
                return new SdlElement { Type = 'b', Index = b };
            case 'a' when int.TryParse(s[1..], out var a):
                return new SdlElement { Type = 'a', Index = a, Half = half, Inverted = inverted };
            case 'h':
                var parts = s[1..].Split('.');
                if (parts.Length == 2 && int.TryParse(parts[0], out var h) && int.TryParse(parts[1], out var m))
                    return new SdlElement { Type = 'h', Index = h, HatMask = m };
                return null;
            default: return null;
        }
    }

    public override string ToString() => Type switch
    {
        'b' => $"b{Index}",
        'a' => $"{(Half == '\0' ? "" : Half.ToString())}a{Index}{(Inverted ? "~" : "")}",
        'h' => $"h{Index}.{HatMask}",
        _ => "?"
    };
}

/// <summary>One line of SDL_GameControllerDB: "GUID,Name,key:element,...,platform:Windows,".</summary>
public sealed record SdlMapping
{
    public required string Guid { get; init; }
    public required string Name { get; init; }
    public string Platform { get; init; } = "";
    /// <summary>Gamepad element name (e.g. "a", "leftx", "+leftx", "lefttrigger") to physical element.</summary>
    public Dictionary<string, SdlElement> Elements { get; init; } = new(StringComparer.OrdinalIgnoreCase);

    public ushort VendorId => ParseLe16(8);
    public ushort ProductId => ParseLe16(16);

    private ushort ParseLe16(int offset)
    {
        if (Guid.Length < offset + 4) return 0;
        var lo = Convert.ToByte(Guid.Substring(offset, 2), 16);
        var hi = Convert.ToByte(Guid.Substring(offset + 2, 2), 16);
        return (ushort)(lo | (hi << 8));
    }

    public static SdlMapping? Parse(string line)
    {
        line = line.Trim();
        if (line.Length == 0 || line[0] == '#') return null;
        var parts = line.Split(',');
        if (parts.Length < 3 || parts[0].Length != 32) return null;
        var map = new SdlMapping { Guid = parts[0].ToLowerInvariant(), Name = parts[1] };
        string platform = "";
        foreach (var p in parts.Skip(2))
        {
            var idx = p.IndexOf(':');
            if (idx <= 0) continue;
            var key = p[..idx];
            var val = p[(idx + 1)..];
            if (key.Equals("platform", StringComparison.OrdinalIgnoreCase)) { platform = val; continue; }
            if (SdlElement.Parse(val) is { } el) map.Elements[key] = el;
        }
        return map with { Platform = platform };
    }
}

/// <summary>Subset of SDL_GameControllerDB (zlib license) shipped with TUSA64 plus any user-provided file.</summary>
public sealed class SdlMappingDatabase
{
    private readonly List<SdlMapping> _mappings = new();
    public IReadOnlyList<SdlMapping> Mappings => _mappings;

    public static SdlMappingDatabase Load(params string[] paths)
    {
        var db = new SdlMappingDatabase();
        foreach (var path in paths.Where(File.Exists))
            db.AddLines(File.ReadLines(path));
        return db;
    }

    public void AddLines(IEnumerable<string> lines)
    {
        foreach (var l in lines)
            if (SdlMapping.Parse(l) is { } m) _mappings.Add(m);
    }

    /// <summary>Find the Windows mapping for a VID/PID (DirectInput entries).</summary>
    public SdlMapping? FindWindows(ushort vid, ushort pid) =>
        _mappings.LastOrDefault(m => m.Platform.Equals("Windows", StringComparison.OrdinalIgnoreCase) && m.VendorId == vid && m.ProductId == pid);
}
