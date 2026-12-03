using Tusa64.Core.IO;
using Tusa64.Core.Logging;

namespace Tusa64.Tests;

public sealed class TempDir : IDisposable
{
    public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "tusa64-tests-" + Guid.NewGuid().ToString("N"));
    public TempDir() => Directory.CreateDirectory(Path);
    public string File(string name) => System.IO.Path.Combine(Path, name);
    public void Dispose() { try { Directory.Delete(Path, true); } catch { } }
}

public static class TestEnv
{
    public static ILogger Log => LogHub.Null;
    public static string DataDir => System.IO.Path.Combine(AppContext.BaseDirectory, "Data");
    public static AppPaths Paths(TempDir t) => new(System.IO.Path.Combine(t.Path, "appdata"), AppContext.BaseDirectory);
}
