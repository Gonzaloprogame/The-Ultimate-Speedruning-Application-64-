using Tusa64.Core.IO;
using Tusa64.Core.Json;
using Tusa64.Core.Logging;

namespace Tusa64.Core.Backup;

public sealed record BackupEntry(string OriginalPath, string? BackupFile, bool Existed, string? Sha256);

public sealed record BackupSet
{
    public required string Id { get; init; }
    public required string Label { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public List<BackupEntry> Entries { get; init; } = new();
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

    public BackupService(string backupRoot, ILogger log)
    {
        _root = backupRoot;
        _log = log.ForCategory("Backup");
        System.IO.Directory.CreateDirectory(_root);
    }

    public BackupSet Create(string label, IEnumerable<string> files)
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
        JsonDefaults.Save(Path.Combine(dir, "manifest.json"), set);
        _log.Info($"Backup '{label}' created with {set.Entries.Count} file(s) at {dir}");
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

    /// <summary>Restore every file of a backup set. Files that did not exist at backup time are deleted.</summary>
    public void Restore(BackupSet set)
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
        _log.Info($"Backup '{set.Label}' ({set.Id}) restored");
    }

    private static string Sanitize(string s)
    {
        var chars = s.Select(c => char.IsLetterOrDigit(c) ? c : '_').ToArray();
        var r = new string(chars);
        return r.Length > 40 ? r[..40] : r;
    }
}
