using System;
using System.Collections.Generic;
using HundoBuddy.Art;
using HundoBuddy.Tennis;
using UnityEngine;

namespace HundoBuddy.Halls;

/// <summary>
/// The computer as one sees it: a small round drone that hovers behind its bat, or its cue, and holds it by the end of the
/// handle. How it flies is worked out by DroneFlight. Here it gets its body.
///
/// It never throws. When it says that it isn't there, the bat floats alone, as it always did.
/// </summary>
internal sealed class HallDrone
{
    internal const string Model = "trainers", Part = "Drone", Tube = "DroneTube", Rod = "DroneRod", Hand = "DroneHand", Finger = "DroneFinger";
    internal static readonly string[] Pods = { "DronePodLeft", "DronePodRight" }, Glows = { "DroneGlow", "DroneGlowRight" }, Eyes = { "EyeLeft", "EyeRight" };

    /// <summary>In the order of DroneMood. The right eye's have "Right" behind them.</summary>
    internal static readonly string[] Moods = { "EyeOpen", "EyeHappy", "EyeSad" };

    private const int Fingers = 4;
    private static readonly HookGuard Guard = new("the computer's drone");
    private static readonly string[] Loose = { Tube, Rod, Tube, Rod, Hand }; // Both halves of the arm, and what holds the handle.

    // Light that comes out of it, so it doesn't go down with the lamps.
    private static Color _eyes = new(0.92f, 1f, 1f, 1f), _glow = new(0.35f, 0.80f, 1f, 0.75f);

    private readonly Transform _parent;
    private readonly int _order;
    private readonly bool _followsLamps;
    private readonly CourtShade _shade = new();
    private readonly TennisMade _made = new();
    private readonly DroneFlight _flight = new();
    private readonly Transform[] _pods = new Transform[Pods.Length], _gaze = new Transform[Eyes.Length], _loose = new Transform[Loose.Length], _fingers = new Transform[Fingers];
    private readonly Quaternion[] _straight = new Quaternion[Eyes.Length];
    private readonly Vector3[] _wide = new Vector3[Eyes.Length]; // The right eye is the left one in a mirror.
    private readonly Transform[,] _moods = new Transform[Eyes.Length, Moods.Length];
    private Transform _root, _body;
    private Renderer[] _renderers;
    private HallLight _light;
    private Vector2 _handle;
    private DroneMood _mood;

    /// <param name="order">When it is drawn, as the bat or the cue. Its eyes come one later.</param>
    /// <param name="followsLamps">As for HallGlove. Without it the drone always has all of the light.</param>
    public HallDrone(Transform parent, int order, bool followsLamps = false)
    {
        _parent = parent;
        _order = order;
        _followsLamps = followsLamps;
    }

    public static void Want() => ModelStock.Want(Model);

    /// <summary>In every picture in which it plays.</summary>
    /// <param name="task">DroneTask.Bat or DroneTask.Cue.</param>
    /// <param name="mood">What its eyes say. Calm, but for a moment after a point.</param>
    /// <param name="seconds">Since the last picture.</param>
    /// <param name="light">HallRoom.Light. Null when there is none.</param>
    /// <param name="size">Less than 1: it vanishes, or comes up somewhere else.</param>
    /// <returns>False when there is nothing to see of it.</returns>
    public bool Show(in DroneTask task, DroneMood mood, float seconds, HallLight light, float size = 1f)
    {
        if (light == null || !_parent || !Guard.On || !ModelStock.IsReady(Model))
        {
            Hide();
            return false;
        }
        try
        {
            if (!_root || !ReferenceEquals(light, _light))
            {
                Make(light);
            }
            _flight.Step(seconds, task);
            Put(task);
            // All of it around the middle of its body.
            size = Mathf.Clamp(size, 0.01f, 1f);
            _root.localScale = size * Vector3.one;
            _root.localPosition = (1f - size) * _flight.Place;
            Look(mood);
            _shade.Lay(_renderers, _followsLamps ? light.Level : 1f);
            _root.gameObject.SetActive(true);
            return true;
        }
        catch (Exception e)
        {
            Guard.Failed(e);
            Remove();
            return false;
        }
    }

    public void Hide()
    {
        if (_root)
        {
            _root.gameObject.SetActive(false);
        }
        _flight.Restart();
    }

    public void Remove()
    {
        Hide();
        _made.Drop();
        _root = null;
        _light = null;
    }

    private void Put(in DroneTask task)
    {
        _body.localPosition = _flight.Place;
        _body.localRotation = _flight.Way;
        Bone(0, _flight.ShoulderAt, _flight.ElbowAt);
        Bone(2, _flight.ElbowAt, _flight.WristAt);
        Transform hand = _loose[4];
        hand.localPosition = task.End;
        hand.localRotation = BatGrip.Facing(task.Along, task.Face);
        if (_handle != task.Handle)
        {
            _handle = task.Handle;
            for (int i = 0; i < Fingers; i++)
            {
                Quaternion turn = MachineSums.ToSide(i * 0.5f * Mathf.PI);
                _fingers[i].localRotation = turn;
                _fingers[i].localPosition = turn * new Vector3(i % 2 == 0 ? _handle.x : _handle.y, 0f, 0f);
            }
        }
        foreach (Transform pod in _pods)
        {
            pod.localRotation = MachineSums.Up(-_flight.Pods * Mathf.Deg2Rad);
        }
    }

    /// <summary>One half of the arm: the tube begins at one joint, and the rod that slides in it ends at the other.</summary>
    private void Bone(int first, Vector3 from, Vector3 to)
    {
        Quaternion way = DroneFlight.Towards(to - from, _flight.Bow);
        _loose[first].localPosition = from;
        _loose[first + 1].localPosition = to;
        _loose[first].localRotation = _loose[first + 1].localRotation = way;
    }

    private void Look(DroneMood mood)
    {
        Quaternion aside = MachineSums.ToSide(_flight.Eyes.x * Mathf.Deg2Rad), up = MachineSums.Up(_flight.Eyes.y * Mathf.Deg2Rad);
        for (int side = 0; side < Eyes.Length; side++)
        {
            _gaze[side].localRotation = aside * _straight[side] * up;
            if (mood != _mood)
            {
                for (int i = 0; i < Moods.Length; i++)
                {
                    _moods[side, i].gameObject.SetActive(i == (int)mood);
                }
            }
            _moods[side, 0].localScale = Lidded(_wide[side], _flight.Open);
        }
        _mood = mood;
    }

    /// <summary>An eye that is open this far. Closed it is a thin line.</summary>
    internal static Vector3 Lidded(Vector3 wide, float open) => new(wide.x, wide.y * Mathf.Max(0.08f, open), wide.z);

    // ---------- Making it ----------

    private void Make(HallLight light)
    {
        _made.Drop();
        _light = light;
        GameObject root = _made.Thing("Drone", _parent);
        root.SetActive(false);
        _root = root.transform;
        var all = new List<Renderer>();
        ModelThing body = Piece(Part, _root, all);
        _body = body.Root;
        for (int i = 0; i < Loose.Length; i++)
        {
            _loose[i] = Piece(Loose[i], _root, all).Root;
        }
        for (int i = 0; i < Fingers; i++)
        {
            _fingers[i] = Piece(Finger, _loose[4], all).Root;
        }
        _renderers = all.ToArray();
        _shade.Forget();
        Material eyes = _made.Plain(_order + 1, hides: false), glow = _made.Plain(_order + 1, hides: false);
        eyes.color = _eyes;
        glow.color = _glow;
        for (int side = 0; side < Eyes.Length; side++)
        {
            _pods[side] = Find(body, Pods[side]);
            Find(body, Glows[side]).GetComponent<Renderer>().sharedMaterial = glow;
            _gaze[side] = Find(body, Eyes[side]);
            _straight[side] = _gaze[side].localRotation;
            for (int i = 0; i < Moods.Length; i++)
            {
                _moods[side, i] = Find(body, Moods[i] + (side == 0 ? "" : "Right"));
                _moods[side, i].GetComponent<Renderer>().sharedMaterial = eyes;
                _moods[side, i].gameObject.SetActive(i == 0);
            }
            _wide[side] = _moods[side, 0].localScale;
        }
        _mood = DroneMood.Calm;
        _handle = Vector2.zero;
    }

    private ModelThing Piece(string part, Transform parent, List<Renderer> all)
    {
        ModelThing made = ModelStock.MakeInHall(Model, parent, _light, _order, part);
        all.AddRange(made.Renderers);
        return made;
    }

    private static Transform Find(ModelThing thing, string part) => thing.Find(part) ?? throw new InvalidOperationException($"The drone has no {part}.");
}
