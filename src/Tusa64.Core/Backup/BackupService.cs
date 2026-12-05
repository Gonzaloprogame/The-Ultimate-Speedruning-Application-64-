using Tusa64.Core.IO;
using Tusa64.Core.Json;
using Tusa64.Core.Logging;
using Tusa64.Core.Platform;

namespace Tusa64.Core.Backup;

public sealed record BackupEntry(string OriginalPath, string? BackupFile, bool Existed, string? Sha256);

/// <summary>A HKEY_CURRENT_USER value as it was before TUSA64 changed it (<see cref="Value"/> null = did not exist).</summary>
public sealed record RegistryBackupEntry(string SubKey, string Name, RegValue? Value);

public sealed record BackupSet
{
    public required string Id { get; init; }
    public required string Label { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public List<BackupEntry> Entries { get; init; } = new();
    public List<RegistryBackupEntry> Registry { get; init; } = new();
    /// <summary>Whole registry trees (every value and sub key), restored exactly: see <see cref="RegistryTreeSnapshot"/>.</summary>
    public List<RegistryTreeSnapshot> RegistryTrees { get; init; } = new();
    public string Directory { get; init; } = "";
}

/// <summary>
/// Snapshot files before TUSA64 modifies them. Every modification made by TUSA64 goes through
/// <see cref="CreateAsync"/> first, so the user can always roll back from the "Perfiles y logs" page.
/// Files that did not exist are recorded too, so restoring deletes files created by TUSA64.
/// </summary>
public sealed class BackupService
{
    private readonly string _root;
    private readonly ILogger _log;
    private readonly IUserRegistry? _registry;

    public BackupService(string backupRoot, ILogger log, IUserRegistry? registry = null)
    {
        _root = backupRoot;
        _registry = registry;
        _log = log.ForCategory("Backup");
        System.IO.Directory.CreateDirectory(_root);
    }

    public BackupSet Create(string label, IEnumerable<string> files) => Create(label, files, Array.Empty<(string, string)>());

    /// <summary>Snapshot files and HKCU registry values (sub key, value name) before modifying them.</summary>
    public BackupSet Create(string label, IEnumerable<string> files, IEnumerable<(string SubKey, string Name)> registryValues) =>
        Create(label, files, registryValues, Array.Empty<string>());

    /// <summary>Also snapshot whole HKCU trees (e.g. everything Project64 keeps in the registry).</summary>
    public BackupSet Create(string label, IEnumerable<string> files, IEnumerable<(string SubKey, string Name)> registryValues, IEnumerable<string> registryTrees)
    {
        var id = DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + "-" + Sanitize(label);
        var dir = Path.Combine(_root, id);
        System.IO.Directory.CreateDirectory(dir);
        var set = new BackupSet { Id = id, Label = label, CreatedAt = DateTimeOffset.Now, Directory = dir };
        int i = 0;
        foreach (var file in files.Select(Path.GetFullPath).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (File.Exists(file))
            {
                var name = $"{i++:D3}_{Path.GetFileName(file)}";
                File.Copy(file, Path.Combine(dir, name));
                set.Entries.Add(new BackupEntry(file, name, true, FileHasher.Sha256(file)));
            }
            else
            {
                set.Entries.Add(new BackupEntry(file, null, false, null));
            }
        }
        foreach (var (subKey, name) in registryValues.Distinct())
        {
            if (_registry is null) throw new InvalidOperationException("No registry access configured for backups");
            set.Registry.Add(new RegistryBackupEntry(subKey, name, _registry.Get(subKey, name)));
        }
        foreach (var root in registryTrees.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (_registry is null) throw new InvalidOperationException("No registry access configured for backups");
            set.RegistryTrees.Add(RegistryTreeSnapshot.Capture(_registry, root));
        }
        JsonDefaults.Save(Path.Combine(dir, "manifest.json"), set);
        _log.Info($"Backup '{label}' created with {set.Entries.Count} file(s), {set.Registry.Count} registry value(s) and " +
                  $"{set.RegistryTrees.Count} registry tree(s) ({set.RegistryTrees.Sum(t => t.ValueCount)} values) at {dir}");
        return set;
    }

    public Task<BackupSet> CreateAsync(string label, IEnumerable<string> files) => Task.Run(() => Create(label, files));

    public IReadOnlyList<BackupSet> List()
    {
        var list = new List<BackupSet>();
        foreach (var dir in System.IO.Directory.EnumerateDirectories(_root))
        {
            try
            {
                var set = JsonDefaults.Load<BackupSet>(Path.Combine(dir, "manifest.json"));
                if (set is not null) list.Add(set with { Directory = dir });
            }
            catch (Exception ex) { _log.Warn($"Unreadable backup manifest in {dir}", ex); }
        }
        return list.OrderByDescending(s => s.CreatedAt).ToList();
    }

    /// <summary>Restore every file (and registry value) of a backup set. Files/values that did not exist at backup time are deleted.</summary>
    public void Restore(BackupSet set) => RestoreWithReport(set);

    /// <summary>Like <see cref="Restore"/>; also says what the registry trees needed.</summary>
    public IReadOnlyList<RegistryRestoreReport> RestoreWithReport(BackupSet set)
    {
        foreach (var e in set.Entries)
        {
            if (e.Existed && e.BackupFile is not null)
            {
                var src = Path.Combine(set.Directory, e.BackupFile);
                if (e.Sha256 is not null && !FileHasher.HashEquals(FileHasher.Sha256(src), e.Sha256))
                    throw new InvalidDataException($"Backup file {src} is corrupted (hash mismatch); restore aborted.");
                System.IO.Directory.CreateDirectory(Path.GetDirectoryName(e.OriginalPath)!);
                File.Copy(src, e.OriginalPath, overwrite: true);
            }
            else if (!e.Existed && File.Exists(e.OriginalPath))
            {
                File.Delete(e.OriginalPath);
            }
        }
        if (set.Registry.Count > 0)
        {
            if (_registry is null) throw new InvalidOperationException("No registry access configured; cannot restore registry values");
            foreach (var r in set.Registry)
            {
                if (r.Value is null) _registry.Delete(r.SubKey, r.Name);
                else _registry.Set(r.SubKey, r.Name, r.Value);
            }
        }
        var reports = new List<RegistryRestoreReport>();
        if (set.RegistryTrees.Count > 0)
        {
            if (_registry is null) throw new InvalidOperationException("No registry access configured; cannot restore registry trees");
            foreach (var t in set.RegistryTrees)
            {
                var r = t.Restore(_registry);
                reports.Add(r);
                _log.Info($"Registry HKCU\\{t.Root}: {r}");
            }
        }
        _log.Info($"Backup '{set.Label}' ({set.Id}) restored");
        return reports;
    }

    /// <summary>Remove a backup set that is no longer needed (only inside the backup folder).</summary>
    public void Delete(BackupSet set)
    {
        var dir = Path.GetFullPath(set.Directory);
        var root = Path.GetFullPath(_root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        if (!dir.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException($"{dir} is not a TUSA64 backup");
        if (System.IO.Directory.Exists(dir)) System.IO.Directory.Delete(dir, recursive: true);
    }

    private static string Sanitize(string s)
    {
        var chars = s.Select(c => char.IsLetterOrDigit(c) ? c : '_').ToArray();
        var r = new string(chars);
        return r.Length > 40 ? r[..40] : r;
    }
}
