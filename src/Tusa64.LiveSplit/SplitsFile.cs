using System.Xml.Linq;

namespace Tusa64.LiveSplit;

/// <summary>
/// Generates/edits LiveSplit splits files (.lss) in the format written by LiveSplit's XMLRunSaver
/// (Run version="1.7.0"). Only structural data is produced; times are left empty so LiveSplit fills them.
/// </summary>
public static class SplitsFile
{
    public static XDocument Create(string gameName, string categoryName, IEnumerable<string> segments,
        string? region = null, string? layoutPath = null, IDictionary<string, string>? variables = null)
    {
        var segs = segments.ToList();
        if (segs.Count == 0) segs.Add("Finish");
        var run = new XElement("Run", new XAttribute("version", "1.7.0"),
            new XElement("GameIcon"),
            new XElement("GameName", gameName),
            new XElement("CategoryName", categoryName),
            new XElement("LayoutPath", layoutPath ?? ""),
            new XElement("Metadata",
                new XElement("Run", new XAttribute("id", "")),
                new XElement("Platform", new XAttribute("usesEmulator", "True"), "Nintendo 64"),
                new XElement("Region", region ?? ""),
                new XElement("Variables", (variables ?? new Dictionary<string, string>())
                    .Select(kv => new XElement("Variable", new XAttribute("name", kv.Key), kv.Value)))),
            new XElement("Offset", "00:00:00"),
            new XElement("AttemptCount", "0"),
            new XElement("AttemptHistory"),
            new XElement("Segments", segs.Select(name =>
                new XElement("Segment",
                    new XElement("Name", name),
                    new XElement("Icon"),
                    new XElement("SplitTimes", new XElement("SplitTime", new XAttribute("name", "Personal Best"))),
                    new XElement("BestSegmentTime"),
                    new XElement("SegmentHistory")))),
            new XElement("AutoSplitterSettings"));
        return new XDocument(new XDeclaration("1.0", "UTF-8", null), run);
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
            : new XElement("Segment", new XElement("Name", n), new XElement("Icon"),
                new XElement("SplitTimes", new XElement("SplitTime", new XAttribute("name", "Personal Best"))),
                new XElement("BestSegmentTime"), new XElement("SegmentHistory"))).ToList();
        segments.ReplaceNodes(rebuilt);
        doc.Save(path);
    }

    public static void SetLayoutPath(string path, string layoutPath)
    {
        var doc = XDocument.Load(path);
        var el = doc.Root!.Element("LayoutPath");
        if (el is null) doc.Root.Add(new XElement("LayoutPath", layoutPath)); else el.Value = layoutPath;
        doc.Save(path);
    }
}
