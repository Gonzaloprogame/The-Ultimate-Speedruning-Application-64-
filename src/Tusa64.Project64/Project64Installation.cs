using System.Diagnostics;

namespace Tusa64.Project64;

public enum Project64Flavor
{
    Unknown,
    /// <summary>1.6 / 1.7: settings in the Windows registry, plugins configured by their own dialogs.</summary>
    Legacy1x,
    /// <summary>2.x: Config\Project64.cfg, N-Rage input plugin by default.</summary>
    V2,
    /// <summary>3.0.x: Config\Project64.cfg, Project64-Input (DirectInput) plugin.</summary>
    V3,
    /// <summary>4.x development builds: Project64-Input with SDL backend (different binding format).</summary>
    V4Dev,
}

public sealed record Project64Install(string Directory, string ExePath, Version? Version, Project64Flavor Flavor)
{
    public string ConfigPath => Path.Combine(Directory, "Config", "Project64.cfg");
    public bool UsesConfigFile => Flavor is Project64Flavor.V2 or Project64Flavor.V3 or Project64Flavor.V4Dev;
    /// <summary>TUSA64 can write controller bindings only for the 3.0.x Project64-Input format (verified against its source).</summary>
    public bool SupportsInputConfiguration => Flavor == Project64Flavor.V3;
    public string DisplayVersion => Version is null ? "?" : Version.ToString(Math.Min(3, Version.Build >= 0 ? 3 : 2));
}

public static class Project64Installation
{
    public const string ExeName = "Project64.exe";
    public static readonly string[] ProcessNames = { "Project64", "Project64d" };

    public static Project64Flavor FlavorFor(Version? v) => v switch
    {
        null => Project64Flavor.Unknown,
        { Major: 1 } => Project64Flavor.Legacy1x,
        { Major: 2 } => Project64Flavor.V2,
        { Major: 3 } => Project64Flavor.V3,
        { Major: >= 4 } => Project64Flavor.V4Dev,
        _ => Project64Flavor.Unknown,
    };

    public static Project64Install? FromDirectory(string? dir)
    {
        if (string.IsNullOrWhiteSpace(dir)) return null;
        var exe = Path.Combine(dir, ExeName);
        if (!File.Exists(exe)) return null;
        Version? v = null;
        try
        {
            var fvi = FileVersionInfo.GetVersionInfo(exe);
            if (fvi.FileMajorPart > 0 || fvi.FileMinorPart > 0)
                v = new Version(fvi.FileMajorPart, fvi.FileMinorPart, fvi.FileBuildPart, Math.Max(0, fvi.FilePrivatePart));
            else if (Version.TryParse(fvi.ProductVersion?.Split(' ', '-')[0], out var pv)) v = pv;
        }
        catch { }
        v ??= IdentifyByHash(exe);
        var flavor = FlavorFor(v);
        // A Config\Project64.cfg next to an unknown-version exe means 2.x or later.
        if (flavor == Project64Flavor.Unknown && File.Exists(Path.Combine(dir, "Config", "Project64.cfg"))) flavor = Project64Flavor.V3;
        return new Project64Install(dir, exe, v, flavor);
    }

    /// <summary>
    /// Executables without a version resource, identified by SHA-256. Project64 1.6's Project64.exe is packed with
    /// ASPack and has no VERSIONINFO, so FileVersionInfo returns nothing for it.
    /// </summary>
    public static IReadOnlyDictionary<string, Version> KnownExecutables { get; } = new Dictionary<string, Version>(StringComparer.OrdinalIgnoreCase)
    {
        // Project64 1.6 (193,536 bytes, 2005-04-01): byte-identical in wermi's build v7 (the package the official SM64
        // emulator guide links) and in the 1.6 release archived at archive.org ("project-64-1.6"). Checked in CI.
        ["8d7d373d024206f7513721b320ef3359b885aa6ea73dc2c14b3a42f0c099be2b"] = new Version(1, 6, 0, 0),
    };

    public static Version? IdentifyByHash(string exePath)
    {
        try
        {
            var info = new FileInfo(exePath);
            if (!info.Exists || info.Length > 64 * 1024 * 1024) return null;
            using var stream = info.OpenRead();
            using var sha = System.Security.Cryptography.SHA256.Create();
            var hash = Convert.ToHexString(sha.ComputeHash(stream));
            return KnownExecutables.TryGetValue(hash, out var version) ? version : null;
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    public static IReadOnlyList<Project64Install> Detect(IEnumerable<string>? extra = null)
    {
        var found = new List<Project64Install>();
        void Add(string? d) { if (FromDirectory(d) is { } i && !found.Any(f => f.Directory.Equals(i.Directory, StringComparison.OrdinalIgnoreCase))) found.Add(i); }

        foreach (var name in ProcessNames)
            foreach (var p in Process.GetProcessesByName(name))
            {
                try { Add(Path.GetDirectoryName(p.MainModule?.FileName)); } catch { }
            }
        foreach (var e in extra ?? Enumerable.Empty<string>()) Add(e);
        var pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        var pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        foreach (var root in new[] { pf86, pf }.Where(r => !string.IsNullOrEmpty(r)))
        {
            if (!Directory.Exists(root)) continue;
            foreach (var d in Directory.EnumerateDirectories(root, "Project64*")) Add(d);
        }
        foreach (var root in new[] { home, Path.Combine(home, "Desktop"), Path.Combine(home, "Downloads"), Path.Combine(home, "Documents"), @"C:\" })
        {
            if (!Directory.Exists(root)) continue;
            try { foreach (var d in Directory.EnumerateDirectories(root, "Project64*")) Add(d); } catch { }
            try { foreach (var d in Directory.EnumerateDirectories(root, "Project 64*")) Add(d); } catch { }
        }
        return found;
    }

    /// <summary>True when <paramref name="directory"/> is inside Program Files / Program Files (x86).</summary>
    public static bool IsUnderProgramFiles(string directory, IEnumerable<string>? roots = null)
    {
        roots ??= new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
        };
        string Norm(string p) => Path.GetFullPath(p).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var dir = Norm(directory);
        return roots.Where(r => !string.IsNullOrEmpty(r)).Any(r => dir.StartsWith(Norm(r), StringComparison.OrdinalIgnoreCase));
    }

    public static bool IsRunning() => ProcessNames.Any(n => Process.GetProcessesByName(n).Length > 0);

    /// <summary>Start Project64, optionally loading a ROM (positional argument, see Project64-core/AppInit.cpp ParseCommand).</summary>
    public static Process? Launch(Project64Install install, string? romPath)
    {
        var psi = new ProcessStartInfo(install.ExePath)
        {
            WorkingDirectory = install.Directory,
            UseShellExecute = false,
            Arguments = BuildArguments(install, romPath),
        };
        return Process.Start(psi);
    }

    /// <summary>
    /// Command line for loading a ROM. Project64 3.x parses its arguments (AppInit.cpp), so a path with spaces is
    /// quoted. Project64 1.6 instead opens the raw command line as the file name and does not strip quotes, so a
    /// quoted path fails with "Attempt to open file failed." (reported by LaunchBox/IceRomManager users; changed in
    /// 1.7). For 1.6 and older — and for an unknown version without Config\Project64.cfg — the path goes unquoted.
    /// </summary>
    public static string BuildArguments(Project64Install install, string? romPath)
    {
        if (string.IsNullOrEmpty(romPath)) return "";
        return PassesRawCommandLine(install) ? romPath : Quote(romPath);
    }

    public static bool PassesRawCommandLine(Project64Install install) => install.Version switch
    {
        { Major: < 1 } => true,
        { Major: 1, Minor: < 7 } => true,
        null => install.Flavor == Project64Flavor.Unknown,
        _ => false,
    };

    private static string Quote(string path) =>
        path.IndexOfAny(new[] { ' ', '\t' }) < 0 ? path : "\"" + path.TrimEnd('\\') + "\"";
}
