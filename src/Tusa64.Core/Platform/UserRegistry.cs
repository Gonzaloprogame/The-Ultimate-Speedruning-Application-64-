using System.Runtime.Versioning;

namespace Tusa64.Core.Platform;

public enum RegValueKind { DWord, String, ExpandString, QWord, Binary, MultiString }

/// <summary>
/// A registry value under HKEY_CURRENT_USER. DWORD and REG_SZ are what Project64 1.6 uses; the other kinds exist so a
/// value can be saved and put back exactly as it was (same kind, same data).
/// </summary>
public sealed record RegValue(RegValueKind Kind, int DWord = 0, string? Text = null, long QWord = 0, byte[]? Bytes = null, string[]? Lines = null)
{
    public static RegValue Dword(int v) => new(RegValueKind.DWord, v);
    public static RegValue Str(string s) => new(RegValueKind.String, 0, s);

    /// <summary>Same kind and same data (records compare arrays by reference, this compares their contents).</summary>
    public bool SameAs(RegValue? other) =>
        other is not null && other.Kind == Kind && Kind switch
        {
            RegValueKind.DWord => other.DWord == DWord,
            RegValueKind.QWord => other.QWord == QWord,
            RegValueKind.Binary => (other.Bytes ?? Array.Empty<byte>()).AsSpan().SequenceEqual(Bytes ?? Array.Empty<byte>()),
            RegValueKind.MultiString => (other.Lines ?? Array.Empty<string>()).SequenceEqual(Lines ?? Array.Empty<string>()),
            _ => (other.Text ?? "") == (Text ?? ""),
        };

    public override string ToString() => Kind switch
    {
        RegValueKind.DWord => $"{DWord} (0x{DWord:X})",
        RegValueKind.QWord => $"{QWord} (0x{QWord:X})",
        RegValueKind.Binary => $"{Bytes?.Length ?? 0} byte(s)",
        RegValueKind.MultiString => string.Join(" | ", Lines ?? Array.Empty<string>()),
        _ => $"\"{Text}\"",
    };
}

/// <summary>
/// HKEY_CURRENT_USER access, abstracted so code that edits per-user settings of legacy programs
/// (e.g. Project64 1.6) can be tested without Windows.
/// </summary>
public interface IUserRegistry
{
    RegValue? Get(string subKey, string name);
    void Set(string subKey, string name, RegValue value);
    void Delete(string subKey, string name);
    /// <summary>Value names of a key ("" is the default value); null when the key does not exist.</summary>
    IReadOnlyList<string>? GetValueNames(string subKey);
    /// <summary>Direct sub key names (empty when the key does not exist).</summary>
    IReadOnlyList<string> GetSubKeyNames(string subKey);
    /// <summary>Delete a key with everything under it (nothing happens when it does not exist).</summary>
    void DeleteSubKeyTree(string subKey);
}

/// <summary>Real HKEY_CURRENT_USER. HKCU\Software is shared between 32- and 64-bit views, so 32-bit programs see the same values.</summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsUserRegistry : IUserRegistry
{
    public RegValue? Get(string subKey, string name)
    {
        using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(subKey);
        if (k is null) return null;
        var v = k.GetValue(name, null, Microsoft.Win32.RegistryValueOptions.DoNotExpandEnvironmentNames);
        if (v is null) return null;
        return k.GetValueKind(name) switch
        {
            Microsoft.Win32.RegistryValueKind.DWord => RegValue.Dword((int)v),
            Microsoft.Win32.RegistryValueKind.String => RegValue.Str((string)v),
            Microsoft.Win32.RegistryValueKind.ExpandString => new RegValue(RegValueKind.ExpandString, Text: (string)v),
            Microsoft.Win32.RegistryValueKind.QWord => new RegValue(RegValueKind.QWord, QWord: (long)v),
            Microsoft.Win32.RegistryValueKind.MultiString => new RegValue(RegValueKind.MultiString, Lines: (string[])v),
            // REG_BINARY and anything unusual (REG_NONE, ...) are kept as their raw bytes.
            _ => new RegValue(RegValueKind.Binary, Bytes: v as byte[] ?? Array.Empty<byte>()),
        };
    }

    public void Set(string subKey, string name, RegValue value)
    {
        using var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(subKey, writable: true);
        switch (value.Kind)
        {
            case RegValueKind.DWord: k.SetValue(name, value.DWord, Microsoft.Win32.RegistryValueKind.DWord); break;
            case RegValueKind.QWord: k.SetValue(name, value.QWord, Microsoft.Win32.RegistryValueKind.QWord); break;
            case RegValueKind.ExpandString: k.SetValue(name, value.Text ?? "", Microsoft.Win32.RegistryValueKind.ExpandString); break;
            case RegValueKind.Binary: k.SetValue(name, value.Bytes ?? Array.Empty<byte>(), Microsoft.Win32.RegistryValueKind.Binary); break;
            case RegValueKind.MultiString: k.SetValue(name, value.Lines ?? Array.Empty<string>(), Microsoft.Win32.RegistryValueKind.MultiString); break;
            default: k.SetValue(name, value.Text ?? "", Microsoft.Win32.RegistryValueKind.String); break;
        }
    }

    public void Delete(string subKey, string name)
    {
        using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(subKey, writable: true);
        k?.DeleteValue(name, throwOnMissingValue: false);
    }

    public IReadOnlyList<string>? GetValueNames(string subKey)
    {
        using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(subKey);
        return k?.GetValueNames();
    }

    public IReadOnlyList<string> GetSubKeyNames(string subKey)
    {
        using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(subKey);
        return k?.GetSubKeyNames() ?? Array.Empty<string>();
    }

    public void DeleteSubKeyTree(string subKey) => Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(subKey, throwOnMissingSubKey: false);
}

/// <summary>In-memory registry (tests, and non-Windows hosts where there is no registry to touch). Case-insensitive like the real one.</summary>
public sealed class MemoryUserRegistry : IUserRegistry
{
    private sealed class Key
    {
        public required string Path { get; init; }
        public Dictionary<string, (string Name, RegValue Value)> Values { get; } = new(StringComparer.OrdinalIgnoreCase);
    }

    private readonly Dictionary<string, Key> _keys = new(StringComparer.OrdinalIgnoreCase);

    private static string Norm(string subKey) => subKey.Trim('\\');

    private Key Create(string subKey)
    {
        subKey = Norm(subKey);
        if (_keys.TryGetValue(subKey, out var k)) return k;
        int slash = subKey.LastIndexOf('\\');
        if (slash > 0) Create(subKey[..slash]);
        return _keys[subKey] = new Key { Path = subKey };
    }

    public RegValue? Get(string subKey, string name) =>
        _keys.TryGetValue(Norm(subKey), out var k) && k.Values.TryGetValue(name, out var v) ? v.Value : null;

    public void Set(string subKey, string name, RegValue value) => Create(subKey).Values[name] = (name, value);

    public void Delete(string subKey, string name)
    {
        if (_keys.TryGetValue(Norm(subKey), out var k)) k.Values.Remove(name);
    }

    public IReadOnlyList<string>? GetValueNames(string subKey) =>
        _keys.TryGetValue(Norm(subKey), out var k) ? k.Values.Values.Select(v => v.Name).ToList() : null;

    public IReadOnlyList<string> GetSubKeyNames(string subKey)
    {
        var prefix = Norm(subKey) + "\\";
        return _keys.Values.Where(k => k.Path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && k.Path.IndexOf('\\', prefix.Length) < 0)
            .Select(k => k.Path[prefix.Length..]).ToList();
    }

    public void DeleteSubKeyTree(string subKey)
    {
        var root = Norm(subKey);
        foreach (var path in _keys.Keys.Where(p => p.Equals(root, StringComparison.OrdinalIgnoreCase) ||
                                                   p.StartsWith(root + "\\", StringComparison.OrdinalIgnoreCase)).ToList())
            _keys.Remove(path);
    }

    public int Count => _keys.Values.Sum(k => k.Values.Count);
}

public static class UserRegistry
{
    public static IUserRegistry CreateDefault() =>
        OperatingSystem.IsWindows() ? new WindowsUserRegistry() : new MemoryUserRegistry();
}
