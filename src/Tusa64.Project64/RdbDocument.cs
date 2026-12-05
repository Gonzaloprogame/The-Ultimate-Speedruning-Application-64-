using System.Text;

namespace Tusa64.Project64;

/// <summary>
/// Minimal, lossless editor for Project64 1.6's ROM database (Project64.rdb): an INI-like text file in Latin-1 with
/// CRLF line endings, one section per ROM named "[CRC1-CRC2-C:country]" (format string "%08X-%08X-C:%X" in
/// Project64.exe 1.6). Only the lines TUSA64 changes are touched; comments, spacing, order and every other ROM entry
/// are written back byte for byte. The same line-preserving editor is used for GLideN64.ini (Qt QSettings IniFormat).
/// </summary>
public sealed class RdbDocument
{
    private static readonly Encoding Latin1 = Encoding.Latin1;
    private readonly List<string> _lines;
    private readonly string _newLine;
    private readonly bool _endsWithNewLine;

    private RdbDocument(List<string> lines, string newLine, bool endsWithNewLine)
    {
        _lines = lines;
        _newLine = newLine;
        _endsWithNewLine = endsWithNewLine;
    }

    public static RdbDocument Load(string path) => Parse(File.ReadAllText(path, Latin1));

    public static RdbDocument Parse(string text)
    {
        var newLine = text.Contains("\r\n") ? "\r\n" : "\n";
        var ends = text.EndsWith(newLine, StringComparison.Ordinal);
        var body = ends ? text[..^newLine.Length] : text;
        var lines = text.Length == 0 ? new List<string>() : body.Split(newLine).ToList();
        return new RdbDocument(lines, newLine, ends);
    }

    public override string ToString()
    {
        var s = string.Join(_newLine, _lines);
        return _endsWithNewLine ? s + _newLine : s;
    }

    public void Save(string path) => File.WriteAllText(path, ToString(), Latin1);

    private static string? SectionName(string line)
    {
        var t = line.TrimStart();
        if (!t.StartsWith('[')) return null;
        var end = t.IndexOf(']');
        return end > 1 ? t[1..end].Trim() : null;
    }

    private static (string Key, string Value)? KeyValue(string line)
    {
        var t = line.TrimStart();
        if (t.Length == 0 || t.StartsWith("//") || t.StartsWith('[') || t.StartsWith(';')) return null;
        var eq = t.IndexOf('=');
        return eq <= 0 ? null : (t[..eq].Trim(), t[(eq + 1)..]);
    }

    /// <summary>Index of the section header line and the end (exclusive) of its body, or null when missing.</summary>
    private (int Header, int End)? FindSection(string section)
    {
        for (int i = 0; i < _lines.Count; i++)
        {
            if (!string.Equals(SectionName(_lines[i]), section, StringComparison.OrdinalIgnoreCase)) continue;
            int end = i + 1;
            while (end < _lines.Count && SectionName(_lines[end]) is null) end++;
            return (i, end);
        }
        return null;
    }

    public bool HasSection(string section) => FindSection(section) is not null;

    public string? Get(string section, string key)
    {
        if (FindSection(section) is not { } s) return null;
        for (int i = s.Header + 1; i < s.End; i++)
            if (KeyValue(_lines[i]) is { } kv && string.Equals(kv.Key, key, StringComparison.OrdinalIgnoreCase))
                return kv.Value.TrimEnd();
        return null;
    }

    /// <summary>Set a value, keeping the rest of the file intact. Missing keys go after the section's last entry;
    /// a missing section is appended at the end of the file.</summary>
    public void Set(string section, string key, string value)
    {
        if (key.Contains('=') || key.Contains('\n') || value.Contains('\n') || value.Contains('\r'))
            throw new ArgumentException("Invalid RDB key/value");
        if (FindSection(section) is not { } s)
        {
            if (_lines.Count > 0 && _lines[^1].Length != 0) _lines.Add("");
            _lines.Add($"[{section}]");
            _lines.Add($"{key}={value}");
            return;
        }
        int lastEntry = s.Header;
        for (int i = s.Header + 1; i < s.End; i++)
        {
            if (KeyValue(_lines[i]) is not { } kv) continue;
            lastEntry = i;
            if (!string.Equals(kv.Key, key, StringComparison.OrdinalIgnoreCase)) continue;
            var indent = _lines[i][..(_lines[i].Length - _lines[i].TrimStart().Length)];
            _lines[i] = $"{indent}{kv.Key}={value}";
            return;
        }
        _lines.Insert(lastEntry + 1, $"{key}={value}");
    }
}
