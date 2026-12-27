using System.Collections.Generic;
using BepInEx.Configuration;
using HundoBuddy.Art;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// The two grips around the yoke of a Seamoth, on yours and on everybody else's: rubber with a hollow for each finger, a
/// trigger that goes in when you pull it, and a round lamp in front of the thumb.
///
/// The lamps show what the two triggers do. On the right is the sign for the lights, bright while they are on. On the left
/// is the chosen module: bright when it is ready, dim while it recharges, and a dash when there is none. A thin ring of
/// light says that your open hand is near enough to take hold.
/// </summary>
internal static class SeamothGrips
{
    /// <summary>The model (art/models/mothgrip.py), in the axes of the yoke's own bone.</summary>
    internal const string Model = "mothgrip";

    private sealed class Pair
    {
        public SeaMoth Seamoth;
        public Transform Yoke;
        public ModelThing Thing;
        public GameObject Shown;
        public LightSheet Lights;
        public readonly Transform[] Triggers = new Transform[2];
        public readonly LightSheet[] Rings = new LightSheet[2], Signs = new LightSheet[4]; // The signs in the order of GripRules.Sign.
        public readonly float[] Pulls = new float[2], Glows = new float[2], Flashes = new float[2];
        public readonly bool[] Ignores = new bool[2], Down = new bool[2];
    }

    private const float LookEvery = 0.5f;

    private static float _shownWithin = 30f;  // Metres from your eyes. Further away nobody sees them.
    private static float _pullTime = 0.05f;   // Seconds in which the trigger goes all the way.
    private static float _flashTime = 0.25f, _ringTime = 0.12f;

    private static readonly List<Pair> Pairs = new();
    private static ConfigEntry<bool> _on;
    private static Pair _driven;
    private static float _lookAt;

    public static void Bind(ConfigFile config) =>
        _on = config.Bind("Vehicles", "SeamothGrips", true,
            "Show rubber grips on the yoke of every Seamoth, with a trigger and a lamp each. In VR the triggers move with yours. The "
            + "right lamp shows whether the lights are on, the left one the chosen module and whether it is ready.");

    /// <summary>The place for a fist, in the axes of the yoke.</summary>
    public static HandBar Bar(int hand) => GripRules.Bar(hand == 0, _driven != null);

    /// <summary>This hand holds its grip. Say it every frame.</summary>
    public static void Hold(int hand, Transform yoke)
    {
        bool hasTrigger = _driven != null;
        BarHands.Hold(hand, yoke, Bar(hand), hasTrigger ? GripRules.Index(_driven.Pulls[hand]) : -1f, hasTrigger ? GripRules.Thumb : -1f);
    }

    /// <summary>Called every frame.</summary>
    /// <param name="vehicle">The one you drive, or null.</param>
    public static void Tick(Vehicle vehicle)
    {
        if (!_on.Value)
        {
            Reset();
            return;
        }
        if (_driven != null && !ReferenceEquals(_driven.Seamoth, vehicle))
        {
            Rest(_driven);
            _driven = null;
            _lookAt = 0f;
        }
        float now = Time.unscaledTime;
        if (now >= _lookAt || (_driven == null && vehicle is SeaMoth))
        {
            _lookAt = now + LookEvery;
            Look(vehicle);
        }
        if (_driven != null)
        {
            Live(_driven, Time.unscaledDeltaTime);
        }
    }

    public static void Reset()
    {
        foreach (Pair pair in Pairs)
        {
            pair.Thing.Remove();
        }
        Pairs.Clear();
        _driven = null;
    }

    // ---------- All Seamoths, now and then ----------

    private static void Look(Vehicle driven)
    {
        for (int i = Pairs.Count - 1; i >= 0; i--)
        {
            if (!Pairs[i].Seamoth || !Pairs[i].Shown)
            {
                Pairs[i].Thing.Remove();
                Pairs.RemoveAt(i);
            }
        }
        foreach (Vehicle vehicle in VehicleList.All())
        {
            if (vehicle is SeaMoth seamoth && !Has(seamoth) && ModelStock.IsReady(Model) && VehicleList.IsFinished(seamoth))
            {
                Add(seamoth);
            }
        }
        Camera eyes = MainCamera.camera;
        foreach (Pair pair in Pairs)
        {
            if (ReferenceEquals(pair.Seamoth, driven))
            {
                _driven = pair;
                Show(pair, true);
                continue;
            }
            Show(pair, eyes && (pair.Yoke.position - eyes.transform.position).sqrMagnitude < _shownWithin * _shownWithin);
            if (pair.Shown.activeSelf)
            {
                pair.Lights.Show(GripRules.Shine(LightsOn(pair.Seamoth) ? 1f : 0f, 0f));
            }
        }
    }

    private static bool Has(SeaMoth seamoth)
    {
        foreach (Pair pair in Pairs)
        {
            if (ReferenceEquals(pair.Seamoth, seamoth))
            {
                return true;
            }
        }
        return false;
    }

    private static void Show(Pair pair, bool shown)
    {
        if (pair.Shown.activeSelf != shown)
        {
            pair.Shown.SetActive(shown);
        }
    }

    private static void Add(SeaMoth seamoth)
    {
        Transform yoke = seamoth.leftHandPlug ? seamoth.leftHandPlug.parent : null;
        if (!yoke)
        {
            return;
        }
        ModelThing thing = ModelStock.Make(Model, yoke).LitByPlace();
        thing.Root.name = "HundoBuddySeamothGrips";
        thing.Root.GetComponent<SkyApplier>().dynamic = true; // It goes from one biome to the next.
        var pair = new Pair { Seamoth = seamoth, Yoke = yoke, Thing = thing, Shown = thing.Root.gameObject, Lights = new LightSheet(thing.Find("LampLights")) };
        for (int hand = 0; hand < 2; hand++)
        {
            pair.Triggers[hand] = thing.Find(hand == 0 ? "TriggerL" : "TriggerR");
            pair.Rings[hand] = new LightSheet(thing.Find(hand == 0 ? "RingL" : "RingR"));
        }
        for (int sign = 0; sign < pair.Signs.Length; sign++)
        {
            pair.Signs[sign] = new LightSheet(thing.Find("Lamp" + (GripRules.Sign)sign));
        }
        Rest(pair);
        Pairs.Add(pair);
    }

    /// <summary>As it is while nobody sits in it, as far as you can tell.</summary>
    private static void Rest(Pair pair)
    {
        if (!pair.Shown)
        {
            return;
        }
        for (int hand = 0; hand < 2; hand++)
        {
            pair.Pulls[hand] = pair.Glows[hand] = pair.Flashes[hand] = 0f;
            pair.Ignores[hand] = pair.Down[hand] = false;
            pair.Triggers[hand].localRotation = Quaternion.identity;
            pair.Rings[hand].Show(Color.black);
        }
        ShowSign(pair, GripRules.Sign.None, 0f);
    }

    private static bool LightsOn(SeaMoth seamoth) => seamoth.toggleLights && seamoth.toggleLights.GetLightsActive();

    // ---------- The one you drive ----------

    private static void Live(Pair pair, float seconds)
    {
        if (!pair.Shown)
        {
            _driven = null;
            return;
        }
        for (int hand = 0; hand < 2; hand++)
        {
            bool holds = SeamothSticks.Holds(hand), pulled = holds && Pulled(pair, hand);
            if (pulled && !pair.Down[hand])
            {
                pair.Flashes[hand] = 1f;
            }
            pair.Down[hand] = pulled;
            float was = pair.Pulls[hand];
            pair.Pulls[hand] = Mathf.MoveTowards(was, pulled ? 1f : 0f, seconds / _pullTime);
            if (pair.Pulls[hand] != was)
            {
                pair.Triggers[hand].localRotation = Quaternion.Euler(GripRules.TriggerTurn * pair.Pulls[hand], 0f, 0f);
            }
            pair.Flashes[hand] = Mathf.MoveTowards(pair.Flashes[hand], 0f, seconds / _flashTime);
            float glow = holds ? GripRules.HeldRing : SeamothSticks.AtHandle(hand) ? 1f : 0f;
            pair.Glows[hand] = Mathf.MoveTowards(pair.Glows[hand], glow, seconds / _ringTime);
            pair.Rings[hand].Show(GripRules.Ring(pair.Glows[hand]));
        }
        SeaMoth seamoth = pair.Seamoth;
        pair.Lights.Show(GripRules.Shine(LightsOn(seamoth) ? 1f : 0f, pair.Flashes[1]));
        int slot = seamoth.GetActiveSlotID();
        GripRules.Sign sign = GripRules.SignOf(slot < 0 ? TechType.None : seamoth.GetSlotBinding(slot));
        float share = sign == GripRules.Sign.None ? 0f : GripRules.Ready(seamoth.GetSlotProgress(slot), seamoth.GetSlotCharge(slot), pair.Down[0]);
        ShowSign(pair, sign, GripRules.Shine(share, pair.Flashes[0]));
    }

    /// <summary>The trigger that your index finger pulls. When it only closed with the others, as you took hold, that is no pull.</summary>
    private static bool Pulled(Pair pair, int hand)
    {
        bool down = hand == 0 ? HelmInput.LeftTriggerHeld() : HelmInput.RightTriggerHeld();
        pair.Ignores[hand] = down && (pair.Ignores[hand] || (!pair.Down[hand] && SeamothSticks.JustTook(hand)));
        return down && !pair.Ignores[hand];
    }

    private static void ShowSign(Pair pair, GripRules.Sign shown, float share) => ShowSign(pair, shown, GripRules.Shine(share, 0f));

    private static void ShowSign(Pair pair, GripRules.Sign shown, Color colour)
    {
        for (int sign = 0; sign < pair.Signs.Length; sign++)
        {
            pair.Signs[sign].Show(sign == (int)shown ? colour : Color.black);
        }
    }
}

/// <summary>Where a hand lies on the grips, and what their lamps show. Plain sums, for testing.</summary>
internal static class GripRules
{
    /// <summary>What the left trigger does. The model has a sheet for each, "Lamp" and the name.</summary>
    internal enum Sign { None, Sonar, Shock, Torpedo }

    /// <summary>Degrees that a trigger turns when it is pulled.</summary>
    internal const float TriggerTurn = 14f;

    /// <summary>The thumb lies stretched out on its rest.</summary>
    internal const float Thumb = 0.02f;

    /// <summary>How bright the ring stays while you hold on.</summary>
    internal const float HeldRing = 0.22f;

    // Measured on the game's own hand and the model: so the skin of the finger just touches the trigger.
    private const float IndexRests = 0.575f, IndexPulls = 0.60f;

    // The rim of the yoke is a tube of 36 mm, and the rubber goes around it.
    private const float Rim = 0.036f, Sleeve = 0.0405f;

    private static readonly Color Light = new(0.30f, 1f, 0.88f), Flash = new(0.92f, 1f, 0.98f);

    private static readonly HandBar[] Bars = { Make(true, Rim), Make(false, Rim), Make(true, Sleeve), Make(false, Sleeve) };

    private static HandBar Make(bool isLeft, float thick)
    {
        float side = isLeft ? -1f : 1f;
        return new HandBar(new Vector3(0.244f * side, -0.0885f, 0.0283f), new Vector3(0f, 1f, 0.2275f), room: 0.004f, thick,
            palm: new Vector3(-0.979f * side, -0.137f, 0.149f), swing: 8f);
    }

    /// <summary>The place for a fist, in the axes of the yoke.</summary>
    /// <param name="hasSleeve">Whether the rubber is there, or only the game's bare rim.</param>
    public static HandBar Bar(bool isLeft, bool hasSleeve) => Bars[(isLeft ? 0 : 1) + (hasSleeve ? 2 : 0)];

    /// <summary>How far the index finger is closed. It goes in with the trigger.</summary>
    public static float Index(float pull) => IndexRests + (IndexPulls - IndexRests) * pull;

    public static Sign SignOf(TechType module) => module switch
    {
        TechType.SeamothSonarModule => Sign.Sonar,
        TechType.SeamothElectricalDefense => Sign.Shock,
        TechType.SeamothTorpedoModule => Sign.Torpedo,
        _ => Sign.None,
    };

    /// <summary>How bright the chosen module is, from 0 to 1.</summary>
    /// <param name="progress">1 when it can be used, less while it recharges.</param>
    /// <param name="charge">For one that grows stronger while the trigger is held: how strong it is by now.</param>
    public static float Ready(float progress, float charge, bool isPulled) =>
        progress < 1f ? 0.05f + 0.35f * Mathf.Clamp01(progress) : isPulled ? 0.45f + 0.55f * Mathf.Clamp01(charge) : 1f;

    /// <summary>The colour of a sign. Also when it is dark it can just be read, as a print on the glass would be.</summary>
    public static Color Shine(float share, float flash)
    {
        float bright = 0.07f + 0.93f * Mathf.Clamp01(share);
        return Color.Lerp(new Color(Light.r * bright, Light.g * bright, Light.b * bright), Flash, flash);
    }

    public static Color Ring(float share) => new(Light.r * share, Light.g * share, Light.b * share);
}
