namespace Tusa64.LiveSplit;

/// <summary>
/// Settings of a LiveSplit autosplitter as LiveSplit stores them inside a splits file (&lt;AutoSplitterSettings&gt;, written by
/// LiveSplit.ScriptableAutoSplit's ComponentSettings.GetSettings: Version "1.5", ScriptPath, the basic Start/Reset/Split
/// checkboxes and &lt;CustomSettings&gt; with one &lt;Setting id=".." type="bool"&gt; per script setting).
/// LiveSplit applies them when the autosplitter for the run's game is activated (settings.cfg ActiveAutoSplitters).
/// </summary>
public sealed record AutoSplitterSetup(bool Start, bool Split, bool Reset, IReadOnlyDictionary<string, bool> Settings);

/// <summary>Everything TUSA64 sets in a splits file for a game/region/category, besides the segments.</summary>
public sealed record RunSetup
{
    public required string GameName { get; init; }
    public required string CategoryName { get; init; }
    public string Platform { get; init; } = "";
    public bool UsesEmulator { get; init; } = true;
    public string Region { get; init; } = "";
    public IReadOnlyDictionary<string, string> Variables { get; init; } = new Dictionary<string, string>();
    /// <summary>Null leaves the file's autosplitter settings as they are.</summary>
    public AutoSplitterSetup? AutoSplitter { get; init; }
}
