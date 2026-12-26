using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Two repair tools on the same thing: it goes faster than two alone, with brighter sparks and one shared pulse.
///
/// Each game only knows what its own player repairs. For a vehicle, a leak in the Aurora or a wall of a base, Nitrox
/// passes on what each of you adds. For a hole in the Cyclops, a panel or the radio it doesn't: each game counts from
/// the start for itself, and tells the others when it is done. So there, two were no faster than one.
///
/// Each game says what its player is working on, and with a friend on the same thing every spark of the tool mends
/// more: a little where both of you count, a lot where only one does. It is still the game's own repair that does it,
/// so Nitrox passes it on as always.
/// </summary>
internal static class WeldTogether
{
    private sealed class Mate
    {
        public ushort Id;
        public Guid Thing;
        public int Spot;
        public float Until; // Nothing more was heard by then: they stopped, or dropped out.
        public Welder Tool;
        public readonly BrightSparks Sparks = new();
    }

    private const float TellEvery = 1f, BelieveFor = 2.5f; // Seconds. One lost message doesn't matter.
    private const float Linger = 0.3f;    // The pointer slips off for a moment.
    private const float DoneWithin = 3f;  // News that a vehicle is whole can take a moment.
    private const float PulseEvery = 0.5f;
    private const float SpotSize = 0.25f; // Metres.

    // How much more one spark mends when you are two. Both come to two and a half times what one can do.
    private static float _bothCount = 1.25f, _oneCounts = 2.5f;

    private static readonly HookGuard Guard = new("repairing together");
    private static readonly List<Mate> Mates = new();
    private static readonly BrightSparks MySparks = new();
    private static ConfigEntry<bool> _on;
    private static bool _resolved;
    private static AccessTools.FieldRef<Welder, bool> _used, _sparking;
    private static AccessTools.FieldRef<Welder, LiveMixin> _targetOf;

    private static Welder _welder;
    private static LiveMixin _target;
    private static Guid _thing;
    private static int _spot;
    private static bool _hasId, _addsUp, _told, _changed, _together;
    private static float _workedAt, _toldAt, _togetherAt = -100f;
    private static double _pulse;

    public static void Bind(ConfigFile config) => _on = config.Bind("Tools", "WeldTogether", true,
        "Two repair tools on the same thing are faster than two alone, with brighter sparks and a shared pulse in your hands.");

    public static void Register()
    {
        PeerEvents.Listen(PeerEvents.Weld, Received);
        Hooks.Add(Hooks.Game, "Welder", "Weld", typeof(WeldTogether), prefix: nameof(Weld_Prefix), finalizer: nameof(Weld_Finalizer));
    }

    /// <summary>Whether this version of the game has what's needed. Looked up once.</summary>
    internal static bool Resolve()
    {
        if (!_resolved)
        {
            _resolved = true;
            try
            {
                _used = AccessTools.FieldRefAccess<Welder, bool>("usedThisFrame");
                _sparking = AccessTools.FieldRefAccess<Welder, bool>("fxIsPlaying");
                _targetOf = AccessTools.FieldRefAccess<Welder, LiveMixin>("activeWeldTarget");
            }
            catch (Exception e)
            {
                _targetOf = null;
                Plugin.Log.LogWarning($"Couldn't find out what you are repairing, so two of you are no faster than one: {e.Message}");
            }
        }
        return _targetOf != null;
    }

    /// <summary>Called every frame.</summary>
    public static void Tick()
    {
        if (!_on.Value || !NitroxBridge.InSession(out _) || !Resolve())
        {
            Reset();
            return;
        }
        float now = Time.unscaledTime;
        Work(now);
        Tell(now);
        Mate mate = _target is not null ? OnSameThing(now) : null;
        _together = mate != null;
        if (_together)
        {
            _togetherAt = now;
            Pulse();
        }
        MySparks.Show(_together && _welder ? _welder.fxControl : null);
        foreach (Mate other in Mates)
        {
            other.Sparks.Show(other == mate ? ToolOf(other) : null);
        }
    }

    /// <summary>What you are repairing right now, and whether it is whole.</summary>
    private static void Work(float now)
    {
        _welder = Inventory.main ? Inventory.main.GetHeldTool() as Welder : null;
        LiveMixin target = _welder && _used(_welder) ? _targetOf(_welder) : null;
        if (target && target.GetHealthFraction() < 1f && !IsEmpty(_welder))
        {
            _workedAt = now;
            if (!ReferenceEquals(target, _target))
            {
                _target = target;
                _hasId = Identify(target, out _thing, out _spot);
                _addsUp = target.GetComponent<Vehicle>() || target.GetComponent<RadiationLeak>() || target.GetComponent<BaseCell>();
                _changed = true;
                _togetherAt = -100f;
            }
            return;
        }
        if (_target is null)
        {
            return;
        }
        if (now - _togetherAt < DoneWithin && IsWhole(_target))
        {
            Done();
        }
        else if (now - _workedAt > Linger && now - _togetherAt >= DoneWithin)
        {
            _target = null;
        }
    }

    private static bool IsEmpty(Welder welder) => welder.TryGetComponent(out EnergyMixin battery) && battery.IsDepleted();

    /// <summary>
    /// A hole in the ship disappears when a friend's game closes it, without its health ever filling up here. Something
    /// that is gone altogether was destroyed, which is no success.
    /// </summary>
    private static bool IsWhole(LiveMixin target) => target
        && (target.GetHealthFraction() >= 1f || (!target.gameObject.activeInHierarchy && target.GetComponent<CyclopsDamagePoint>()));

    private static void Done()
    {
        _target = null;
        _togetherAt = -100f;
        Haptics.Buzz(Haptics.Hand.Both, 0.25f, 130f, 1f);
        GameMessages.Show("Fixed together.");
        if (_welder && _sparking(_welder) && _welder.fxControl)
        {
            // The game lets the sparks fly for as long as you hold the trigger.
            _welder.fxControl.StopAndDestroy(0f);
            _sparking(_welder) = false;
        }
    }

    /// <summary>Holes in a ship have no id of their own. So it is the nearest thing that has one, and the place in it.</summary>
    private static bool Identify(LiveMixin target, out Guid id, out int spot)
    {
        Vector3 place = target.transform.position;
        for (Transform at = target.transform; at; at = at.parent)
        {
            if (NitroxBridge.TryGetId(at.gameObject, out id))
            {
                spot = SpotOf(at.InverseTransformPoint(place));
                return true;
            }
        }
        id = default;
        spot = 0;
        return false;
    }

    /// <summary>A place in a quarter of a metre, in the 24 bits a float holds exactly. It repeats after 64 metres.</summary>
    internal static int SpotOf(Vector3 place) => Step(place.x) | (Step(place.y) << 8) | (Step(place.z) << 16);

    private static int Step(float metres) => (int)Math.Round(metres / SpotSize) & 255;

    /// <summary>The same place, or right next to it: both games round it for themselves.</summary>
    internal static bool SameSpot(int a, int b)
    {
        for (int shift = 0; shift < 24; shift += 8)
        {
            int apart = ((a >> shift) - (b >> shift)) & 255;
            if (apart > 1 && apart < 255)
            {
                return false;
            }
        }
        return true;
    }

    private static void Tell(float now)
    {
        bool working = _target is not null && _hasId && now - _workedAt <= Linger;
        if (working ? !_told || _changed || now - _toldAt >= TellEvery : _told)
        {
            _told = working;
            _changed = false;
            _toldAt = now;
            ItemId.Pack(_thing, _spot, out Vector3 position, out Quaternion rotation);
            PeerEvents.Send(PeerEvents.Weld, working ? (byte)1 : (byte)0, position, rotation);
        }
    }

    // A friend works on something, or stopped.
    private static void Received(ushort sender, byte data, Vector3 position, Quaternion rotation)
    {
        Mate mate = Mates.Find(m => m.Id == sender);
        if (mate == null)
        {
            Mates.Add(mate = new Mate { Id = sender });
        }
        bool known = ItemId.Unpack(position, rotation, out mate.Thing, out float spot);
        mate.Spot = (int)spot;
        mate.Until = known && data == 1 ? Time.unscaledTime + BelieveFor : 0f;
    }

    private static Mate OnSameThing(float now)
    {
        if (!_hasId || now - _workedAt > Linger)
        {
            return null;
        }
        foreach (Mate mate in Mates)
        {
            if (now < mate.Until && mate.Thing == _thing && SameSpot(mate.Spot, _spot))
            {
                return mate;
            }
        }
        return null;
    }

    private static VFXController ToolOf(Mate mate)
    {
        if (!mate.Tool || !mate.Tool.gameObject.activeInHierarchy)
        {
            mate.Tool = null;
            Transform hand = NitroxBridge.HandOf(NitroxBridge.FindRemote(mate.Id));
            for (int i = 0; hand && i < hand.childCount && !mate.Tool; i++)
            {
                hand.GetChild(i).TryGetComponent(out mate.Tool);
            }
        }
        return mate.Tool ? mate.Tool.fxControl : null;
    }

    // By the clock both games share, so that both of you feel it at the same moment.
    private static void Pulse()
    {
        if (!NitroxBridge.SharedTime(out double seconds))
        {
            seconds = Time.unscaledTime;
        }
        double pulse = Math.Floor(seconds / PulseEvery);
        if (pulse != _pulse)
        {
            _pulse = pulse;
            Haptics.Buzz(Haptics.Hand.Both, 0.08f, 70f, 0.6f);
        }
    }

    // Prefix on Welder.Weld, which mends what the pointer is on.
    public static void Weld_Prefix(ref float ___healthPerWeld, LiveMixin ___activeWeldTarget, out float __state)
    {
        __state = ___healthPerWeld;
        if (_together && Guard.On && ReferenceEquals(___activeWeldTarget, _target))
        {
            ___healthPerWeld *= _addsUp ? _bothCount : _oneCounts;
        }
    }

    // Finalizer on Welder.Weld: the tool is as it was, whatever happened.
    public static void Weld_Finalizer(ref float ___healthPerWeld, float __state)
    {
        if (__state > 0f)
        {
            ___healthPerWeld = __state;
        }
    }

    public static void Reset()
    {
        if (_target is null && Mates.Count == 0 && !_told)
        {
            return;
        }
        MySparks.Show(null);
        foreach (Mate mate in Mates)
        {
            mate.Sparks.Show(null);
        }
        Mates.Clear();
        _target = null;
        _welder = null;
        _together = _told = false;
        _togetherAt = -100f;
    }
}

/// <summary>Makes the sparks of one repair tool brighter for a while. The game makes new ones each time the tool starts.</summary>
internal sealed class BrightSparks
{
    private static float _bigger = 1.4f, _more = 2f;

    private readonly List<(ParticleSystem System, float Size, float Rate, int Most)> _changed = new();
    private readonly List<ParticleSystem> _found = new();
    private readonly GameObject[] _made = new GameObject[2]; // Above and under water.

    /// <summary>Called every frame.</summary>
    /// <param name="sparks">The tool's effects, or null for sparks as they always are.</param>
    public void Show(VFXController sparks)
    {
        if (!sparks)
        {
            End();
            return;
        }
        for (int i = 0; i < _made.Length && i < sparks.emitters.Length; i++)
        {
            GameObject made = sparks.emitters[i].instanceGO;
            if (made && !ReferenceEquals(made, _made[i]))
            {
                _made[i] = made;
                Brighten(made);
            }
        }
    }

    private void Brighten(GameObject made)
    {
        _changed.RemoveAll(gone => !gone.System);
        made.GetComponentsInChildren(true, _found);
        foreach (ParticleSystem system in _found)
        {
            if (!IsSpark(system.name))
            {
                continue;
            }
            ParticleSystem.MainModule main = system.main;
            ParticleSystem.EmissionModule emission = system.emission;
            _changed.Add((system, main.startSizeMultiplier, emission.rateOverTimeMultiplier, main.maxParticles));
            main.startSizeMultiplier *= _bigger;
            main.maxParticles = (int)(main.maxParticles * _more);
            emission.rateOverTimeMultiplier *= _more;
        }
        _found.Clear();
    }

    /// <summary>More smoke or more bubbles would only hide what you are doing.</summary>
    internal static bool IsSpark(string part) => part.IndexOf("Smk", StringComparison.Ordinal) < 0
        && part.IndexOf("Bubble", StringComparison.Ordinal) < 0 && part.IndexOf("Blob", StringComparison.Ordinal) < 0;

    private void End()
    {
        if (_changed.Count == 0 && _made[0] is null && _made[1] is null)
        {
            return;
        }
        foreach ((ParticleSystem system, float size, float rate, int most) in _changed)
        {
            if (system)
            {
                ParticleSystem.MainModule main = system.main;
                ParticleSystem.EmissionModule emission = system.emission;
                main.startSizeMultiplier = size;
                main.maxParticles = most;
                emission.rateOverTimeMultiplier = rate;
            }
        }
        _changed.Clear();
        _made[0] = _made[1] = null;
    }
}
