namespace Tusa64.Sdk;

/// <summary>State reported by a finish detector on every poll.</summary>
public enum DetectorState
{
    /// <summary>The game is not in a state where the run can end yet.</summary>
    Waiting,
    /// <summary>The run is close to ending (e.g. final fight reached); purely informative.</summary>
    Armed,
    /// <summary>The finish condition is met on this sample. The engine still confirms it over several samples.</summary>
    Finished,
    /// <summary>The memory does not look like the expected game/version; the engine never stops the timer.</summary>
    Invalid,
}

public readonly record struct DetectorSample(DetectorState State, string Detail)
{
    public static DetectorSample Waiting(string detail = "") => new(DetectorState.Waiting, detail);
    public static DetectorSample Armed(string detail = "") => new(DetectorState.Armed, detail);
    public static DetectorSample Finished(string detail) => new(DetectorState.Finished, detail);
    public static DetectorSample Invalid(string detail) => new(DetectorState.Invalid, detail);
}

/// <summary>
/// A finish detector for one game + category. Instances are stateful (they may remember previous samples
/// to detect transitions) and are created fresh for every run by <see cref="IDetectorModule.CreateDetector"/>.
/// Implementations must be fast (called up to 60 times per second) and must never write to memory.
/// </summary>
public interface IFinishDetector
{
    /// <summary>Called when a new attempt starts (timer started/reset).</summary>
    void Reset();

    /// <summary>Evaluate the current RAM contents.</summary>
    DetectorSample Poll(IRdram rdram);
}

/// <summary>Describes a category that a module can detect the end of.</summary>
public sealed record CategoryDescriptor
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public string Description { get; init; } = "";
    /// <summary>Human-readable description of the exact finish condition.</summary>
    public string FinishCondition { get; init; } = "";
    /// <summary>Default split names for LiveSplit (last one is the finish split).</summary>
    public IReadOnlyList<string> DefaultSplits { get; init; } = Array.Empty<string>();
}

/// <summary>
/// Entry point of a community detector module. Put a class implementing this interface (with a public
/// parameterless constructor) in a DLL that references only Tusa64.Sdk and drop it in the TUSA64 "modules" folder.
/// </summary>
public interface IDetectorModule
{
    /// <summary>Stable game id, e.g. "sm64". Must match the game id in the game library JSON.</summary>
    string GameId { get; }
    string GameName { get; }
    /// <summary>Module version, shown in diagnostics.</summary>
    Version ModuleVersion { get; }
    IReadOnlyList<GameVersionSignature> Versions { get; }
    IReadOnlyList<CategoryDescriptor> Categories { get; }

    /// <summary>Create a detector for a category and a version previously matched through <see cref="Versions"/>.</summary>
    IFinishDetector CreateDetector(string categoryId, string versionId);
}
