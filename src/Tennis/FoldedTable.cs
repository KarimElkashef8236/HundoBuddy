using System;
using HundoBuddy.Art;
using TMPro;
using UnityEngine;
using Object = UnityEngine.Object;

namespace HundoBuddy.Tennis;

/// <summary>
/// The wall in the ship where both games begin: the folded table on its wheels, and over it a rack with two bats, two cues,
/// a sign and the key for the surroundings. In a ship without a free wall all but the table hang around the doorway instead.
///
/// The model is art/models/gameswall.py. Should it fail to load, plain shapes do the same (FoldedTable.Plain.cs). It has no
/// colliders, so nobody bumps into it and nothing can be built against it by mistake.
/// </summary>
internal sealed partial class FoldedTable
{
    /// <summary>The model. Nothing stands there before it is ready.</summary>
    internal const string Model = "gameswall";

    // Metres, from the middle of its back edge on the floor: x along the wall, y up, z into the room.
    internal const float Width = 1.53f, Height = 1.50f, Depth = 0.40f;

    /// <summary>The rack over the table: its lower and its upper edge. It goes back to the wall, which is so far behind.</summary>
    internal const float RackLow = 1.55f, RackTop = 2.06f, RackBack = 0.13f;

    /// <summary>From the middle of a bat's blade to the middle of its handle, which is where a hand reaches for it.</summary>
    internal static readonly Vector3 Handle = new(0f, -0.11f, 0f);

    /// <summary>How wide the words are on the two signs, in millimetres. Beside them is the key.</summary>
    internal const float RackWords = 456f, DoorWords = 480f;

    /// <summary>The part of a cue that a hand can take, from its tip.</summary>
    internal const float CueFrom = 0.08f, CueTo = 1.45f;

    private const float SignUnit = 0.001f;

    private readonly GameObject _root;
    private readonly Transform[] _bats = new Transform[2]; // Each in the middle of its handle.
    private readonly Transform[] _cues = new Transform[2]; // Each at its tip, with z to the thick end. Null without the model.
    private Transform _table, _pool;
    private Transform[] _halves = { }; // The one in front first.
    private Quaternion[] _hung = { };
    private TextMeshProUGUI _words;
    private RoomKey _key;
    private readonly RollAway _roll;
    private bool _isOut;

    /// <param name="place">In the ship.</param>
    /// <param name="isSignOnly">No room for the table itself.</param>
    /// <param name="isOut">Somebody plays at the table already.</param>
    /// <param name="letters">Whose font the sign gets. Null: no words on it.</param>
    /// <param name="keyPressed">What the key for the surroundings does.</param>
    public FoldedTable(SubRoot ship, Vector3 place, Quaternion turn, bool isSignOnly, bool isOut, TextMeshProUGUI letters, Action keyPressed)
    {
        _isOut = isOut;
        _roll = new RollAway(isOut);
        _root = new GameObject("HundoBuddy folded table");
        _root.transform.SetParent(ship.transform, false);
        _root.transform.localPosition = place;
        _root.transform.localRotation = turn;
        if (ModelStock.Make(Model, _root.transform) is { } wall)
        {
            Hang(wall.LitByPlace(), isSignOnly, letters);
            string which = isSignOnly ? "Door" : "";
            _key = new RoomKey(ship, wall.Find(which + "KeyRoom"), wall.Find(which + "RoomCap"), wall.Find(which + "RoomRing"), keyPressed);
        }
        else
        {
            BuildPlain(isSignOnly, letters);
            Transform plane = new GameObject("KeyRoom").transform;
            plane.SetParent(_root.transform, false);
            plane.localPosition = new Vector3(0f, (isSignOnly ? PlainSignOverDoor : PlainSign) + 0.17f, 0.06f); // Over the words.
            plane.localRotation = Quaternion.Euler(0f, 180f, 0f);
            _key = new RoomKey(ship, plane, null, null, keyPressed);
        }
        if (_table)
        {
            _table.gameObject.SetActive(!isOut);
        }
    }

    /// <summary>Whether it can be built by now, one way or the other.</summary>
    public static bool IsReady => ModelStock.IsReady(Model) || ModelStock.HasFailed(Model);

    /// <summary>It goes with the ship.</summary>
    public bool Exists => _root;

    /// <summary>The handle of a bat, or a cue from its tip on. Null when this wall has none.</summary>
    public Transform Hanging(bool isCue, int which) => (isCue ? _cues : _bats)[which];

    /// <summary>The nearest bat that hangs there, or -1, and how far this place in the world is from it, in metres.</summary>
    public int NearestBat(Vector3 place, out float distance)
    {
        int nearest = -1;
        distance = float.MaxValue;
        for (int i = 0; i < 2; i++)
        {
            if (_bats[i] && _bats[i].gameObject.activeSelf)
            {
                Closer(i, (_bats[i].position - place).magnitude, ref nearest, ref distance);
            }
        }
        return nearest;
    }

    /// <summary>The same for the cues, which you can take anywhere along their length.</summary>
    public int NearestCue(Vector3 place, out float distance)
    {
        int nearest = -1;
        distance = float.MaxValue;
        for (int i = 0; i < 2; i++)
        {
            if (_cues[i] && _cues[i].gameObject.activeSelf)
            {
                Closer(i, DistanceToRod(place, _cues[i].position, _cues[i].forward, CueFrom, CueTo), ref nearest, ref distance);
            }
        }
        return nearest;
    }

    /// <summary>This hand is about to press the key for the surroundings, or has just done it.</summary>
    public bool IsAtKey(HandPlace hand, float now) => _key.IsMeantBy(hand, now);

    private static void Closer(int which, float away, ref int nearest, ref float distance)
    {
        if (away < distance)
        {
            nearest = which;
            distance = away;
        }
    }

    /// <summary>How far a place is from a rod that begins at tip and goes along way. Only what lies between from and to counts.</summary>
    internal static float DistanceToRod(Vector3 place, Vector3 tip, Vector3 way, float from, float to)
    {
        float at = Mathf.Clamp(Vector3.Dot(place - tip, way), from, to);
        return (tip + way * at - place).magnitude;
    }

    /// <summary>What hangs there now. Every frame.</summary>
    /// <param name="hasTennis">Somebody may only want to play pool. Then there are no bats.</param>
    /// <param name="hasPool">Without it there are no cues, no triangle, and no word of it on the sign.</param>
    public void Show(WallHooks bats, WallHooks cues, bool hasTennis, bool hasPool)
    {
        for (int i = 0; i < 2; i++)
        {
            Show(_bats[i], hasTennis && bats.Hangs(i));
            Show(_cues[i], hasPool && cues.Hangs(i));
        }
        Show(_pool, hasPool);
    }

    private static void Show(Transform thing, bool isThere)
    {
        if (thing && thing.gameObject.activeSelf != isThere) // A ship can sink while somebody plays.
        {
            thing.gameObject.SetActive(isThere);
        }
    }

    /// <summary>Whether it can be told where to roll.</summary>
    public bool IsAtRest => _roll.IsAtRest;

    /// <summary>The folded table makes room for the one in the middle of the ship, or comes back.</summary>
    /// <param name="way">Where it rolls to, in its own axes. Counts only while it is at rest.</param>
    public void Unfold(bool isOut, Vector3 way)
    {
        _isOut = isOut;
        _roll.Choose(way);
    }

    /// <summary>Every frame.</summary>
    /// <param name="eyes">Yours, in the world.</param>
    public void Tick(float now, float seconds, Vector3 eyes)
    {
        if (!_root)
        {
            return;
        }
        _key.Tick(now);
        if (!_table || !_roll.Step(_isOut, seconds, RollAway.IsInWay(_root.transform.InverseTransformPoint(eyes), _roll.Way)))
        {
            return;
        }
        _table.localPosition = _roll.Place;
        for (int i = 0; i < _halves.Length; i++)
        {
            _halves[i].localRotation = _hung[i] * Quaternion.Euler(-_roll.Lean(isBehind: i == 1), 0f, 0f);
        }
        _table.gameObject.SetActive(_roll.Gone < 1f);
    }

    /// <summary>The words on the sign. The names in it are the players' own.</summary>
    public void Say(string words)
    {
        if (_words && _words.text != words)
        {
            _words.text = words;
        }
    }

    public void Remove()
    {
        _key.Remove();
        if (_root)
        {
            Object.Destroy(_root);
        }
        foreach (Material look in _plainLooks)
        {
            Object.Destroy(look);
        }
    }

    // ---------- Building ----------

    /// <summary>Hangs up what this wall needs of the model, and puts the rest away.</summary>
    private void Hang(ModelThing wall, bool isSignOnly, TextMeshProUGUI letters)
    {
        Transform table = wall.Find("Table");
        table.gameObject.SetActive(!isSignOnly);
        wall.Find("Rack").gameObject.SetActive(!isSignOnly);
        wall.Find("Door").gameObject.SetActive(isSignOnly);
        if (!isSignOnly)
        {
            _table = table;
            _halves = new[] { wall.Find("HalfA"), wall.Find("HalfB") };
            _hung = new[] { _halves[0].localRotation, _halves[1].localRotation };
        }
        _pool = wall.Find(isSignOnly ? "DoorPool" : "RackPool");
        for (int i = 0; i < 2; i++)
        {
            Transform bat = wall.Find("Bat" + (i + 1)), cue = wall.Find("Cue" + (i + 1));
            if (isSignOnly)
            {
                HangAt(bat, wall.Find("DoorBat" + (i + 1)));
                HangAt(cue, wall.Find("DoorCue" + (i + 1)));
            }
            _cues[i] = cue;
            // A joint in the middle of the handle, which is the place that counts for a hand.
            Transform handle = new GameObject("Handle").transform;
            handle.SetParent(bat.parent, false);
            handle.localRotation = bat.localRotation;
            handle.localPosition = bat.localPosition + bat.localRotation * Handle;
            bat.SetParent(handle, false);
            bat.localPosition = -Handle;
            bat.localRotation = Quaternion.identity;
            _bats[i] = handle;
        }
        if (letters)
        {
            Transform glass = wall.Find(isSignOnly ? "DoorDisplay" : "Display");
            _words = Line("Words", AddCanvas(glass, new Vector3(0f, 0f, 0.002f)), letters, 0f, 0f);
            _words.rectTransform.sizeDelta = isSignOnly ? new Vector2(DoorWords, 88f) : new Vector2(RackWords, 126f);
            _words.enableWordWrapping = true; // Some of what it says is long.
            _words.enableAutoSizing = true;
            _words.fontSizeMin = 20f;
            _words.fontSizeMax = 58f;
            _words.overflowMode = TextOverflowModes.Ellipsis;
        }
    }

    private static void HangAt(Transform thing, Transform hook)
    {
        thing.localPosition = hook.localPosition;
        thing.localRotation = hook.localRotation;
    }

    private static Transform AddCanvas(Transform on, Vector3 place)
    {
        var made = new GameObject("Sign", typeof(RectTransform), typeof(Canvas));
        made.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace; // Without a raycaster the laser goes through it.
        Transform sign = made.transform;
        sign.SetParent(on, false);
        sign.localPosition = place;
        sign.localRotation = Quaternion.Euler(0f, 180f, 0f); // A canvas is read from behind.
        sign.localScale = Vector3.one * SignUnit;
        ((RectTransform)sign).sizeDelta = new Vector2(1000f, 260f);
        return sign;
    }

    private static TextMeshProUGUI Line(string name, Transform sign, TextMeshProUGUI letters, float y, float size)
    {
        TextMeshProUGUI line = OutsideScreen.AddText(name, sign, letters);
        line.rectTransform.anchoredPosition = new Vector2(0f, y);
        line.rectTransform.sizeDelta = new Vector2(1500f, size * 1.4f);
        line.fontSize = size;
        line.alignment = TextAlignmentOptions.Center;
        line.richText = false; // There are names on it.
        line.color = new Color(0.72f, 0.92f, 0.96f);
        line.text = "";
        return line;
    }
}
