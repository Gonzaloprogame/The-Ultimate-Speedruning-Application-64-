using System.Diagnostics;
using System.Xml.Linq;

namespace Tusa64.LiveSplit;

public sealed record LiveSplitInstall(string Directory, string ExePath, string? Version);

/// <summary>Detects, configures and launches LiveSplit.</summary>
public static class LiveSplitInstallation
{
    public const string ExeName = "LiveSplit.exe";

    public static LiveSplitInstall? FromDirectory(string? directory)
    {
        if (string.IsNullOrWhiteSpace(directory)) return null;
        var exe = Path.Combine(directory, ExeName);
        if (!File.Exists(exe)) return null;
        string? version = null;
        try { version = FileVersionInfo.GetVersionInfo(exe).ProductVersion; } catch { }
        version = NormalizeVersion(version);
        return new LiveSplitInstall(directory, exe, version);
    }

    /// <summary>
    /// Official LiveSplit builds stamp the executable as "1.0.0+&lt;commit&gt;" (observed in the 1.8.37 release), which
    /// says nothing about the release. Drop the build metadata and hide the placeholder 1.0.0.
    /// </summary>
    public static string? NormalizeVersion(string? productVersion)
    {
        if (string.IsNullOrWhiteSpace(productVersion)) return null;
        var v = productVersion.Split('+')[0].Trim();
        return v is "" or "1.0.0" or "1.0.0.0" ? null : v;
    }

    /// <summary>Look at a running LiveSplit process first, then common folders.</summary>
    public static LiveSplitInstall? Detect(IEnumerable<string>? extraCandidates = null)
    {
        foreach (var p in Process.GetProcessesByName("LiveSplit"))
        {
            try
            {
                var path = p.MainModule?.FileName;
                if (path is not null && FromDirectory(Path.GetDirectoryName(path)) is { } i) return i;
            }
            catch { /* access denied on elevated process */ }
        }
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var candidates = (extraCandidates ?? Enumerable.Empty<string>()).Concat(new[]
        {
            Path.Combine(home, "LiveSplit"),
            Path.Combine(home, "Desktop", "LiveSplit"),
            Path.Combine(home, "Downloads", "LiveSplit"),
            Path.Combine(home, "Documents", "LiveSplit"),
            @"C:\LiveSplit",
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "LiveSplit"),
        });
        return candidates.Select(FromDirectory).FirstOrDefault(i => i is not null);
    }

    public static bool IsRunning() => Process.GetProcessesByName("LiveSplit").Length > 0;

    /// <summary>Launch LiveSplit with splits (-s) and layout (-l), as parsed by LiveSplit's Program.Main.</summary>
    public static Process? Launch(LiveSplitInstall install, string? splitsPath, string? layoutPath)
    {
        var psi = new ProcessStartInfo(install.ExePath) { WorkingDirectory = install.Directory, UseShellExecute = false };
        if (!string.IsNullOrEmpty(splitsPath)) { psi.ArgumentList.Add("-s"); psi.ArgumentList.Add(splitsPath); }
        if (!string.IsNullOrEmpty(layoutPath)) { psi.ArgumentList.Add("-l"); psi.ArgumentList.Add(layoutPath); }
        return Process.Start(psi);
    }

    public static string SettingsPath(LiveSplitInstall install) => Path.Combine(install.Directory, "settings.cfg");

    /// <summary>
    /// Set LiveSplit to start its TCP server automatically (settings.cfg: ServerStartup=1 (TCP), ServerPort).
    /// Values from LiveSplit.Core/Options/ServerTypes.cs and XMLSettingsSaver. LiveSplit rewrites settings.cfg
    /// on exit, so this must only be called while LiveSplit is closed.
    /// </summary>
    public static void EnableTcpServerOnStartup(LiveSplitInstall install, int port = 16834)
    {
        if (IsRunning()) throw new InvalidOperationException("Close LiveSplit before changing its settings (it overwrites settings.cfg on exit).");
        var path = SettingsPath(install);
        if (!File.Exists(path)) throw new FileNotFoundException("LiveSplit settings.cfg not found; start and close LiveSplit once first.", path);
        var doc = XDocument.Load(path);
        var root = doc.Root ?? throw new InvalidDataException("settings.cfg is empty");
        Set(root, "ServerStartup", "1");
        Set(root, "ServerPort", port.ToString());
        doc.Save(path);
    }

    private static void Set(XElement root, string name, string value)
    {
        var el = root.Element(name);
        if (el is null) root.Add(new XElement(name, value)); else el.Value = value;
    }
}
