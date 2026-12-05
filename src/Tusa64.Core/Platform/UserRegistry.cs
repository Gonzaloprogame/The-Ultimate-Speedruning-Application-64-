using System.Runtime.Versioning;

namespace Tusa64.Core.Platform;

public enum RegValueKind { DWord, String }

/// <summary>A registry value under HKEY_CURRENT_USER (DWORD or REG_SZ).</summary>
public sealed record RegValue(RegValueKind Kind, int DWord = 0, string? Text = null)
{
    public static RegValue Dword(int v) => new(RegValueKind.DWord, v);
    public static RegValue Str(string s) => new(RegValueKind.String, 0, s);
    public override string ToString() => Kind == RegValueKind.DWord ? $"{DWord} (0x{DWord:X})" : $"\"{Text}\"";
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
            Microsoft.Win32.RegistryValueKind.String or Microsoft.Win32.RegistryValueKind.ExpandString => RegValue.Str((string)v),
            // Other kinds are reported as text so callers see "something unexpected is there" instead of "missing".
            _ => RegValue.Str(v.ToString() ?? ""),
        };
    }

    public void Set(string subKey, string name, RegValue value)
    {
        using var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(subKey, writable: true);
        if (value.Kind == RegValueKind.DWord) k.SetValue(name, value.DWord, Microsoft.Win32.RegistryValueKind.DWord);
        else k.SetValue(name, value.Text ?? "", Microsoft.Win32.RegistryValueKind.String);
    }

    public void Delete(string subKey, string name)
    {
        using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(subKey, writable: true);
        k?.DeleteValue(name, throwOnMissingValue: false);
    }
}

/// <summary>In-memory registry (tests, and non-Windows hosts where there is no registry to touch).</summary>
public sealed class MemoryUserRegistry : IUserRegistry
{
    private readonly Dictionary<(string, string), RegValue> _values = new();
    private static (string, string) K(string subKey, string name) => (subKey.ToUpperInvariant(), name.ToUpperInvariant());
    public RegValue? Get(string subKey, string name) => _values.TryGetValue(K(subKey, name), out var v) ? v : null;
    public void Set(string subKey, string name, RegValue value) => _values[K(subKey, name)] = value;
    public void Delete(string subKey, string name) => _values.Remove(K(subKey, name));
    public int Count => _values.Count;
}

public static class UserRegistry
{
    public static IUserRegistry CreateDefault() =>
        OperatingSystem.IsWindows() ? new WindowsUserRegistry() : new MemoryUserRegistry();
}
