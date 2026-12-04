using Tusa64.Input.Model;
using Xunit;

namespace Tusa64.Tests;

/// <summary>
/// Real files: a.jsf / b.jsf / z.jsf shipped in a Project64 1.6 distribution (archive.org item "project-64-1.6").
/// a.jsf decodes to the plugin's documented default keys with [ ] as A/B.
/// </summary>
public class JaboJsfTests
{
    private const string A = "48000000500000004b0000004d000000c8000000d0000000cb000000cd0000001a0000001b0000001c0000002c0000001e0000001f000000c7000000cf000000d3000000d1000000";
    private const string B = "06000000070000000800000009000000c8000000d0000000cb000000cd0000001a0000001b0000001c0000002c0000001e0000001f00000002000000030000000400000005000000";
    private const string Z = "08000000090000000600000007000000c8000000d0000000cb000000cd0000002d0000002e0000001c0000002c0000001e0000001f00000004000000050000000200000003000000";

    [Fact]
    public void ImportsRealFileAsDocumentedDefaultKeys()
    {
        var r = JaboJsfFile.Import(Convert.FromHexString(A));
        Assert.Empty(r.Warnings);
        Assert.Equal("Num8", DirectInputKeys.Name(r.Bindings[N64Control.DPadUp].Index));
        Assert.Equal("Up", DirectInputKeys.Name(r.Bindings[N64Control.AnalogUp].Index));
        Assert.Equal("Right", DirectInputKeys.Name(r.Bindings[N64Control.AnalogRight].Index));
        Assert.Equal("Enter", DirectInputKeys.Name(r.Bindings[N64Control.Start].Index));
        Assert.Equal("Z", DirectInputKeys.Name(r.Bindings[N64Control.Z].Index));
        Assert.Equal("A", DirectInputKeys.Name(r.Bindings[N64Control.L].Index));
        Assert.Equal("S", DirectInputKeys.Name(r.Bindings[N64Control.R].Index));
        Assert.Equal("Home", DirectInputKeys.Name(r.Bindings[N64Control.CUp].Index));
        Assert.Equal("PageDown", DirectInputKeys.Name(r.Bindings[N64Control.CRight].Index));
    }

    [Theory]
    [InlineData(A)]
    [InlineData(B)]
    [InlineData(Z)]
    public void ExportReproducesRealFilesByteForByte(string hex)
    {
        var imported = JaboJsfFile.Import(Convert.FromHexString(hex));
        var profile = new ControllerProfile { Family = ControllerFamily.Keyboard, Bindings = imported.Bindings };
        var result = JaboJsfFile.Export(profile);
        Assert.Empty(result.Problems);
        Assert.Equal(hex, Convert.ToHexString(result.Data!).ToLowerInvariant());
    }

    [Fact]
    public void GamepadBindingsAreRefusedNotGuessed()
    {
        var profile = new ControllerProfile().With(N64Control.A, InputBinding.Button(0)).With(N64Control.AnalogUp, InputBinding.Axis(1, AxisDirection.Low));
        var result = JaboJsfFile.Export(profile);
        Assert.Null(result.Data);
        Assert.Equal(2, result.Problems.Count);
    }

    [Fact]
    public void UnassignedControlsBecomeZeroWithAWarning()
    {
        var profile = new ControllerProfile().With(N64Control.A, InputBinding.KeyCode(0x2D));
        var result = JaboJsfFile.Export(profile);
        Assert.NotNull(result.Data);
        Assert.Equal(72, result.Data!.Length);
        Assert.Equal(0x2D, BitConverter.ToInt32(result.Data, 8 * 4));
        Assert.Equal(17, result.Warnings.Count);
    }

    [Fact]
    public void Rejects162RebuildFilesAndWrongSizes()
    {
        var v162 = new byte[81];
        "CP_1.7.1"u8.CopyTo(v162);
        Assert.Throws<InvalidDataException>(() => JaboJsfFile.Import(v162));
        Assert.Throws<InvalidDataException>(() => JaboJsfFile.Import(new byte[71]));
    }

    [Fact]
    public void UnknownGamepadValuesAreReportedOnImport()
    {
        var data = Convert.FromHexString(A);
        BitConverter.GetBytes(0x10002u).CopyTo(data, 8 * 4); // value with bit 16 set in the A slot
        var r = JaboJsfFile.Import(data);
        Assert.Single(r.Warnings);
        Assert.Equal(BindingKind.Unassigned, r.Bindings[N64Control.A].Kind);
    }
}
