using System.Windows;
using Microsoft.Win32;

namespace Tusa64.App.Infrastructure;

/// <summary>Thin wrapper over the standard Windows dialogs so view models stay testable and simple.</summary>
public static class Dialogs
{
    private static Window? Owner => Application.Current?.MainWindow;

    public static bool Confirm(string title, string message) =>
        MessageBox.Show(Owner!, message, title, MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;

    public static void Info(string title, string message) =>
        MessageBox.Show(Owner!, message, title, MessageBoxButton.OK, MessageBoxImage.Information);

    public static void Error(string title, string message) =>
        MessageBox.Show(Owner!, message, title, MessageBoxButton.OK, MessageBoxImage.Error);

    public static string? OpenFile(string title, string filter, string? initialDirectory = null)
    {
        var d = new OpenFileDialog { Title = title, Filter = filter, CheckFileExists = true };
        if (!string.IsNullOrEmpty(initialDirectory) && Directory.Exists(initialDirectory)) d.InitialDirectory = initialDirectory;
        return d.ShowDialog(Owner) == true ? d.FileName : null;
    }

    public static string? SaveFile(string title, string filter, string fileName)
    {
        var d = new SaveFileDialog { Title = title, Filter = filter, FileName = fileName, OverwritePrompt = true };
        return d.ShowDialog(Owner) == true ? d.FileName : null;
    }

    public static string? PickFolder(string title, string? initialDirectory = null)
    {
#if TUSA_LEGACY
        // net6.0 WPF has no OpenFolderDialog (added in .NET 8): use the shell dialog it wraps.
        return LegacyFolderPicker.Show(Owner, title, initialDirectory);
#else
        var d = new OpenFolderDialog { Title = title, Multiselect = false };
        if (!string.IsNullOrEmpty(initialDirectory) && Directory.Exists(initialDirectory)) d.InitialDirectory = initialDirectory;
        return d.ShowDialog(Owner) == true ? d.FolderName : null;
#endif
    }

    public static void OpenInShell(string pathOrUrl)
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(pathOrUrl) { UseShellExecute = true });
        }
        catch (Exception ex) { Error("TUSA64", "No se pudo abrir: " + ex.Message); }
    }
}
