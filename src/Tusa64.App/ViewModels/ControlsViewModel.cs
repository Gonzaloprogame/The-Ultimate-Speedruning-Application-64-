using System.Collections.ObjectModel;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Tusa64.App.Infrastructure;
using Tusa64.Core.Config;
using Tusa64.Core.Json;
using Tusa64.Input.Model;
using Tusa64.Input.Windows;
using Tusa64.Project64;
using Tusa64.Services;

namespace Tusa64.App.ViewModels;

public sealed record DeviceOption(string Display, InputDeviceInfo? Device)
{
    public bool IsKeyboard => Device is null;
}

public sealed partial class BindingRow : ObservableObject
{
    public BindingRow(N64Control control) { Control = control; Name = N64ControlInfo.DisplayName(control); }
    public N64Control Control { get; }
    public string Name { get; }
    [ObservableProperty] private string binding = "—";
    [ObservableProperty] private bool isPressed;
    [ObservableProperty] private bool isCapturing;
}

/// <summary>Visual controller configurator with live test, press-to-bind and direct write to Project64 3.0.x.</summary>
public sealed partial class ControlsViewModel : PageViewModel
{
    private readonly DispatcherTimer _poll;
    private ControllerProfile _profile = new();
    private BindingScanner? _scanner;
    private BindingRow? _capturing;
    private DateTime _captureDeadline;
    private readonly HashSet<int> _keysDown = new();
    private bool _loading;

    public ControlsViewModel(AppState state) : base(state)
    {
        foreach (var c in N64ControlInfo.All) Rows.Add(new BindingRow(c));
        foreach (var p in N64LayoutPreset.All) Presets.Add(p);
        selectedPreset = Presets[0];
        _poll = new DispatcherTimer(DispatcherPriority.Input, state.Dispatcher) { Interval = TimeSpan.FromMilliseconds(16) };
        _poll.Tick += (_, _) => PollOnce();
        state.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(AppState.ActiveProfile)) LoadFromActive(); };
    }

    public override string Title => "Controles";

    public ObservableCollection<DeviceOption> Devices { get; } = new();
    public ObservableCollection<BindingRow> Rows { get; } = new();
    public ObservableCollection<N64LayoutPreset> Presets { get; } = new();
    public IReadOnlyList<int> Ports { get; } = new[] { 1, 2, 3, 4 };

    [ObservableProperty] private DeviceOption? selectedDevice;
    [ObservableProperty] private N64LayoutPreset selectedPreset;
    [ObservableProperty] private string profileName = "";
    [ObservableProperty] private int range = 100;
    [ObservableProperty] private int deadzone = 25;
    [ObservableProperty] private bool realN64Range = true;
    [ObservableProperty] private bool removeDuplicate = true;
    [ObservableProperty] private int port = 1;
    [ObservableProperty] private int stickX;
    [ObservableProperty] private int stickY;
    [ObservableProperty] private double stickDotLeft = 70;
    [ObservableProperty] private double stickDotTop = 70;
    [ObservableProperty] private string rawState = "";
    [ObservableProperty] private string deviceStatus = "";
    [ObservableProperty] private string captureHint = "";
    [ObservableProperty] private string warnings = "";
    [ObservableProperty] private bool dirty;

    public override void OnShown()
    {
        RefreshDevices();
        if (!Dirty) LoadFromActive();
        _poll.Start();
    }

    public override void OnHidden()
    {
        _poll.Stop();
        CancelCapture();
    }

    // ---- devices ----

    [RelayCommand]
    private void RefreshDevices()
    {
        var keep = SelectedDevice?.Device?.InstanceGuid ?? _profile.DeviceInstanceGuid;
        var wasKeyboard = SelectedDevice?.IsKeyboard ?? _profile.Family == ControllerFamily.Keyboard;
        Devices.Clear();
        try
        {
            foreach (var d in State.Devices?.EnumerateDevices() ?? Array.Empty<InputDeviceInfo>())
                Devices.Add(new DeviceOption($"{d.Name}  ({ControllerIdentification.DisplayName(d.Family)}, {d.VendorId:X4}:{d.ProductId:X4})", d));
        }
        catch (Exception ex) { DeviceStatus = "No se pudo usar DirectInput: " + ex.Message; }
        Devices.Add(new DeviceOption("Teclado", null));
        SelectedDevice = wasKeyboard
            ? Devices.Last()
            : Devices.FirstOrDefault(d => d.Device?.InstanceGuid == keep) ?? Devices.First();
        if (!wasKeyboard && keep is not null && SelectedDevice.Device?.InstanceGuid != keep)
            DeviceStatus = "El mando de este perfil no está conectado. Conéctalo o elige otro y pulsa 'Generar desde plantilla'.";
        else if (string.IsNullOrEmpty(DeviceStatus) || DeviceStatus.StartsWith("El mando")) DeviceStatus = $"{Devices.Count - 1} mando(s) detectado(s).";
    }

    // ---- profile <-> UI ----

    private void LoadFromActive()
    {
        var p = State.ActiveProfile;
        if (p is null) return;
        Port = p.ControllerPort;
        Show(p.Controller);
        Dirty = false;
    }

    private void Show(ControllerProfile profile)
    {
        _loading = true;
        _profile = profile;
        ProfileName = profile.Name;
        Range = profile.Range;
        Deadzone = profile.Deadzone;
        RealN64Range = profile.RealN64Range;
        RemoveDuplicate = profile.RemoveDuplicate;
        foreach (var r in Rows) r.Binding = profile.Get(r.Control).ToString();
        _loading = false;
    }

    private ControllerProfile Current() => _profile with
    {
        Name = string.IsNullOrWhiteSpace(ProfileName) ? _profile.Name : ProfileName.Trim(),
        Range = Range,
        Deadzone = Deadzone,
        RealN64Range = RealN64Range,
        RemoveDuplicate = RemoveDuplicate,
        Bindings = new Dictionary<N64Control, InputBinding>(_profile.Bindings),
    };

    partial void OnRangeChanged(int value) { if (!_loading) { _profile = _profile with { Range = value }; Dirty = true; } }
    partial void OnDeadzoneChanged(int value) { if (!_loading) { _profile = _profile with { Deadzone = value }; Dirty = true; } }
    partial void OnRealN64RangeChanged(bool value) { if (!_loading) { _profile = _profile with { RealN64Range = value }; Dirty = true; } }
    partial void OnRemoveDuplicateChanged(bool value) { if (!_loading) { _profile = _profile with { RemoveDuplicate = value }; Dirty = true; } }

    [RelayCommand]
    private void GenerateFromPreset()
    {
        var dev = SelectedDevice;
        if (dev is null) return;
        ControllerChoice choice = dev.Device is { } d
            ? new ControllerChoice(d.Family == ControllerFamily.Unknown ? ControllerFamily.Generic : d.Family, d.Name, d.InstanceGuid, d.VendorId, d.ProductId, d.AxisSlots)
            : new ControllerChoice(ControllerFamily.Keyboard, "Teclado");
        var (profile, warnings) = State.Builder.BuildController(choice, SelectedPreset);
        Warnings = string.Join(Environment.NewLine, warnings);
        Show(profile with { Range = Range, Deadzone = Deadzone, RealN64Range = RealN64Range, RemoveDuplicate = RemoveDuplicate });
        Dirty = true;
    }

    [RelayCommand]
    private void ClearBinding(BindingRow? row)
    {
        if (row is null) return;
        _profile = _profile.With(row.Control, InputBinding.None);
        row.Binding = InputBinding.None.ToString();
        Dirty = true;
    }

    // ---- press to bind ----

    [RelayCommand]
    private void Capture(BindingRow? row)
    {
        if (row is null) return;
        CancelCapture();
        _capturing = row;
        row.IsCapturing = true;
        _captureDeadline = DateTime.UtcNow.AddSeconds(6);
        var baseline = SelectedDevice?.Device is { } d ? State.Devices?.Poll(d.InstanceGuid) : null;
        _scanner = baseline is null ? null : new BindingScanner(baseline);
        CaptureHint = SelectedDevice?.IsKeyboard == true || baseline is null
            ? $"Pulsa la tecla para «{row.Name}» (Esc cancela)…"
            : $"Pulsa el botón o mueve el stick para «{row.Name}» (6 s)…";
    }

    private void CancelCapture()
    {
        if (_capturing is not null) _capturing.IsCapturing = false;
        _capturing = null;
        _scanner = null;
        CaptureHint = "";
    }

    private void Assign(InputBinding binding)
    {
        if (_capturing is null) return;
        var row = _capturing;
        // The physical device of the profile follows the device used for joystick bindings.
        if (!binding.IsKeyboard && SelectedDevice?.Device is { } d)
            _profile = _profile with
            {
                DeviceInstanceGuid = d.InstanceGuid,
                DeviceName = d.Name,
                Family = _profile.Family is ControllerFamily.Keyboard or ControllerFamily.Unknown ? (d.Family == ControllerFamily.Unknown ? ControllerFamily.Generic : d.Family) : _profile.Family,
            };
        _profile = _profile.With(row.Control, binding);
        row.Binding = binding.ToString();
        Dirty = true;
        CancelCapture();
        // Chain to the next control for quick full remaps.
        var next = Rows.IndexOf(row) + 1;
        if (next < Rows.Count) Capture(Rows[next]);
    }

    /// <summary>Keyboard input from the view (DIK code). Returns true if consumed.</summary>
    public bool OnKeyDown(int dik, bool isEscape)
    {
        _keysDown.Add(dik);
        if (_capturing is null) return false;
        if (isEscape) { CancelCapture(); return true; }
        Assign(InputBinding.KeyCode(dik));
        return true;
    }

    public void OnKeyUp(int dik) => _keysDown.Remove(dik);

    // ---- live test ----

    private void PollOnce()
    {
        if (_capturing is not null && DateTime.UtcNow > _captureDeadline) CancelCapture();
        RawInputState? state = null;
        if (SelectedDevice?.Device is { } d)
        {
            state = State.Devices?.Poll(d.InstanceGuid);
            if (state is null) { RawState = "Mando desconectado"; }
            else if (_scanner is not null && _scanner.Scan(state) is { } b) Assign(b);
        }
        state ??= new RawInputState();
        foreach (var k in _keysDown) state.PressedKeys.Add(k);

        foreach (var r in Rows) r.IsPressed = Pj64InputMath.IsPressed(_profile.Get(r.Control), state);
        var (x, y) = Pj64InputMath.Stick(_profile, state);
        StickX = x;
        StickY = y;
        const double center = 70, radius = 62;
        StickDotLeft = center + x / 128.0 * radius - 7;
        StickDotTop = center - y / 128.0 * radius - 7;
        if (SelectedDevice?.Device is not null && state.Axes.Any(a => a is not null))
            RawState = string.Join("  ", state.Axes.Select((v, i) => v is int iv ? $"{InputBinding.AxisNames[i]}={iv}" : null).Where(s => s is not null)) +
                       "   Botones: " + string.Join(",", state.Buttons.Select((b, i) => b ? i.ToString() : null).Where(s => s is not null)) +
                       "   POV: " + string.Join(",", state.Povs.Where(p => p >= 0));
    }

    // ---- persistence ----

    [RelayCommand]
    private void SaveToProfile()
    {
        var p = State.ActiveProfile;
        if (p is null) { State.Notify("No hay perfil activo: crea uno con 'Configurar todo'.", NotifyLevel.Warning); return; }
        var ctrl = Current();
        var problems = ctrl.Validate().ToList();
        if (problems.Count > 0) { Dialogs.Error("Controles", string.Join("\n", problems)); return; }
        State.RunSafe("Guardar controles", () =>
        {
            State.SaveProfile(p with { Controller = ctrl, ControllerPort = Port });
            Dirty = false;
            State.Notify("Controles guardados en el perfil.", NotifyLevel.Success);
        });
    }

    [RelayCommand]
    private void ApplyToProject64()
    {
        var pj = FindProject64();
        if (pj is null) return;
        if (!pj.SupportsInputConfiguration)
        {
            Dialogs.Error("Project64", $"Project64 {pj.DisplayVersion}: TUSA64 solo escribe controles en Project64 3.0.x (formato verificado). Configura el plugin desde Project64.");
            return;
        }
        if (Project64Installation.IsRunning()) { Dialogs.Error("Project64", "Cierra Project64 primero: sobrescribe su configuración al salir."); return; }
        var ctrl = Current();
        var problems = ctrl.Validate().ToList();
        if (ctrl.NeedsDevice) problems.Add("Elige el mando conectado en 'Dispositivo' y pulsa 'Generar desde plantilla' (o asigna los botones).");
        if (problems.Count > 0) { Dialogs.Error("Controles", string.Join("\n", problems)); return; }
        State.RunSafe("Aplicar controles", () =>
        {
            var ini = File.Exists(pj.ConfigPath) ? IniDocument.Load(pj.ConfigPath) : IniDocument.Parse("");
            var cfg = new Project64Config(ini);
            var changes = Pj64InputConfig.Apply(ini, ctrl, Port).ToList();
            if (!string.Equals(ini.Get("Plugin", Project64Config.PluginKey(PluginKind.Controller)), @"Input\Project64-Input.dll", StringComparison.OrdinalIgnoreCase))
                changes.Add(cfg.SetPlugin(PluginKind.Controller, @"Input\Project64-Input.dll", "TUSA64 controls"));
            if (changes.Count == 0) { State.Notify("Project64 ya tiene estos controles."); return; }
            if (!Dialogs.Confirm("Aplicar a Project64", $"Se cambiarán {changes.Count} valor(es) en\n{pj.ConfigPath}\n(puerto {Port}). Se hará copia de seguridad. ¿Continuar?")) return;
            State.Host.Backups.Create($"Controles puerto {Port}", new[] { pj.ConfigPath });
            Directory.CreateDirectory(Path.GetDirectoryName(pj.ConfigPath)!);
            ini.Save(pj.ConfigPath);
            var reread = Pj64InputConfig.Read(IniDocument.Load(pj.ConfigPath), Port);
            var bad = N64ControlInfo.All.Where(c => reread.Get(c) != ctrl.Get(c)).ToList();
            if (bad.Count > 0) State.Notify("Verificación fallida en: " + string.Join(", ", bad), NotifyLevel.Error);
            else State.Notify($"Controles aplicados y verificados en Project64 (puerto {Port}).", NotifyLevel.Success);
        });
    }

    [RelayCommand]
    private void ImportFromProject64()
    {
        var pj = FindProject64();
        if (pj is null || !File.Exists(pj.ConfigPath)) { State.Notify("No hay Project64.cfg que importar.", NotifyLevel.Warning); return; }
        if (!pj.SupportsInputConfiguration) { State.Notify($"El formato de controles de Project64 {pj.DisplayVersion} no está soportado.", NotifyLevel.Warning); return; }
        State.RunSafe("Importar de Project64", () =>
        {
            Show(Pj64InputConfig.Read(IniDocument.Load(pj.ConfigPath), Port));
            Dirty = true;
            RefreshDevices();
        });
    }

    [RelayCommand]
    private void ExportProfile()
    {
        var f = Dialogs.SaveFile("Exportar perfil de mando", "Perfil de mando|*.controller.json", (ProfileName ?? "mando") + ".controller.json");
        if (f is null) return;
        State.RunSafe("Exportar mando", () => JsonDefaults.Save(f, Current() with { DeviceInstanceGuid = null }));
    }

    [RelayCommand]
    private void ImportProfile()
    {
        var f = Dialogs.OpenFile("Importar perfil de mando", "Perfil de mando|*.controller.json;*.json");
        if (f is null) return;
        State.RunSafe("Importar mando", () =>
        {
            var p = JsonDefaults.Load<ControllerProfile>(f) ?? throw new InvalidDataException("Archivo vacío");
            Show(p with { DeviceInstanceGuid = SelectedDevice?.Device?.InstanceGuid });
            Dirty = true;
        });
    }

    /// <summary>Project64 1.6 (Jabo's DirectInput7): save the bindings as a .jsf the plugin loads with its own "Load" button.</summary>
    [RelayCommand]
    private void ExportJsf()
    {
        var result = JaboJsfFile.Export(Current());
        if (result.Data is null)
        {
            Dialogs.Error("Exportar para Project64 1.6",
                "Este perfil no se puede guardar como .jsf:\n\n• " + string.Join("\n• ", result.Problems) +
                "\n\nDe momento el .jsf solo admite teclado. No se sabe con certeza cómo guarda Jabo's DirectInput7 los botones y ejes de un mando, " +
                "y TUSA64 no escribe un formato sin verificar. Asigna esos controles en el propio plugin de Project64 1.6.");
            return;
        }
        var f = Dialogs.SaveFile("Exportar para Project64 1.6 (Jabo's DirectInput7)", "Joystick Save File|*.jsf", (ProfileName ?? "mando") + JaboJsfFile.Extension);
        if (f is null) return;
        State.RunSafe("Exportar .jsf", () =>
        {
            File.WriteAllBytes(f, result.Data);
            var extra = result.Warnings.Count > 0 ? " " + string.Join(" ", result.Warnings) : "";
            State.Notify($"Guardado {Path.GetFileName(f)}. En Project64 1.6: Options ▸ Configure Controller Plugin… ▸ Load Profile. La zona muerta y el rango no van en el .jsf: ajústalos en esa misma ventana.{extra}", NotifyLevel.Success);
        });
    }

    [RelayCommand]
    private void ImportJsf()
    {
        var f = Dialogs.OpenFile("Importar de Project64 1.6 (Jabo's DirectInput7)", "Joystick Save File|*.jsf");
        if (f is null) return;
        State.RunSafe("Importar .jsf", () =>
        {
            var r = JaboJsfFile.Import(File.ReadAllBytes(f));
            Show(_profile with
            {
                Name = Path.GetFileNameWithoutExtension(f),
                Family = ControllerFamily.Keyboard,
                DeviceName = "Teclado",
                DeviceInstanceGuid = null,
                Bindings = r.Bindings,
            });
            Dirty = true;
            if (r.Warnings.Count > 0) State.Notify(string.Join(" ", r.Warnings), NotifyLevel.Warning);
            else State.Notify($"Importado {Path.GetFileName(f)}.", NotifyLevel.Success);
        });
    }

    private Project64Install? FindProject64()
    {
        var dir = State.ActiveProfile?.Project64.InstallDirectory;
        var pj = Project64Installation.FromDirectory(string.IsNullOrEmpty(dir) ? State.Host.Settings.Project64Directory : dir);
        if (pj is null) State.Notify("Project64 no encontrado: selecciónalo en la sección Project64.", NotifyLevel.Warning);
        return pj;
    }
}
