using System;
using System.Collections.Generic;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// What is on the Seaglide's map in VR besides the ground: you as an arrow that points where you look, your friends as
/// divers in the colour they have in Nitrox, figures of the Cyclops and the vehicles, and beacons, signals and "look here"
/// markers. Until the figures have been read, arrows and balls take their place.
///
/// The game's own map only has a flat dot in its middle. It doesn't say which way you face, and nothing else is on it.
///
/// Each of them stands on a thin line that goes down to the ground, so you can tell how high it is. What is too far off
/// for the map is at its rim: an arrow in its direction, with its name and how far it is. The most important come first.
/// </summary>
internal static class GlideMapMarks
{
    /// <summary>The most important first. See GlideMapRules.Order.</summary>
    internal enum Kind { Friend, Cyclops, Marker, Vehicle, Place }

    private sealed class Mark
    {
        public Kind Kind;
        public Transform Thing;
        public Color Color;
        public string FullName, Name;
        public bool Seen, IsSuit, IsFigure;
        public float Order;
        public Vector3 Faces;     // Which way a pin looks.
        public Vector3 Sea;       // Where it is, in metres from where the ground's own measure starts.
        public Vector3 At;        // Where it is on the disc.
        public GlideMapRules.Spot Spot;
        public float Metres;      // From you.
        public bool Shown, OverGround;
        public float Ground;
        public Transform Dot, Stem, Pointer;
        public GlideMapLabels.Label Label;
    }

    private const float LookEvery = 0.5f, GroundEvery = 0.1f;
    private const int LongestName = 18;
    private const float ShortestStem = 0.0005f; // Metres.

    // Can be changed while the game runs, to try things out. Metres on the disc.
    private static float _ownSize = 0.013f, _friendSize = 0.011f, _pointerSize = 0.009f; // Half as long as the arrow.
    private static float _dot = 0.01f, _markerDot = 0.013f, _smallDot = 0.007f;
    private static float _diver = 0.028f, _seamoth = 0.018f, _prawn = 0.02f, _pin = 0.022f; // Figures: how long or high.
    private static float _mostLean = 0.7f; // How far a pin may lean, as an angle.
    private static Vector3 _cyclops = new(12f, 12f, 54f); // Metres of sea: it is to scale.
    private static float _stem = 0.0012f;
    private static float _labelUp = 0.016f, _depthLabelAside = 0.008f;
    private static float _sayDepthFrom = 50f; // Metres above the sea floor.
    private static int _most = 16, _mostAtRim = 5;
    private static Color _ownColor = Color.white, _stemColor = new(0.75f, 0.9f, 1f, 0.8f);

    private static readonly Dictionary<int, Mark> Known = new();
    private static readonly List<Mark> InOrder = new();
    private static readonly List<int> Gone = new();
    private static readonly List<ushort> Friends = new();
    private static readonly Dictionary<Color, Material> Looks = new();
    private static readonly Comparison<Mark> ByOrder = (a, b) => a.Order.CompareTo(b.Order);

    private static Transform _board, _own, _ownStem;
    private static Mesh _arrow;
    private static GlideMapLabels.Label _depth;
    private static float _nextLook, _nextGround;
    private static int _nextMark;
    private static bool _failed;

    // ---------- Every frame ----------

    public static void Tick()
    {
        if (GlideMapView.Opened <= 0f || _failed)
        {
            _nextLook = 0f;
            return;
        }
        if (!_board || _board.parent != GlideMapView.Disc)
        {
            Clear(); // The disc is a new one.
            _board = new GameObject("Marks").transform;
            _board.SetParent(GlideMapView.Disc, false);
            _own = MakeArrow(_ownColor);
            _ownStem = MakeStem();
        }
        float now = Time.unscaledTime;
        if (now >= _nextLook)
        {
            _nextLook = now + LookEvery;
            LookAround();
        }
        if (now >= _nextGround && InOrder.Count > 0)
        {
            _nextGround = now + GroundEvery;
            _nextMark = (_nextMark + 1) % InOrder.Count;
            Mark mark = InOrder[_nextMark];
            mark.OverGround = mark.Spot == GlideMapRules.Spot.Inside && GlideMapGround.Under(mark.Sea, out mark.Ground, out _);
        }
        Write();
    }

    /// <summary>After the disc has been put in its place.</summary>
    public static void Late()
    {
        Camera eyes = MainCamera.camera;
        if (GlideMapView.Opened <= 0f || !_board || !eyes)
        {
            return;
        }
        _board.localScale = Vector3.one * GlideMapView.Opened;
        Vector3 middle = GlideMapView.Middle, you = GlideMapView.You;
        float scale = GlideMapView.Scale, sight = GlideMapView.Sight;

        GlideMapRules.Place(you - middle, sight, out Vector3 own);
        _own.localPosition = own * scale;
        _own.localScale = Vector3.one * _ownSize;
        Turn(_own, eyes.transform.forward);
        Stand(_ownStem, own, GlideMapView.FloorKnown, GlideMapView.Floor);

        foreach (Mark mark in InOrder)
        {
            if (!mark.Shown || !mark.Thing)
            {
                Hide(mark);
                continue;
            }
            mark.Sea = GlideMapView.ToSea(mark.Thing.position);
            mark.Metres = Vector3.Distance(mark.Sea, you);
            mark.Spot = GlideMapRules.Place(mark.Sea - middle, sight, out Vector3 at);
            mark.At = at * scale;
            bool inside = mark.Spot == GlideMapRules.Spot.Inside;
            Show(mark.Dot, inside);
            Show(mark.Pointer, !inside);
            if (inside)
            {
                mark.Dot.localPosition = mark.At;
                Shape(mark, scale, eyes.transform.position);
                Stand(mark.Stem, at, mark.OverGround, mark.Ground);
            }
            else
            {
                Show(mark.Stem, false);
                mark.Pointer.localPosition = mark.At;
                mark.Pointer.localScale = Vector3.one * _pointerSize;
                mark.Pointer.localRotation = Quaternion.LookRotation(new Vector3(at.x, 0f, at.z), Vector3.up);
            }
        }
        PlaceLabels(eyes.transform);
    }

    private static void Shape(Mark mark, float scale, Vector3 eyes)
    {
        if (mark.IsFigure)
        {
            switch (mark.Kind)
            {
                case Kind.Friend:
                    mark.Dot.localScale = Vector3.one * _diver;
                    Turn(mark.Dot, mark.Thing.forward);
                    break;
                case Kind.Cyclops:
                    mark.Dot.localScale = Vector3.one * (Figures.CyclopsLength * scale); // It is to scale.
                    Turn(mark.Dot, -mark.Thing.forward); // Its bow is at the back of its own axes.
                    break;
                case Kind.Vehicle:
                    mark.Dot.localScale = Vector3.one * (mark.IsSuit ? _prawn : _seamoth);
                    Turn(mark.Dot, mark.Thing.forward);
                    break;
                default:
                    mark.Dot.localScale = Vector3.one * _pin;
                    mark.Faces = MapRules.PinFaces(_board.InverseTransformPoint(eyes) - mark.At, mark.Faces, _mostLean);
                    mark.Dot.localRotation = Quaternion.LookRotation(mark.Faces, Vector3.up);
                    break;
            }
            return;
        }
        switch (mark.Kind)
        {
            case Kind.Friend:
                mark.Dot.localScale = Vector3.one * _friendSize;
                Turn(mark.Dot, mark.Thing.forward);
                break;
            case Kind.Cyclops:
                mark.Dot.localScale = _cyclops * scale;
                Turn(mark.Dot, mark.Thing.forward);
                break;
            default:
                float size = mark.Kind == Kind.Marker ? _markerDot : mark.Kind == Kind.Vehicle ? _dot : _smallDot;
                mark.Dot.localScale = Vector3.one * size;
                break;
        }
    }

    /// <summary>Turns something on the disc the way a thing in the world faces, as seen from above.</summary>
    private static void Turn(Transform shown, Vector3 forward)
    {
        forward = GlideMapView.ToSeaDirection(forward);
        forward.y = 0f;
        if (forward.sqrMagnitude > 0.01f) // Not while it points straight up or down.
        {
            shown.localRotation = Quaternion.LookRotation(forward, Vector3.up);
        }
    }

    /// <summary>The line from something down to the ground.</summary>
    /// <param name="at">Where it is, in metres from the middle.</param>
    /// <param name="ground">The height of the ground under it, in the ground's own measure.</param>
    private static void Stand(Transform stem, Vector3 at, bool known, float ground)
    {
        float scale = GlideMapView.Scale, lowest = -GlideMapView.Sight * 0.46f;
        float foot = Mathf.Max(ground - GlideMapView.Middle.y, lowest), length = (at.y - foot) * scale;
        bool shown = known && length > ShortestStem;
        Show(stem, shown);
        if (shown)
        {
            stem.localScale = new Vector3(_stem, length, _stem);
            stem.localPosition = new Vector3(at.x * scale, foot * scale + length * 0.5f, at.z * scale);
        }
    }

    private static void Show(Transform thing, bool shown)
    {
        if (thing && thing.gameObject.activeSelf != shown)
        {
            thing.gameObject.SetActive(shown);
        }
    }

    private static void Hide(Mark mark)
    {
        Show(mark.Dot, false);
        Show(mark.Stem, false);
        Show(mark.Pointer, false);
        GlideMapLabels.GiveBack(ref mark.Label);
    }

    // ---------- Labels ----------

    /// <summary>Hands out the labels and brings one text a frame up to date, because laying out a text takes a moment.</summary>
    private static void Write()
    {
        float below = GlideMapView.You.y - GlideMapView.Floor;
        if (!GlideMapView.FloorKnown || below < _sayDepthFrom)
        {
            GlideMapLabels.GiveBack(ref _depth);
        }
        else if ((_depth ??= GlideMapLabels.Take(_board)) != null
                 && GlideMapLabels.Write(_depth, null, GlideMapRules.Rounded(below), "m to the sea floor", Color.white))
        {
            return;
        }
        foreach (Mark mark in InOrder)
        {
            if (!mark.Shown || mark.Spot != GlideMapRules.Spot.Rim)
            {
                GlideMapLabels.GiveBack(ref mark.Label);
            }
            else if ((mark.Label ??= GlideMapLabels.Take(_board)) != null
                     && GlideMapLabels.Write(mark.Label, mark.Name, GlideMapRules.Rounded(mark.Metres), "m", mark.Color))
            {
                return;
            }
        }
    }

    private static void PlaceLabels(Transform eyes)
    {
        GlideMapLabels.BeginPlacing(eyes.position);
        if (_depth != null)
        {
            // Beside the line, half-way up.
            Vector3 aside = eyes.right * (_depthLabelAside + _depth.Width * 0.5f);
            GlideMapLabels.Place(_depth, Vector3.Lerp(_own.position, _ownStem.position, 0.5f) + aside);
        }
        foreach (Mark mark in InOrder)
        {
            if (mark.Label != null && mark.Shown)
            {
                GlideMapLabels.Place(mark.Label, _board.TransformPoint(mark.At) + Vector3.up * _labelUp);
            }
        }
    }

    // ---------- What there is ----------

    private static void LookAround()
    {
        foreach (Mark mark in Known.Values)
        {
            mark.Seen = false;
        }
        Figures.Want();
        LookForFriends();
        LookForPings();
        foreach (KeyValuePair<int, Mark> known in Known)
        {
            if (!known.Value.Seen)
            {
                Gone.Add(known.Key);
            }
        }
        foreach (int key in Gone)
        {
            Remove(Known[key]);
            Known.Remove(key);
        }
        Gone.Clear();
        Choose();
    }

    private static void LookForFriends()
    {
        if (!NitroxBridge.InSession(out _))
        {
            return;
        }
        NitroxBridge.RemotePlayerIds(Friends);
        foreach (ushort id in Friends)
        {
            object friend = NitroxBridge.FindRemote(id);
            GameObject body = NitroxBridge.BodyOf(friend);
            if (!body)
            {
                continue;
            }
            if (!FriendInfo.TryColor(friend, out Color color))
            {
                color = Color.yellow;
            }
            See(int.MinValue + id, Kind.Friend, body.transform, NitroxBridge.NameOf(friend, id), color);
        }
    }

    /// <summary>Everything the game has an icon for. Those you have switched off in the PDA stay off, except the Cyclops.</summary>
    private static void LookForPings()
    {
        Dictionary<string, PingInstance>.Enumerator pings = PingManager.GetEnumerator();
        while (pings.MoveNext())
        {
            PingInstance ping = pings.Current.Value;
            if (!ping || !ping.origin || ping.pingType == PingType.None)
            {
                continue;
            }
            Color[] colors = PingManager.colorOptions;
            Color color = colors[ping.colorIndex >= 0 && ping.colorIndex < colors.Length ? ping.colorIndex : 0];
            Kind kind = Kind.Place;
            if (!ping.displayPingInManager)
            {
                // A "look here" marker, or the icon Nitrox puts over a friend, who is on the map already.
                if (!Markers.TryColor(ping, out color))
                {
                    continue;
                }
                kind = Kind.Marker;
            }
            else if (ping.pingType == PingType.Cyclops)
            {
                kind = Kind.Cyclops;
            }
            else if (!ping.visible)
            {
                continue;
            }
            else if (ping.pingType == PingType.Seamoth || ping.pingType == PingType.Exosuit)
            {
                kind = Kind.Vehicle;
            }
            Transform thing = ping.origin;
            if (kind == Kind.Cyclops || kind == Kind.Vehicle)
            {
                SubRoot ship = ping.GetComponentInParent<SubRoot>();
                if (ship && (ship.subDestroyed || kind == Kind.Vehicle)) // A docked vehicle is where the ship is.
                {
                    continue;
                }
                thing = ship ? ship.transform : thing; // It lies on the map the way the ship lies in the sea.
            }
            string name = kind == Kind.Marker ? "Look here" : ping.GetLabel();
            if (string.IsNullOrEmpty(name))
            {
                name = Language.main.Get(PingManager.sCachedPingTypeTranslationStrings.Get(ping.pingType));
            }
            See(ping.GetInstanceID(), kind, thing, name, color, ping.pingType == PingType.Exosuit);
        }
    }

    private static void See(int key, Kind kind, Transform thing, string name, Color color, bool isSuit = false)
    {
        if (!Known.TryGetValue(key, out Mark mark))
        {
            Known[key] = mark = new Mark { Kind = kind };
        }
        else if (mark.Color != color || mark.Kind != kind || (Figures.AreReady && !mark.IsFigure && FigureOf(mark) != null))
        {
            Remove(mark); // It is made again in its new colour, or as a figure.
            mark.Kind = kind;
        }
        mark.IsSuit = isSuit;
        mark.Seen = true;
        mark.Thing = thing; // Nitrox makes a new body when someone rejoins.
        mark.Color = color;
        if (mark.FullName != name)
        {
            mark.FullName = name;
            mark.Name = GlideMapRules.Shortened(name, LongestName);
        }
        mark.Sea = GlideMapView.ToSea(thing.position);
        mark.Metres = Vector3.Distance(mark.Sea, GlideMapView.You);
        mark.Spot = GlideMapRules.Place(mark.Sea - GlideMapView.Middle, GlideMapView.Sight, out _);
        mark.Order = GlideMapRules.Order(kind, mark.Metres);
    }

    /// <summary>Who gets a place. A world with thirty beacons would otherwise bury the map.</summary>
    private static void Choose()
    {
        InOrder.Clear();
        InOrder.AddRange(Known.Values);
        InOrder.Sort(ByOrder);
        int shown = 0, atRim = 0;
        foreach (Mark mark in InOrder)
        {
            bool rim = mark.Spot == GlideMapRules.Spot.Rim;
            mark.Shown = shown < _most && (!rim || atRim < _mostAtRim);
            if (!mark.Shown)
            {
                continue;
            }
            shown++;
            atRim += rim ? 1 : 0;
            if (!mark.Dot)
            {
                Material look = Look(mark.Color);
                string figure = FigureOf(mark);
                mark.Dot = figure != null ? Figures.Make(figure, _board, look) : null;
                mark.IsFigure = mark.Dot;
                if (!mark.Dot)
                {
                    mark.Dot = mark.Kind == Kind.Friend ? MakeArrow(mark.Color) : Markers.MakeDot(_board, look);
                }
                mark.Pointer = MakeArrow(mark.Color);
                mark.Stem = MakeStem();
                Hide(mark);
            }
        }
    }

    // ---------- Making them ----------

    /// <summary>Beacons and signals stay balls.</summary>
    private static string FigureOf(Mark mark) => mark.Kind switch
    {
        Kind.Friend => Figures.Swimming,
        Kind.Cyclops => Figures.Cyclops,
        Kind.Vehicle => Figures.Of(mark.IsSuit),
        Kind.Marker => Figures.Pin,
        _ => null,
    };

    private static Material Look(Color color)
    {
        if (!Looks.TryGetValue(color, out Material look) || !look)
        {
            Looks[color] = look = color.a < 1f ? Markers.SolidMaterial(color) : Figures.Look(color); // Lines are see-through.
        }
        return look;
    }

    private static Transform MakeStem()
    {
        GameObject stem = GameObject.CreatePrimitive(PrimitiveType.Cube);
        UnityEngine.Object.DestroyImmediate(stem.GetComponent<Collider>());
        stem.transform.SetParent(_board, false);
        GlideMapGround.Plain(stem.GetComponent<MeshRenderer>(), Look(_stemColor));
        return stem.transform;
    }

    private static Transform MakeArrow(Color color)
    {
        var arrow = new GameObject("Arrow");
        arrow.transform.SetParent(_board, false);
        arrow.AddComponent<MeshFilter>().sharedMesh = _arrow ? _arrow : _arrow = ArrowMesh();
        GlideMapGround.Plain(arrow.AddComponent<MeshRenderer>(), Look(color));
        return arrow.transform;
    }

    /// <summary>
    /// An arrowhead with a ridge, pointing along z, from -1 to 1. Its sides are shaded differently, because the plain look
    /// knows no light and you couldn't tell its shape.
    /// </summary>
    private static Mesh ArrowMesh()
    {
        Vector3 tip = new(0f, 0f, 1f), left = new(-0.75f, 0f, -1f), right = new(0.75f, 0f, -1f),
            notch = new(0f, 0f, -0.5f), ridge = new(0f, 0.45f, -0.55f);
        var corners = new List<Vector3>
        {
            tip, left, ridge, tip, ridge, right, left, notch, ridge, ridge, notch, right, // Above.
            tip, notch, left, tip, right, notch, // Below.
        };
        var shades = new List<Color>();
        var order = new List<int>();
        float[] sides = { 1f, 0.72f, 0.5f, 0.5f, 0.35f, 0.35f };
        for (int i = 0; i < corners.Count; i++)
        {
            float shade = sides[i / 3];
            shades.Add(new Color(shade, shade, shade, 1f));
            order.Add(i);
        }
        var mesh = new Mesh { name = "HundoBuddyArrow", hideFlags = HideFlags.HideAndDontSave };
        mesh.SetVertices(corners);
        mesh.SetColors(shades);
        mesh.SetTriangles(order, 0);
        return mesh;
    }

    private static void Remove(Mark mark)
    {
        if (mark.Dot) UnityEngine.Object.Destroy(mark.Dot.gameObject);
        if (mark.Stem) UnityEngine.Object.Destroy(mark.Stem.gameObject);
        if (mark.Pointer) UnityEngine.Object.Destroy(mark.Pointer.gameObject);
        mark.Dot = mark.Stem = mark.Pointer = null;
        mark.IsFigure = false;
        GlideMapLabels.GiveBack(ref mark.Label);
    }

    private static void Clear()
    {
        foreach (Mark mark in Known.Values)
        {
            Remove(mark);
        }
        Known.Clear();
        InOrder.Clear();
        _depth = null;
        GlideMapLabels.Clear();
        if (_board) UnityEngine.Object.Destroy(_board.gameObject);
        _board = _own = _ownStem = null;
        _nextLook = 0f;
    }

    /// <summary>It kept failing: the map stays, without anything on it.</summary>
    public static void GiveUp()
    {
        Reset();
        _failed = true;
    }

    public static void Reset()
    {
        Clear();
        foreach (Material look in Looks.Values)
        {
            if (look) UnityEngine.Object.Destroy(look);
        }
        Looks.Clear();
        if (_arrow) UnityEngine.Object.Destroy(_arrow);
        _arrow = null;
    }
}
