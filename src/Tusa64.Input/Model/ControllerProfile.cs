namespace Tusa64.Input.Model;

/// <summary>
/// A controller configuration for N64 controller port 1..4, in Project64-input terms.
/// Stored as JSON in the TUSA64 profile and written to Project64.cfg by Tusa64.Project64.
/// </summary>
public sealed record ControllerProfile
{
    public string Name { get; init; } = "Default";
    public ControllerFamily Family { get; init; } = ControllerFamily.Unknown;
    /// <summary>DirectInput product name the profile was made for (informative).</summary>
    public string DeviceName { get; init; } = "";
    /// <summary>DirectInput instance GUID of the device. Resolved when applying if empty.</summary>
    public Guid? DeviceInstanceGuid { get; init; }
    public Dictionary<N64Control, InputBinding> Bindings { get; init; } = new();
    /// <summary>Project64-input: Range (1-100, default 100).</summary>
    public int Range { get; init; } = 100;
    /// <summary>Project64-input: Deadzone percent (0-100, default 25).</summary>
    public int Deadzone { get; init; } = 25;
    /// <summary>Project64-input 4.x dev builds only: Sensitivity (0-100, default 100). Ignored by 3.0.x.</summary>
    public int Sensitivity { get; init; } = 100;
    /// <summary>Project64-input: scale the diagonal like a real N64 stick (default true).</summary>
    public bool RealN64Range { get; init; } = true;
    public bool RemoveDuplicate { get; init; } = true;
    /// <summary>Project64-input Plugin: 1 none, 2 mempak (default), 3 rumble, 4 transfer, 5 raw.</summary>
    public int Pak { get; init; } = 2;

    public InputBinding Get(N64Control c) => Bindings.TryGetValue(c, out var b) ? b : InputBinding.None;

    public ControllerProfile With(N64Control c, InputBinding b)
    {
        var copy = new Dictionary<N64Control, InputBinding>(Bindings) { [c] = b };
        return this with { Bindings = copy };
    }

    public IEnumerable<string> Validate()
    {
        if (Range is < 1 or > 100) yield return "El rango debe estar entre 1 y 100";
        if (Deadzone is < 0 or > 100) yield return "La zona muerta debe estar entre 0 y 100";
        if (Sensitivity is < 0 or > 100) yield return "La sensibilidad debe estar entre 0 y 100";
        foreach (var c in new[] { N64Control.A, N64Control.B, N64Control.Start, N64Control.Z,
                     N64Control.AnalogUp, N64Control.AnalogDown, N64Control.AnalogLeft, N64Control.AnalogRight })
            if (Get(c).Kind == BindingKind.Unassigned) yield return $"{N64ControlInfo.DisplayName(c)} no está asignado";
    }

    /// <summary>
    /// True when the profile has gamepad bindings but no physical device yet (a generic template created before
    /// the controller was connected). Such a profile is valid, but cannot be written to Project64 until a device is chosen.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool NeedsDevice =>
        DeviceInstanceGuid is null &&
        Bindings.Values.Any(b => b.Kind is BindingKind.JoyButton or BindingKind.JoyAxis or BindingKind.JoyPov or BindingKind.JoySlider);
}
