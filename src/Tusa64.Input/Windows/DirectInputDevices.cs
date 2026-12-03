using System.Runtime.Versioning;
using Tusa64.Input.Model;
using Vortice.DirectInput;

namespace Tusa64.Input.Windows;

public sealed record InputDeviceInfo(
    Guid InstanceGuid,
    Guid ProductGuid,
    string Name,
    ushort VendorId,
    ushort ProductId,
    ControllerFamily Family,
    IReadOnlyList<int> AxisSlots,
    int ButtonCount,
    int PovCount);

public interface IInputDeviceProvider : IDisposable
{
    IReadOnlyList<InputDeviceInfo> EnumerateDevices();
    /// <summary>Poll a device; returns null if it is disconnected.</summary>
    RawInputState? Poll(Guid instanceGuid);
}

/// <summary>
/// Enumerates and polls game controllers with DirectInput 8 (Vortice.DirectInput), i.e. exactly the API and
/// device identities (instance GUIDs, DIJOYSTATE offsets) that Project64 3.0.x's input plugin uses.
/// Non-exclusive, background access: it never steals the controller from Project64.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class DirectInputDeviceProvider : IInputDeviceProvider
{
    private readonly IDirectInput8 _di;
    private readonly Dictionary<Guid, IDirectInputDevice8> _open = new();
    private readonly nint _windowHandle;

    public DirectInputDeviceProvider(nint windowHandle)
    {
        _windowHandle = windowHandle;
        _di = DInput.DirectInput8Create();
    }

    public IReadOnlyList<InputDeviceInfo> EnumerateDevices()
    {
        var list = new List<InputDeviceInfo>();
        foreach (var d in _di.GetDevices(DeviceClass.GameControl, DeviceEnumerationFlags.AttachedOnly))
        {
            var (vid, pid) = ControllerIdentification.FromDirectInputProductGuid(d.ProductGuid);
            var slots = new List<int>();
            int buttons = 0, povs = 0;
            try
            {
                var dev = GetOrOpen(d.InstanceGuid);
                foreach (var o in dev.GetObjects())
                {
                    if (o.ObjectType == ObjectGuid.Button) buttons++;
                    else if (o.ObjectType == ObjectGuid.PovController) povs++;
                    else if (IsAxis(o) && SlotFromOffset(o.Offset) is int s && !slots.Contains(s)) slots.Add(s);
                }
            }
            catch { /* device busy/unplugged: still list it */ }
            slots.Sort();
            list.Add(new InputDeviceInfo(d.InstanceGuid, d.ProductGuid, d.ProductName, vid, pid,
                ControllerIdentification.Identify(vid, pid), slots, buttons, povs));
        }
        return list;
    }

    /// <summary>DIJOYSTATE offsets: lX 0, lY 4, lZ 8, lRx 12, lRy 16, lRz 20, rglSlider 24/28.</summary>
    private static int? SlotFromOffset(int offset) => offset is >= 0 and < 32 && offset % 4 == 0 ? offset / 4 : null;

    private static bool IsAxis(DeviceObjectInstance o) =>
        o.ObjectType == ObjectGuid.XAxis || o.ObjectType == ObjectGuid.YAxis || o.ObjectType == ObjectGuid.ZAxis ||
        o.ObjectType == ObjectGuid.RxAxis || o.ObjectType == ObjectGuid.RyAxis || o.ObjectType == ObjectGuid.RzAxis ||
        o.ObjectType == ObjectGuid.Slider;

    private IDirectInputDevice8 GetOrOpen(Guid guid)
    {
        if (_open.TryGetValue(guid, out var dev)) return dev;
        dev = _di.CreateDevice(guid);
        dev.SetDataFormat<RawJoystickState>();
        dev.SetCooperativeLevel(_windowHandle, CooperativeLevel.Background | CooperativeLevel.NonExclusive);
        foreach (var o in dev.GetObjects())
        {
            if (!IsAxis(o)) continue;
            try { dev.GetObjectPropertiesById(o.ObjectId).Range = new InputRange { Minimum = 0, Maximum = 65535 }; } catch { }
        }
        dev.Acquire();
        _open[guid] = dev;
        return dev;
    }

    public RawInputState? Poll(Guid instanceGuid)
    {
        try
        {
            var dev = GetOrOpen(instanceGuid);
            if (dev.Poll().Failure) { dev.Acquire(); dev.Poll(); }
            var js = dev.GetCurrentJoystickState();
            var s = new RawInputState();
            var info = EnumerateCached(instanceGuid);
            int[] values = { js.X, js.Y, js.Z, js.RotationX, js.RotationY, js.RotationZ,
                js.Sliders.Length > 0 ? js.Sliders[0] : 0, js.Sliders.Length > 1 ? js.Sliders[1] : 0 };
            for (int i = 0; i < RawInputState.AxisSlots; i++)
                s.Axes[i] = info is null || info.Contains(i) ? values[i] : null;
            for (int i = 0; i < Math.Min(js.Buttons.Length, s.Buttons.Length); i++) s.Buttons[i] = js.Buttons[i];
            for (int i = 0; i < Math.Min(js.PointOfViewControllers.Length, 4); i++) s.Povs[i] = js.PointOfViewControllers[i];
            return s;
        }
        catch
        {
            if (_open.Remove(instanceGuid, out var dev)) { try { dev.Unacquire(); dev.Dispose(); } catch { } }
            return null;
        }
    }

    private readonly Dictionary<Guid, HashSet<int>> _slotCache = new();
    private HashSet<int>? EnumerateCached(Guid g)
    {
        if (_slotCache.TryGetValue(g, out var set)) return set;
        if (!_open.TryGetValue(g, out var dev)) return null;
        set = new HashSet<int>();
        foreach (var o in dev.GetObjects())
            if (IsAxis(o) && SlotFromOffset(o.Offset) is int sl) set.Add(sl);
        _slotCache[g] = set;
        return set;
    }

    public void Dispose()
    {
        foreach (var d in _open.Values) { try { d.Unacquire(); d.Dispose(); } catch { } }
        _open.Clear();
        _di.Dispose();
    }
}
