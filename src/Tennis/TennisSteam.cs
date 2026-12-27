using System;
using System.Linq.Expressions;
using System.Reflection;
using System.Text;
using UnityEngine;

namespace HundoBuddy.Tennis;

/// <summary>
/// What the table tennis reads from SteamVR itself: where both controllers are, their buttons, the real floor, and how a
/// fist holds a controller.
///
/// The numbers are taken straight from SteamVR's actions, not from the game's objects. Those have world places, and
/// hundreds of metres from the middle of the world the way back to a place in your room costs a tenth of a millimetre in
/// every frame, which looks like speed. HundoBuddy is built without SteamVR, so every reading is bound once to a delegate,
/// and then costs neither reflection nor garbage.
/// </summary>
internal static class TennisSteam
{
    private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
    private const int RunningOk = 200;           // ETrackingResult.Running_OK
    private const int RenderModelName = 1003;    // ETrackedDeviceProperty.Prop_RenderModelName_String

    internal delegate bool PoseAt(float secondsFromNow, out Vector3 place, out Quaternion way, out Vector3 speed, out Vector3 turning);

    /// <summary>One controller. A test in the running game may put its own readings here.</summary>
    internal sealed class Controller
    {
        public Func<Vector3> Place, Speed, Turning;
        public Func<Quaternion> Way;
        public Func<bool> IsActive, IsValid, IsConnected, Trigger;
        public Func<int> Tracking;
        public Func<Vector2> Stick;
        public PoseAt Ahead;
        public object Source;

        /// <summary>SteamVR sees it now. Without this it goes on guessing, or keeps the last place for good.</summary>
        public bool IsTracked => IsActive != null && IsActive() && IsValid() && IsConnected() && Tracking() == RunningOk;
    }

    /// <summary>SteamVR's zero over the real floor: its place, and which way it looks.</summary>
    internal readonly struct Zero
    {
        public readonly bool IsKnown;
        public readonly float X, Y, Z, Sin, Cos;

        public Zero(float x, float y, float z, float sin, float cos)
        {
            IsKnown = true;
            X = x;
            Y = y;
            Z = z;
            Sin = sin;
            Cos = cos;
        }

        /// <summary>Within a centimetre and a degree. Everything beyond that was a re-centre.</summary>
        public bool IsSame(in Zero other) => IsKnown == other.IsKnown && Math.Abs(X - other.X) < 0.01f && Math.Abs(Y - other.Y) < 0.01f
            && Math.Abs(Z - other.Z) < 0.01f && Math.Abs(Sin - other.Sin) < 0.02f && Math.Abs(Cos - other.Cos) < 0.02f;
    }

    /// <summary>0 left, 1 right.</summary>
    internal static readonly Controller[] Hands = { new(), new() };

    /// <summary>Y, B and SteamVR's own menu button, on whichever controller. Null when there is no such button.</summary>
    internal static Func<bool> Y, B, Menu;

    /// <summary>The lower button of the left and of the right controller, for a guest of the hall. Null when there is none.</summary>
    internal static Func<bool> X, A;

    private static bool _resolved, _found, _isBound;
    private static MethodInfo _pose, _button, _stick;
    private static Type _hands, _openVr, _steamVr;
    private static Func<Zero> _zero;

    /// <summary>Whether this SteamVR has what's needed. Looked up once.</summary>
    internal static bool Resolve()
    {
        if (!_resolved)
        {
            _resolved = true;
            Type input = Hooks.FindType("SteamVR", "Valve.VR.SteamVR_Input");
            _hands = Hooks.FindType("SteamVR", "Valve.VR.SteamVR_Input_Sources");
            _openVr = Hooks.FindType("SteamVR", "Valve.VR.OpenVR");
            _steamVr = Hooks.FindType("SteamVR", "Valve.VR.SteamVR");
            _pose = Getter(input, "GetPoseAction");
            _button = Getter(input, "GetBooleanAction");
            _stick = Getter(input, "GetVector2Action");
            _found = _hands != null && OfHand(_pose) != null && OfHand(_button) != null && OfHand(_stick) != null && CanBind();
            if (!_found)
            {
                Plugin.Log.LogWarning("SteamVR's controllers weren't found the way HundoBuddy expects, so you can't play table tennis.");
            }
            _zero = _found ? BindZero() : null;
        }
        return _found;
    }

    /// <summary>
    /// Finds the controllers and buttons by their names, the first time that somebody takes a bat. By then SteamVR has
    /// loaded them. Asking for a button once is also what makes SteamVR keep it up to date.
    /// </summary>
    /// <returns>False also when no button is left that could open the game's menu: then nobody may start to play.</returns>
    internal static bool Ready()
    {
        if (!_isBound && Resolve())
        {
            BindPose(Hands[0], Source(_pose, "LeftHandPose", "LeftHand"));
            BindPose(Hands[1], Source(_pose, "RightHandPose", "RightHand"));
            Hands[0].Trigger = Read<bool>(Source(_button, "LeftHand", "LeftHand"), "state");
            Hands[1].Trigger = Read<bool>(Source(_button, "RightHand", "RightHand"), "state");
            Hands[0].Stick = Read<Vector2>(Source(_stick, "Move", "LeftHand"), "axis");
            Hands[1].Stick = Read<Vector2>(Source(_stick, "Look", "RightHand"), "axis");
            Y = Read<bool>(Source(_button, "PDA", "Any"), "state");
            B = Read<bool>(Source(_button, "Exit", "Any"), "state");
            Menu = Read<bool>(Source(_button, "UIMenu", "Any"), "state");
            X = Read<bool>(Source(_button, "Reload", "Any"), "state");
            A = Read<bool>(Source(_button, "AltTool", "Any"), "state");
            _isBound = Hands[0].Place != null && Hands[1].Place != null && (Y ?? B ?? Menu) != null;
        }
        return _isBound;
    }

    private static MethodInfo Getter(Type input, string name) =>
        input?.GetMethod(name, Any, null, new[] { typeof(string), typeof(bool) }, null);

    /// <summary>The indexer that gives an action of one hand. The base class has one of its own, so the types have to fit.</summary>
    private static PropertyInfo OfHand(MethodInfo getter) => getter?.ReturnType.GetProperty("Item", new[] { _hands });

    private static object Source(MethodInfo getter, string action, string hand)
    {
        object found = getter.Invoke(null, new object[] { action, false });
        return found == null ? null : OfHand(getter).GetValue(found, new[] { Enum.Parse(_hands, hand) });
    }

    private static Func<T> Read<T>(object source, string property) => source == null
        ? null
        : (Func<T>)Delegate.CreateDelegate(typeof(Func<T>), source, source.GetType().GetProperty(property).GetGetMethod());

    /// <summary>Whether a pose has all the readings, with the types they have to have. Doesn't need SteamVR to run.</summary>
    private static bool CanBind()
    {
        Type pose = OfHand(_pose).PropertyType;
        bool Has(Type of, string property, Type type) => of.GetProperty(property)?.PropertyType == type;
        return Has(pose, "localPosition", typeof(Vector3)) && Has(pose, "localRotation", typeof(Quaternion))
            && Has(pose, "velocity", typeof(Vector3)) && Has(pose, "angularVelocity", typeof(Vector3))
            && Has(pose, "active", typeof(bool)) && Has(pose, "poseIsValid", typeof(bool)) && Has(pose, "deviceIsConnected", typeof(bool))
            && pose.GetProperty("trackingState")?.PropertyType.IsEnum == true
            && Has(OfHand(_button).PropertyType, "state", typeof(bool)) && Has(OfHand(_stick).PropertyType, "axis", typeof(Vector2));
    }

    /// <param name="source">SteamVR's SteamVR_Action_Pose_Source, or null.</param>
    internal static void BindPose(Controller hand, object source)
    {
        if (source == null)
        {
            return;
        }
        hand.Source = source;
        hand.Place = Read<Vector3>(source, "localPosition");
        hand.Way = Read<Quaternion>(source, "localRotation");
        hand.Speed = Read<Vector3>(source, "velocity");
        hand.Turning = Read<Vector3>(source, "angularVelocity");
        hand.IsActive = Read<bool>(source, "active");
        hand.IsValid = Read<bool>(source, "poseIsValid");
        hand.IsConnected = Read<bool>(source, "deviceIsConnected");
        // An enum: only a compiled conversion reads it as a number without boxing it.
        hand.Tracking = Expression.Lambda<Func<int>>(
            Expression.Convert(Expression.Property(Expression.Constant(source), "trackingState"), typeof(int))).Compile();
        MethodInfo ahead = source.GetType().GetMethod("GetPoseAtTimeOffset");
        hand.Ahead = ahead == null ? null : Delegate.CreateDelegate(typeof(PoseAt), source, ahead, false) as PoseAt;
    }

    // ---------- The real floor ----------

    /// <summary>One compiled call, because SteamVR's matrix is a type that isn't known here.</summary>
    private static Func<Zero> BindZero()
    {
        PropertyInfo system = _openVr?.GetProperty("System", BindingFlags.Public | BindingFlags.Static);
        MethodInfo read = system?.PropertyType.GetMethod("GetSeatedZeroPoseToStandingAbsoluteTrackingPose", Type.EmptyTypes);
        if (read?.ReturnType.GetField("m10") == null)
        {
            Plugin.Log.LogWarning("SteamVR doesn't say how high your floor is the way HundoBuddy expects, so at the table "
                + "tennis table your eyes are at 1.50 m.");
            return null;
        }
        ParameterExpression vr = Expression.Variable(system.PropertyType), matrix = Expression.Variable(read.ReturnType);
        Expression Number(string name) => Expression.Field(matrix, name);
        return Expression.Lambda<Func<Zero>>(Expression.Block(new[] { vr, matrix },
            Expression.Assign(vr, Expression.Property(null, system)),
            Expression.Condition(Expression.ReferenceEqual(vr, Expression.Constant(null)),
                Expression.Default(typeof(Zero)),
                Expression.Block(Expression.Assign(matrix, Expression.Call(vr, read)),
                    Expression.New(typeof(Zero).GetConstructors()[0],
                        Number("m3"), Number("m7"), Number("m11"), Number("m2"), Number("m10")))))).Compile();
    }

    internal static Zero ReadZero() => _zero == null ? default : _zero();

    // ---------- Once, when a bat is taken ----------

    /// <summary>Where a fist is on this controller, and which way its thumb points, if SteamVR knows it.</summary>
    internal static bool TryFist(bool isLeft, out Vector3 fist, out Vector3 thumb)
    {
        fist = thumb = default;
        object vr = Vr(), models = _openVr?.GetProperty("RenderModels")?.GetValue(null), source = Hands[isLeft ? 0 : 1].Source;
        MethodInfo ask = models?.GetType().GetMethod("GetComponentStateForDevicePath");
        MethodInfo handle = Hooks.FindType("SteamVR", "Valve.VR.SteamVR_Input_Source")?.GetMethod("GetHandle", new[] { _hands });
        if (vr == null || source == null || ask == null || handle == null)
        {
            return false;
        }
        string model = Text(vr, RenderModelName, source.GetType().GetProperty("trackedDeviceIndex")?.GetValue(source));
        ParameterInfo[] wanted = ask.GetParameters();
        object[] args =
        {
            model, "openxr_grip", handle.Invoke(null, new[] { Enum.Parse(_hands, isLeft ? "LeftHand" : "RightHand") }),
            Activator.CreateInstance(wanted[3].ParameterType.GetElementType()),
            Activator.CreateInstance(wanted[4].ParameterType.GetElementType()),
        };
        if (string.IsNullOrEmpty(model) || !(bool)ask.Invoke(models, args))
        {
            return false;
        }
        object place = args[4].GetType().GetField("mTrackingToComponentLocal").GetValue(args[4]);
        fist = (Vector3)place.GetType().GetMethod("GetPosition").Invoke(place, null);
        thumb = (Quaternion)place.GetType().GetMethod("GetRotation").Invoke(place, null) * new Vector3(0f, 0f, 1f);
        return true;
    }

    /// <summary>The program that brings the picture to the headset, and the headset. Each has delays and places of its own.</summary>
    internal static string Driver()
    {
        object vr = Vr();
        object Say(string property) => vr?.GetType().GetProperty(property)?.GetValue(vr);
        return Clean($"{Say("hmd_TrackingSystemName")}-{Say("hmd_ModelNumber")}");
    }

    /// <summary>Only what is safe as a name in the file.</summary>
    internal static string Clean(string name)
    {
        var clean = new StringBuilder();
        foreach (char c in name)
        {
            if (clean.Length < 60 && c < 128 && (char.IsLetterOrDigit(c) || c == '-' || c == '.' || c == '_'))
            {
                clean.Append(c);
            }
        }
        return clean.Length > 1 ? clean.ToString() : "unknown";
    }

    /// <summary>Null while SteamVR isn't running. Only asking for the instance would start it.</summary>
    private static object Vr() => _steamVr?.GetProperty("active", BindingFlags.Public | BindingFlags.Static)?.GetValue(null) is true
        ? _steamVr.GetProperty("instance", BindingFlags.Public | BindingFlags.Static)?.GetValue(null)
        : null;

    private static string Text(object vr, int property, object device)
    {
        MethodInfo ask = vr.GetType().GetMethod("GetStringProperty");
        return device == null || ask == null
            ? null
            : (string)ask.Invoke(vr, new[] { Enum.ToObject(ask.GetParameters()[0].ParameterType, property), device });
    }
}
