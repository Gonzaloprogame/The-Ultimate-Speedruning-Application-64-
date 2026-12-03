namespace Tusa64.Core.IO;

/// <summary>Locations used by TUSA64. Everything user-specific lives under %AppData%\TUSA64 (or a portable folder).</summary>
public sealed class AppPaths
{
    public AppPaths(string root, string installDirectory)
    {
        Root = root;
        InstallDirectory = installDirectory;
        foreach (var d in new[] { Root, Profiles, Backups, Logs, Downloads, Modules, Layouts, Splits, UserGames })
            Directory.CreateDirectory(d);
    }

    /// <summary>Default: %AppData%\TUSA64, or "&lt;exe dir&gt;\UserData" when a file named "portable.txt" sits next to the exe.</summary>
    public static AppPaths CreateDefault()
    {
        var exeDir = AppContext.BaseDirectory;
        var root = File.Exists(Path.Combine(exeDir, "portable.txt"))
            ? Path.Combine(exeDir, "UserData")
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TUSA64");
        return new AppPaths(root, exeDir);
    }

    public string Root { get; }
    public string InstallDirectory { get; }
    public string Profiles => Path.Combine(Root, "profiles");
    public string Backups => Path.Combine(Root, "backups");
    public string Logs => Path.Combine(Root, "logs");
    public string Downloads => Path.Combine(Root, "downloads");
    public string Modules => Path.Combine(Root, "modules");
    public string Layouts => Path.Combine(Root, "layouts");
    public string Splits => Path.Combine(Root, "splits");
    public string UserGames => Path.Combine(Root, "games");
    public string SettingsFile => Path.Combine(Root, "settings.json");
    /// <summary>Read-only data shipped with the application (games library, controller DB, ...).</summary>
    public string BundledData => Path.Combine(InstallDirectory, "Data");
}
