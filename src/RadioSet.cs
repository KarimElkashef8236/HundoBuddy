using System;
using HundoBuddy.Art;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// The ship's radio as you see it: a sturdy set in a yoke on a post beside the walkway, or on the yellow handrail for
/// whoever plays on a monitor. It turns towards you in its yoke, its keys go in under a finger and light up around their
/// edge, and its two knobs turn. The words in its window are RadioPanel's. It has nothing to bump into.
///
/// The ones by the games are the same model, only larger and on a shorter post.
/// </summary>
internal sealed class RadioSet
{
    /// <summary>The model (art/models/radio.py).</summary>
    public const string Model = "radio";

    /// <summary>One key, or a row of the list. The knobs have none.</summary>
    public sealed class Key
    {
        public Transform Body;
        public GameObject Ring;
        public Vector3 Home;
        public float In, DipsUntil; // Metres, seconds.
        public bool IsLit;
    }

    private static float _dip = 0.12f, _back = 0.09f; // Seconds that a click holds a key down, metres a second back out.

    private readonly ModelThing _thing;
    private readonly Transform _yoke, _set;
    private readonly Transform[] _knobs;
    private readonly GameObject _lamp;

    /// <summary>One in the ship. Only while the model is ready.</summary>
    public RadioSet(Transform on, Vector3 at, float size, bool isOnRail = false) : this(ModelStock.Make(Model, on).LitByPlace(), at, size, isOnRail)
    {
    }

    /// <summary>One in a hall, where the lamps of the ship don't reach. Only while the model is ready.</summary>
    public RadioSet(Transform on, Vector3 at, float size, HallLight light) : this(ModelStock.MakeInHall(Model, on, light, ScreenLook.HallOrder), at, size, false)
    {
    }

    private RadioSet(ModelThing thing, Vector3 at, float size, bool isOnRail)
    {
        _thing = thing;
        _thing.Root.name = "HundoBuddyRadioSet";
        _thing.Root.localPosition = at;
        _thing.Root.localScale = new Vector3(size, size, size);
        _yoke = _thing.Find("Yoke");
        _set = _thing.Find("Set");
        _knobs = new[] { _thing.Find("KnobVolume"), _thing.Find("KnobTune") };
        _lamp = _thing.Find("Lamp").gameObject;
        foreach (Renderer part in _thing.Renderers)
        {
            if (StartsHidden(part.name, isOnRail))
            {
                part.gameObject.SetActive(false);
            }
        }
    }

    /// <summary>
    /// What isn't seen on a set that was just put up: the lamp, the lit edges of the keys and the other kind of stand. The
    /// keys themselves are only looked up when somebody comes near, and until then every one of them would seem chosen.
    /// </summary>
    internal static bool StartsHidden(string part, bool isOnRail) =>
        part == "Lamp" || part == (isOnRail ? "StandFloor" : "StandRail") || part.StartsWith("Ring", StringComparison.Ordinal);

    /// <summary>Puts it on a post that is only so high over the floor, instead of the one that stands on a beam of the bridge.</summary>
    public void StandLower(float high, float size)
    {
        RadioPlaces.Post(high, size, out float shorter, out float up);
        Transform post = _thing.Find("StandFloor");
        post.localScale = new Vector3(1f, shorter, 1f);
        post.localPosition = new Vector3(0f, up, 0f);
    }

    /// <summary>Whether it is still there. It goes with the ship, or with the hall.</summary>
    public bool Exists => _thing.Root;

    /// <summary>What the keys, the knobs and the words are fixed to. Its z axis points away from whoever reads it.</summary>
    public Transform Body => _set;

    public Key KeyOf(string name)
    {
        Transform body = _thing.Find("Key" + name);
        return new Key { Body = body, Ring = _thing.Find("Ring" + name).gameObject, Home = body.localPosition };
    }

    public void Aim(float turn, float lean)
    {
        _yoke.localRotation = Quaternion.Euler(0f, turn, 0f);
        _set.localRotation = Quaternion.Euler(lean, 0f, 0f);
    }

    /// <param name="angle">Clockwise from where its mark points up, in degrees.</param>
    public void TurnKnob(int which, float angle) => _knobs[which].localRotation = Quaternion.Euler(0f, 0f, -angle);

    /// <summary>All of it. Behind a wall nobody has to draw it.</summary>
    public void Show(bool isShown)
    {
        if (_thing.Root.gameObject.activeSelf != isShown)
        {
            _thing.Root.gameObject.SetActive(isShown);
        }
    }

    /// <summary>Whether the lamp beside "on air" is lit.</summary>
    public void Light(bool isOn)
    {
        if (_lamp.activeSelf != isOn)
        {
            _lamp.SetActive(isOn);
        }
    }

    /// <summary>A click of the laser or the mouse, or a finger too fast to be seen: down and up by itself.</summary>
    public static void Dip(Key key, float now) => key.DipsUntil = now + _dip;

    /// <summary>Moves one key. Every frame.</summary>
    /// <param name="pushed">How far a fingertip has it in right now, in metres.</param>
    public static void Follow(Key key, float pushed, bool isLit, float now)
    {
        float to = now < key.DipsUntil ? Mathf.Max(pushed, RadioFace.KeyTravel) : pushed;
        float into = to >= key.In ? to : Mathf.MoveTowards(key.In, to, _back * Time.unscaledDeltaTime);
        if (into != key.In)
        {
            key.In = into;
            key.Body.localPosition = key.Home + new Vector3(0f, 0f, into);
        }
        if (isLit != key.IsLit)
        {
            key.IsLit = isLit;
            key.Ring.SetActive(isLit);
        }
    }

    public void Remove() => _thing.Remove();
}
