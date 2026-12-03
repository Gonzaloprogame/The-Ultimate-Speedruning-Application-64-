using Tusa64.Input.Model;
using Tusa64.Input.Sdl;
using Tusa64.Profiles;

namespace Tusa64.Services;

/// <summary>The controller selected in the 3-step flow.</summary>
public sealed record ControllerChoice(
    ControllerFamily Family,
    string Name,
    Guid? InstanceGuid = null,
    ushort VendorId = 0,
    ushort ProductId = 0,
    IReadOnlyList<int>? AxisSlots = null);

/// <summary>Builds a complete profile from just Game + Category + Controller ("Configure Everything").</summary>
public sealed class QuickProfileBuilder
{
    // Reference devices used when only the family is known (VID/PID from SDL_GameControllerDB Windows entries).
    private static readonly Dictionary<ControllerFamily, (ushort Vid, ushort Pid)> ReferenceDevices = new()
    {
        [ControllerFamily.DualShock4] = (0x054C, 0x09CC),
        [ControllerFamily.DualSense] = (0x054C, 0x0CE6),
        [ControllerFamily.Xbox360] = (0x045E, 0x028E),
        [ControllerFamily.XboxOne] = (0x045E, 0x02EA),
        [ControllerFamily.SwitchPro] = (0x057E, 0x2009),
    };

    private readonly GameLibrary _games;
    private readonly SdlMappingDatabase _db;

    public QuickProfileBuilder(GameLibrary games, SdlMappingDatabase db)
    {
        _games = games;
        _db = db;
    }

    public (ControllerProfile Profile, IReadOnlyList<string> Warnings) BuildController(ControllerChoice choice, N64LayoutPreset? preset = null)
    {
        preset ??= N64LayoutPreset.Standard;
        if (choice.Family == ControllerFamily.Keyboard) return (ProfileFactory.KeyboardDefault(), Array.Empty<string>());

        var warnings = new List<string>();
        SdlMapping? mapping = null;
        if (choice.VendorId != 0) mapping = _db.FindWindows(choice.VendorId, choice.ProductId);
        if (mapping is null && ReferenceDevices.TryGetValue(choice.Family, out var refDev))
        {
            mapping = _db.FindWindows(refDev.Vid, refDev.Pid);
            if (mapping is not null && choice.VendorId != 0)
                warnings.Add($"No hay mapeo exacto para {choice.VendorId:X4}:{choice.ProductId:X4}; se usa el de '{mapping.Name}'. Comprueba con la prueba en tiempo real.");
        }
        if (mapping is null)
        {
            warnings.Add("Mando sin mapeo conocido: asigna los botones con 'Pulsa para asignar'.");
            return (new ControllerProfile { Name = choice.Name, Family = choice.Family, DeviceName = choice.Name, DeviceInstanceGuid = choice.InstanceGuid }, warnings);
        }
        var result = ProfileFactory.FromSdlMapping(mapping, preset, choice.Family, choice.InstanceGuid, choice.AxisSlots);
        warnings.AddRange(result.Warnings);
        if (choice.Family is ControllerFamily.SwitchPro or ControllerFamily.JoyCon)
            warnings.Add("Los mandos de Nintendo cambian de distribución según el driver (Bluetooth/USB/Steam). Verifica cada botón en la prueba en tiempo real.");
        return (result.Profile with { DeviceName = choice.Name }, warnings);
    }

    public (SpeedrunProfile Profile, IReadOnlyList<string> Warnings) Build(string gameId, string categoryId, ControllerChoice controller, string? versionId = null)
    {
        var game = _games.Find(gameId) ?? throw new ArgumentException($"Juego desconocido '{gameId}'");
        var category = game.Categories.FirstOrDefault(c => c.Id == categoryId) ?? throw new ArgumentException($"Categoría desconocida '{categoryId}'");
        var version = versionId ?? game.Regions.FirstOrDefault()?.VersionId ?? "";
        var (ctrl, warnings) = BuildController(controller);
        var profile = new SpeedrunProfile
        {
            Name = $"{game.Name} — {category.Name} — {ControllerIdentification.DisplayName(controller.Family)}",
            GameId = game.Id,
            VersionId = version,
            CategoryId = category.Id,
            RecommendedProject64 = game.Emulator.Project64Versions.FirstOrDefault() ?? "",
            Controller = ctrl,
            LiveSplit = new LiveSplitProfileSettings { Segments = category.Splits.ToList() },
        };
        return (profile, warnings);
    }
}
