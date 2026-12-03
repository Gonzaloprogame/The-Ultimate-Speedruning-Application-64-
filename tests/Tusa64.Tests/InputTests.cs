using Tusa64.Core.Config;
using Tusa64.Input.Model;
using Tusa64.Input.Sdl;
using Tusa64.Project64;

namespace Tusa64.Tests;

public class SdlMappingTests
{
    private static SdlMappingDatabase Db() =>
        SdlMappingDatabase.Load(Path.Combine(TestEnv.DataDir, "controllers", "gamecontrollerdb.txt"));

    [Fact]
    public void ParsesGuidVidPid()
    {
        var m = SdlMapping.Parse("030000004c050000c405000000000000,PS4 Controller,a:b1,lefttrigger:a3,dpup:h0.1,platform:Windows,")!;
        Assert.Equal(0x054C, m.VendorId);
        Assert.Equal(0x05C4, m.ProductId);
        Assert.Equal('h', m.Elements["dpup"].Type);
        Assert.Equal("Windows", m.Platform);
    }

    [Theory]
    [InlineData((ushort)0x054C, (ushort)0x05C4, "PS4 Controller")]
    [InlineData((ushort)0x054C, (ushort)0x0CE6, "PS5 Controller")]
    [InlineData((ushort)0x045E, (ushort)0x028E, "Xbox 360 Controller")]
    [InlineData((ushort)0x057E, (ushort)0x2009, "Nintendo Switch Pro Controller")]
    public void BundledDatabaseHasTargetControllers(ushort vid, ushort pid, string name) =>
        Assert.Equal(name, Db().FindWindows(vid, pid)?.Name);

    [Fact]
    public void Ds4StandardPresetResolvesToDirectInputLayout()
    {
        var m = Db().FindWindows(0x054C, 0x05C4)!;
        var r = ProfileFactory.FromSdlMapping(m, N64LayoutPreset.Standard, ControllerFamily.DualShock4, Guid.NewGuid());
        Assert.Empty(r.Warnings);
        var p = r.Profile;
        Assert.Equal(InputBinding.Button(1), p.Get(N64Control.A));                    // Cross
        Assert.Equal(InputBinding.Button(0), p.Get(N64Control.B));                    // Square
        Assert.Equal(InputBinding.Button(9), p.Get(N64Control.Start));                // Options
        Assert.Equal(InputBinding.Axis(3, AxisDirection.High), p.Get(N64Control.Z));  // L2 (Rx)
        Assert.Equal(InputBinding.Axis(0, AxisDirection.Low), p.Get(N64Control.AnalogLeft));
        Assert.Equal(InputBinding.Axis(1, AxisDirection.Low), p.Get(N64Control.AnalogUp));
        Assert.Equal(InputBinding.Axis(5, AxisDirection.Low), p.Get(N64Control.CUp));  // right stick Y = Rz
        Assert.Equal(InputBinding.Hat(0, PovDirection.Up), p.Get(N64Control.DPadUp));
    }

    [Fact]
    public void Xbox360TriggersUseHalfAxes()
    {
        var m = Db().FindWindows(0x045E, 0x028E)!;
        var p = ProfileFactory.FromSdlMapping(m, N64LayoutPreset.Triggers, ControllerFamily.Xbox360, Guid.NewGuid()).Profile;
        Assert.Equal(InputBinding.Axis(2, AxisDirection.High), p.Get(N64Control.Z)); // lefttrigger:+a2
        Assert.Equal(InputBinding.Axis(2, AxisDirection.Low), p.Get(N64Control.R));  // righttrigger:-a2
    }

    [Fact]
    public void AxisIndexIsMappedThroughPresentSlots()
    {
        var m = SdlMapping.Parse("03000000aaaa0000bbbb000000000000,Test,leftx:a0,lefty:a1,rightx:a2,righty:a3,a:b0,platform:Windows,")!;
        // Device has X, Y, Rx, Ry (no Z): SDL a2 = Rx (slot 3), a3 = Ry (slot 4).
        var b = ProfileFactory.Resolve(m, "-righty", new[] { 0, 1, 3, 4 }, out var w);
        Assert.Null(w);
        Assert.Equal(InputBinding.Axis(4, AxisDirection.Low), b);
    }

    [Fact]
    public void FamilyFromDirectInputProductGuid()
    {
        var g = new Guid("05C4054C-0000-0000-0000-504944564944");
        var (vid, pid) = ControllerIdentification.FromDirectInputProductGuid(g);
        Assert.Equal((0x054C, 0x05C4), ((int)vid, (int)pid));
        Assert.Equal(ControllerFamily.DualShock4, ControllerIdentification.Identify(vid, pid));
        Assert.Equal(ControllerFamily.DualSense, ControllerIdentification.Identify(0x054C, 0x0CE6));
        Assert.Equal(ControllerFamily.SwitchPro, ControllerIdentification.Identify(0x057E, 0x2009));
        Assert.Equal(ControllerFamily.Generic, ControllerIdentification.Identify(0x1234, 0x5678));
    }
}

public class Pj64InputTests
{
    [Fact]
    public void KeyboardDefaultsMatchProject64_301_Strings()
    {
        // Values copied from Project64 3.0.1 InputSettings.cpp defaults.
        var kb = ProfileFactory.KeyboardDefault();
        Assert.Equal("{6F1D2B61-D5A0-11CF-BFC7-444553540000} 2D 0 5", Pj64InputConfig.Format(kb.Get(N64Control.A), null));
        Assert.Equal("{6F1D2B61-D5A0-11CF-BFC7-444553540000} C8 0 5", Pj64InputConfig.Format(kb.Get(N64Control.AnalogUp), null));
        Assert.Equal("{6F1D2B61-D5A0-11CF-BFC7-444553540000} 17 0 5", Pj64InputConfig.Format(kb.Get(N64Control.DPadUp), null));
        Assert.Equal("{6F1D2B61-D5A0-11CF-BFC7-444553540000} 1C 0 5", Pj64InputConfig.Format(kb.Get(N64Control.Start), null));
    }

    [Fact]
    public void JoystickFormatting()
    {
        var dev = new Guid("12345678-9abc-def0-1234-56789abcdef0");
        Assert.Equal("{12345678-9ABC-DEF0-1234-56789ABCDEF0} 0A 0 1", Pj64InputConfig.Format(InputBinding.Button(10), dev));
        Assert.Equal("{12345678-9ABC-DEF0-1234-56789ABCDEF0} 01 1 2", Pj64InputConfig.Format(InputBinding.Axis(1, AxisDirection.High), dev));
        Assert.Equal("{12345678-9ABC-DEF0-1234-56789ABCDEF0} 08 3 3", Pj64InputConfig.Format(InputBinding.Hat(0, PovDirection.Left), dev));
        Assert.Equal("{00000000-0000-0000-0000-000000000000} 00 0 0", Pj64InputConfig.Format(InputBinding.None, dev));
    }

    [Fact]
    public void ApplyThenReadRoundTrips()
    {
        var dev = Guid.NewGuid();
        var db = SdlMappingDatabase.Load(Path.Combine(TestEnv.DataDir, "controllers", "gamecontrollerdb.txt"));
        var profile = ProfileFactory.FromSdlMapping(db.FindWindows(0x054C, 0x0CE6)!, N64LayoutPreset.Standard, ControllerFamily.DualSense, dev).Profile
            with { Deadzone = 12, RealN64Range = false };
        var ini = IniDocument.Parse("[Settings]\r\nAuto Start=1\r\n");
        var changes = Pj64InputConfig.Apply(ini, profile, port: 1);
        Assert.Contains(changes, c => c.Section == @"Input\Controller 1" && c.Key == "ButtonA");
        var back = Pj64InputConfig.Read(IniDocument.Parse(ini.ToString()), 1);
        foreach (var c in N64ControlInfo.All) Assert.Equal(profile.Get(c), back.Get(c));
        Assert.Equal(dev, back.DeviceInstanceGuid);
        Assert.Equal(12, back.Deadzone);
        Assert.False(back.RealN64Range);
        Assert.Empty(Pj64InputConfig.Apply(ini, profile, 1)); // idempotent
    }

    [Fact]
    public void ParsesProject64Format()
    {
        var (b, g) = Pj64InputConfig.Parse("{6F1D2B61-D5A0-11CF-BFC7-444553540000} CB 0 5");
        Assert.Equal(InputBinding.KeyCode(0xCB), b);
        Assert.Equal(Pj64InputConfig.SysKeyboardGuid, g);
        Assert.Throws<FormatException>(() => Pj64InputConfig.Parse("garbage"));
    }
}

public class InputMathTests
{
    private static readonly ControllerProfile Stick = new()
    {
        Deadzone = 25,
        Bindings = new()
        {
            [N64Control.AnalogLeft] = InputBinding.Axis(0, AxisDirection.Low),
            [N64Control.AnalogRight] = InputBinding.Axis(0, AxisDirection.High),
            [N64Control.AnalogUp] = InputBinding.Axis(1, AxisDirection.Low),
            [N64Control.AnalogDown] = InputBinding.Axis(1, AxisDirection.High),
            [N64Control.A] = InputBinding.Button(1),
        },
    };

    [Fact]
    public void CenteredStickIsZeroAndDeadzoneApplies()
    {
        var s = RawInputState.Centered();
        Assert.Equal((0, 0), Pj64InputMath.Stick(Stick, s));
        s.Axes[0] = 32767 + 5000; // inside 25% dead zone
        Assert.Equal((0, 0), Pj64InputMath.Stick(Stick, s));
    }

    [Fact]
    public void FullDeflectionReachesN64Range()
    {
        var s = RawInputState.Centered();
        s.Axes[0] = 65534; // full right
        var (x, y) = Pj64InputMath.Stick(Stick, s);
        Assert.InRange(x, 120, 127);
        Assert.Equal(0, y);
        s.Axes[0] = 32767; s.Axes[1] = 0; // full up
        (x, y) = Pj64InputMath.Stick(Stick, s);
        Assert.Equal(0, x);
        Assert.InRange(y, 120, 127);
    }

    [Fact]
    public void ButtonsAndPovs()
    {
        var s = RawInputState.Centered();
        s.Buttons[1] = true;
        Assert.True(Pj64InputMath.IsPressed(InputBinding.Button(1), s));
        s.Povs[0] = 27000;
        Assert.True(Pj64InputMath.IsPressed(InputBinding.Hat(0, PovDirection.Left), s));
        Assert.False(Pj64InputMath.IsPressed(InputBinding.Hat(0, PovDirection.Up), s));
        s.Povs[0] = 0xFFFF;
        Assert.False(Pj64InputMath.IsPressed(InputBinding.Hat(0, PovDirection.Up), s));
    }

    [Fact]
    public void ScannerDetectsFirstChangedInput()
    {
        var baseline = RawInputState.Centered();
        baseline.Axes[3] = 0; // trigger at rest (low)
        var scanner = new BindingScanner(baseline);
        var cur = baseline.Clone();
        Assert.Null(scanner.Scan(cur));
        cur.Axes[3] = 65535; // trigger pressed
        Assert.Equal(InputBinding.Axis(3, AxisDirection.High), scanner.Scan(cur));
        var s2 = new BindingScanner(baseline);
        var c2 = baseline.Clone(); c2.Buttons[7] = true;
        Assert.Equal(InputBinding.Button(7), s2.Scan(c2));
    }
}
