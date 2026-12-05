using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Tusa64.App.Infrastructure;
using Tusa64.LiveSplit;
using Tusa64.LiveSplit.Design;

namespace Tusa64.App.ViewModels;

public sealed record PixelRow(ImageSource Icon, string Name, string Delta, Brush DeltaBrush, string Time, Brush Background, double Height);

public sealed record PixelFontRow(string Family, string File, PixelLayout.FontState State)
{
    public string Text => State switch
    {
        PixelLayout.FontState.AllUsers => $"{Family}: instalada ✔",
        PixelLayout.FontState.CurrentUserOnly => $"{Family}: instalada solo para tu usuario (si LiveSplit no la muestra, instálala «para todos los usuarios»)",
        _ => $"{Family}: no instalada",
    };
    public bool Ok => State != PixelLayout.FontState.Missing;
}

/// <summary>
/// "Layout Pixel": TUSA64's own pixel layout (pixel fonts, night-sky background, pixel icons on every split).
/// Writes a new .lsl (never overwrites), and optionally puts the icons in the profile's splits file, with a backup,
/// only while LiveSplit is closed and without replacing icons the runner chose unless asked.
/// </summary>
public sealed partial class PixelLayoutViewModel : ObservableObject
{
    private readonly AppState _state;
    private readonly Action<string> _saved;

    public PixelLayoutViewModel(AppState state, Action<string> saved)
    {
        _state = state;
        _saved = saved;
        var fontsUri = new Uri(FontsDirectory.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar);
        // The preview loads the fonts from Data/fonts, so it looks right even before they are installed.
        TitleFont = new FontFamily(fontsUri, "./#" + PixelLayout.TitleFontName);
        TextFont = new FontFamily(fontsUri, "./#" + PixelLayout.TextFontName);
        Refresh();
    }

    public string FontsDirectory => Path.Combine(_state.Host.Paths.BundledData, "fonts");

    public FontFamily TitleFont { get; }
    public FontFamily TextFont { get; }
    public ObservableCollection<PixelRow> Rows { get; } = new();
    public ObservableCollection<PixelRow> Info { get; } = new();
    public ObservableCollection<PixelFontRow> FontRows { get; } = new();

    [ObservableProperty] private ImageSource? background;
    [ObservableProperty] private ImageSource? gameIcon;
    [ObservableProperty] private string titleText = "";
    [ObservableProperty] private double previewWidth = 320;
    [ObservableProperty] private Brush? titleBrush;
    [ObservableProperty] private Brush? timerBrush;
    [ObservableProperty] private Brush? timerBackground;
    [ObservableProperty] private Brush? titleBackground;
    [ObservableProperty] private double timerHeight;
    [ObservableProperty] private bool fontsOk;
    [ObservableProperty] private bool applyIcons = true;
    [ObservableProperty] private bool replaceOwnIcons;
    [ObservableProperty] private string splitsInfo = "";
    [ObservableProperty] private string status = "";

    private static ImageSource Png(byte[] png)
    {
        var img = new BitmapImage();
        img.BeginInit();
        img.CacheOption = BitmapCacheOption.OnLoad;
        img.StreamSource = new MemoryStream(png);
        img.EndInit();
        img.Freeze();
        return img;
    }

    /// <summary>"Super Mario 64" → "SM64": initials, numbers kept whole.</summary>
    private static string Acronym(string name) =>
        string.Concat(name.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(w => char.IsDigit(w[0]) ? w : w[..1].ToUpperInvariant()));

    private LayoutSpec Spec()
    {
        var p = _state.ActiveProfile;
        var game = p is null ? null : _state.Host.Games.Find(p.GameId);
        var category = game?.Categories.FirstOrDefault(c => c.Id == p!.CategoryId);
        IReadOnlyList<string> segments = p?.LiveSplit.Segments.Count > 0 ? p.LiveSplit.Segments : category?.Splits ?? new List<string>();
        if (p is not null && File.Exists(p.LiveSplit.SplitsPath))
        {
            try { segments = SplitsFile.Read(p.LiveSplit.SplitsPath).Segments; } catch { }
        }
        if (segments.Count == 0) segments = new[] { "Bowser in the Dark World", "Bowser in the Fire Sea", "Bowser in the Sky" };
        return new LayoutSpec
        {
            GameName = game?.Name ?? "Super Mario 64",
            CategoryName = category?.Name ?? "16 Star",
            Segments = segments,
            SingleLineTitle = true,
        };
    }

    [RelayCommand]
    public void Refresh()
    {
        var spec = Spec();
        var theme = PixelLayout.Theme(spec);
        PreviewWidth = theme.Width;
        Background = Png(theme.BackgroundImagePng!);
        GameIcon = Png(PixelArt.IconPng(PixelIcon.Game));
        // One-line title, shortened like LiveSplit does when it does not fit ("SM64 - 16 Star").
        var full = $"{spec.GameName} - {spec.CategoryName}";
        TitleText = full.Length * 16 + 48 <= theme.Width ? full : $"{Acronym(spec.GameName)} - {spec.CategoryName}";
        TitleBrush = LayoutPreview.Solid(theme.TitleText ?? theme.Text);
        TitleBackground = new LinearGradientBrush(Color.FromArgb(theme.Title1.A, theme.Title1.R, theme.Title1.G, theme.Title1.B),
            Color.FromArgb(theme.Title2.A, theme.Title2.R, theme.Title2.G, theme.Title2.B), 90);
        TimerBackground = new LinearGradientBrush(Color.FromArgb(theme.Timer1.A, theme.Timer1.R, theme.Timer1.G, theme.Timer1.B),
            Color.FromArgb(theme.Timer2.A, theme.Timer2.R, theme.Timer2.G, theme.Timer2.B), 90);
        TimerBrush = LayoutPreview.Solid(theme.Ahead);
        TimerHeight = theme.TimerHeight;

        // A run in progress, like the CI render: first split ahead, second behind, now on the third.
        Rows.Clear();
        var current = new LinearGradientBrush(
            Color.FromArgb(theme.CurrentSplitTop.A, theme.CurrentSplitTop.R, theme.CurrentSplitTop.G, theme.CurrentSplitTop.B),
            Color.FromArgb(theme.CurrentSplitBottom.A, theme.CurrentSplitBottom.R, theme.CurrentSplitBottom.G, theme.CurrentSplitBottom.B), 90);
        double total = 0;
        for (int i = 0; i < spec.Rows; i++)
        {
            total += 330.4 + 95.5 * i;
            Brush bg = i == Math.Min(2, spec.Rows - 1) ? current : LayoutPreview.Solid(i % 2 == 0 ? theme.Splits1 : theme.Splits2);
            var (delta, brush) = i switch
            {
                0 => ("-5.1", LayoutPreview.Solid(theme.Ahead)),
                1 => ("+5.4", LayoutPreview.Solid(theme.Behind)),
                _ => ("", LayoutPreview.Solid(theme.Text)),
            };
            var t = TimeSpan.FromSeconds(total);
            Rows.Add(new PixelRow(Png(PixelArt.IconPng(PixelArt.IconFor(spec.Segments[i]))), spec.Segments[i], delta, brush,
                t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : t.ToString(@"m\:ss"), bg, 25 + theme.SplitHeight));
        }
        Info.Clear();
        Info.Add(new PixelRow(GameIcon, "Previous Segment", "+10.5", LayoutPreview.Solid(theme.Behind), "", LayoutPreview.Solid(theme.Info1), 31));
        Info.Add(new PixelRow(GameIcon, "Sum of Best Segments", "", LayoutPreview.Solid(theme.Text), "16:12", LayoutPreview.Solid(theme.Info2), 31));

        CheckFonts();

        var p = _state.ActiveProfile;
        SplitsInfo = p is not null && File.Exists(p.LiveSplit.SplitsPath)
            ? $"Splits del perfil: {Path.GetFileName(p.LiveSplit.SplitsPath)}"
            : "El perfil activo no tiene archivo de splits todavía: el layout se crea igual; los iconos se podrán poner cuando existan los splits.";
    }

    private void CheckFonts()
    {
        var families = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in Fonts.SystemFontFamilies)
            foreach (var n in f.FamilyNames.Values) families.Add(n);
        var machine = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
        var user = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "Windows", "Fonts");
        FontRows.Clear();
        foreach (var (family, file, state) in PixelLayout.CheckFonts(machine, user, families))
            FontRows.Add(new PixelFontRow(family, file, state));
        FontsOk = FontRows.All(r => r.Ok);
    }

    /// <summary>Opens each font with Windows' font viewer; the user presses "Instalar" there (TUSA64 installs nothing itself).</summary>
    [RelayCommand]
    private void InstallFonts()
    {
        foreach (var row in FontRows.Where(r => !r.Ok))
        {
            var file = Path.Combine(FontsDirectory, row.File);
            if (File.Exists(file)) Dialogs.OpenInShell(file);
        }
        Status = "Se ha abierto el visor de fuentes de Windows: pulsa «Instalar» en cada ventana y luego «Comprobar de nuevo». " +
                 "Si LiveSplit estaba abierto, ciérralo y ábrelo para que vea las fuentes.";
    }

    [RelayCommand]
    private void OpenFontsFolder() => Dialogs.OpenInShell(FontsDirectory);

    [RelayCommand]
    private void Create()
    {
        var spec = Spec();
        _state.RunSafe("Crear layout Pixel", () =>
        {
            var p = _state.ActiveProfile;
            var splits = p?.LiveSplit.SplitsPath;
            bool splitsExist = !string.IsNullOrEmpty(splits) && File.Exists(splits);
            if (splitsExist && LiveSplitInstallation.IsRunning())
            {
                Status = "Cierra LiveSplit antes: si está abierto, al guardar sus splits sobrescribiría los cambios (layout e iconos).";
                _state.Notify(Status, NotifyLevel.Warning);
                return;
            }

            var dir = _state.Host.Layouts.Directory_;
            Directory.CreateDirectory(dir);
            var baseName = $"TUSA64 {spec.CategoryName} - {PixelLayout.Name}";
            foreach (var c in Path.GetInvalidFileNameChars()) baseName = baseName.Replace(c, '_');
            var path = Path.Combine(dir, baseName + ".lsl");
            for (int i = 2; File.Exists(path); i++) path = Path.Combine(dir, $"{baseName} ({i}).lsl"); // never overwrite
            LayoutWriter.Save(PixelLayout.Theme(spec), spec, path);

            var messages = new List<string> { $"Layout '{Path.GetFileNameWithoutExtension(path)}' creado." };
            if (p is not null)
            {
                _state.SaveProfile(p with { LiveSplit = p.LiveSplit with { LayoutPath = path } });
                if (splitsExist)
                {
                    _state.Host.Backups.Create("Layout Pixel en los splits", new[] { splits! });
                    var doc = XDocument.Load(splits!);
                    var layoutEl = doc.Root!.Element("LayoutPath");
                    if (layoutEl is null) doc.Root.Add(new XElement("LayoutPath", path)); else layoutEl.Value = path;
                    if (ApplyIcons)
                    {
                        var changes = PixelLayout.ApplyIcons(doc, ReplaceOwnIcons);
                        messages.Add(changes.SegmentIconsSet + (changes.GameIconSet ? 1 : 0) > 0
                            ? $"Iconos pixel puestos en {changes.SegmentIconsSet} split(s){(changes.GameIconSet ? " y en el juego" : "")}."
                            : "Los splits ya tenían los iconos pixel.");
                        if (changes.SegmentIconsKept > 0 && !ReplaceOwnIcons)
                            messages.Add($"{changes.SegmentIconsKept} icono(s) se han dejado como estaban (los tenías tú o ya eran estos).");
                    }
                    SplitsFile.Save(doc, splits!);
                    messages.Add("Copia de seguridad de los splits en «Perfiles y logs».");
                }
                messages.Add("Asignado al perfil: LiveSplit lo usará la próxima vez que abra los splits.");
            }
            if (!FontsOk) messages.Add("Instala las fuentes pixel para que LiveSplit las muestre (si no, usará otra fuente).");
            _saved(path);
            Status = string.Join(" ", messages);
            _state.Notify(Status, NotifyLevel.Success);
        });
    }
}
