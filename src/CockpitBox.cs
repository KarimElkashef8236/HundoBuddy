using System;
using System.Collections.Generic;
using HundoBuddy.Art;
using UnityEngine;
using Object = UnityEngine.Object;

namespace HundoBuddy;

/// <summary>
/// The box around one panel of the cockpit buttons: a real key for every button, which goes in under your fingertip and
/// springs back, with a sign that shines on it. A place without a button has a cover, and "Get out" has a guard around it.
/// A box that would have nothing but covers isn't there at all, arm included: a Seamoth without modules has none on the right.
///
/// It only shows. What a button does and when it is pressed is up to CockpitButtons and FingerPad, with or without a box.
/// </summary>
internal sealed class CockpitBox
{
    /// <summary>The model (art/models/cockpitbox.py), in the axes of the panel: x right, y up, z away from the reader.</summary>
    internal const string Model = "cockpitbox";

    private sealed class Cap
    {
        public Transform Key;
        public GameObject Cover, Guard;
        public MeshFilter Sign;
        public LightSheet SignLight, Bar;
        public BoxRules.Sign Shown = BoxRules.Sign.None;
        public float Depth;
    }

    private readonly ModelThing _thing;
    private readonly List<Renderer> _drawn = new();
    private readonly Cap[] _caps;
    private readonly bool[] _covered;
    private readonly Mesh[] _signs;

    /// <param name="spots">Where the buttons are, in the panel's own units.</param>
    /// <param name="arm">The model's arm for this vehicle. It is made for the right-hand side.</param>
    public CockpitBox(FingerPanel panel, HelmPadLayout.Spot[] spots, string arm, bool isLeft)
    {
        _thing = ModelStock.Make(Model, panel.Root.parent);
        _thing.Root.name = "HundoBuddyCockpitBox";
        _thing.Root.SetPositionAndRotation(panel.Root.position, panel.Root.rotation);
        _signs = new Mesh[Enum.GetValues(typeof(BoxRules.Sign)).Length];
        for (int sign = 1; sign < _signs.Length; sign++)
        {
            _signs[sign] = _thing.Find("Sign" + (BoxRules.Sign)sign).GetComponent<MeshFilter>().sharedMesh;
        }
        // The model has one of each. What this box doesn't need goes, and the keys get copies.
        var parts = new HashSet<Transform> { _thing.Find(spots.Length > 2 ? "Box" : "Slim"), _thing.Find(arm) };
        if (isLeft)
        {
            _thing.Find(arm).localScale = new Vector3(-1f, 1f, 1f);
        }
        _caps = new Cap[spots.Length];
        _covered = new bool[spots.Length];
        for (int i = 0; i < spots.Length; i++)
        {
            _caps[i] = MakeCap(new Vector3(spots[i].X, spots[i].Y, 0f) * HelmPadLayout.UnitSize);
        }
        foreach (Renderer part in _thing.Renderers)
        {
            if (parts.Contains(part.transform))
            {
                _drawn.Add(part);
            }
            else
            {
                part.gameObject.SetActive(false);
                Object.Destroy(part.gameObject);
            }
        }
        _thing.LitByPlace();
        var sky = _thing.Root.GetComponent<SkyApplier>();
        sky.renderers = _drawn.ToArray();
        sky.dynamic = true; // It goes from one biome to the next.
    }

    /// <summary>Metres that the key in this place is pushed in now.</summary>
    public float Depth(int place) => _caps[place].Depth;

    /// <summary>Puts a cover on a place, or the key back.</summary>
    public void Cover(int place, bool covered)
    {
        Cap cap = _caps[place];
        if (cap.Cover.activeSelf != covered)
        {
            cap.Cover.SetActive(covered);
            cap.Key.gameObject.SetActive(!covered);
            cap.Depth = 0f;
        }
        cap.Guard.SetActive(!covered && cap.Shown == BoxRules.Sign.GetOut);
        _covered[place] = covered;
        _thing.Root.gameObject.SetActive(BoxRules.HasKey(_covered));
    }

    /// <summary>Called every frame for a place with a key.</summary>
    /// <param name="pushed">Metres that the key should be in.</param>
    /// <param name="bar">The little light above the sign. Black while it is off.</param>
    public void Show(int place, BoxRules.Sign sign, Color colour, Color bar, float pushed, float seconds)
    {
        Cap cap = _caps[place];
        if (sign != cap.Shown)
        {
            cap.Shown = sign;
            cap.Sign.sharedMesh = _signs[(int)sign];
            cap.Guard.SetActive(sign == BoxRules.Sign.GetOut);
        }
        cap.SignLight.Show(sign == BoxRules.Sign.None ? Color.black : colour);
        cap.Bar.Show(bar);
        float depth = BoxRules.Follow(cap.Depth, pushed, seconds);
        if (depth != cap.Depth)
        {
            cap.Depth = depth;
            Vector3 at = cap.Key.localPosition;
            at.z = depth;
            cap.Key.localPosition = at;
        }
    }

    private Cap MakeCap(Vector3 at)
    {
        Transform key = Copy("Key", _thing.Root, at);
        Transform sign = Copy("SignLights", key, Vector3.zero);
        var cap = new Cap
        {
            Key = key,
            Cover = Copy("Cover", _thing.Root, at).gameObject,
            Guard = Copy("Guard", _thing.Root, at).gameObject,
            Sign = sign.GetComponent<MeshFilter>(), SignLight = new LightSheet(sign), Bar = new LightSheet(Copy("Bar", key, Vector3.zero)),
        };
        cap.Cover.SetActive(false);
        cap.Guard.SetActive(false);
        return cap;
    }

    private Transform Copy(string part, Transform parent, Vector3 at)
    {
        GameObject made = Object.Instantiate(_thing.Find(part).gameObject, parent, false);
        made.transform.localPosition = at;
        _drawn.Add(made.GetComponent<Renderer>());
        return made.transform;
    }
}

/// <summary>What is written on the keys, how they shine and how they move. Plain sums, for testing.</summary>
internal static class BoxRules
{
    /// <summary>The model has a sheet of light for each, "Sign" and the name.</summary>
    internal enum Sign { None, Lights, GetOut, Storage, Torpedo, Sonar, Shock, Depth, Solar, Power, Armour }

    /// <summary>Metres that a key stands out in front of the panel, and how far it can go in.</summary>
    internal const float Proud = 0.002f, Travel = 0.004f;

    /// <summary>A finger that is deeper than this has gone past the key.</summary>
    private const float Past = 0.04f;

    private const float Rises = 0.05f; // Metres per second. That is 80 ms from the bottom.

    private static readonly Color On = new(0.30f, 1f, 0.88f), Rests = new(0.62f, 0.68f, 0.67f);
    private static readonly Color Leaves = new(1f, 0.42f, 0.08f), Touched = new(0.92f, 1f, 0.98f);

    /// <summary>Whether a box with these covers has anything to press.</summary>
    public static bool HasKey(bool[] covered) => Array.IndexOf(covered, false) >= 0;

    /// <summary>The sign for a picture of the game, and a short word below it. A module of another mod has neither.</summary>
    public static Sign SignOf(TechType picture, out string word)
    {
        Sign sign;
        (sign, word) = picture switch
        {
            TechType.Flashlight => (Sign.Lights, "LIGHTS"),
            TechType.BaseHatch => (Sign.GetOut, "GET OUT"),
            TechType.VehicleStorageModule => (Sign.Storage, "STORAGE"),
            TechType.GasTorpedo => (Sign.Torpedo, "GAS"),
            TechType.WhirlpoolTorpedo => (Sign.Torpedo, "VORTEX"),
            TechType.SeamothTorpedoModule => (Sign.Torpedo, "TORPEDO"),
            TechType.SeamothSonarModule => (Sign.Sonar, "SONAR"),
            TechType.SeamothElectricalDefense => (Sign.Shock, "SHOCK"),
            TechType.VehicleHullModule1 or TechType.VehicleHullModule2 or TechType.VehicleHullModule3 => (Sign.Depth, "DEPTH"),
            TechType.SeamothSolarCharge => (Sign.Solar, "SOLAR"),
            TechType.VehiclePowerUpgradeModule => (Sign.Power, "POWER"),
            TechType.VehicleArmorPlating => (Sign.Armour, "HULL"),
            _ => (Sign.None, string.Empty),
        };
        return sign;
    }

    /// <summary>How far a fingertip pushes a key in.</summary>
    /// <param name="depth">Metres the fingertip is through the panel, so below 0 in front of it.</param>
    public static float Pushed(float depth) => depth > Past ? 0f : Mathf.Clamp(depth + Proud, 0f, Travel);

    /// <summary>A key goes in with the finger, never slower, and comes back on its spring.</summary>
    public static float Follow(float was, float pushed, float seconds) => pushed >= was ? pushed : Mathf.Max(pushed, was - Rises * seconds);

    /// <param name="alpha">1 when it works, less while it waits or does nothing.</param>
    /// <param name="isTouched">Whether a finger or the laser is on it.</param>
    public static Color Shine(Sign sign, bool isLit, float alpha, bool isTouched)
    {
        Color colour = isLit ? On : sign == Sign.GetOut ? Leaves : Rests;
        colour = new Color(colour.r * alpha, colour.g * alpha, colour.b * alpha);
        return isTouched && alpha >= 1f ? Color.Lerp(colour, Touched, 0.5f) : colour;
    }

    public static Color Bar(bool isLit, float alpha) => isLit ? new Color(On.r * alpha, On.g * alpha, On.b * alpha) : Color.black;
}
