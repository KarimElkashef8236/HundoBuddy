using System;
using System.Collections.Generic;
using HundoBuddy.Art;
using HundoBuddy.Tennis;
using UnityEngine;

namespace HundoBuddy.Halls;

/// <summary>
/// What a hand is doing. Open, Closed (around a ball in the palm), Points and Palm (the ball lies in it) are measured from the
/// middle of the palm: y out of it, z along the fingers. Bat and Pen are in the axes of the bat that they hold. Bridge has the
/// cue in its groove: z along it to its tip, y up, and the cloth 45 mm under it. Fist is in the axes of the cue's own model, and
/// those look the other way: z along it to its butt, y up.
///
/// The others are there to be mixed with these two. Rail, Edge and High are bridges, too: on the frame, 25 mm under the cue;
/// on the cloth 56 mm under it, with the wrist over the frame; and on the ends of the fingers, 95 mm high. Thin is the fist
/// where the cue is only 15 mm thick.
/// </summary>
internal enum GlovePose : byte { Open, Closed, Points, Palm, Bat, Pen, Bridge, Fist, Rail, Edge, High, Thin }

/// <summary>
/// One hand in a diver's glove, for the games in the hall. It is only ever moved, turned and put into another pose. Shapes,
/// pictures and looks are shared by all gloves; the few objects of a pose are made when it is seen for the first time.
///
/// It never throws. When it says that it isn't there, draw something simpler.
/// </summary>
internal sealed class HallGlove
{
    internal const string Model = "gloves", CuffPart = "Cuff", RingLook = "ring";

    /// <summary>The end of the finger that points, for the right hand. What presses a button.</summary>
    internal static readonly Vector3 PointTip = new(0.025f, 0.004f, 0.102f);

    /// <summary>The ring around the cuff when nobody has picked a colour.</summary>
    internal static readonly Color UsualRing = new(0.10f, 0.62f, 0.70f);

    private static readonly HookGuard Guard = new("the gloves in the hall");
    private static readonly string[] Names = Enum.GetNames(typeof(GlovePose));
    private static readonly Dictionary<RingKey, Material> Rings = new(); // As few as there are players, lights and draw orders.

    private readonly struct RingKey : IEquatable<RingKey>
    {
        private readonly HallLight _light;
        private readonly int _order, _colour;

        public RingKey(HallLight light, int order, Color32 colour)
        {
            _light = light;
            _order = order;
            _colour = colour.r | (colour.g << 8) | (colour.b << 16);
        }

        public bool Equals(RingKey other) => ReferenceEquals(_light, other._light) && _order == other._order && _colour == other._colour;

        public override bool Equals(object other) => other is RingKey key && Equals(key);

        public override int GetHashCode() => (_order * 397) ^ _colour;
    }

    private readonly Transform _parent;
    private readonly int _order;
    private readonly bool _followsLamps;
    private readonly ModelThing[] _poses = new ModelThing[Names.Length];
    private readonly CourtShade[] _shades = Array.ConvertAll(Names, _ => new CourtShade());

    // The joint of the wrist in the axes of each pose, and how it is turned: y out of the palm, z along the fingers.
    private readonly Vector3[] _cuffs = new Vector3[Names.Length];
    private readonly Quaternion[] _cuffWays = new Quaternion[Names.Length];
    private HallLight _light;
    private Color _ring;
    private int _shown = -1;

    // The hand that is between poses.
    private static GloveSkins _skins;
    private readonly CourtShade _movingShade = new();
    private ModelThing _moving;
    private GloveMotion _motion;
    private Mesh _shape;
    private bool _isMoving;

    /// <param name="parent">In whose axes it is put somewhere. When that goes, the glove goes with it.</param>
    /// <param name="order">When it is drawn, as the bat or the cue that it holds.</param>
    /// <param name="followsLamps">
    /// It gets dark with the lamps of the hall, as pool's own things do. Or else it always has all of the light: at the
    /// tennis table a rally may go on while the games room comes or goes.
    /// </param>
    public HallGlove(Transform parent, int order, bool followsLamps = false)
    {
        _parent = parent;
        _order = order;
        _followsLamps = followsLamps;
    }

    /// <summary>Has the model made ready. Early, or the first match begins with the plain hands. Costs nothing when it is.</summary>
    public static void Want() => ModelStock.Want(Model);

    /// <summary>The colour of somebody's ring: the one he picked in Nitrox. It has to be looked up, so ask once and keep it.</summary>
    /// <param name="friend">Null: you.</param>
    public static Color RingOf(object friend)
    {
        try
        {
            return (friend == null ? NitroxBridge.OwnColor(out Color color) : FriendInfo.TryColor(friend, out color)) ? color : UsualRing;
        }
        catch (Exception e)
        {
            Plugin.LogOnce("glove-ring", $"The colour of a player isn't known. {e.Message}");
            return UsualRing;
        }
    }

    /// <summary>In every picture: this hand, in this pose, there.</summary>
    /// <param name="at">The zero of the pose, and how it is turned, in the parent's axes.</param>
    /// <param name="light">HallRoom.Light. Null when there is none.</param>
    /// <param name="lit">How much of the light falls on it. Less than 1 for a hand whose controller is lost.</param>
    /// <returns>False when there is nothing to see of it, because the model isn't ready or something is wrong with it.</returns>
    public bool Show(GlovePose pose, bool isLeft, Vector3 at, Quaternion way, HallLight light, Color ring, float lit = 1f)
    {
        if (!TryPose(pose, light, ring, lit, out ModelThing thing))
        {
            return false;
        }
        Put(thing.Root, isLeft, at, way);
        Wrist = at + way * Mirrored(_cuffs[(int)pose], isLeft);
        WristWay = way * Mirrored(_cuffWays[(int)pose], isLeft);
        return true;
    }

    /// <summary>The same for a hand of which only the wrist is known.</summary>
    /// <param name="wrist">Where its joint is.</param>
    /// <param name="way">y out of the palm, z along the fingers.</param>
    public bool ShowOnWrist(GlovePose pose, bool isLeft, Vector3 wrist, Quaternion way, HallLight light, Color ring, float lit = 1f)
    {
        if (!TryPose(pose, light, ring, lit, out ModelThing thing))
        {
            return false;
        }
        WristWay = way;
        way *= BatGrip.Back(Mirrored(_cuffWays[(int)pose], isLeft));
        Put(thing.Root, isLeft, wrist - way * Mirrored(_cuffs[(int)pose], isLeft), way);
        Wrist = wrist;
        return true;
    }

    /// <summary>What all poses are made of, for whoever mixes them. Null while the model isn't ready, or when something is wrong with it.</summary>
    public static GloveSkins Skins
    {
        get
        {
            if (_skins == null && Guard.On && ModelStock.IsReady(Model))
            {
                try
                {
                    _skins = new GloveSkins(ModelStock.FileOf(Model));
                }
                catch (Exception e)
                {
                    Guard.Failed(e);
                }
            }
            return _skins;
        }
    }

    /// <summary>
    /// In every picture: this hand, somewhere between the poses. When it begins to do something else it glides there instead
    /// of jumping. Costs a little while its fingers move, and nothing more when they don't.
    /// </summary>
    /// <param name="doing">What it is doing, any number: when it changes, the hand glides.</param>
    /// <param name="at">The zero of the poses, and how they are turned, in the parent's axes. All poses in a mix have to share it.</param>
    /// <returns>As the other one: false when there is nothing to see of it.</returns>
    public bool Show(GloveMix mix, int doing, bool isLeft, Vector3 at, Quaternion way, HallLight light, Color ring, float seconds, float lit = 1f)
    {
        if (!TryMoving(light, ring, lit))
        {
            return false;
        }
        _motion.Put(mix, doing, isLeft, at, way, seconds);
        if (_motion.IsNew)
        {
            _shape.vertices = _motion.Places;
            _shape.normals = _motion.Normals;
            _shape.tangents = _motion.Tangents;
        }
        Wrist = _motion.Wrist;
        WristWay = _motion.WristWay;
        Put(_moving.Root, isLeft, Wrist, WristWay);
        return true;
    }

    /// <summary>The same for a hand of which only the wrist is known.</summary>
    /// <param name="way">y out of the palm, z along the fingers.</param>
    public bool ShowOnWrist(GloveMix mix, int doing, bool isLeft, Vector3 wrist, Quaternion way, HallLight light, Color ring, float seconds, float lit = 1f)
    {
        if (Skins == null)
        {
            Hide();
            return false;
        }
        Skins.Cuff(mix, out Vector3 cuff, out Quaternion cuffWay);
        way *= BatGrip.Back(Mirrored(cuffWay, isLeft));
        return Show(mix, doing, isLeft, wrist - way * Mirrored(cuff, isLeft), way, light, ring, seconds, lit);
    }

    public void Hide()
    {
        if (_shown >= 0 && _poses[_shown].Root)
        {
            _poses[_shown].Root.gameObject.SetActive(false);
        }
        _shown = -1;
        if (_isMoving && _moving.Root)
        {
            _moving.Root.gameObject.SetActive(false);
        }
        _isMoving = false;
        _motion?.Forget();
    }

    /// <summary>The joint of the wrist, there where the hand was shown last, in the parent's axes. y out of the palm, z along the fingers.</summary>
    public Vector3 Wrist { get; private set; }
    public Quaternion WristWay { get; private set; }

    /// <summary>All of it gone. It comes back when it is shown again.</summary>
    public void Remove()
    {
        Hide();
        for (int i = 0; i < _poses.Length; i++)
        {
            _poses[i]?.Remove();
            _poses[i] = null;
        }
        _moving?.Remove();
        _moving = null;
        if (_shape)
        {
            UnityEngine.Object.Destroy(_shape);
        }
        _light = null;
    }

    /// <summary>What is made for the right hand, for this one.</summary>
    internal static Vector3 Mirrored(Vector3 at, bool isLeft) => isLeft ? new Vector3(-at.x, at.y, at.z) : at;

    internal static Quaternion Mirrored(Quaternion way, bool isLeft) => isLeft ? new Quaternion(way.x, -way.y, -way.z, way.w) : way;

    private static void Put(Transform hand, bool isLeft, Vector3 at, Quaternion way)
    {
        hand.localPosition = at;
        hand.localRotation = way;
        hand.localScale = Mirrored(Vector3.one, isLeft); // Unity turns the triangles round, and the game's shader the bumps.
    }

    private bool TryPose(GlovePose pose, HallLight light, Color ring, float lit, out ModelThing thing)
    {
        thing = null;
        if (light == null || !_parent || !Guard.On || !ModelStock.IsReady(Model))
        {
            Hide();
            return false;
        }
        try
        {
            if (!ReferenceEquals(light, _light) || _ring != ring)
            {
                Remove(); // The surroundings were changed in the middle of the game.
                _light = light;
                _ring = ring;
            }
            int index = (int)pose;
            lit *= _followsLamps ? light.Level : 1f;
            if (_shown == index && _poses[index].Root)
            {
                thing = _poses[index];
                _shades[index].Lay(thing.Renderers, lit);
                return true;
            }
            if (_poses[index] == null || !_poses[index].Root)
            {
                _poses[index] = Make(Names[index]);
                _shades[index].Forget();
                Transform cuff = _poses[index].Find(Names[index] + CuffPart);
                _cuffs[index] = cuff.localPosition;
                _cuffWays[index] = cuff.localRotation;
            }
            Hide();
            thing = _poses[index];
            _shades[index].Lay(thing.Renderers, lit);
            thing.Root.gameObject.SetActive(true);
            _shown = index;
            return true;
        }
        catch (Exception e)
        {
            Guard.Failed(e);
            Hide();
            return false;
        }
    }

    private bool TryMoving(HallLight light, Color ring, float lit)
    {
        if (light == null || !_parent || !Guard.On || Skins == null)
        {
            Hide();
            return false;
        }
        try
        {
            if (!ReferenceEquals(light, _light) || _ring != ring)
            {
                Remove();
                _light = light;
                _ring = ring;
            }
            if (_moving == null || !_moving.Root || !_shape)
            {
                _moving?.Remove();
                MakeMoving();
            }
            if (!_isMoving)
            {
                Hide();
                _moving.Root.gameObject.SetActive(true);
                _isMoving = true;
            }
            _movingShade.Lay(_moving.Renderers, lit * (_followsLamps ? light.Level : 1f));
            return true;
        }
        catch (Exception e)
        {
            Guard.Failed(e);
            Hide();
            return false;
        }
    }

    // Any pose will do: its skin gets a shape of its own, which hangs on the wrist.
    private void MakeMoving()
    {
        string part = Names[0];
        _moving = Make(part);
        _movingShade.Forget();
        _motion = new GloveMotion(Skins);
        _shape = new Mesh { name = "HundoBuddyGlove", hideFlags = HideFlags.HideAndDontSave };
        _shape.MarkDynamic();
        _shape.vertices = _motion.Places;
        _shape.uv = Skins.Uvs;
        _shape.triangles = Skins.Triangles;
        _shape.bounds = new Bounds(Vector3.zero, Vector3.one * 0.6f); // A hand is never longer than that, whatever it does.
        Transform skin = _moving.Find(part), cuff = _moving.Find(part + CuffPart);
        skin.GetComponent<MeshFilter>().sharedMesh = _shape;
        cuff.localPosition = Vector3.zero;
        cuff.localRotation = Quaternion.identity;
        _moving.Root.gameObject.SetActive(false);
        _isMoving = false;
    }

    private ModelThing Make(string part)
    {
        ModelThing made = ModelStock.MakeInHall(Model, _parent, _light, _order, part);
        try
        {
            if (made.Renderers.Length == 0 || !made.Find(part + CuffPart))
            {
                throw new InvalidOperationException($"There is no hand {part}.");
            }
            Material mine = RingFor(_light, _order, _ring);
            foreach (Renderer renderer in made.Renderers)
            {
                Material[] looks = renderer.sharedMaterials;
                int at = Array.FindIndex(looks, look => look.name.EndsWith(" " + RingLook));
                if (at >= 0)
                {
                    looks[at] = mine;
                    renderer.sharedMaterials = looks;
                }
            }
            return made;
        }
        catch
        {
            made.Root.gameObject.SetActive(false);
            made.Remove();
            throw;
        }
    }

    private static Material RingFor(HallLight light, int order, Color colour)
    {
        var key = new RingKey(light, order, colour);
        if (!Rings.TryGetValue(key, out Material look) || !look)
        {
            look = ModelStock.LookInHall(Model, RingLook, light, order);
            look.color = colour;
            Rings[key] = look;
        }
        return look;
    }
}
