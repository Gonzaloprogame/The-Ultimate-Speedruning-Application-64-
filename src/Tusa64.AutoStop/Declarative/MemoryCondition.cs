using System.Globalization;
using Tusa64.Sdk;

namespace Tusa64.AutoStop.Declarative;

public enum ValueType { U8, S8, U16, S16, U32, S32, F32 }

public enum CompareOp { Eq, Ne, Gt, Ge, Lt, Le, MaskAny, MaskAll, MaskNone }

/// <summary>A single memory comparison, e.g. "s16 at 0x8032DDF8 == 34".</summary>
public sealed record MemoryCondition
{
    public uint Address { get; init; }
    public ValueType Type { get; init; } = ValueType.U32;
    public CompareOp Op { get; init; } = CompareOp.Eq;
    /// <summary>Compared value. Accepts decimal or 0x-prefixed hex in JSON (via string) — stored as double for F32 support.</summary>
    [System.Text.Json.Serialization.JsonConverter(typeof(Tusa64.Core.Json.FlexibleStringConverter))]
    public string Value { get; init; } = "0";
    /// <summary>Optional human label used in detector details.</summary>
    public string? Label { get; init; }

    public double ReadValue(IRdram r) => Type switch
    {
        ValueType.U8 => r.ReadU8(Address),
        ValueType.S8 => r.ReadS8(Address),
        ValueType.U16 => r.ReadU16(Address),
        ValueType.S16 => r.ReadS16(Address),
        ValueType.U32 => r.ReadU32(Address),
        ValueType.S32 => r.ReadS32(Address),
        ValueType.F32 => r.ReadF32(Address),
        _ => throw new InvalidOperationException()
    };

    public double ParsedValue()
    {
        var s = Value.Trim();
        if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            return Convert.ToUInt64(s[2..], 16);
        return double.Parse(s, CultureInfo.InvariantCulture);
    }

    public bool Evaluate(IRdram r, out double actual)
    {
        actual = ReadValue(r);
        var expected = ParsedValue();
        return Op switch
        {
            CompareOp.Eq => actual == expected,
            CompareOp.Ne => actual != expected,
            CompareOp.Gt => actual > expected,
            CompareOp.Ge => actual >= expected,
            CompareOp.Lt => actual < expected,
            CompareOp.Le => actual <= expected,
            CompareOp.MaskAny => ((ulong)(long)actual & (ulong)expected) != 0,
            CompareOp.MaskAll => ((ulong)(long)actual & (ulong)expected) == (ulong)expected,
            CompareOp.MaskNone => ((ulong)(long)actual & (ulong)expected) == 0,
            _ => false
        };
    }

    public override string ToString() =>
        $"{Label ?? $"{Type} @0x{Address:X8}"} {Op} {Value}";
}

public enum EdgeMode
{
    /// <summary>Finish when the finish conditions become true after having been false since the last reset (recommended).</summary>
    Rising,
    /// <summary>Finish whenever the finish conditions are true.</summary>
    Level,
}

/// <summary>All lists are AND-ed. Empty "validate" means no identity check beyond the version tell.</summary>
public sealed record ConditionSet
{
    public List<MemoryCondition> Validate { get; init; } = new();
    public List<MemoryCondition> Armed { get; init; } = new();
    public List<MemoryCondition> Finish { get; init; } = new();
    public EdgeMode Edge { get; init; } = EdgeMode.Rising;
}

/// <summary>Generic detector driven by <see cref="ConditionSet"/>. Used by JSON modules (no code needed).</summary>
public sealed class ConditionDetector : IFinishDetector
{
    private readonly ConditionSet _set;
    private readonly GameVersionSignature? _version;
    private bool _seenFalse;

    public ConditionDetector(ConditionSet set, GameVersionSignature? version)
    {
        _set = set;
        _version = version;
    }

    public void Reset() => _seenFalse = false;

    public DetectorSample Poll(IRdram rdram)
    {
        if (_version?.RamTellAddress is { } tellAddr && _version.RamTellValue is { } tellVal)
        {
            var tell = rdram.ReadU32(tellAddr);
            if (tell != tellVal)
                return DetectorSample.Invalid($"version tell 0x{tell:X8} != expected 0x{tellVal:X8} ({_version.VersionId})");
        }
        foreach (var c in _set.Validate)
            if (!c.Evaluate(rdram, out var v)) return DetectorSample.Invalid($"validation failed: {c} (actual {v})");

        bool finish = _set.Finish.Count > 0;
        foreach (var c in _set.Finish)
            if (!c.Evaluate(rdram, out _)) { finish = false; break; }

        if (!finish)
        {
            _seenFalse = true;
            bool armed = _set.Armed.Count > 0 && _set.Armed.All(c => c.Evaluate(rdram, out _));
            return armed ? DetectorSample.Armed("armed") : DetectorSample.Waiting();
        }
        if (_set.Edge == EdgeMode.Rising && !_seenFalse)
            return DetectorSample.Waiting("finish state already active when monitoring started; waiting for a fresh transition");
        return DetectorSample.Finished(string.Join(" && ", _set.Finish.Select(c => c.ToString())));
    }
}
