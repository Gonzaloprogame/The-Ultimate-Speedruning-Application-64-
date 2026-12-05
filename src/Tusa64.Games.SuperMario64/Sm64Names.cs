using Tusa64.Sdk;

namespace Tusa64.Games.SuperMario64;

/// <summary>
/// Names of SM64 level numbers and Mario actions, generated from the decompilation (Sm64Names.Generated.cs). The same
/// header builds every version (US/JP/EU/Shindou), with no version conditionals around the action values.
/// Course names are the game's own (text/us/courses.h); castle areas, Bowser fights and the ending have no course
/// text, so they are named after their LEVEL_* constant.
/// </summary>
public static partial class Sm64Names
{
    public static bool IsKnownLevel(short level) => LevelTable.ContainsKey(level);
    public static bool IsKnownAction(uint action) => ActionTable.ContainsKey(action);

    public static string LevelId(short level) => LevelTable.TryGetValue(level, out var l) ? l.Id : $"nivel {level}";
    public static string LevelName(short level) => LevelTable.TryGetValue(level, out var l) ? l.Name : $"nivel desconocido ({level})";
    public static string ActionName(uint action) => ActionTable.TryGetValue(action, out var a) ? a : $"acción desconocida (0x{action:X8})";

    public static int LevelCount => LevelTable.Count;
    public static int ActionCount => ActionTable.Count;
}

/// <summary>One reading of the three values AutoStop uses.</summary>
public sealed record Sm64LiveSample(short Level, short Stars, uint Action)
{
    public static Sm64LiveSample Read(IRdram r, Sm64Addresses a) => new(r.ReadS16(a.CurrLevelNum), r.ReadS16(a.NumStars), r.ReadU32(a.MarioAction));

    public bool Plausible => Stars is >= 0 and <= 120 && Sm64Names.IsKnownLevel(Level) && Sm64Names.IsKnownAction(Action);
    public override string ToString() => $"{Sm64Names.LevelName(Level)} · {Stars} estrella(s) · {Sm64Names.ActionName(Action)}";
}

/// <summary>
/// Accumulates readings from the user's real game, to tell whether TUSA64 reads the right addresses for that version:
/// with the right addresses every level is a real level, the star count is 0–120 and every action is one of the
/// game's actions; the wrong ones give random values that almost never all match. Plus what the player can confirm
/// on screen (star count, level names, actions changing as Mario moves).
/// </summary>
public sealed class Sm64LiveCheck
{
    private readonly HashSet<short> _levels = new();
    private readonly HashSet<uint> _actions = new();
    private readonly List<short> _levelOrder = new();

    public int Samples { get; private set; }
    public int Implausible { get; private set; }
    public int UnknownActions { get; private set; }
    public int UnknownLevels { get; private set; }
    public int BadStarCounts { get; private set; }
    public short MaxStars { get; private set; } = -1;
    public Sm64LiveSample? Last { get; private set; }
    public IReadOnlyCollection<uint> DistinctActions => _actions;
    /// <summary>Levels in the order they were first seen.</summary>
    public IReadOnlyList<short> Levels => _levelOrder;

    public void Observe(Sm64LiveSample s)
    {
        Samples++;
        Last = s;
        bool level = Sm64Names.IsKnownLevel(s.Level), action = Sm64Names.IsKnownAction(s.Action), stars = s.Stars is >= 0 and <= 120;
        if (!level) UnknownLevels++;
        if (!action) UnknownActions++;
        if (!stars) BadStarCounts++;
        if (!(level && action && stars)) { Implausible++; return; }
        if (_levels.Add(s.Level)) _levelOrder.Add(s.Level);
        _actions.Add(s.Action);
        if (s.Stars > MaxStars) MaxStars = s.Stars;
    }

    public void Reset()
    {
        _levels.Clear();
        _levelOrder.Clear();
        _actions.Clear();
        Samples = Implausible = UnknownActions = UnknownLevels = BadStarCounts = 0;
        MaxStars = -1;
        Last = null;
    }

    /// <summary>Enough evidence that the addresses are right: many readings, all plausible, Mario moved and the level changed.</summary>
    public bool LooksRight => Samples >= 100 && Implausible == 0 && _actions.Count >= 5 && _levels.Count >= 2;

    public string Verdict =>
        Samples == 0 ? "Sin lecturas todavía."
        : Implausible > 0 ? $"✖ {Implausible} de {Samples} lecturas con valores imposibles para SM64 " +
                            $"(niveles desconocidos: {UnknownLevels}, acciones desconocidas: {UnknownActions}, estrellas fuera de 0–120: {BadStarCounts}). " +
                            "Las direcciones de esta versión no cuadran con tu juego: no confíes en AutoStop con ella."
        : LooksRight ? $"✔ {Samples} lecturas, todas válidas: {_actions.Count} acciones distintas de Mario y {_levels.Count} niveles. Las direcciones cuadran con tu juego."
        : $"{Samples} lecturas válidas hasta ahora. Muévete (salta, corre) y entra en un cuadro o sal del castillo para completar la comprobación.";
}
