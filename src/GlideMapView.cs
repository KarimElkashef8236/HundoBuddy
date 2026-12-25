using System;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// The Seaglide's map in VR: a clear model of the sea floor that stands over the front of the Seaglide like on a table.
///
/// The game's own map was made for a monitor, where the Seaglide always hangs in the same place in front of you. In VR it
/// hangs on one hand. The map then sits beside that hand, swings with every turn of the wrist, and is placed before the
/// hand is, so it trembles. It is as big as a saucer, already half gone 10 centimetres from its middle, and grainy.
///
/// So this is a map of our own, from the same ground and in the same look:
/// - It is placed after your hands and head have moved, follows the hand softly, and doesn't turn with the wrist. North is
///   always the same way. It leans a little towards your eyes. Where it is, is remembered relative to your room, so it
///   doesn't lag behind when you swim or turn with the stick. Your own view is never touched.
/// - It is clear up to the rim, has no grain and doesn't pulse.
/// - High above the sea floor its middle slides down, so there is always ground to see. You stay on top, on a line that
///   says how deep it is.
///
/// If something it needs isn't there, or it keeps failing, the game's own map is used instead.
/// </summary>
internal static class GlideMapView
{
    private const float NoCeiling = 100000f;
    private const string ShaderName = "FX/WBOIT-HoloMap", SolidShader = "Hidden/Internal-Colored";

    // Everything about how it looks. None of this has been seen in a headset yet, so all of it can be changed while the
    // game runs: it is read again every frame.
    private static float[] _radius = { 0.16f, 0.25f, 0.34f }; // Metres, for the three sizes.
    private static float[] _sight = { 150f, 150f, 200f };     // Metres of sea from the middle to the rim.
    // Where its middle is, seen from your right hand, along the way the Seaglide points. Metres, for the middle size.
    private static float _forward = 0.28f, _up = 0.16f, _left = 0.2f;
    private static Vector3 _handle = new(0.215f, 0f, 0.018f); // Where your right hand is on the Seaglide.
    private static float _forwardPerSize = 1f, _upPerSize = 0.3f; // A bigger one stands further off by so much of the difference.
    private static float _fromEyes = 0.38f;     // Metres. It never comes closer.
    private static float _tilt = 16f;           // Degrees towards your eyes. More than 18 cuts the hills off at the far side.
    private static float _lower = 0.1f;         // Parts of the radius. The glow's middle is so much lower: more to see below.
    private static float _calm = 3f, _quick = 14f, _quickFrom = 0.12f; // How it follows the hand. See GlideMapRules.Follow.
    private static float _turning = 4f;         // How fast it follows a turn of the Seaglide, and your head with its tilt.
    private static float _solidness = 0.8f;     // 0 to 1. The game has 0.5.
    private static float _strength = 1.3f;      // How bright. The game has 4.
    private static float _rim = 0.15f;          // The part of the radius over which it fades out.
    private static float _lines = 0.35f, _linesPer4m = 0.25f, _lineWidth = 1.1f; // Lines of equal depth: one every 16 metres.
    private static float _grain = 0f, _pulse = 0f;
    private static float _fade = 4f;            // Per second.
    private static float _comfortable = 20f;    // Metres above the sea floor from which the middle starts to slide down.
    private static float _sliding = 1.5f;       // How fast it does.
    private static float _roofGap = 10f;        // In a cave, ground more than this over you doesn't hide the rest.
    private static float _longestWait = 2f;     // Seconds until it is shown even if the ground isn't complete.

    private static readonly int WireframeIntensity = Shader.PropertyToID("_WireframeIntensity");
    private static readonly int WireframeDensity = Shader.PropertyToID("_WireframeDensity");
    private static readonly int WireframeWidth = Shader.PropertyToID("_WireframeWidth");
    private static readonly int ScanIntensity = Shader.PropertyToID("_ScanIntensity");
    private static readonly int NoiseIntensity = Shader.PropertyToID("_NoiseIntensity");

    private static GameObject _root;
    private static Transform _land;
    private static Transform _sheet; // The ground hangs on it. It carries the scale.
    private static Material _look, _onlySolid;
    private static Color _color;
    private static Vector3 _floorAt; // Where you were when the ground under you was last found.
    private static bool _placed;
    private static Vector3 _at, _heading, _lean; // Relative to your room.
    private static float _opened, _openedAt, _slide, _slideGoal, _nextLook, _radiusNow, _sightNow, _ceiling = NoCeiling;
    private static bool _wasWanted, _missing, _failed;

    /// <summary>Something it needs isn't there, or it kept failing.</summary>
    public static bool Broken => _missing || _failed;

    /// <summary>What hangs on this lies on the disc: x east, z north, y up, in metres as you see them, from the middle.</summary>
    public static Transform Disc => _root ? _root.transform : null;

    /// <summary>The middle of the map, in metres from where the ground's own measure starts.</summary>
    public static Vector3 Middle { get; private set; }

    /// <summary>Where you are, in the same measure.</summary>
    public static Vector3 You { get; private set; }

    /// <summary>The height of the ground under you, in the same measure. Only when FloorKnown.</summary>
    public static float Floor { get; private set; }
    public static bool FloorKnown { get; private set; }

    /// <summary>A place in the world, in metres from where the ground's own measure starts. Only while the map is on.</summary>
    public static Vector3 ToSea(Vector3 world) => _land.InverseTransformPoint(world);
    public static Vector3 ToSeaDirection(Vector3 world) => _land.InverseTransformDirection(world);

    /// <summary>Metres of sea from the middle to the rim, and metres on the disc for each of them.</summary>
    public static float Sight => _sightNow;
    public static float Scale => _radiusNow / Mathf.Max(_sightNow, 1f);

    /// <summary>How far it has faded in. 0 when there is nothing to see.</summary>
    public static float Opened => _root && _root.activeSelf ? _opened : 0f;

    // ---------- Every frame ----------

    /// <param name="map">The part of the Seaglide in your hand that has the game's map. Null when there is none.</param>
    /// <param name="wanted">Whether the map is on and can be shown here.</param>
    /// <param name="size">0, 1 or 2.</param>
    public static void Tick(VehicleInterface_MapController map, bool wanted, int size)
    {
        Transform land = _land = Land();
        wanted &= map && land && !Broken && Player.main;
        if (wanted && !_root && !Make(map))
        {
            return;
        }
        float seconds = Time.unscaledDeltaTime;
        if (wanted)
        {
            Prepare(land, size, seconds);
        }
        GlideMapGround.Tick(wanted, You, You + Vector3.down * (_slideGoal + _lower * _sightNow), _sightNow);
        if (!_root)
        {
            return;
        }
        bool ready = GlideMapGround.Complete || Time.unscaledTime - _openedAt > _longestWait || _opened > 0f;
        // Put away, it goes with the Seaglide at once. Otherwise it fades.
        _opened = map && land ? Mathf.MoveTowards(_opened, wanted && ready ? 1f : 0f, seconds * _fade) : 0f;
        bool shown = _opened > 0f;
        if (_root.activeSelf != shown)
        {
            _root.SetActive(shown);
            _placed = false;
        }
        if (shown)
        {
            Dress();
        }
    }

    /// <summary>What the ground's own measure starts from, or null while there is no world.</summary>
    private static Transform Land() =>
        LargeWorldStreamer.main && LargeWorldStreamer.main.land ? LargeWorldStreamer.main.land.transform : null;

    private static void Prepare(Transform land, int size, float seconds)
    {
        float now = Time.unscaledTime;
        float radius = _radius[size], sight = _sight[size];
        if (!_wasWanted)
        {
            _openedAt = now;
            _slideGoal = 0f;
            FloorKnown = false; // You may be somewhere else by now.
        }
        bool first = _opened <= 0f;
        _wasWanted = true;
        _radiusNow = first ? radius : Mathf.MoveTowards(_radiusNow, radius, seconds * 0.5f);
        _sightNow = first ? sight : Mathf.MoveTowards(_sightNow, sight, seconds * 250f);
        You = land.InverseTransformPoint(Player.main.transform.position);
        if (now >= _nextLook || !FloorKnown)
        {
            _nextLook = now + 0.2f;
            // Over a hole in the known ground, the last depth is as good a guess as any. But not for long: beyond the edge
            // of the world there is no floor at all.
            if (GlideMapGround.Under(You, out float ground, out bool roof))
            {
                Floor = ground;
                FloorKnown = true;
                _floorAt = You;
                _slideGoal = GlideMapRules.Slide(You.y - ground, _comfortable);
                _ceiling = roof ? _roofGap : NoCeiling;
            }
            else if (GlideMapGround.Complete && GlideMapRules.IsPastGuessing(You - _floorAt))
            {
                FloorKnown = false;
            }
        }
        _slide = first ? _slideGoal : Mathf.Lerp(_slide, _slideGoal, 1f - Mathf.Exp(-_sliding * seconds));
        Middle = You + Vector3.down * _slide;
    }

    /// <summary>Called when the map isn't on, so that the next time starts afresh.</summary>
    public static void Closed() => _wasWanted = false;

    /// <summary>After your head and hands have moved: puts the disc in its place.</summary>
    public static void Late(Seaglide held)
    {
        Camera eyes = MainCamera.camera;
        if (Opened <= 0f || !held || !eyes || !eyes.transform.parent || !_land)
        {
            return;
        }
        Transform room = eyes.transform.parent, glide = held.transform;
        float seconds = Time.unscaledDeltaTime;

        Vector3 ahead = glide.forward;
        ahead.y = 0f;
        // Pointing straight up or down it has no direction. Then the last one stays.
        Vector3 heading = ahead.magnitude > 0.35f || !_placed ? room.InverseTransformDirection(ahead).normalized : _heading;
        if (heading == Vector3.zero)
        {
            heading = Vector3.forward;
        }
        _heading = _placed ? Vector3.Lerp(_heading, heading, 1f - Mathf.Exp(-_turning * seconds)) : heading;
        if (_heading.sqrMagnitude < 0.01f)
        {
            _heading = heading; // Half-way through a turn to the exact opposite.
        }
        ahead = room.TransformDirection(_heading);
        ahead.y = 0f;
        ahead.Normalize();

        float bigger = _radiusNow - _radius[1];
        // From the hand, which stays where it is when the wrist turns, and not from the middle of the Seaglide, which swings.
        Vector3 goal = glide.TransformPoint(_handle) + ahead * (_forward + bigger * _forwardPerSize)
                       + Vector3.up * (_up + bigger * _upPerSize) - Vector3.Cross(Vector3.up, ahead) * _left;
        Vector3 fromEyes = goal - eyes.transform.position;
        if (fromEyes.magnitude < _fromEyes)
        {
            goal = eyes.transform.position + (fromEyes.sqrMagnitude > 0.0001f ? fromEyes.normalized : ahead) * _fromEyes;
        }
        goal = room.InverseTransformPoint(goal);
        float follow = GlideMapRules.Follow(Vector3.Distance(_at, goal), _calm, _quick, _quickFrom, seconds);
        _at = _placed ? Vector3.Lerp(_at, goal, follow) : goal;
        Vector3 at = room.TransformPoint(_at);

        Vector3 lean = Vector3.RotateTowards(Vector3.up, (eyes.transform.position - at).normalized, _tilt * Mathf.Deg2Rad, 0f);
        lean = room.InverseTransformDirection(lean);
        _lean = _placed ? Vector3.Lerp(_lean, lean, 1f - Mathf.Exp(-_turning * seconds)) : lean;
        _placed = true;

        Quaternion rotation = Quaternion.FromToRotation(Vector3.up, room.TransformDirection(_lean)) * _land.rotation;
        _root.transform.SetPositionAndRotation(at, rotation);
        _sheet.localScale = Vector3.one * (Scale * GlideMapRules.MetresPerUnit);
        _sheet.localPosition = Middle * -Scale;
        _look.SetVector(ShaderPropertyID._MapCenterWorldPos, at + Vector3.down * (_lower * _radiusNow));
        Vector3 up = Quaternion.Inverse(rotation) * Vector3.up;
        float lower = _lower * _sightNow;
        GlideMapGround.Renew(Middle - up * lower, up, _sightNow, _ceiling + _slide + lower);
    }

    // ---------- The look ----------

    private static bool Make(VehicleInterface_MapController map)
    {
        MiniWorld world = map.interfacePrefab ? map.interfacePrefab.GetComponentInChildren<MiniWorld>(true) : null;
        Material look = world ? world.hologramMaterial : null;
        if (!look || !look.shader || look.shader.name != ShaderName)
        {
            _missing = true;
            Plugin.LogOnce("glide-map-look", "The Seaglide's glowing map wasn't found the way HundoBuddy expects, "
                + "so you get the game's own map instead of the clear one.");
            return false;
        }
        if (!_look)
        {
            // Our own copies. The game would clear them away with the next world.
            _look = new Material(look) { hideFlags = HideFlags.HideAndDontSave };
            _color = look.GetColor(ShaderPropertyID._Color);
            _onlySolid = MakeOnlySolid(_look.renderQueue - 1);
        }
        _root = new GameObject("HundoBuddyGlideMap");
        _root.SetActive(false);
        _sheet = new GameObject("Ground").transform;
        _sheet.SetParent(_root.transform, false);
        GlideMapGround.Begin(_sheet, _look, _onlySolid);
        _opened = 0f;
        return true;
    }

    /// <summary>
    /// A look that shows nothing but hides what is drawn behind it later, or null. It is Unity's plain one, which the game
    /// also has loaded and which HundoBuddy's dots use, told to leave the picture as it is.
    /// </summary>
    private static Material MakeOnlySolid(int queue)
    {
        Shader plain = ShaderManager.preloadedShaders ? ShaderManager.preloadedShaders.DebugDisplaySolid : null;
        if (!plain || plain.name != SolidShader)
        {
            Plugin.LogOnce("glide-map-solid",
                "Unity's plain look wasn't found, so you can see through the hills on the Seaglide's map.");
            return null;
        }
        var made = new Material(plain) { hideFlags = HideFlags.HideAndDontSave, renderQueue = queue };
        made.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.Zero);
        made.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.One);
        made.SetInt("_ZWrite", 1);
        made.SetInt("_ZTest", (int)UnityEngine.Rendering.CompareFunction.LessEqual);
        made.SetInt("_Cull", (int)UnityEngine.Rendering.CullMode.Off);
        made.SetFloat("_ZBias", 1f); // A hair further away, or it would fight with the glowing one in the same place.
        return made;
    }

    private static void Dress()
    {
        Color color = _color;
        color.a = _solidness * _opened;
        _look.SetColor(ShaderPropertyID._Color, color);
        _look.SetColor(ShaderPropertyID._ColorStrength, new Color(_strength, _strength, _strength, 1f));
        _look.SetFloat(ShaderPropertyID._FadeRadius, _radiusNow);
        _look.SetFloat(ShaderPropertyID._FadeSharpness, 1f / Mathf.Max(0.001f, _radiusNow * _rim));
        _look.SetFloat(WireframeIntensity, _lines);
        _look.SetFloat(WireframeDensity, _linesPer4m);
        _look.SetFloat(WireframeWidth, _lineWidth);
        _look.SetFloat(ScanIntensity, _pulse);
        _look.SetFloat(NoiseIntensity, _grain);
    }

    /// <summary>It kept failing: the game's own map takes over.</summary>
    public static void GiveUp()
    {
        Reset();
        _failed = true; // For good: whatever called it doesn't try again either.
    }

    public static void Reset()
    {
        GlideMapGround.Reset();
        if (_root) UnityEngine.Object.Destroy(_root);
        if (_look) UnityEngine.Object.Destroy(_look);
        if (_onlySolid) UnityEngine.Object.Destroy(_onlySolid);
        _root = null;
        _look = _onlySolid = null;
        _opened = _slide = _slideGoal = 0f;
        _ceiling = NoCeiling;
        FloorKnown = false;
        _placed = _wasWanted = _missing = false;
    }
}
