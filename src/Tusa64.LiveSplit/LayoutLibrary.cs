using System.Xml.Linq;

namespace Tusa64.LiveSplit;

public sealed record LayoutInfo(string Name, string Path, IReadOnlyList<string> Components, string Mode);

/// <summary>
/// Manages LiveSplit layouts (.lsl). LiveSplit stores fonts as BinaryFormatter blobs, so TUSA64 does not
/// synthesize layouts from nothing: it imports layouts saved by LiveSplit, clones them, and edits simple
/// properties (component order/removal, AlwaysOnTop, opacity, colors) while preserving everything else.
/// </summary>
public sealed class LayoutLibrary
{
    private readonly string _directory;
    public LayoutLibrary(string directory)
    {
        _directory = directory;
        Directory.CreateDirectory(directory);
    }

    public string Directory_ => _directory;

    public IReadOnlyList<LayoutInfo> List() =>
        Directory.EnumerateFiles(_directory, "*.lsl").Select(TryRead).Where(l => l is not null).Select(l => l!).OrderBy(l => l.Name).ToList();

    public static LayoutInfo? TryRead(string path)
    {
        try { return Read(path); } catch { return null; }
    }

    public static LayoutInfo Read(string path)
    {
        var doc = XDocument.Load(path);
        if (doc.Root?.Name != "Layout") throw new InvalidDataException("Not a LiveSplit layout (root is not <Layout>)");
        var comps = doc.Root.Element("Components")?.Elements("Component")
            .Select(c => (string?)c.Element("Path") ?? "?").ToList() ?? new List<string>();
        return new LayoutInfo(System.IO.Path.GetFileNameWithoutExtension(path), path, comps, (string?)doc.Root.Element("Mode") ?? "Vertical");
    }

    public LayoutInfo Import(string sourcePath, string? newName = null)
    {
        Read(sourcePath); // validate
        var dest = UniquePath(newName ?? System.IO.Path.GetFileNameWithoutExtension(sourcePath));
        File.Copy(sourcePath, dest);
        return Read(dest);
    }

    public LayoutInfo Clone(string sourcePath, string newName) => Import(sourcePath, newName);

    public void Delete(string path)
    {
        if (System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(path)) != System.IO.Path.GetFullPath(_directory))
            throw new InvalidOperationException("Only layouts inside the TUSA64 library can be deleted");
        File.Delete(path);
    }

    /// <summary>Set a value under &lt;Layout&gt;&lt;Settings&gt; (e.g. AlwaysOnTop=True, Opacity=0.9, BackgroundColor=FF0F0F0F).</summary>
    public static void SetSetting(string path, string name, string value)
    {
        var doc = XDocument.Load(path);
        var settings = doc.Root!.Element("Settings") ?? throw new InvalidDataException("Layout without <Settings>");
        var el = settings.Element(name);
        if (el is null) settings.Add(new XElement(name, value)); else el.Value = value;
        doc.Save(path);
    }

    /// <summary>Reorder/remove components (by index list over the current components).</summary>
    public static void ReorderComponents(string path, IReadOnlyList<int> newOrder)
    {
        var doc = XDocument.Load(path);
        var comps = doc.Root!.Element("Components") ?? throw new InvalidDataException("Layout without <Components>");
        var list = comps.Elements("Component").ToList();
        if (newOrder.Any(i => i < 0 || i >= list.Count) || newOrder.Distinct().Count() != newOrder.Count)
            throw new ArgumentException("Invalid component order");
        comps.ReplaceNodes(newOrder.Select(i => new XElement(list[i])));
        doc.Save(path);
    }

    private string UniquePath(string name)
    {
        foreach (var c in System.IO.Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
        var p = System.IO.Path.Combine(_directory, name + ".lsl");
        for (int i = 2; File.Exists(p); i++) p = System.IO.Path.Combine(_directory, $"{name} ({i}).lsl");
        return p;
    }
}
