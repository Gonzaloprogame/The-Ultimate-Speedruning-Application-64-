using System.Runtime.Versioning;
using Tusa64.AutoStop.Modules;
using Tusa64.Core.Logging;
using Tusa64.Memory.N64;
using Tusa64.Memory.Process;
using Tusa64.Sdk;

namespace Tusa64.AutoStop.Engine;

/// <summary>
/// Attaches to a running emulator (Project64 by default), locates its RDRAM by scanning (see
/// <see cref="RdramLocator"/>) and identifies the game version with the module's RAM tells.
/// Read-only: the emulator process is opened with PROCESS_VM_READ | PROCESS_QUERY_INFORMATION only.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class EmulatorRdramSource : IRdramSource
{
    private readonly IDetectorModule _module;
    private readonly IReadOnlyList<string> _processNames;
    private readonly ILogger _log;
    private IProcessMemory? _process;

    public EmulatorRdramSource(IDetectorModule module, IReadOnlyList<string> processNames, ILogger log)
    {
        _module = module;
        _processNames = processNames;
        _log = log.ForCategory("Emulator");
    }

    public GameMatch? CurrentMatch { get; private set; }

    public IRdram? TryAttach(out string status)
    {
        Detach();
        var processes = _processNames.SelectMany(System.Diagnostics.Process.GetProcessesByName).ToList();
        if (processes.Count == 0)
        {
            status = $"Emulator not running (looking for {string.Join(", ", _processNames)}.exe)";
            return null;
        }
        foreach (var p in processes)
        {
            IProcessMemory? mem = null;
            try
            {
                mem = new WindowsProcessMemory(p);
                GameVersionSignature? matched = null;
                var candidates = RdramLocator.FindCandidates(mem, r => (matched = VersionMatcher.MatchByRam(_module, r)) is not null);
                if (candidates.Count == 0)
                {
                    var any = RdramLocator.FindCandidates(mem);
                    status = any.Count == 0
                        ? $"{p.ProcessName} ({p.Id}): no booted N64 game found in memory"
                        : $"{p.ProcessName} ({p.Id}): a game is running but it is not a supported version of {_module.GameName}";
                    mem.Dispose();
                    continue;
                }
                var c = candidates[0];
                _process = mem;
                CurrentMatch = new GameMatch(_module.GameId, matched!.VersionId, "RAM tell");
                status = $"{p.ProcessName} ({p.Id}) — {_module.GameName} [{matched.VersionId}] RDRAM at 0x{c.HostAddress:X} ({c.Reason})";
                _log.Info(status);
                return new ProcessRdram(mem, c.HostAddress, c.Size);
            }
            catch (Exception ex)
            {
                mem?.Dispose();
                _log.Debug($"Attach to {p.ProcessName} ({p.Id}) failed: {ex.Message}");
            }
        }
        status = "Could not read emulator memory (try running TUSA64 with the same privileges as the emulator)";
        return null;
    }

    public void Detach()
    {
        _process?.Dispose();
        _process = null;
        CurrentMatch = null;
    }
}
