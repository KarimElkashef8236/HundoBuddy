using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Two Prawn Suits, knuckle to knuckle: a deep clang, bubbles, and both of you feel it.
///
/// In the game a steel fist takes 50 off whatever it hits. Nitrox already ignores that for the vehicle a friend is
/// sitting in, but not for a parked one or a Cyclops that happens to be yours to look after, and a wall of a ship you
/// work beside is hit easily. So with a friend around, claw and drill don't hurt vehicles and ships at all. A creature
/// that clings to one still gets it.
///
/// Arms that touch without a punch count as well. Each of you sees the other's arms a moment late, so the first game to
/// notice tells the other, and neither counts the same meeting twice.
/// </summary>
internal static class SteelFist
{
    private const byte Suit = 0, Seamoth = 1, Ship = 2; // What was hit. Travels in the message.
    private const float LookEvery = 0.5f;
    private const float KnockEvery = 0.3f;

    private static float _around = 10f;      // Metres between two suits whose arms could meet.
    private static float _counts = 5f;       // Metres from your eyes. The game's fist reaches further than its arm.
    private static float _heard = 40f, _felt = 4.5f;
    private static float _bubblesFor = 0.35f, _bubblesGone = 4f;

    private static readonly Vector3 Upwards = new(-90f, 0f, 0f);

    private static readonly string[] Paths =
    {
        "event:/sub/cyclops/impact_solid_hard", "event:/sub/seamoth/impact_solid_soft", "event:/sub/cyclops/impact_solid_soft",
    };

    private static readonly FMODAsset[] Sounds = new FMODAsset[3];
    private static readonly HookGuard Guard = new("the fists of the Prawn Suit");
    private static readonly FistContact Contact = new();
    private static readonly List<ushort> Friends = new();
    private static ConfigEntry<bool> _on;
    private static Exosuit _friend;
    private static float _lookAt, _knockAt, _bubblesUntil;
    private static VFXController _bubbles;

    public static void Bind(ConfigFile config) =>
        _on = config.Bind("Vehicles", "SteelFist", true,
            "When the arms of two Prawn Suits meet, both of you hear it clang and feel it. While you play together, the suit's claw and "
            + "drill don't damage vehicles or the Cyclops.");

    /// <summary>Also without VR.</summary>
    public static void Register()
    {
        foreach (string arm in new[] { "ExosuitClawArm", "ExosuitDrillArm" })
        {
            Hooks.Add(Hooks.Game, arm, "OnHit", typeof(SteelFist), transpiler: nameof(OnHit_Transpiler));
        }
        PeerEvents.Listen(PeerEvents.SteelFist, Received);
    }

    // ---------- Punching ----------

    /// <summary>Both methods hurt what they hit in one place. That goes by us now, with the same values.</summary>
    public static IEnumerable<CodeInstruction> OnHit_Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var code = new List<CodeInstruction>(instructions);
        MethodInfo hurt = AccessTools.Method(typeof(LiveMixin), nameof(LiveMixin.TakeDamage));
        List<CodeInstruction> hurts = code.FindAll(i => Equals(i.operand, hurt));
        if (hurts.Count != 1)
        {
            Plugin.LogOnce("steel-fist", "The Prawn Suit's arms work in another way in this game version, so they can still damage a friend's vehicle.");
            return code;
        }
        hurts[0].opcode = OpCodes.Call;
        hurts[0].operand = AccessTools.Method(typeof(SteelFist), nameof(Hurt));
        return code;
    }

    /// <summary>In the place of LiveMixin.TakeDamage. Only runs for the suit you drive yourself.</summary>
    internal static bool Hurt(LiveMixin hit, float damage, Vector3 place, DamageType type, GameObject dealer)
    {
        try
        {
            if (Guard.On && _on.Value && IsFriendly(hit, out byte what) && NitroxBridge.InSession(out _))
            {
                if (type != DamageType.Drill) // A drill makes noise enough by itself.
                {
                    Punched(what, place);
                }
                return false;
            }
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
        return hit.TakeDamage(damage, place, type, dealer);
    }

    /// <summary>Only the hull itself. What clings to it, such as a lava larva, has a health of its own.</summary>
    private static bool IsFriendly(LiveMixin hit, out byte what)
    {
        what = Ship;
        if (hit.TryGetComponent(out Vehicle vehicle))
        {
            what = vehicle is Exosuit ? Suit : Seamoth;
            return true;
        }
        return hit.TryGetComponent(out SubRoot ship) && ship.isCyclops;
    }

    private static void Punched(byte what, Vector3 place)
    {
        Camera eyes = MainCamera.camera;
        if (!eyes || (eyes.transform.position - place).magnitude > _counts || !Counts(what))
        {
            return;
        }
        Clang(what, place, Cockpits.Driven(Player.main) as Exosuit);
        PeerEvents.Send(PeerEvents.SteelFist, what, place, Quaternion.identity);
    }

    private static bool Counts(byte what)
    {
        float now = Time.unscaledTime;
        if (what == Suit)
        {
            return Contact.Count(now);
        }
        if (now < _knockAt)
        {
            return false;
        }
        _knockAt = now + KnockEvery;
        return true;
    }

    private static void Received(ushort sender, byte data, Vector3 position, Quaternion rotation)
    {
        if (_on.Value && data < Paths.Length && Player.main && !WaitScreen.IsWaiting
            && (Player.main.transform.position - position).sqrMagnitude < _heard * _heard && Counts(data))
        {
            Clang(data, position, NitroxBridge.Vehicles.Of(NitroxBridge.FindRemote(sender)) as Exosuit);
        }
    }

    // ---------- Touching ----------

    /// <summary>Called every frame.</summary>
    public static void Tick(Vehicle vehicle)
    {
        float now = Time.unscaledTime;
        if (_bubbles && now >= _bubblesUntil)
        {
            StopBubbles();
        }
        if (!(vehicle is Exosuit mine) || !_on.Value)
        {
            _friend = null;
            return;
        }
        if (now >= _lookAt)
        {
            _lookAt = now + LookEvery;
            _friend = FindFriend(mine);
        }
        if (_friend && Nearest(mine, _friend, out Vector3 place, out float distance) && Contact.Step(now, distance))
        {
            Clang(Suit, place, mine);
            PeerEvents.Send(PeerEvents.SteelFist, Suit, place, Quaternion.identity);
        }
    }

    public static void Reset()
    {
        _friend = null;
        if (_bubbles)
        {
            StopBubbles();
        }
    }

    private static Exosuit FindFriend(Exosuit mine)
    {
        Exosuit nearest = null;
        float best = _around * _around;
        if (!NitroxBridge.InSession(out _))
        {
            return null;
        }
        NitroxBridge.RemotePlayerIds(Friends);
        foreach (ushort id in Friends)
        {
            if (NitroxBridge.Vehicles.Of(NitroxBridge.FindRemote(id)) is Exosuit suit && suit && !ReferenceEquals(suit, mine)
                && (suit.transform.position - mine.transform.position).sqrMagnitude < best)
            {
                best = (suit.transform.position - mine.transform.position).sqrMagnitude;
                nearest = suit;
            }
        }
        return nearest;
    }

    private static bool Nearest(Exosuit mine, Exosuit theirs, out Vector3 place, out float distance)
    {
        place = default;
        distance = float.MaxValue;
        for (int i = 0; i < 4; i++)
        {
            if (Forearm(mine.GetArm(i & 1), out Vector3 elbow, out Vector3 fist) && Forearm(theirs.GetArm(i >> 1), out Vector3 elbow2, out Vector3 fist2))
            {
                float apart = FistContact.Apart(elbow, fist, elbow2, fist2, out Vector3 between);
                if (apart < distance)
                {
                    distance = apart;
                    place = between;
                }
            }
        }
        return distance < float.MaxValue;
    }

    /// <summary>From the elbow to the end of what is on it. The game marks a point near that end on every kind of arm.</summary>
    private static bool Forearm(IExosuitArm arm, out Vector3 elbow, out Vector3 end)
    {
        float further = 0.1f;
        Transform mark = null;
        switch (arm)
        {
            case ExosuitClawArm claw:
                mark = claw.front;
                further = 0.5f; // That is its wrist.
                break;
            case ExosuitDrillArm drill:
                mark = drill.front;
                further = 1f; // Where the bit begins.
                break;
            case ExosuitGrapplingArm hook:
                mark = hook.front;
                break;
            case ExosuitTorpedoArm tubes:
                mark = tubes.siloFirst;
                break;
            case ExosuitPropulsionArm cannon:
                mark = cannon.propulsionCannon ? cannon.propulsionCannon.muzzle : null;
                break;
        }
        elbow = end = default;
        if (!mark || !mark.parent)
        {
            return false;
        }
        elbow = mark.parent.position;
        end = mark.position;
        end += (end - elbow).normalized * further;
        return true;
    }

    // ---------- What you notice ----------

    /// <param name="suit">The one that hit. Its jets lend the bubbles.</param>
    private static void Clang(byte what, Vector3 place, Exosuit suit)
    {
        string path = Paths[what];
        if (!Sounds[what])
        {
            Sounds[what] = GameSounds.Asset(path);
        }
        if (GameSounds.Exists(path))
        {
            FMODUWE.PlayOneShot(Sounds[what], place, what == Suit ? 1f : 0.7f);
        }
        Bubble(suit, place, what == Suit ? _bubblesFor : _bubblesFor / 2f);
        Vehicle mine = Cockpits.Driven(Player.main);
        if (mine && (mine.transform.position - place).sqrMagnitude < _felt * _felt)
        {
            if (what == Suit)
            {
                Haptics.Buzz(Haptics.Hand.Both, 0.16f, 45f, 1f);
            }
            else
            {
                Haptics.Buzz(Haptics.Hand.Both, 0.08f, 70f, 0.5f);
            }
        }
    }

    private static void Bubble(Exosuit suit, Vector3 place, float seconds)
    {
        VFXController jets = suit ? suit.fxcontrol : null;
        if (!jets || jets.emitters == null || jets.emitters.Length == 0 || !jets.emitters[0].fx || place.y > Ocean.GetOceanLevel())
        {
            return;
        }
        if (_bubbles)
        {
            StopBubbles();
        }
        _bubbles = new GameObject("HundoBuddy bubbles").AddComponent<VFXController>();
        _bubbles.transform.position = place;
        _bubbles.emitters = new[]
        {
            new VFXController.VFXEmitter { fx = jets.emitters[0].fx, spawnOnPlay = true, parented = false, eulerOffset = Upwards },
        };
        _bubbles.Play(0);
        _bubblesUntil = Time.unscaledTime + seconds;
    }

    private static void StopBubbles()
    {
        _bubbles.StopAndDestroy(0, _bubblesGone); // Those on their way still rise.
        UnityEngine.Object.Destroy(_bubbles.gameObject);
        _bubbles = null;
    }
}

/// <summary>
/// Decides when the arms of two suits meet: they come together, and have to part before it counts again. Two suits that
/// stand arm in arm don't rattle. Only sums, so it can be tested.
/// </summary>
internal sealed class FistContact
{
    internal const float Touching = 0.55f; // Metres between the middles of two forearms. Each is about that thick.
    internal const float Parted = 0.95f;
    internal const float Slowest = 0.4f;   // Metres per second towards each other.
    internal const float Quiet = 0.7f;     // Seconds. A claw needs one for the next punch.

    private const float Fastest = 30f;     // A suit was moved, for example by a lift of the net.
    private const float SpeedTime = 0.05f, Forget = 0.25f;

    private bool _armed;
    private float _at = float.NegativeInfinity, _distance, _speed;
    private float _countedAt = float.NegativeInfinity;

    /// <summary>Once per frame while two suits are near each other. True when their arms meet.</summary>
    public bool Step(float now, float distance)
    {
        float seconds = now - _at, speed = seconds > 0f ? (_distance - distance) / seconds : 0f;
        if (seconds > Forget || Math.Abs(speed) > Fastest)
        {
            _armed = false; // Arms that show up crossed haven't met.
            _speed = 0f;
        }
        else
        {
            _speed += (speed - _speed) * (1f - (float)Math.Exp(-seconds / SpeedTime));
        }
        _at = now;
        _distance = distance;
        if (distance > Parted)
        {
            _armed = true;
        }
        if (distance > Touching || !_armed)
        {
            return false;
        }
        _armed = false;
        return _speed > Slowest && Count(now);
    }

    /// <summary>A meeting that something else noticed: a punch, or the friend's game. False when it is still the last one.</summary>
    public bool Count(float now)
    {
        if (now - _countedAt < Quiet)
        {
            return false;
        }
        _countedAt = now;
        _armed = false;
        return true;
    }

    /// <summary>How far two straight arms are from each other, and the place in the middle between them.</summary>
    internal static float Apart(Vector3 from, Vector3 to, Vector3 from2, Vector3 to2, out Vector3 between)
    {
        Vector3 along = to - from, along2 = to2 - from2, gap = from - from2;
        float a = Vector3.Dot(along, along), e = Vector3.Dot(along2, along2), b = Vector3.Dot(along, along2);
        float c = Vector3.Dot(along, gap), f = Vector3.Dot(along2, gap), slant = a * e - b * b;
        // The nearest point on the first arm if the second one had no ends, then the nearest to that on the second, and back.
        float s = slant > 1e-6f ? Mathf.Clamp01((b * f - c * e) / slant) : 0f;
        float t = e > 1e-6f ? Mathf.Clamp01((b * s + f) / e) : 0f;
        s = a > 1e-6f ? Mathf.Clamp01((b * t - c) / a) : 0f;
        Vector3 point = from + along * s, point2 = from2 + along2 * t;
        between = (point + point2) * 0.5f;
        return (point - point2).magnitude;
    }
}
