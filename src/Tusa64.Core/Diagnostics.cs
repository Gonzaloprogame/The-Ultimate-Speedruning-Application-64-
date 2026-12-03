namespace Tusa64.Core;

public enum CheckStatus { Ok, Warning, Error, Skipped }

/// <summary>Result of one verification step (used by Configure Everything and the dashboard).</summary>
public sealed record CheckResult(string Name, CheckStatus Status, string Message)
{
    public static CheckResult Ok(string name, string message) => new(name, CheckStatus.Ok, message);
    public static CheckResult Warn(string name, string message) => new(name, CheckStatus.Warning, message);
    public static CheckResult Fail(string name, string message) => new(name, CheckStatus.Error, message);
    public static CheckResult Skip(string name, string message) => new(name, CheckStatus.Skipped, message);
}
