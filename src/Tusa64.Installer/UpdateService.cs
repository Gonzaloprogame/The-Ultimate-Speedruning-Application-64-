using System.Diagnostics;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Tusa64.Core.IO;
using Tusa64.Core.Logging;

namespace Tusa64.Installer;

/// <summary>How this copy of TUSA64 was installed; decides which release file updates it.</summary>
public enum InstallKind
{
    /// <summary>Installed with TUSA64-Setup-x.y.z.exe (Inno Setup, per user).</summary>
    Installer,
    /// <summary>Portable zip (portable.txt next to the exe).</summary>
    Portable,
    /// <summary>Portable zip of the Windows 8.1 (.NET 6) edition.</summary>
    PortableWin81,
    /// <summary>Running from a build folder: updates are reported but never applied.</summary>
    Development,
}

/// <summary>A semantic version "1.2.3" or "1.2.3-beta.1" (build metadata after '+' ignored).</summary>
public sealed record AppVersion(Version Number, string PreRelease) : IComparable<AppVersion>
{
    public static AppVersion? TryParse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var t = text.Trim().TrimStart('v', 'V').Split('+')[0];
        var dash = t.IndexOf('-');
        var core = dash < 0 ? t : t[..dash];
        var pre = dash < 0 ? "" : t[(dash + 1)..];
        if (!Version.TryParse(core.Count(c => c == '.') == 0 ? core + ".0" : core, out var v)) return null;
        return new AppVersion(new Version(v.Major, v.Minor, Math.Max(0, v.Build)), pre);
    }

    public int CompareTo(AppVersion? other)
    {
        if (other is null) return 1;
        var c = Number.CompareTo(other.Number);
        if (c != 0) return c;
        // 1.0.0-beta < 1.0.0; "win81" is an edition tag, not a pre-release.
        var a = PreRelease.Equals("win81", StringComparison.OrdinalIgnoreCase) ? "" : PreRelease;
        var b = other.PreRelease.Equals("win81", StringComparison.OrdinalIgnoreCase) ? "" : other.PreRelease;
        if (a.Length == 0 && b.Length == 0) return 0;
        if (a.Length == 0) return 1;
        if (b.Length == 0) return -1;
        return ComparePreRelease(a, b);
    }

    private static int ComparePreRelease(string a, string b)
    {
        var pa = a.Split('.'); var pb = b.Split('.');
        for (int i = 0; i < Math.Min(pa.Length, pb.Length); i++)
        {
            var na = int.TryParse(pa[i], out var ia); var nb = int.TryParse(pb[i], out var ib);
            int c = na && nb ? ia.CompareTo(ib) : na ? -1 : nb ? 1 : string.CompareOrdinal(pa[i], pb[i]);
            if (c != 0) return c;
        }
        return pa.Length.CompareTo(pb.Length);
    }

    public override string ToString() => PreRelease.Length == 0 ? Number.ToString(3) : $"{Number.ToString(3)}-{PreRelease}";
}

public sealed record UpdateRelease(AppVersion Version, string Tag, string Name, string Notes, bool PreRelease, DateTimeOffset? Published, string HtmlUrl, IReadOnlyList<ReleaseAsset> Assets);

public sealed record UpdateCheck(AppVersion Current, UpdateRelease? Latest, ReleaseAsset? Asset, string? Problem)
{
    public bool UpdateAvailable => Latest is not null && Latest.Version.CompareTo(Current) > 0;
}

/// <summary>
/// Self-update from this project's GitHub Releases (public REST API, no account needed):
/// picks the newest release (pre-releases optional), chooses the file matching how TUSA64 is installed,
/// downloads it, verifies its SHA-256 (GitHub asset digest, else SHA256SUMS.txt of the same release; never
/// unverified) and hands over to an updater that runs after TUSA64 exits. User data is never touched.
/// </summary>
public sealed class UpdateService
{
    public const string Repository = "Gonzaloprogame/The-Ultimate-Speedruning-Application-64-";
    public const string ReleasesPage = "https://github.com/" + Repository + "/releases";

    private readonly HttpClient _http;
    private readonly ILogger _log;
    private readonly string _downloadDir;

    public UpdateService(HttpClient http, string downloadDirectory, ILogger log)
    {
        _http = http;
        _downloadDir = downloadDirectory;
        _log = log.ForCategory("Update");
    }

    public static string AssetPattern(InstallKind kind) => kind switch
    {
        InstallKind.Installer => @"^TUSA64-Setup-[0-9][^/]*\.exe$",
        InstallKind.PortableWin81 => @"^TUSA64-[0-9][^/]*-win81-portable-x64\.zip$",
        _ => @"^TUSA64-[0-9][^/]*-portable-win-x64\.zip$",
    };

    public static string ChecksumFile(InstallKind kind) => kind == InstallKind.PortableWin81 ? "SHA256SUMS-win81.txt" : "SHA256SUMS.txt";

    public static InstallKind DetectKind(string exeDirectory, bool legacyEdition, bool singleFile)
    {
        if (!singleFile) return InstallKind.Development;
        if (File.Exists(Path.Combine(exeDirectory, "portable.txt"))) return legacyEdition ? InstallKind.PortableWin81 : InstallKind.Portable;
        if (File.Exists(Path.Combine(exeDirectory, "unins000.exe"))) return InstallKind.Installer;
        return legacyEdition ? InstallKind.PortableWin81 : InstallKind.Portable;
    }

    public async Task<IReadOnlyList<UpdateRelease>> ListReleasesAsync(CancellationToken ct = default)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, $"https://api.github.com/repos/{Repository}/releases?per_page=30");
        req.Headers.UserAgent.Add(new ProductInfoHeaderValue("TUSA64-Updater", "1.0"));
        req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        using var resp = await _http.SendAsync(req, ct).ConfigureAwait(false);
        resp.EnsureSuccessStatusCode();
        return ParseReleases(await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false));
    }

    public static IReadOnlyList<UpdateRelease> ParseReleases(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var list = new List<UpdateRelease>();
        foreach (var r in doc.RootElement.EnumerateArray())
        {
            if (r.TryGetProperty("draft", out var d) && d.GetBoolean()) continue;
            var info = GitHubReleaseResolver.Parse(r.GetRawText());
            if (AppVersion.TryParse(info.Tag) is not { } v) continue;
            list.Add(new UpdateRelease(v, info.Tag, info.Name,
                r.TryGetProperty("body", out var b) && b.ValueKind == JsonValueKind.String ? b.GetString() ?? "" : "",
                r.TryGetProperty("prerelease", out var p) && p.GetBoolean(),
                r.TryGetProperty("published_at", out var pa) && pa.ValueKind == JsonValueKind.String && DateTimeOffset.TryParse(pa.GetString(), out var dt) ? dt : null,
                info.HtmlUrl, info.Assets));
        }
        return list;
    }

    /// <summary>Newest release usable by this install (has the right file), optionally including pre-releases.</summary>
    public static UpdateCheck Choose(AppVersion current, IEnumerable<UpdateRelease> releases, InstallKind kind, bool includePreReleases)
    {
        var pattern = AssetPattern(kind);
        var candidates = releases
            .Where(r => includePreReleases || !r.PreRelease)
            .Select(r => (r, asset: r.Assets.FirstOrDefault(a => Regex.IsMatch(a.Name, pattern, RegexOptions.IgnoreCase))))
            .Where(x => x.asset is not null)
            .OrderByDescending(x => x.r.Version)
            .ToList();
        if (candidates.Count == 0) return new UpdateCheck(current, null, null, "No hay ninguna versión publicada con el archivo para esta instalación.");
        var (best, file) = candidates[0];
        return new UpdateCheck(current, best, file, null);
    }

    public async Task<UpdateCheck> CheckAsync(AppVersion current, InstallKind kind, bool includePreReleases, CancellationToken ct = default)
    {
        var releases = await ListReleasesAsync(ct).ConfigureAwait(false);
        var check = Choose(current, releases, kind, includePreReleases);
        _log.Info(check.UpdateAvailable
            ? $"Update available: {current} → {check.Latest!.Version} ({check.Asset!.Name})"
            : $"No update (current {current}, latest {check.Latest?.Version.ToString() ?? "none"})");
        return check;
    }

    /// <summary>SHA-256 published for an asset: GitHub's digest, else the release's checksum file.</summary>
    public async Task<string> ExpectedSha256Async(UpdateRelease release, ReleaseAsset asset, InstallKind kind, CancellationToken ct = default)
    {
        if (!string.IsNullOrEmpty(asset.Sha256)) return asset.Sha256!;
        var sums = release.Assets.FirstOrDefault(a => a.Name.Equals(ChecksumFile(kind), StringComparison.OrdinalIgnoreCase))
                   ?? throw new DownloadVerificationException("La versión no publica hash SHA-256 de sus archivos; no se instalará sin verificar.");
        var text = await _http.GetStringAsync(sums.DownloadUrl, ct).ConfigureAwait(false);
        return ParseChecksums(text, asset.Name)
               ?? throw new DownloadVerificationException($"{sums.Name} no contiene {asset.Name}; no se instalará sin verificar.");
    }

    public static string? ParseChecksums(string text, string fileName)
    {
        foreach (var line in text.Split('\n'))
        {
            var m = Regex.Match(line.Trim(), @"^([0-9a-fA-F]{64})\s+\*?(.+)$");
            if (m.Success && m.Groups[2].Value.Trim().Equals(fileName, StringComparison.OrdinalIgnoreCase)) return m.Groups[1].Value.ToLowerInvariant();
        }
        return null;
    }

    /// <summary>Download and verify the update file. A file whose hash does not match is deleted.</summary>
    public async Task<string> DownloadAsync(UpdateCheck check, InstallKind kind, IProgress<double>? progress = null, CancellationToken ct = default)
    {
        if (check.Latest is null || check.Asset is null) throw new InvalidOperationException("No update selected");
        var expected = await ExpectedSha256Async(check.Latest, check.Asset, kind, ct).ConfigureAwait(false);
        var installer = new InstallService(_http, Path.Combine(_downloadDir, "updates"), _log);
        var result = await installer.DownloadAsync(check.Asset.DownloadUrl, check.Asset.Name, expected, null, progress, ct).ConfigureAwait(false);
        if (!result.Verified) throw new DownloadVerificationException("Descarga sin verificar");
        return result.FilePath;
    }

    /// <summary>
    /// Prepare the hand-over. Installer: run the new setup silently (it closes nothing else, keeps user data, and
    /// relaunches TUSA64). Portable: extract to a staging folder and start a PowerShell script that waits for this
    /// process to exit, keeps a copy of the previous version in "&lt;app&gt;\.tusa64-previous", copies the new files
    /// over (never UserData) and starts TUSA64 again. The caller must exit right after this returns.
    /// </summary>
    public ProcessStartInfo PrepareApply(string downloadedFile, InstallKind kind, string appDirectory, string exePath, int processId)
    {
        switch (kind)
        {
            case InstallKind.Installer:
                return new ProcessStartInfo(downloadedFile, "/SILENT /SUPPRESSMSGBOXES /NORESTART /RELAUNCH") { UseShellExecute = true };
            case InstallKind.Portable:
            case InstallKind.PortableWin81:
            {
                var staging = Path.Combine(_downloadDir, "updates", "staging-" + Path.GetFileNameWithoutExtension(downloadedFile));
                if (Directory.Exists(staging)) Directory.Delete(staging, true);
                new InstallService(_http, Path.Combine(_downloadDir, "updates"), _log).ExtractZip(downloadedFile, staging);
                if (!File.Exists(Path.Combine(staging, "TUSA64.exe"))) throw new InvalidDataException("El zip de la actualización no contiene TUSA64.exe");
                var script = Path.Combine(_downloadDir, "updates", "apply-update.ps1");
                File.WriteAllText(script, PortableScript(staging, appDirectory, exePath, processId), new UTF8Encoding(true));
                return new ProcessStartInfo("powershell.exe",
                    $"-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"{script}\"") { UseShellExecute = false, CreateNoWindow = true };
            }
            default:
                throw new InvalidOperationException("Esta copia de TUSA64 se ejecuta desde una compilación; actualiza con git/IDE.");
        }
    }

    public static string PortableScript(string staging, string appDirectory, string exePath, int processId)
    {
        static string Q(string s) => "'" + s.Replace("'", "''") + "'";
        return $@"# TUSA64 portable updater (generated). Waits for TUSA64 to exit, swaps the program files, restarts it.
$ErrorActionPreference = 'Stop'
$staging = {Q(staging)}
$app = {Q(appDirectory)}
$exe = {Q(exePath)}
$log = Join-Path $staging '..\update.log'
try {{
  Wait-Process -Id {processId} -Timeout 60 -ErrorAction SilentlyContinue
  Start-Sleep -Milliseconds 500
  $prev = Join-Path $app '.tusa64-previous'
  if (Test-Path $prev) {{ Remove-Item $prev -Recurse -Force }}
  New-Item -ItemType Directory -Path $prev | Out-Null
  foreach ($name in @('TUSA64.exe', 'Data', 'README.md', 'THIRD-PARTY-NOTICES.md', 'WINDOWS_8.1.md')) {{
    $p = Join-Path $app $name
    if (Test-Path $p) {{ Copy-Item $p -Destination $prev -Recurse -Force }}
  }}
  # Program files only: UserData (profiles, backups, logs) and portable.txt are left as they are.
  Get-ChildItem $staging | Where-Object {{ $_.Name -ne 'UserData' }} | ForEach-Object {{
    $dest = Join-Path $app $_.Name
    if ($_.PSIsContainer -and (Test-Path $dest)) {{ Remove-Item $dest -Recurse -Force }}
    Copy-Item $_.FullName -Destination $dest -Recurse -Force
  }}
  'ok ' + (Get-Date) | Set-Content $log
  Remove-Item $staging -Recurse -Force -ErrorAction SilentlyContinue
}} catch {{
  ('error ' + (Get-Date) + ' ' + $_) | Set-Content $log
  # Put the previous version back so TUSA64 still starts.
  $prev = Join-Path $app '.tusa64-previous'
  if (Test-Path (Join-Path $prev 'TUSA64.exe')) {{
    Get-ChildItem $prev | ForEach-Object {{
      $dest = Join-Path $app $_.Name
      if ($_.PSIsContainer -and (Test-Path $dest)) {{ Remove-Item $dest -Recurse -Force -ErrorAction SilentlyContinue }}
      Copy-Item $_.FullName -Destination $dest -Recurse -Force -ErrorAction SilentlyContinue
    }}
  }}
}}
Start-Process -FilePath $exe -WorkingDirectory $app
";
    }
}
