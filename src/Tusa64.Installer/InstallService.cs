using System.IO.Compression;
using Tusa64.Core.IO;
using Tusa64.Core.Logging;

namespace Tusa64.Installer;

public sealed record DownloadResult(string FilePath, string Sha256, bool Verified, string VerificationSource);

public sealed class DownloadVerificationException : Exception
{
    public DownloadVerificationException(string message) : base(message) { }
}

/// <summary>
/// Downloads and installs tools with verification:
///  - HTTPS only, official sources from the manifest;
///  - SHA-256 compared with the hash published by GitHub (asset digest) or a known hash from the manifest;
///  - a file whose hash does not match is deleted and never extracted;
///  - extraction refuses paths escaping the target folder (zip-slip) and never overwrites a non-empty folder.
/// </summary>
public sealed class InstallService
{
    private readonly HttpClient _http;
    private readonly ILogger _log;
    private readonly string _downloadDir;

    public InstallService(HttpClient http, string downloadDirectory, ILogger log)
    {
        _http = http;
        _downloadDir = downloadDirectory;
        _log = log.ForCategory("Installer");
        Directory.CreateDirectory(downloadDirectory);
    }

    public async Task<DownloadResult> DownloadAsync(string url, string fileName, string? expectedSha256, string? knownSha256,
        IProgress<double>? progress = null, CancellationToken ct = default)
    {
        if (!url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            throw new DownloadVerificationException("Only HTTPS downloads are allowed");
        var safeName = Path.GetFileName(fileName);
        var target = Path.Combine(_downloadDir, safeName);
        var partial = target + ".part";
        _log.Info($"Downloading {url}");
        using (var resp = await _http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false))
        {
            resp.EnsureSuccessStatusCode();
            var total = resp.Content.Headers.ContentLength;
            await using var src = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            await using var dst = File.Create(partial);
            var buffer = new byte[81920];
            long done = 0;
            int read;
            while ((read = await src.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
            {
                await dst.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
                done += read;
                if (total > 0) progress?.Report((double)done / total.Value);
            }
        }
        var hash = await FileHasher.Sha256Async(partial, ct).ConfigureAwait(false);
        var result = Verify(partial, hash, expectedSha256, knownSha256);
        File.Move(partial, target, overwrite: true);
        _log.Info($"Downloaded {safeName} sha256={hash} verified={result.Verified} ({result.VerificationSource})");
        return result with { FilePath = target };
    }

    /// <summary>Check a file the user downloaded manually.</summary>
    public static DownloadResult VerifyLocalFile(string path, string? expectedSha256, string? knownSha256)
    {
        var hash = FileHasher.Sha256(path);
        return Verify(path, hash, expectedSha256, knownSha256);
    }

    private static DownloadResult Verify(string path, string hash, string? expected, string? known)
    {
        foreach (var (reference, source) in new[] { (expected, "GitHub release digest"), (known, "TUSA64 sources manifest") })
        {
            if (string.IsNullOrWhiteSpace(reference)) continue;
            if (!FileHasher.HashEquals(hash, reference))
            {
                try { File.Delete(path); } catch { }
                throw new DownloadVerificationException($"SHA-256 mismatch ({source}): expected {reference}, got {hash}. The file was deleted.");
            }
            return new DownloadResult(path, hash, true, source);
        }
        return new DownloadResult(path, hash, false, "no published hash available — confirm the SHA-256 manually");
    }

    public void ExtractZip(string zipPath, string targetDirectory, bool allowNonEmptyTarget = false)
    {
        var root = Path.GetFullPath(targetDirectory);
        if (Directory.Exists(root) && Directory.EnumerateFileSystemEntries(root).Any() && !allowNonEmptyTarget)
            throw new IOException($"The folder {root} is not empty; choose an empty folder (TUSA64 never overwrites an existing installation).");
        Directory.CreateDirectory(root);
        using var zip = ZipFile.OpenRead(zipPath);
        foreach (var entry in zip.Entries)
        {
            var dest = Path.GetFullPath(Path.Combine(root, entry.FullName));
            if (!dest.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) && dest != root)
                throw new IOException($"Unsafe path in archive: {entry.FullName}");
            if (entry.FullName.EndsWith('/') || entry.FullName.EndsWith('\\')) { Directory.CreateDirectory(dest); continue; }
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            if (File.Exists(dest) && !allowNonEmptyTarget) throw new IOException($"Refusing to overwrite {dest}");
            entry.ExtractToFile(dest, overwrite: allowNonEmptyTarget);
        }
        _log.Info($"Extracted {zipPath} to {root}");
    }
}
