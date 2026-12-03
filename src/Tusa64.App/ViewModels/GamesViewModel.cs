using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Tusa64.App.Infrastructure;
using Tusa64.Core.Json;
using Tusa64.Profiles;
using Tusa64.Project64;
using Tusa64.Sdk;

namespace Tusa64.App.ViewModels;

public sealed record CategoryView(string Name, string Id, string Splits, string FinishCondition, string Notes);
public sealed record RegionView(string Name, string VersionId, string Crc, string RamTell);
public sealed record ModuleView(string GameId, string Name, string Version, string Origin, int Categories);

public sealed partial class GamesViewModel : PageViewModel
{
    public GamesViewModel(AppState state) : base(state) => Reload();

    public override string Title => "Juegos y categorías";

    public ObservableCollection<GameDefinition> Games { get; } = new();
    public ObservableCollection<CategoryView> Categories { get; } = new();
    public ObservableCollection<RegionView> Regions { get; } = new();
    public ObservableCollection<ModuleView> Modules { get; } = new();
    public ObservableCollection<string> LoadErrors { get; } = new();

    [ObservableProperty] private GameDefinition? selectedGame;
    [ObservableProperty] private string emulatorInfo = "";
    [ObservableProperty] private string moduleInfo = "";
    [ObservableProperty] private string romCheck = "";

    private void Reload()
    {
        Games.Clear();
        foreach (var g in State.Host.Games.Games) Games.Add(g);
        Modules.Clear();
        foreach (var m in State.Host.Detectors.Modules)
            Modules.Add(new ModuleView(m.Module.GameId, m.Module.GameName, m.Module.ModuleVersion.ToString(), m.Origin, m.Module.Categories.Count));
        LoadErrors.Clear();
        foreach (var e in State.Host.Detectors.LoadErrors) LoadErrors.Add(e);
        SelectedGame ??= Games.FirstOrDefault();
    }

    partial void OnSelectedGameChanged(GameDefinition? value)
    {
        Categories.Clear();
        Regions.Clear();
        RomCheck = "";
        if (value is null) return;
        var module = State.Host.Detectors.Find(value.ModuleId);
        foreach (var c in value.Categories)
        {
            var desc = module?.Categories.FirstOrDefault(d => d.Id == c.Id);
            Categories.Add(new CategoryView(c.Name, c.Id, string.Join(" → ", c.Splits), desc?.FinishCondition ?? "Sin detector para esta categoría", c.Notes));
        }
        foreach (var r in value.Regions)
        {
            var sig = module?.Versions.FirstOrDefault(v => v.VersionId == r.VersionId);
            Regions.Add(new RegionView(r.Name, r.VersionId,
                r.RomCrc1 is { } c1 && r.RomCrc2 is { } c2 ? $"{c1:X8}-{c2:X8}" : "—",
                sig?.RamTellAddress is { } ta && sig.RamTellValue is { } tv ? $"0x{ta:X8} = 0x{tv:X8}" : "Sin firma (AutoStop no disponible)"));
        }
        var e = value.Emulator;
        EmulatorInfo = (e.Project64Versions.Count > 0 ? $"Project64 recomendado: {string.Join(", ", e.Project64Versions)}. " : "") + e.Notes;
        ModuleInfo = module is null ? "No hay módulo AutoStop para este juego." : $"Módulo AutoStop '{module.GameId}' v{module.ModuleVersion}";
    }

    [RelayCommand]
    private void OpenRules()
    {
        if (!string.IsNullOrEmpty(SelectedGame?.Emulator.RulesUrl)) Dialogs.OpenInShell(SelectedGame!.Emulator.RulesUrl);
    }

    [RelayCommand]
    private void CheckRom()
    {
        if (SelectedGame is null) return;
        var f = Dialogs.OpenFile("Comprobar ROM (solo lectura)", "ROM de N64|*.z64;*.n64;*.v64|Todos|*.*");
        if (f is null) return;
        State.RunSafe("Comprobar ROM", () =>
        {
            var h = RomHeader.Read(f);
            var match = SelectedGame.Regions.FirstOrDefault(r => r.RomCrc1 == h.Crc1 && r.RomCrc2 == h.Crc2);
            RomCheck = match is null
                ? $"✖ {h.InternalName} [{h.RdbKey}] no coincide con ninguna versión conocida de {SelectedGame.Name}. Una ROM modificada o de otra versión invalida la run y AutoStop no funcionará."
                : $"✔ {h.InternalName} — {SelectedGame.Name} {match.Name} ({match.VersionId}), formato {h.ByteOrder}. ROM sin modificar.";
        });
    }

    [RelayCommand]
    private void OpenModulesFolder()
    {
        Directory.CreateDirectory(State.Host.Paths.Modules);
        Dialogs.OpenInShell(State.Host.Paths.Modules);
    }

    [RelayCommand]
    private void ImportGame()
    {
        var f = Dialogs.OpenFile("Importar definición de juego", "Juego TUSA64|*.game.json|JSON|*.json");
        if (f is null) return;
        State.RunSafe("Importar juego", () =>
        {
            var g = JsonDefaults.Load<GameDefinition>(f) ?? throw new InvalidDataException("Archivo vacío");
            if (string.IsNullOrWhiteSpace(g.Id) || g.Categories.Count == 0) throw new InvalidDataException("Falta 'id' o 'categories'");
            Directory.CreateDirectory(State.Host.Paths.UserGames);
            var dest = Path.Combine(State.Host.Paths.UserGames, g.Id + ".game.json");
            if (File.Exists(dest) && !Dialogs.Confirm("Importar juego", $"Ya existe '{g.Id}'. ¿Reemplazarlo?")) return;
            File.Copy(f, dest, overwrite: true);
            State.Host.Games.Add(g with { SourceFile = dest });
            Reload();
            SelectedGame = Games.FirstOrDefault(x => x.Id == g.Id);
            State.Notify($"Juego '{g.Name}' importado.", NotifyLevel.Success);
        });
    }
}
