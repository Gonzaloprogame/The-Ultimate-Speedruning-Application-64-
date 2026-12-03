namespace Tusa64.Input.Model;

/// <summary>
/// Snapshot of a DirectInput joystick (DIJOYSTATE layout). Axes are in DirectInput's default range 0..65535
/// (center 32767); absent axes are null. POV values are hundredths of degrees, -1 (or 0xFFFF low word) when centered.
/// </summary>
public sealed class RawInputState
{
    public const int AxisSlots = 8;
    public int?[] Axes { get; } = new int?[AxisSlots];
    public bool[] Buttons { get; } = new bool[128];
    public int[] Povs { get; } = { -1, -1, -1, -1 };
    public HashSet<int> PressedKeys { get; } = new();

    public RawInputState Clone()
    {
        var c = new RawInputState();
        Array.Copy(Axes, c.Axes, AxisSlots);
        Array.Copy(Buttons, c.Buttons, Buttons.Length);
        Array.Copy(Povs, c.Povs, Povs.Length);
        foreach (var k in PressedKeys) c.PressedKeys.Add(k);
        return c;
    }

    public static RawInputState Centered(int axisCount = 6)
    {
        var s = new RawInputState();
        for (int i = 0; i < axisCount; i++) s.Axes[i] = 32767;
        return s;
    }
}

/// <summary>
/// Evaluates bindings exactly like Project64 3.0.1's input plugin (Source/Project64-input/DirectInput.cpp):
/// digital thresholds AXIS_TOP_VALUE / AXIS_BOTTOM_VALUE, POV ±56.75° windows, radial dead zone and
/// "RealN64Range" diagonal scaling, then division by N64DIVIDER (258) to obtain the N64 stick value.
/// </summary>
public static class Pj64InputMath
{
    public const int MaxAxisValue = 32767;
    public const int MinAxisValue = -32767;
    public const int AxisTopValue = MaxAxisValue / 2;                  // 16383
    public const int AxisBottomValue = MaxAxisValue + AxisTopValue;    // 49150
    public const int RangeRelative = 0x8000;
    public const int N64Divider = 258;
    private const int PovAngleThreshold = 5675;

    public static bool PovPressed(PovDirection dir, int angle)
    {
        if ((angle & 0xFFFF) == 0xFFFF || angle < 0) return false;
        return dir switch
        {
            PovDirection.Up => angle >= 36000 - PovAngleThreshold || angle <= PovAngleThreshold,
            PovDirection.Right => angle >= 9000 - PovAngleThreshold && angle <= 9000 + PovAngleThreshold,
            PovDirection.Down => angle >= 18000 - PovAngleThreshold && angle <= 18000 + PovAngleThreshold,
            PovDirection.Left => angle >= 27000 - PovAngleThreshold && angle <= 27000 + PovAngleThreshold,
            _ => false
        };
    }

    public static bool IsPressed(InputBinding b, RawInputState s) => b.Kind switch
    {
        BindingKind.JoyButton => b.Index < s.Buttons.Length && s.Buttons[b.Index],
        BindingKind.JoyPov => b.Index < s.Povs.Length && PovPressed(b.Pov, s.Povs[b.Index]),
        BindingKind.JoyAxis or BindingKind.JoySlider => s.Axes[b.Index] is int v &&
            (b.Direction == AxisDirection.High ? v > AxisBottomValue : v < AxisTopValue),
        BindingKind.Key => s.PressedKeys.Contains(b.Index),
        _ => false
    };

    /// <summary>Returns the N64 stick (X, Y) for the given profile and device state; Y positive = up.</summary>
    public static (int X, int Y) Stick(ControllerProfile p, RawInputState s)
    {
        long x = 0, y = 0;
        (N64Control c, bool negative)[] order =
        {
            (N64Control.AnalogRight, false), (N64Control.AnalogLeft, true),
            (N64Control.AnalogDown, true), (N64Control.AnalogUp, false),
        };
        for (int i = 0; i < order.Length; i++)
        {
            var b = p.Get(order[i].c);
            bool neg = order[i].negative;
            bool pressed;
            long value = 0;
            switch (b.Kind)
            {
                case BindingKind.JoyAxis:
                case BindingKind.JoySlider:
                    if (s.Axes[b.Index] is not int raw) continue;
                    value = (raw - MaxAxisValue) * -1L;
                    if (b.Direction == AxisDirection.High) { neg = !neg; pressed = value < 0; }
                    else pressed = value > 0;
                    break;
                default:
                    pressed = IsPressed(b, s);
                    if (pressed) value = MaxAxisValue;
                    break;
            }
            if (!pressed) continue;
            value = neg ? -value : value;
            if (i < 2) x += value; else y += value;
        }

        long deadZone = (long)p.Deadzone * RangeRelative / 100;
        double deadZoneRelation = (double)RangeRelative / (RangeRelative - deadZone);
        long absX = Math.Abs(x), absY = Math.Abs(y);
        if (absX * absX + absY * absY > deadZone * deadZone)
        {
            double mag = Math.Sqrt((double)absX * absX + (double)absY * absY);
            double rel = (mag - deadZone) / mag * deadZoneRelation;
            x = (long)(x * rel);
            y = (long)(y * rel);
        }
        else { x = y = 0; }

        if (p.RealN64Range && (x != 0 || y != 0) && (absX != 0 || absY != 0))
        {
            long rangeX = absX > absY ? MaxAxisValue : MaxAxisValue * absX / Math.Max(absY, 1);
            long rangeY = absX > absY ? MaxAxisValue * absY / Math.Max(absX, 1) : MaxAxisValue;
            double diag = Math.Sqrt((double)(rangeX * rangeX + rangeY * rangeY));
            double rel = MaxAxisValue / diag;
            x = (long)(x * rel);
            y = (long)(y * rel);
        }
        x = Math.Clamp(x, MinAxisValue, MaxAxisValue);
        y = Math.Clamp(y, MinAxisValue, MaxAxisValue);
        return ((int)(x / N64Divider), (int)(y / N64Divider));
    }
}

/// <summary>"Press a button to assign" — detects the first input that changed from a baseline (same rules as Project64's scanner).</summary>
public sealed class BindingScanner
{
    private RawInputState _baseline;
    public BindingScanner(RawInputState baseline) => _baseline = baseline.Clone();

    public InputBinding? Scan(RawInputState current)
    {
        for (int slot = 0; slot < RawInputState.AxisSlots; slot++)
        {
            if (current.Axes[slot] is not int v || _baseline.Axes[slot] is not int b) continue;
            bool wasLow = b < Pj64InputMath.AxisTopValue, wasHigh = b > Pj64InputMath.AxisBottomValue;
            if (v < Pj64InputMath.AxisTopValue && !wasLow) return InputBinding.Axis(slot, AxisDirection.Low);
            if (v > Pj64InputMath.AxisBottomValue && !wasHigh) return InputBinding.Axis(slot, AxisDirection.High);
        }
        for (int pov = 0; pov < current.Povs.Length; pov++)
            foreach (var dir in new[] { PovDirection.Up, PovDirection.Down, PovDirection.Left, PovDirection.Right })
                if (Pj64InputMath.PovPressed(dir, current.Povs[pov]) && !Pj64InputMath.PovPressed(dir, _baseline.Povs[pov]))
                    return InputBinding.Hat(pov, dir);
        for (int i = 0; i < current.Buttons.Length; i++)
            if (current.Buttons[i] && !_baseline.Buttons[i]) return InputBinding.Button(i);
        foreach (var k in current.PressedKeys)
            if (!_baseline.PressedKeys.Contains(k)) return InputBinding.KeyCode(k);
        _baseline = current.Clone(); // follow released inputs so a later press is detected
        return null;
    }
}
