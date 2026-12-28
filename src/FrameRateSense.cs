using System;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;

namespace HundoBuddy;

/// <summary>What SteamVR measured for one picture. Milliseconds, and 0 for what it doesn't know.</summary>
internal readonly struct FrameTimes
{
    public readonly float Whole, Game, After, Steam, PosesReady, FrameReady;

    /// <param name="whole">Of the graphics card, from the start of the headset's turn until everything is drawn.</param>
    /// <param name="game">Only what the game had it draw until it handed the picture over,</param>
    /// <param name="after">and what it had it draw after that.</param>
    /// <param name="steam">SteamVR's own share.</param>
    /// <param name="posesReady">When the game began with this picture,</param>
    /// <param name="frameReady">and when it handed it over.</param>
    public FrameTimes(float whole, float game, float after, float steam, float posesReady, float frameReady)
    {
        Whole = whole;
        Game = game;
        After = after;
        Steam = steam;
        PosesReady = posesReady;
        FrameReady = frameReady;
    }

    /// <summary>
    /// How long the graphics card was busy. Both of SteamVR's numbers can be too large, never too small: the whole one has
    /// the time in it in which it still waited for the game, and the others that in which it waited in between.
    /// </summary>
    public float Gpu
    {
        get
        {
            float parts = Game + After + Steam;
            return Game <= 0f ? Math.Max(0f, Whole) : Whole <= 0f ? parts : Math.Min(Whole, parts);
        }
    }

    /// <summary>How long the game worked on it.</summary>
    public float Cpu => FrameReady > PosesReady && FrameReady - PosesReady < 1000f ? FrameReady - PosesReady : 0f;
}

/// <summary>
/// Asks SteamVR how long the pictures take, whether its own menu is open, and what the headset is called.
///
/// HundoBuddy is built without SteamVR, so each question is compiled once into one call. After that it costs neither
/// reflection nor garbage.
/// </summary>
internal static class FrameRateSense
{
    private const BindingFlags Static = BindingFlags.Public | BindingFlags.Static;
    private const uint Ago = 3; // Pictures. The graphics card is a little behind, and the newest ones have no times yet.
    private const int SystemName = 1000, ModelNumber = 1001, RenderModelName = 1003, Maker = 1005; // OpenVR's numbers.

    private static readonly HookGuard Guard = new("asking SteamVR how long the pictures take");
    private static bool _resolved;
    private static Func<FrameTimes> _times;
    private static Func<uint> _dropped;
    private static Func<bool> _hasInput;
    private static MethodInfo _text, _roleOf;
    private static PropertyInfo _system;

    /// <summary>Looks everything up once.</summary>
    /// <returns>False when this SteamVR can't say it, or isn't there at all.</returns>
    internal static bool Resolve()
    {
        if (!_resolved)
        {
            _resolved = true;
            Type open = Hooks.FindType("SteamVR", "Valve.VR.OpenVR");
            if (open != null)
            {
                try
                {
                    _times = Times(open);
                    _dropped = Dropped(open);
                    _hasInput = InputAsked(open);
                    _system = open.GetProperty("System", Static);
                    _text = _system?.PropertyType.GetMethod("GetStringTrackedDeviceProperty");
                    _roleOf = _system?.PropertyType.GetMethod("GetTrackedDeviceIndexForControllerRole");
                }
                catch (Exception e)
                {
                    Plugin.Verbose($"SteamVR's times can't be read. {e}");
                }
                if (_times == null || _dropped == null || _hasInput == null || _text == null || _roleOf == null)
                {
                    _times = null;
                    Plugin.Log.LogWarning("This SteamVR version doesn't say how long the pictures take the way HundoBuddy expects, so the picture stays as you have set it.");
                }
            }
        }
        return _times != null;
    }

    /// <summary>The times of a picture from a moment ago. False when there are none.</summary>
    public static bool Look(out FrameTimes times)
    {
        times = default;
        if (Guard.On && Resolve())
        {
            try
            {
                times = _times();
            }
            catch (Exception e)
            {
                Guard.Failed(e);
            }
        }
        return times.Gpu > 0f;
    }

    /// <summary>How many pictures never got to the headset, since the game was started.</summary>
    public static uint CountDropped()
    {
        try
        {
            return Guard.On && Resolve() ? _dropped() : 0;
        }
        catch (Exception e)
        {
            Guard.Failed(e);
            return 0;
        }
    }

    /// <summary>Whether the controllers belong to the game. Not while SteamVR's own menu is open.</summary>
    public static bool HasInput()
    {
        try
        {
            return !Guard.On || !Resolve() || _hasInput();
        }
        catch (Exception e)
        {
            Guard.Failed(e);
            return true;
        }
    }

    /// <summary>What the headset calls itself, and what the pictures of both controllers are called. Slow, and makes garbage.</summary>
    public static void Names(out string headset, out string controllers)
    {
        headset = controllers = "";
        if (!Guard.On || !Resolve())
        {
            return;
        }
        try
        {
            if (_system.GetValue(null) is not object vr)
            {
                return;
            }
            headset = $"{Text(vr, 0, Maker)} {Text(vr, 0, ModelNumber)} {Text(vr, 0, SystemName)}".Trim();
            Type role = _roleOf.GetParameters()[0].ParameterType;
            for (int hand = 1; hand <= 2; hand++)
            {
                var device = (uint)_roleOf.Invoke(vr, new[] { Enum.ToObject(role, hand) });
                controllers = (controllers + " " + (device == uint.MaxValue ? "" : Text(vr, device, RenderModelName))).Trim();
            }
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
    }

    private static string Text(object vr, uint device, int property)
    {
        ParameterInfo[] wanted = _text.GetParameters();
        var text = new StringBuilder(256);
        _text.Invoke(vr, new[]
        {
            device, Enum.ToObject(wanted[1].ParameterType, property), text, (uint)text.Capacity,
            Enum.ToObject(wanted[4].ParameterType.GetElementType(), 0),
        });
        return text.ToString();
    }

    // ---------- The compiled questions ----------

    /// <param name="open">SteamVR's OpenVR, or one that a test has made up.</param>
    internal static Func<FrameTimes> Times(Type open)
    {
        PropertyInfo compositor = open.GetProperty("Compositor", Static);
        MethodInfo ask = compositor?.PropertyType.GetMethod("GetFrameTiming");
        Type type = ask?.GetParameters()[0].ParameterType.GetElementType();
        string[] names =
        {
            "m_flTotalRenderGpuMs", "m_flPreSubmitGpuMs", "m_flPostSubmitGpuMs", "m_flCompositorRenderGpuMs", "m_flNewPosesReadyMs", "m_flNewFrameReadyMs",
        };
        if (type?.GetField("m_nSize") == null || Array.Exists(names, name => type.GetField(name)?.FieldType != typeof(float)))
        {
            return null;
        }
        ParameterExpression vr = Expression.Variable(compositor.PropertyType), times = Expression.Variable(type);
        return Expression.Lambda<Func<FrameTimes>>(Expression.Block(new[] { vr, times },
            Expression.Assign(vr, Expression.Property(null, compositor)),
            Expression.Assign(Expression.Field(times, "m_nSize"), Expression.Constant((uint)Marshal.SizeOf(type))),
            Expression.Condition(
                Expression.AndAlso(Expression.ReferenceNotEqual(vr, Expression.Constant(null)), Expression.Call(vr, ask, times, Expression.Constant(Ago))),
                Expression.New(typeof(FrameTimes).GetConstructors()[0], Array.ConvertAll(names, name => (Expression)Expression.Field(times, name))),
                Expression.Default(typeof(FrameTimes))))).Compile();
    }

    internal static Func<uint> Dropped(Type open)
    {
        PropertyInfo compositor = open.GetProperty("Compositor", Static);
        MethodInfo ask = compositor?.PropertyType.GetMethod("GetCumulativeStats");
        Type type = ask?.GetParameters()[0].ParameterType.GetElementType();
        if (type?.GetField("m_nNumDroppedFrames")?.FieldType != typeof(uint))
        {
            return null;
        }
        ParameterExpression vr = Expression.Variable(compositor.PropertyType), stats = Expression.Variable(type);
        return Expression.Lambda<Func<uint>>(Expression.Block(new[] { vr, stats },
            Expression.Assign(vr, Expression.Property(null, compositor)),
            Expression.IfThen(Expression.ReferenceNotEqual(vr, Expression.Constant(null)),
                Expression.Call(vr, ask, stats, Expression.Constant((uint)Marshal.SizeOf(type)))),
            Expression.Field(stats, "m_nNumDroppedFrames"))).Compile();
    }

    internal static Func<bool> InputAsked(Type open)
    {
        PropertyInfo system = open.GetProperty("System", Static);
        MethodInfo ask = system?.PropertyType.GetMethod("IsInputAvailable", Type.EmptyTypes);
        if (ask?.ReturnType != typeof(bool))
        {
            return null;
        }
        ParameterExpression vr = Expression.Variable(system.PropertyType);
        return Expression.Lambda<Func<bool>>(Expression.Block(new[] { vr },
            Expression.Assign(vr, Expression.Property(null, system)),
            Expression.AndAlso(Expression.ReferenceNotEqual(vr, Expression.Constant(null)), Expression.Call(vr, ask)))).Compile();
    }
}
