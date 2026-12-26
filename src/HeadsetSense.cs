using System;
using System.Reflection;

namespace HundoBuddy;

/// <summary>
/// Asks SteamVR about the headset and the controllers: whether they are in use, and how full their batteries are.
/// By reflection, because HundoBuddy is built without SteamVR. Slow, so only now and then.
/// </summary>
internal static class HeadsetSense
{
    private const int Charge = 1012, IsCharging = 1011, HasBattery = 1026; // OpenVR's numbers for these.
    private const uint Headset = 0, Nothing = uint.MaxValue;

    private static readonly HookGuard Guard = new("asking SteamVR about the headset");
    private static bool _resolved;
    private static PropertyInfo _system;
    private static MethodInfo _level, _connected, _indexOf, _float, _bool;
    private static Type _role, _property;

    internal static bool Resolve()
    {
        if (!_resolved)
        {
            _resolved = true;
            Type system = Hooks.FindType("SteamVR", "Valve.VR.CVRSystem");
            _role = Hooks.FindType("SteamVR", "Valve.VR.ETrackedControllerRole");
            _property = Hooks.FindType("SteamVR", "Valve.VR.ETrackedDeviceProperty");
            _level = system?.GetMethod("GetTrackedDeviceActivityLevel");
            _connected = system?.GetMethod("IsTrackedDeviceConnected");
            _indexOf = system?.GetMethod("GetTrackedDeviceIndexForControllerRole");
            _float = system?.GetMethod("GetFloatTrackedDeviceProperty");
            _bool = system?.GetMethod("GetBoolTrackedDeviceProperty");
            if (_role != null && _property != null && _level != null && _connected != null && _indexOf != null && _float != null && _bool != null)
            {
                _system = Hooks.FindType("SteamVR", "Valve.VR.OpenVR")?.GetProperty("System", BindingFlags.Public | BindingFlags.Static);
            }
            if (_system == null)
            {
                Plugin.Log.LogWarning("This SteamVR version doesn't say whether the headset is in use the way HundoBuddy expects, so nobody hears when you take it off.");
            }
        }
        return _system != null;
    }

    private static object Vr => Guard.On && Resolve() ? _system.GetValue(null) : null;

    /// <summary>How busy the headset is, in the numbers of HeadsetWatch.</summary>
    /// <returns>False when SteamVR isn't there to be asked. Then nothing is known about the headset at all.</returns>
    public static bool Look(out int level, out bool connected)
    {
        level = HeadsetWatch.Unknown;
        connected = true;
        try
        {
            if (Vr is object vr)
            {
                level = Convert.ToInt32(_level.Invoke(vr, new object[] { Headset }));
                connected = (bool)_connected.Invoke(vr, new object[] { Headset });
                return true;
            }
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
        return false;
    }

    /// <summary>How full a battery is, from 0 to 1. Negative when nobody knows.</summary>
    /// <param name="which">0 for the headset, 1 and 2 for the left and the right controller.</param>
    public static float Battery(int which, out bool charging)
    {
        charging = false;
        try
        {
            if (!(Vr is object vr))
            {
                return -1f;
            }
            uint device = which == 0 ? Headset : (uint)_indexOf.Invoke(vr, new[] { Enum.ToObject(_role, which) });
            if (device == Nothing || !(bool)_connected.Invoke(vr, new object[] { device }) || !(bool)Ask(_bool, vr, device, HasBattery, out _))
            {
                return -1f;
            }
            charging = (bool)Ask(_bool, vr, device, IsCharging, out _);
            var charge = (float)Ask(_float, vr, device, Charge, out bool known);
            return known ? charge : -1f;
        }
        catch (Exception e)
        {
            Guard.Failed(e);
            return -1f;
        }
    }

    private static object Ask(MethodInfo how, object vr, uint device, int what, out bool known)
    {
        object[] args = { device, Enum.ToObject(_property, what), null };
        args[2] = Enum.ToObject(how.GetParameters()[2].ParameterType.GetElementType(), 0);
        object answer = how.Invoke(vr, args);
        known = Convert.ToInt32(args[2]) == 0;
        return answer;
    }
}
