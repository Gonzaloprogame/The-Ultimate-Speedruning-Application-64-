namespace Tusa64.Core.Platform;

public sealed record RegistryValueSnapshot(string Name, RegValue Value);

public sealed record RegistryKeySnapshot(string SubKey, List<RegistryValueSnapshot> Values);

/// <summary>What <see cref="RegistryTreeSnapshot.Restore"/> had to undo.</summary>
public sealed record RegistryRestoreReport(int ValuesRestored, int ValuesDeleted, int KeysDeleted)
{
    public bool NothingChanged => ValuesRestored == 0 && ValuesDeleted == 0 && KeysDeleted == 0;
    public override string ToString() =>
        NothingChanged ? "sin cambios" : $"{ValuesRestored} valor(es) devuelto(s), {ValuesDeleted} valor(es) nuevo(s) borrado(s), {KeysDeleted} clave(s) nueva(s) borrada(s)";
}

/// <summary>
/// Every key and value under one HKEY_CURRENT_USER key, so a program can be run and its registry put back exactly as it
/// was afterwards: changed values get their old kind and data back, new values and new keys are deleted, and the root
/// key is deleted if it did not exist. Serializable, so it can live in a backup manifest.
/// </summary>
public sealed record RegistryTreeSnapshot(string Root, bool Existed, List<RegistryKeySnapshot> Keys)
{
    public static RegistryTreeSnapshot Capture(IUserRegistry registry, string root)
    {
        root = root.Trim('\\');
        var keys = new List<RegistryKeySnapshot>();
        bool existed = registry.GetValueNames(root) is not null;
        if (existed) Walk(root);
        return new RegistryTreeSnapshot(root, existed, keys);

        void Walk(string key)
        {
            var values = new List<RegistryValueSnapshot>();
            foreach (var name in registry.GetValueNames(key) ?? Array.Empty<string>())
                if (registry.Get(key, name) is { } v) values.Add(new RegistryValueSnapshot(name, v));
            keys.Add(new RegistryKeySnapshot(key, values));
            foreach (var sub in registry.GetSubKeyNames(key)) Walk(key + "\\" + sub);
        }
    }

    public RegistryRestoreReport Restore(IUserRegistry registry)
    {
        if (!Existed)
        {
            bool exists = registry.GetValueNames(Root) is not null;
            if (exists) registry.DeleteSubKeyTree(Root);
            return new RegistryRestoreReport(0, 0, exists ? 1 : 0);
        }

        var saved = Keys.ToDictionary(k => k.SubKey, StringComparer.OrdinalIgnoreCase);
        int restored = 0, deleted = 0, keysDeleted = 0;

        // Keys that appeared: delete them (with whatever is under them).
        void Prune(string key)
        {
            foreach (var sub in registry.GetSubKeyNames(key).ToList())
            {
                var path = key + "\\" + sub;
                if (saved.ContainsKey(path)) Prune(path);
                else { registry.DeleteSubKeyTree(path); keysDeleted++; }
            }
        }
        Prune(Root);

        foreach (var k in Keys)
        {
            var wanted = k.Values.ToDictionary(v => v.Name, v => v.Value, StringComparer.OrdinalIgnoreCase);
            foreach (var name in registry.GetValueNames(k.SubKey) ?? Array.Empty<string>())
                if (!wanted.ContainsKey(name)) { registry.Delete(k.SubKey, name); deleted++; }
            foreach (var (name, value) in wanted)
                if (!value.SameAs(registry.Get(k.SubKey, name))) { registry.Set(k.SubKey, name, value); restored++; }
        }
        return new RegistryRestoreReport(restored, deleted, keysDeleted);
    }

    public int ValueCount => Keys.Sum(k => k.Values.Count);
}
