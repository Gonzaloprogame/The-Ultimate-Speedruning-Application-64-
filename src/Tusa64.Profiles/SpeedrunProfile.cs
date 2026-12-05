using Tusa64.Input.Model;

namespace Tusa64.Profiles;

public sealed record Project64ProfileSettings
{
    /// <summary>Project64 folder to use for this profile (several versions can coexist). Empty = global default.</summary>
    public string InstallDirectory { get; init; } = "";
    /// <summary>ROM file chosen by the user (read-only use: header check + passed to Project64 on launch).</summary>
    public string RomPath { get; init; } = "";
    public string? GraphicsPlugin { get; init; }
    public string? AudioPlugin { get; init; }
    public string? RspPlugin { get; init; }
    /// <summary>Use Project64's own input plugin (required for TUSA64 to manage controls).</summary>
    public bool ManageInputPlugin { get; init; } = true;
    public List<SettingRecommendation> ExtraSettings { get; init; } = new();
}

public sealed record LiveSplitProfileSettings
{
    public string SplitsPath { get; init; } = "";
    public string LayoutPath { get; init; } = "";
    /// <summary>Create the splits file from the category's segments when it does not exist.</summary>
    public bool GenerateSplitsIfMissing { get; init; } = true;
    public List<string> Segments { get; init; } = new();
    public bool LaunchWithProfile { get; init; } = true;
    /// <summary>Configure the game's LiveSplit autosplitter (settings in the splits file, activation in settings.cfg).</summary>
    public bool UseAutoSplitter { get; init; } = true;
    /// <summary>Values chosen for the category's run options (variable → value), e.g. Route = LBLJ.</summary>
    public Dictionary<string, string> RunOptions { get; init; } = new();
}

public sealed record AutoStopProfileSettings
{
    public bool Enabled { get; init; } = true;
    public int ConfirmSamples { get; init; } = 2;
    public int PollIntervalMs { get; init; } = 16;
    public bool RequireRunningTimer { get; init; } = true;
}

/// <summary>Everything needed to prepare one game + category + controller. Stored as JSON (profiles/*.json).</summary>
public sealed record SpeedrunProfile
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    public string Name { get; init; } = "Nuevo perfil";
    public string GameId { get; init; } = "";
    public string VersionId { get; init; } = "";
    public string CategoryId { get; init; } = "";
    public string RecommendedProject64 { get; init; } = "";
    public Project64ProfileSettings Project64 { get; init; } = new();
    public ControllerProfile Controller { get; init; } = new();
    public int ControllerPort { get; init; } = 1;
    public LiveSplitProfileSettings LiveSplit { get; init; } = new();
    public AutoStopProfileSettings AutoStop { get; init; } = new();
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.Now;
    public DateTimeOffset UpdatedAt { get; init; } = DateTimeOffset.Now;
    public int FormatVersion { get; init; } = 1;

    public IEnumerable<string> Validate(GameLibrary library)
    {
        if (string.IsNullOrWhiteSpace(Name)) yield return "El perfil necesita un nombre";
        var game = library.Find(GameId);
        if (game is null) { yield return $"Juego desconocido '{GameId}'"; yield break; }
        if (!game.Categories.Any(c => c.Id == CategoryId)) yield return $"Categoría desconocida '{CategoryId}' para {game.Name}";
        if (game.Regions.Count > 0 && !game.Regions.Any(r => r.VersionId == VersionId)) yield return $"Región/versión desconocida '{VersionId}'";
        if (ControllerPort is < 1 or > 4) yield return "Puerto de mando debe ser 1-4";
        foreach (var e in Controller.Validate()) yield return "Mando: " + e;
    }
}
