using System.Xml.Linq;

namespace Tusa64.LiveSplit;

/// <summary>
/// Generates/edits LiveSplit splits files (.lss) in the format written by LiveSplit's XMLRunSaver
/// (Run version="1.7.0"). Only structural data is produced; times are left empty so LiveSplit fills them. Existing
/// files are only edited field by field (run metadata, autosplitter settings, segment names), never rebuilt.
/// </summary>
public static class SplitsFile
{
    public static XDocument Create(string gameName, string categoryName, IEnumerable<string> segments,
        string? region = null, string? layoutPath = null, IDictionary<string, string>? variables = null)
        => Create(new RunSetup
        {
            GameName = gameName,
            CategoryName = categoryName,
            Platform = "Nintendo 64",
            Region = region ?? "",
            Variables = variables is null ? new Dictionary<string, string>() : new Dictionary<string, string>(variables),
        }, segments, layoutPath);

    public static XDocument Create(RunSetup setup, IEnumerable<string> segments, string? layoutPath = null)
    {
        var segs = segments.ToList();
        if (segs.Count == 0) segs.Add("Finish");
        var run = new XElement("Run", new XAttribute("version", "1.7.0"),
            new XElement("GameIcon"),
            new XElement("GameName", setup.GameName),
            new XElement("CategoryName", setup.CategoryName),
            new XElement("LayoutPath", layoutPath ?? ""),
            new XElement("Metadata",
                new XElement("Run", new XAttribute("id", "")),
                new XElement("Platform", new XAttribute("usesEmulator", setup.UsesEmulator ? "True" : "False"), setup.Platform),
                new XElement("Region", setup.Region),
                new XElement("Variables", setup.Variables.Select(kv => new XElement("Variable", new XAttribute("name", kv.Key), kv.Value)))),
            new XElement("Offset", "00:00:00"),
            new XElement("AttemptCount", "0"),
            new XElement("AttemptHistory"),
            new XElement("Segments", segs.Select(NewSegment)),
            new XElement("AutoSplitterSettings"));
        if (setup.AutoSplitter is { } a) WriteAutoSplitter(run.Element("AutoSplitterSettings")!, a);
        return new XDocument(new XDeclaration("1.0", "UTF-8", null), run);
    }

    private static XElement NewSegment(string name) => new("Segment",
        new XElement("Name", name),
        new XElement("Icon"),
        new XElement("SplitTimes", new XElement("SplitTime", new XAttribute("name", "Personal Best"))),
        new XElement("BestSegmentTime"),
        new XElement("SegmentHistory"));

    /// <summary>A field of a splits file that differs from the wanted <see cref="RunSetup"/>.</summary>
    public sealed record Difference(string Field, string Current, string Wanted);

    /// <summary>What <see cref="ApplyRunSetup(string, RunSetup)"/> would change (empty when the file already matches).</summary>
    public static IReadOnlyList<Difference> RunSetupDifferences(string path, RunSetup setup)
    {
        var doc = XDocument.Load(path);
        var before = Snapshot(doc.Root!);
        ApplyRunSetup(doc, setup);
        var after = Snapshot(doc.Root!);
        return after.Where(kv => !before.TryGetValue(kv.Key, out var b) || b != kv.Value)
            .Select(kv => new Difference(kv.Key, before.TryGetValue(kv.Key, out var b) ? b : "", kv.Value))
            .ToList();
    }

    /// <summary>
    /// Set the game, category, leaderboard metadata and autosplitter settings of an existing splits file. Segments, times,
    /// attempt history and every variable or autosplitter setting TUSA64 does not manage are kept as they are.
    /// </summary>
    public static void ApplyRunSetup(string path, RunSetup setup)
    {
        var doc = XDocument.Load(path);
        ApplyRunSetup(doc, setup);
        doc.Save(path);
    }

    public static void ApplyRunSetup(XDocument doc, RunSetup setup)
    {
        var run = doc.Root ?? throw new InvalidDataException("Empty splits file");
        if (run.Name != "Run") throw new InvalidDataException("Not a LiveSplit splits file (root is not <Run>)");
        Child(run, "GameName", after: "GameIcon").Value = setup.GameName;
        Child(run, "CategoryName", after: "GameName").Value = setup.CategoryName;
        var meta = Child(run, "Metadata", after: "LayoutPath");
        if (meta.Element("Run") is null) meta.AddFirst(new XElement("Run", new XAttribute("id", "")));
        var platform = Child(meta, "Platform", after: "Run");
        platform.Value = setup.Platform;
        platform.SetAttributeValue("usesEmulator", setup.UsesEmulator ? "True" : "False");
        Child(meta, "Region", after: "Platform").Value = setup.Region;
        var vars = Child(meta, "Variables", after: "Region");
        foreach (var (name, value) in setup.Variables)
        {
            var v = vars.Elements("Variable").FirstOrDefault(e => (string?)e.Attribute("name") == name);
            if (v is null) vars.Add(new XElement("Variable", new XAttribute("name", name), value));
            else v.Value = value;
        }
        if (setup.AutoSplitter is { } a)
        {
            var el = run.Element("AutoSplitterSettings");
            if (el is null) run.Add(el = new XElement("AutoSplitterSettings"));
            WriteAutoSplitter(el, a);
        }
    }

    /// <summary>Autosplitter settings stored in a splits file (null when it has none).</summary>
    public static AutoSplitterSetup? ReadAutoSplitter(string path)
    {
        var el = XDocument.Load(path).Root?.Element("AutoSplitterSettings");
        if (el is null || !el.HasElements) return null;
        bool B(string n) => bool.TryParse((string?)el.Element(n), out var b) && b;
        var custom = el.Element("CustomSettings")?.Elements("Setting")
            .Where(e => (string?)e.Attribute("type") == "bool" && e.Attribute("id") is not null)
            .GroupBy(e => (string)e.Attribute("id")!)
            .ToDictionary(g => g.Key, g => bool.TryParse(g.Last().Value, out var b) && b) ?? new Dictionary<string, bool>();
        return new AutoSplitterSetup(B("Start"), B("Split"), B("Reset"), custom);
    }

    private static void WriteAutoSplitter(XElement el, AutoSplitterSetup a)
    {
        // Same element order as ComponentSettings.GetSettings: Version, ScriptPath, Start, Reset, Split, CustomSettings.
        var scriptPath = (string?)el.Element("ScriptPath") ?? "";
        var custom = el.Element("CustomSettings");
        var kept = custom?.Elements("Setting").Where(e => e.Attribute("id") is { } id && !a.Settings.ContainsKey(id.Value)).ToList() ?? new List<XElement>();
        var others = el.Elements().Where(e => e.Name.LocalName is not ("Version" or "ScriptPath" or "Start" or "Reset" or "Split" or "CustomSettings")).ToList();
        el.RemoveNodes();
        el.Add(new XElement("Version", "1.5"),
            new XElement("ScriptPath", scriptPath),
            new XElement("Start", a.Start ? "True" : "False"),
            new XElement("Reset", a.Reset ? "True" : "False"),
            new XElement("Split", a.Split ? "True" : "False"),
            others,
            new XElement("CustomSettings",
                kept,
                a.Settings.Select(kv => new XElement("Setting", new XAttribute("id", kv.Key), new XAttribute("type", "bool"), kv.Value ? "True" : "False"))));
    }

    private static XElement Child(XElement parent, string name, string after)
    {
        var el = parent.Element(name);
        if (el is not null) return el;
        el = new XElement(name);
        if (parent.Element(after) is { } prev) prev.AddAfterSelf(el); else parent.AddFirst(el);
        return el;
    }

    private static Dictionary<string, string> Snapshot(XElement run)
    {
        var d = new Dictionary<string, string>
        {
            ["Juego"] = (string?)run.Element("GameName") ?? "",
            ["Categoría"] = (string?)run.Element("CategoryName") ?? "",
        };
        var meta = run.Element("Metadata");
        var platform = meta?.Element("Platform");
        d["Plataforma"] = platform is null ? "" : $"{platform.Value} (emulador: {((string?)platform.Attribute("usesEmulator") == "True" ? "sí" : "no")})";
        d["Región"] = (string?)meta?.Element("Region") ?? "";
        foreach (var v in meta?.Element("Variables")?.Elements("Variable") ?? Enumerable.Empty<XElement>())
            d[$"Variable {(string?)v.Attribute("name")}"] = v.Value;
        var a = run.Element("AutoSplitterSettings");
        if (a is not null && a.HasElements)
        {
            foreach (var n in new[] { "Start", "Reset", "Split" })
                d[$"Autosplitter {n}"] = (string?)a.Element(n) ?? "";
            foreach (var s in a.Element("CustomSettings")?.Elements("Setting") ?? Enumerable.Empty<XElement>())
                d[$"Autosplitter {(string?)s.Attribute("id")}"] = s.Value;
        }
        return d;
    }

    public static void Save(XDocument doc, string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        doc.Save(path);
    }

    public sealed record Summary(string GameName, string CategoryName, IReadOnlyList<string> Segments, int AttemptCount, string LayoutPath);

    public static Summary Read(string path)
    {
        var doc = XDocument.Load(path);
        var run = doc.Root ?? throw new InvalidDataException("Empty splits file");
        if (run.Name != "Run") throw new InvalidDataException("Not a LiveSplit splits file (root is not <Run>)");
        return new Summary(
            (string?)run.Element("GameName") ?? "",
            (string?)run.Element("CategoryName") ?? "",
            run.Element("Segments")?.Elements("Segment").Select(s => (string?)s.Element("Name") ?? "").ToList() ?? new List<string>(),
            int.TryParse((string?)run.Element("AttemptCount"), out var a) ? a : 0,
            (string?)run.Element("LayoutPath") ?? "");
    }

    /// <summary>Change only the segment names/order of an existing file, preserving times of segments kept by name.</summary>
    public static void ReplaceSegments(string path, IReadOnlyList<string> names)
    {
        var doc = XDocument.Load(path);
        var segments = doc.Root!.Element("Segments") ?? throw new InvalidDataException("No <Segments>");
        var existing = segments.Elements("Segment").ToDictionary(s => (string?)s.Element("Name") ?? "", s => s, StringComparer.Ordinal);
        var rebuilt = names.Select(n => existing.TryGetValue(n, out var e)
            ? new XElement(e)
            : NewSegment(n)).ToList();
        segments.ReplaceNodes(rebuilt);
        doc.Save(path);
    }

    /// <summary>What <see cref="SetIcons"/> would do (or did) to a splits file.</summary>
    public sealed record IconChanges(int SegmentIconsSet, int SegmentIconsKept, bool GameIconSet, bool GameIconKept)
    {
        public bool Any => SegmentIconsSet > 0 || GameIconSet;
    }

    /// <summary>
    /// Puts icons (PNG) on the segments and the game, as LiveSplit stores them (<see cref="Design.LiveSplitImage"/>,
    /// base64 in CDATA). An icon that is already there is only replaced when <paramref name="mayReplace"/> says so for
    /// its current text (e.g. it is one TUSA64 wrote itself); times and everything else are untouched.
    /// </summary>
    public static IconChanges SetIcons(XDocument doc, Func<string, byte[]?> segmentIcon, byte[]? gameIcon,
        Func<string, bool> mayReplace)
    {
        var run = doc.Root ?? throw new InvalidDataException("Empty splits file");
        int set = 0, kept = 0;
        bool gameSet = false, gameKept = false;

        if (gameIcon is not null)
        {
            var el = run.Element("GameIcon");
            if (el is null)
            {
                el = new XElement("GameIcon");
                run.AddFirst(el);
            }
            if (Place(el, gameIcon)) gameSet = true; else gameKept = true;
        }

        foreach (var segment in run.Element("Segments")?.Elements("Segment") ?? Enumerable.Empty<XElement>())
        {
            var png = segmentIcon((string?)segment.Element("Name") ?? "");
            if (png is null) continue;
            var el = segment.Element("Icon");
            if (el is null)
            {
                el = new XElement("Icon");
                (segment.Element("Name") ?? (XNode?)null)?.AddAfterSelf(el);
                if (el.Parent is null) segment.AddFirst(el);
            }
            if (Place(el, png)) set++; else kept++;
        }
        return new IconChanges(set, kept, gameSet, gameKept);

        bool Place(XElement el, byte[] png)
        {
            var current = el.Value.Trim();
            var wanted = Design.LiveSplitImage.ToBase64(png);
            if (current == wanted) return false;
            if (current.Length > 0 && !mayReplace(current)) return false;
            el.ReplaceNodes(new XCData(wanted));
            return true;
        }
    }

    public static void SetLayoutPath(string path, string layoutPath)
    {
        var doc = XDocument.Load(path);
        var el = doc.Root!.Element("LayoutPath");
        if (el is null) doc.Root.Add(new XElement("LayoutPath", layoutPath)); else el.Value = layoutPath;
        doc.Save(path);
    }
}
