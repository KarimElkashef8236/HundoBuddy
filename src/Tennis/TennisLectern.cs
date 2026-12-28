using System;
using HundoBuddy.Art;
using HundoBuddy.Halls;
using UnityEngine;

namespace HundoBuddy.Tennis;

/// <summary>
/// What the panel at a table lies on: a tray with a rim, and a post with a foot. When the panel is brought to somebody, the
/// tray comes along and the post is away. A guest's panel has the same one, wherever he puts it. Without the model the
/// panel floats in the air, as it did before there was one.
/// </summary>
internal static class TennisLectern
{
    private static readonly HookGuard Guard = new("the stand of the panel");
    private static readonly TennisMade Made = new();
    private static readonly CourtShade Shade = new(), SecondShade = new();

    private static Transform _root; // Beside the panel, and on whenever it is.
    private static ModelThing _thing;
    private static ModelThing _second; // The frame of the second strip, which is the same as that of the first.
    private static Transform _tray, _below, _lower, _fork, _tube, _foot;
    private static HallLight _light;
    private static Vector3 _place;
    private static float _lean, _turn;
    private static bool _isBrought, _isMoved, _isOnCarpet;

    /// <summary>It comes as soon as the model is there and the panel is shown.</summary>
    /// <param name="table">What the panel hangs on. That hangs on the ship.</param>
    public static void Build(Transform table)
    {
        Clear();
        GameObject thing = Made.Thing("Lectern", table);
        thing.SetActive(false);
        _root = thing.transform;
        thing.AddComponent<EachPicture>().Do = Step;
    }

    /// <summary>As the panel itself is put.</summary>
    /// <param name="isBrought">To somebody, so it stands on nothing.</param>
    public static void Put(Vector3 place, float lean, float turn, bool isBrought)
    {
        (_place, _lean, _turn, _isBrought) = (place, lean, turn, isBrought);
        _isMoved = true;
    }

    public static void Show(bool isShown)
    {
        if (_root)
        {
            Switch(_root, isShown);
        }
    }

    private static void Step()
    {
        if (!_root || !Guard.On || !ModelStock.IsReady(TennisFrame.Model))
        {
            return;
        }
        try
        {
            HallLight light = CourtLight.Now(_root.parent.parent);
            if (light == null)
            {
                Drop();
                return;
            }
            if (_thing == null || !ReferenceEquals(light, _light))
            {
                Drop();
                Make(light);
                _isMoved = true;
            }
            bool isOnCarpet = CourtLight.IsInRoom;
            if (_isMoved || isOnCarpet != _isOnCarpet)
            {
                _isMoved = false;
                _isOnCarpet = isOnCarpet;
                Stand();
            }
            Switch(_below, TennisPanel.HasStrip);
            Switch(_lower, TennisPanel.HasStrip);
            Shade.Lay(_thing.Renderers, CourtLight.Share);
            SecondShade.Lay(_second.Renderers, CourtLight.Share);
        }
        catch (Exception e)
        {
            Guard.Failed(e);
            Drop();
        }
    }

    private static void Make(HallLight light)
    {
        _light = light;
        _thing = ModelStock.MakeInHall(TennisFrame.Model, _root, light, TennisFrame.Order, "Lectern");
        _second = ModelStock.MakeInHall(TennisFrame.Model, _root, light, TennisFrame.Order, "Below");
        _tray = Part("Tray");
        _below = Part("Below");
        _lower = _second.Find("Below");
        _fork = Part("Fork");
        _tube = Part("Tube");
        _foot = Part("Foot");
        Shade.Forget();
        SecondShade.Forget();

        static Transform Part(string name) =>
            _thing.Find(name) ?? throw new InvalidOperationException($"The model {TennisFrame.Model} has no part {name}.");
    }

    private static void Stand()
    {
        Quaternion turn = StandSums.Turn(_turn);
        _tray.localPosition = _below.localPosition = _place;
        _tray.localRotation = _below.localRotation = _lower.localRotation = turn * CourtSums.Tilt(_lean);
        _lower.localPosition = _place + _lower.localRotation * new Vector3(0f, -TennisPanelLayout.StripStep / 1000f, 0f);
        // The root of a guest's table may have another height over the floor than ours.
        float floor = CourtSums.OnFloor(new Vector3(0f, HallRoom.Floor - _root.parent.localPosition.y, 0f), _isOnCarpet).y;
        CourtSums.Post post = CourtSums.Stand(_place, _lean, _turn, floor);
        bool isStanding = !_isBrought && !post.IsTooShort;
        Switch(_fork, isStanding);
        Switch(_tube, isStanding);
        Switch(_foot, isStanding);
        if (!isStanding)
        {
            return;
        }
        _fork.localPosition = post.Joint;
        _tube.localPosition = new Vector3(post.Joint.x, post.TubeFrom, post.Joint.z);
        _tube.localScale = new Vector3(1f, post.TubeLong, 1f);
        _foot.localPosition = new Vector3(post.Joint.x, floor, post.Joint.z);
        _fork.localRotation = _tube.localRotation = _foot.localRotation = turn;
    }

    private static void Switch(Transform thing, bool isOn)
    {
        if (thing.gameObject.activeSelf != isOn)
        {
            thing.gameObject.SetActive(isOn);
        }
    }

    private static void Drop()
    {
        Drop(ref _thing);
        Drop(ref _second);
        _light = null;
        _tray = _below = _lower = _fork = _tube = _foot = null;
    }

    private static void Drop(ref ModelThing thing)
    {
        if (thing != null && thing.Root)
        {
            thing.Root.gameObject.SetActive(false); // Unity only takes it away at the end of the frame.
            thing.Remove();
        }
        thing = null;
    }

    /// <summary>Also when the ship was destroyed before.</summary>
    public static void Clear()
    {
        Drop();
        Made.Drop();
        _root = null;
        _isBrought = false;
    }
}
