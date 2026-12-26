using UnityEngine;
using mset;

namespace HundoBuddy;

/// <summary>How the inside of the ship is lit in one mood. Everything is a share of the ship's own normal light.</summary>
internal readonly struct MoodLook
{
    /// <summary>What you see while pointing at the switch: what holding it brings.</summary>
    public readonly string Hint;

    /// <summary>The colour of the light in the rooms.</summary>
    public readonly Color Tint;

    /// <summary>The light in the rooms, its reflections, the lamps themselves, and the reflections in the windows.</summary>
    public readonly float Light, Shine, Lamps, Glass;

    private MoodLook(string hint, Color tint, float light, float shine, float lamps, float glass)
    {
        Hint = hint;
        Tint = tint;
        Light = light;
        Shine = shine;
        Lamps = lamps;
        Glass = glass;
    }

    /// <summary>In the order in which holding the switch goes through them. Both games must have the same list.</summary>
    public static readonly MoodLook[] All =
    {
        new("Hold: normal light", Color.white, 1f, 1f, 1f, 1f),
        new("Hold: evening light", new Color(1f, 0.78f, 0.52f), 0.42f, 0.45f, 0.7f, 0.8f),
        new("Hold: deep blue light", new Color(0.3f, 0.55f, 1f), 0.38f, 0.25f, 0.5f, 0.7f),
        new("Hold: red night light", new Color(1f, 0.16f, 0.1f), 0.38f, 0.13f, 0.3f, 0.6f),
    };

    /// <summary>The place of the evening light in the list.</summary>
    public const int Evening = 1;

    /// <summary>Not on the switch and never sent: the light after you have said good night. See GoodNight.</summary>
    public const int Dimmed = 100;

    private static readonly MoodLook Night = new("", new Color(1f, 0.66f, 0.38f), 0.16f, 0.15f, 0.25f, 0.5f);

    public static MoodLook Of(int mood) => mood == Dimmed ? Night : All[mood];

    /// <summary>A mood from a newer HundoBuddy is shown as normal light.</summary>
    public static int Known(int mood) => mood >= 0 && mood < All.Length ? mood : 0;

    public static int Next(int mood) => (Known(mood) + 1) % All.Length;
}

/// <summary>
/// Lights one Cyclops in the mood that was chosen.
///
/// The game has three sets of numbers for the light in the ship: normal, alarm, and no power. Only the set for normal is
/// changed, so an alarm, a leak, silent running or a loss of power looks exactly as always, and the game itself fades
/// between them. The colour isn't part of those sets. It is in the nine colours that the light in the rooms is made of,
/// which the game works out once from numbers of its own. Those are tinted while the light is normal, and worked out
/// again from the same numbers when it isn't, which brings back exactly what was there.
/// </summary>
internal sealed class MoodPainter
{
    private const int Normal = (int)LightingController.LightingState.Operational;
    private const float ChangeTime = 1.5f, AlarmTime = 0.5f;

    private readonly LightingController _control;
    private readonly LightingController.MultiStatesSky _rooms, _glass;
    private readonly float _light, _shine, _windows, _lamps;
    private int _mood;
    private Color _tint = Color.white, _from = Color.white, _to = Color.white;
    private float _share = 1f, _time = ChangeTime;
    private Vector4 _painted;

    /// <summary>Null when this ship's lighting isn't built the way HundoBuddy knows it.</summary>
    public static MoodPainter For(SubRoot ship)
    {
        LightingController control = ship.lightControl;
        if (!control || control.skies == null || control.emissiveController?.intensities == null || control.emissiveController.intensities.Length <= Normal)
        {
            return null;
        }
        LightingController.MultiStatesSky rooms = Find(control, ship.interiorSky), glass = Find(control, ship.glassSky);
        return rooms == null || glass == null || rooms.sky.SH?.cBuffer == null ? null : new MoodPainter(control, rooms, glass);
    }

    private static LightingController.MultiStatesSky Find(LightingController control, Sky sky)
    {
        foreach (LightingController.MultiStatesSky states in control.skies)
        {
            if (sky && states != null && states.sky == sky && states.masterIntensities?.Length > Normal
                && states.diffIntensities?.Length > Normal && states.specIntensities?.Length > Normal)
            {
                return states;
            }
        }
        return null;
    }

    private MoodPainter(LightingController control, LightingController.MultiStatesSky rooms, LightingController.MultiStatesSky glass)
    {
        _control = control;
        _rooms = rooms;
        _glass = glass;
        _light = rooms.diffIntensities[Normal];
        _shine = rooms.specIntensities[Normal];
        _windows = glass.masterIntensities[Normal];
        _lamps = control.emissiveController.intensities[Normal];
    }

    /// <summary>Called every frame. Does next to nothing unless something changes.</summary>
    public void Tick(int mood, float seconds)
    {
        if (!_control || !_rooms.sky || !_glass.sky)
        {
            return;
        }
        bool normal = (int)_control.state == Normal;
        if (mood != _mood)
        {
            _mood = mood;
            SetNumbers(MoodLook.Of(mood));
            if (normal)
            {
                _control.LerpToState(Normal, ChangeTime);
            }
        }
        Color wanted = normal ? MoodLook.Of(mood).Tint : Color.white;
        if (wanted != _to)
        {
            _from = _tint;
            _to = wanted;
            _share = 0f;
            _time = normal ? ChangeTime : AlarmTime;
        }
        if (_share < 1f)
        {
            _share = Mathf.Min(1f, _share + seconds / _time);
            Paint(_share < 1f ? Color.Lerp(_from, _to, _share) : _to);
        }
        else if (_tint != Color.white && _rooms.sky.SH.cBuffer[0] != _painted)
        {
            Paint(_tint); // The game worked the colours out again.
        }
    }

    /// <summary>Puts the ship's own light back at once.</summary>
    public void Restore()
    {
        if (!_control || !_rooms.sky || !_glass.sky)
        {
            return;
        }
        if (_mood != 0)
        {
            _mood = 0;
            _rooms.diffIntensities[Normal] = _light;
            _rooms.specIntensities[Normal] = _shine;
            _glass.masterIntensities[Normal] = _windows;
            _control.emissiveController.intensities[Normal] = _lamps;
            if ((int)_control.state == Normal)
            {
                _control.LerpToState(Normal, AlarmTime);
            }
        }
        _from = _to = Color.white;
        _share = 1f;
        if (_tint != Color.white)
        {
            Paint(Color.white);
        }
    }

    private void SetNumbers(in MoodLook look)
    {
        _rooms.diffIntensities[Normal] = _light * look.Light;
        _rooms.specIntensities[Normal] = _shine * look.Shine;
        _glass.masterIntensities[Normal] = _windows * look.Glass;
        _control.emissiveController.intensities[Normal] = _lamps * look.Lamps;
    }

    private void Paint(Color tint)
    {
        _tint = tint;
        SHEncoding colours = _rooms.sky.SH;
        colours.copyToBuffer();
        if (tint != Color.white)
        {
            Tint(colours.cBuffer, tint);
        }
        _painted = colours.cBuffer[0];
        _rooms.sky.Dirty = true; // Everything lit by it takes the new colours over.
    }

    internal static void Tint(Vector4[] colours, Color tint)
    {
        for (int i = 0; i < colours.Length; i++)
        {
            colours[i].x *= tint.r;
            colours[i].y *= tint.g;
            colours[i].z *= tint.b;
        }
    }
}

/// <summary>
/// The Cyclops's high beams. The ship has two headlights beside its front floodlights that the game never turns on. As
/// they come they are wider than the floodlights, not further. So they are made narrower and longer and look further
/// ahead, and get their own numbers back when they go out. They only shine while the floodlights do, so silent running,
/// a loss of power and the outside cameras turn them off too.
/// </summary>
internal sealed class HeadlightPair
{
    internal const float Range = 130f, Brightness = 2.2f, Angle = 38f, Down = 5f, Outward = 7f;

    private struct Own
    {
        public Light Light;
        public float Range, Brightness, Angle;
        public Quaternion Turn;
    }

    private readonly GameObject _holder;
    private readonly Transform _floodlights;
    private readonly Own[] _lights;
    private bool _lit;

    /// <summary>Null when the ship doesn't have two finished headlights that nobody else turned on.</summary>
    public static HeadlightPair For(SubRoot ship, GameObject floodlights)
    {
        Transform holder = ship.transform.Find("Headlights");
        if (!holder || holder.gameObject.activeSelf || !floodlights || floodlights.transform.childCount == 0)
        {
            return null;
        }
        Light[] lights = holder.GetComponentsInChildren<Light>(true);
        foreach (Light light in lights)
        {
            if (!light.enabled || !light.gameObject.activeSelf || light.type != LightType.Spot)
            {
                return null;
            }
        }
        return lights.Length == 2 ? new HeadlightPair(holder.gameObject, floodlights.transform, lights) : null;
    }

    private HeadlightPair(GameObject holder, Transform floodlights, Light[] lights)
    {
        _holder = holder;
        _floodlights = floodlights;
        _lights = System.Array.ConvertAll(lights, light => new Own
        {
            Light = light, Range = light.range, Brightness = light.intensity, Angle = light.spotAngle, Turn = light.transform.localRotation,
        });
    }

    public void Tick(bool on)
    {
        bool lit = on && _floodlights && _floodlights.childCount > 0 && _floodlights.GetChild(0).gameObject.activeSelf;
        if (lit != _lit)
        {
            Set(lit);
        }
    }

    public void Restore()
    {
        if (_lit)
        {
            Set(false);
        }
    }

    private void Set(bool lit)
    {
        _lit = lit;
        if (!_holder)
        {
            return;
        }
        foreach (Own own in _lights)
        {
            if (!own.Light)
            {
                continue;
            }
            own.Light.range = lit ? Range : own.Range;
            own.Light.intensity = lit ? Brightness : own.Brightness;
            own.Light.spotAngle = lit ? Angle : own.Angle;
            own.Light.transform.localRotation = lit ? Quaternion.Euler(Down, Heading(own.Light.transform.localPosition.x), 0f) : own.Turn;
        }
        _holder.SetActive(lit);
    }

    /// <summary>Ahead, which is 180 degrees in the ship's axes, and a little away from the ship's middle.</summary>
    internal static float Heading(float side) => 180f - Outward * Mathf.Sign(side);
}
