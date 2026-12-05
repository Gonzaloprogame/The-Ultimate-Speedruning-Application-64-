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

    // Real gamepad profiles saved with the 1.6 plugin (archive.org "project-64-1.6_202507" and
    // "project64-n64-nintendo-64-v1.6-emu-pc-emulator").
    private const string Ajustes = "48000000500000004b0000004d00000080010100900101006001010070010100020001000300010009000100000001000400010005000100c7000000cf000000d3000000d1000000";
    private const string ErikaPs3 = "2001010030010100000101001001010080010100900101006001010070010100010001000200010009000100070001000400010005000100e0010100f00101000002010010020100";

    [Fact]
    public void DecodesRealPs3ProfileToMatchingDirections()
    {
        var r = JaboJsfFile.Import(Convert.FromHexString(ErikaPs3));
        Assert.Empty(r.Warnings);
        Assert.Equal(InputBinding.Axis(1, AxisDirection.Low), r.Bindings[N64Control.DPadUp]);
        Assert.Equal(InputBinding.Axis(0, AxisDirection.Low), r.Bindings[N64Control.DPadLeft]);
        Assert.Equal(InputBinding.Hat(0, PovDirection.Up), r.Bindings[N64Control.AnalogUp]);
        Assert.Equal(InputBinding.Hat(0, PovDirection.Right), r.Bindings[N64Control.AnalogRight]);
        Assert.Equal(InputBinding.Axis(5, AxisDirection.Low), r.Bindings[N64Control.CUp]);
        Assert.Equal(InputBinding.Axis(5, AxisDirection.High), r.Bindings[N64Control.CDown]);
        Assert.Equal(InputBinding.Axis(2, AxisDirection.Low), r.Bindings[N64Control.CLeft]);
        Assert.Equal(InputBinding.Axis(2, AxisDirection.High), r.Bindings[N64Control.CRight]);
        Assert.Equal(InputBinding.Button(9), r.Bindings[N64Control.Start]);
    }

    [Theory]
    [InlineData(Ajustes)]
    [InlineData(ErikaPs3)]
    public void ExportReproducesRealGamepadFilesByteForByte(string hex)
    {
        var imported = JaboJsfFile.Import(Convert.FromHexString(hex));
        var result = JaboJsfFile.Export(new ControllerProfile { Bindings = imported.Bindings });
        Assert.Empty(result.Problems);
        Assert.Equal(hex, Convert.ToHexString(result.Data!).ToLowerInvariant());
    }

    [Fact]
    public void UnverifiedGamepadInputsAreRefusedNotGuessed()
    {
        var profile = new ControllerProfile()
            .With(N64Control.A, InputBinding.Hat(1, PovDirection.Up))
            .With(N64Control.B, InputBinding.Axis(6, AxisDirection.High))
            .With(N64Control.Z, InputBinding.Button(40));
        var result = JaboJsfFile.Export(profile);
        Assert.Null(result.Data);
        Assert.Equal(3, result.Problems.Count);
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
    public void UnknownGamepadCodesAreReportedOnImport()
    {
        var data = Convert.FromHexString(A);
        BitConverter.GetBytes(0x10145u).CopyTo(data, 8 * 4); // gamepad flag with a code outside the known table
        var r = JaboJsfFile.Import(data);
        Assert.Single(r.Warnings);
        Assert.Equal(BindingKind.Unassigned, r.Bindings[N64Control.A].Kind);
    }
}
