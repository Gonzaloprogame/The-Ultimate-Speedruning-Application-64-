using System.Reflection;
using System.Runtime.Loader;
using Tusa64.AutoStop.Declarative;
using Tusa64.Core.Logging;
using Tusa64.Sdk;

namespace Tusa64.AutoStop.Modules;

public sealed record LoadedModule(IDetectorModule Module, string Origin);

/// <summary>
/// Holds every detector module: built-in ones, compiled community modules (DLLs implementing
/// <see cref="IDetectorModule"/>) and declarative JSON modules (*.detector.json).
/// Community modules are loaded from the user's modules folder without touching the TUSA64 core.
/// </summary>
public sealed class DetectorRegistry
{
    private readonly Dictionary<string, LoadedModule> _modules = new(StringComparer.OrdinalIgnoreCase);
    private readonly ILogger _log;

    public DetectorRegistry(ILogger log) => _log = log.ForCategory("Modules");

    public IReadOnlyCollection<LoadedModule> Modules => _modules.Values;
    public List<string> LoadErrors { get; } = new();

    public void Register(IDetectorModule module, string origin)
    {
        if (_modules.TryGetValue(module.GameId, out var existing))
            _log.Warn($"Module for '{module.GameId}' from {origin} replaces the one from {existing.Origin}");
        _modules[module.GameId] = new LoadedModule(module, origin);
        _log.Info($"Detector module '{module.GameId}' v{module.ModuleVersion} registered ({origin}); categories: {string.Join(", ", module.Categories.Select(c => c.Id))}");
    }

    public IDetectorModule? Find(string gameId) => _modules.TryGetValue(gameId, out var m) ? m.Module : null;

    /// <summary>Load *.detector.json and *.dll modules from a folder (each DLL may live in its own sub-folder).</summary>
    public void LoadFromDirectory(string directory)
    {
        if (!Directory.Exists(directory)) return;
        foreach (var json in Directory.EnumerateFiles(directory, "*.detector.json", SearchOption.AllDirectories))
        {
            try { Register(DeclarativeModule.Load(json), json); }
            catch (Exception ex) { Fail(json, ex); }
        }
        foreach (var dll in Directory.EnumerateFiles(directory, "*.dll", SearchOption.AllDirectories))
        {
            try { LoadAssembly(dll); }
            catch (Exception ex) { Fail(dll, ex); }
        }
    }

    private void LoadAssembly(string path)
    {
        var name = AssemblyName.GetAssemblyName(path);
        if (name.Name is "Tusa64.Sdk") return; // never load a second copy of the contract assembly
        var context = new ModuleLoadContext(path);
        var asm = context.LoadFromAssemblyPath(Path.GetFullPath(path));
        int found = 0;
        foreach (var type in asm.GetExportedTypes())
        {
            if (type.IsAbstract || !typeof(IDetectorModule).IsAssignableFrom(type)) continue;
            if (Activator.CreateInstance(type) is IDetectorModule module)
            {
                Register(module, path);
                found++;
            }
        }
        if (found == 0) _log.Debug($"{path}: no IDetectorModule found (dependency assembly?)");
    }

    private void Fail(string path, Exception ex)
    {
        LoadErrors.Add($"{path}: {ex.Message}");
        _log.Error($"Failed to load module {path}", ex);
    }

    /// <summary>Isolated context; shares Tusa64.Sdk with the host so the interface types match.</summary>
    private sealed class ModuleLoadContext : AssemblyLoadContext
    {
        private readonly AssemblyDependencyResolver _resolver;
        public ModuleLoadContext(string mainAssemblyPath) : base(Path.GetFileNameWithoutExtension(mainAssemblyPath))
            => _resolver = new AssemblyDependencyResolver(mainAssemblyPath);

        protected override Assembly? Load(AssemblyName assemblyName)
        {
            if (assemblyName.Name == typeof(IDetectorModule).Assembly.GetName().Name) return null; // use host copy
            var path = _resolver.ResolveAssemblyToPath(assemblyName);
            return path is null ? null : LoadFromAssemblyPath(path);
        }
    }
}

public static class VersionMatcher
{
    /// <summary>Return the first version whose RAM tell matches.</summary>
    public static GameVersionSignature? MatchByRam(IDetectorModule module, IRdram rdram)
    {
        foreach (var v in module.Versions)
        {
            if (v.RamTellAddress is not { } addr || v.RamTellValue is not { } value) continue;
            try { if (rdram.ReadU32(addr) == value) return v; }
            catch (ArgumentOutOfRangeException) { }
        }
        return null;
    }
}
