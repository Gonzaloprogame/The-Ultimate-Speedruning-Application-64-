using System.Text;

namespace Tusa64.Core.Config;

/// <summary>
/// Lossless INI document: keeps comments, blank lines, ordering and unknown sections untouched so that
/// TUSA64 only changes the exact keys it is asked to change. Section and key lookups are case-insensitive
/// (Windows GetPrivateProfileString semantics, which Project64 relies on).
/// Section names may contain backslashes (e.g. "Input\Controller 1").
/// </summary>
public sealed class IniDocument
{
    private abstract record Line;
    private sealed record RawLine(string Text) : Line;
    private sealed record SectionLine(string Name, string Text) : Line;
    private sealed record KeyLine(string Key, string Value) : Line;

    private readonly List<Line> _lines = new();
    public string NewLine { get; set; } = "\r\n";

    public static IniDocument Parse(string text)
    {
        var doc = new IniDocument();
        if (text.Contains("\r\n")) doc.NewLine = "\r\n";
        else if (text.Contains('\n')) doc.NewLine = "\n";
        if (text.Length > 0 && text[0] == '﻿') text = text[1..];
        var lines = text.Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            var line = lines[i].TrimEnd('\r');
            if (i == lines.Length - 1 && line.Length == 0) break;
            var trimmed = line.Trim();
            if (trimmed.StartsWith('[') && trimmed.EndsWith(']'))
                doc._lines.Add(new SectionLine(trimmed[1..^1].Trim(), line));
            else if (trimmed.Length > 0 && trimmed[0] != ';' && trimmed[0] != '#' && trimmed.Contains('='))
            {
                int eq = line.IndexOf('=');
                doc._lines.Add(new KeyLine(line[..eq].Trim(), line[(eq + 1)..].Trim()));
            }
            else doc._lines.Add(new RawLine(line));
        }
        return doc;
    }

    public static IniDocument Load(string path) =>
        File.Exists(path) ? Parse(File.ReadAllText(path)) : new IniDocument();

    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var tmp = path + ".tusa64tmp";
        File.WriteAllText(tmp, ToString(), new UTF8Encoding(false));
        File.Move(tmp, path, overwrite: true);
    }

    public IEnumerable<string> Sections => _lines.OfType<SectionLine>().Select(s => s.Name).Distinct(StringComparer.OrdinalIgnoreCase);

    public string? Get(string section, string key)
    {
        string? current = null;
        foreach (var l in _lines)
        {
            if (l is SectionLine s) current = s.Name;
            else if (l is KeyLine k && current is not null &&
                     current.Equals(section, StringComparison.OrdinalIgnoreCase) &&
                     k.Key.Equals(key, StringComparison.OrdinalIgnoreCase))
                return k.Value;
        }
        return null;
    }

    public IReadOnlyDictionary<string, string> GetSection(string section)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        string? current = null;
        foreach (var l in _lines)
        {
            if (l is SectionLine s) current = s.Name;
            else if (l is KeyLine k && string.Equals(current, section, StringComparison.OrdinalIgnoreCase))
                result[k.Key] = k.Value;
        }
        return result;
    }

    public void Set(string section, string key, string value)
    {
        int sectionStart = -1, lastInSection = -1;
        string? current = null;
        for (int i = 0; i < _lines.Count; i++)
        {
            var l = _lines[i];
            if (l is SectionLine s)
            {
                current = s.Name;
                if (current.Equals(section, StringComparison.OrdinalIgnoreCase)) { sectionStart = i; lastInSection = i; }
                continue;
            }
            if (!string.Equals(current, section, StringComparison.OrdinalIgnoreCase)) continue;
            if (l is KeyLine k)
            {
                lastInSection = i;
                if (k.Key.Equals(key, StringComparison.OrdinalIgnoreCase))
                {
                    _lines[i] = k with { Value = value };
                    return;
                }
            }
        }

        if (sectionStart < 0)
        {
            if (_lines.Count > 0 && _lines[^1] is not RawLine { Text.Length: 0 }) _lines.Add(new RawLine(""));
            _lines.Add(new SectionLine(section, "[" + section + "]"));
            _lines.Add(new KeyLine(key, value));
        }
        else
        {
            _lines.Insert(lastInSection + 1, new KeyLine(key, value));
        }
    }

    public bool Remove(string section, string key)
    {
        string? current = null;
        for (int i = 0; i < _lines.Count; i++)
        {
            if (_lines[i] is SectionLine s) current = s.Name;
            else if (_lines[i] is KeyLine k && string.Equals(current, section, StringComparison.OrdinalIgnoreCase) &&
                     k.Key.Equals(key, StringComparison.OrdinalIgnoreCase))
            {
                _lines.RemoveAt(i);
                return true;
            }
        }
        return false;
    }

    public override string ToString()
    {
        var sb = new StringBuilder();
        foreach (var l in _lines)
        {
            sb.Append(l switch
            {
                RawLine r => r.Text,
                SectionLine s => s.Text,
                KeyLine k => k.Key + "=" + k.Value,
                _ => ""
            });
            sb.Append(NewLine);
        }
        return sb.ToString();
    }
}
