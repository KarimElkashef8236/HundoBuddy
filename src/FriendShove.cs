using System;
using System.Collections.Generic;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// The repulsion cannon gives a friend a shove, out in the water.
///
/// The cannon only knows how to throw things, and a friend's body on your screen is a picture of somebody whose own game
/// decides where they are. So the blast leaves that picture alone (see CannonFixes) and tells their game instead. That one
/// looks whether it suits them, and pushes them itself through the speed of their ordinary swimming: terrain and hulls
/// stop them as always, it starts softly, it has a top speed, and it never touches their view or their health.
/// </summary>
internal static class FriendShove
{
    // What a Shove message says. Never change a number: older versions know them.
    private const byte Push = 0, Felt = 1, SwitchedOff = 2;

    private const string Bubbles = "event:/player/bubbles"; // Nitrox passes this one on, so you both hear it.
    private const float OncePerBlast = 0.3f; // Seconds. One blast can hit several parts of the same friend.
    private const float NoteEvery = 60f;

    private static readonly HookGuard Guard = new("shoving a friend");
    private static readonly List<ushort> Friends = new();
    private static readonly Dictionary<ushort, float> ShotAt = new();
    private static readonly HashSet<ushort> Refused = new(); // Said once.

    private static Vector3 _way;
    private static float _strength, _for = float.PositiveInfinity; // How long the push already lasts, in physics time.
    private static float _nextShove, _nextNote;
    private static int _checkedIn;
    private static FMODAsset _sound;

    /// <summary>Whether somebody's shove is moving you right now.</summary>
    internal static bool Moving => _for < ShoveRules.Lasts;

    public static void Register()
    {
        Hooks.Add(Hooks.Game, "UnderwaterMotor", "UpdateMove", typeof(FriendShove), postfix: nameof(Move_Postfix));
        PeerEvents.Listen(PeerEvents.Shove, Received);
    }

    // ---------- You shoot ----------

    /// <summary>Your repulsion cannon hit the body of a friend. Called for every part of them that it hit.</summary>
    /// <param name="velocity">Where the game would have thrown them. Zero when you stand right in front of them.</param>
    public static void Blasted(GameObject body, Vector3 velocity)
    {
        if (!Playtime.ShoveFriends.Value || !Guard.On)
        {
            return;
        }
        try
        {
            Shoot(body, velocity);
        }
        catch (Exception e)
        {
            Guard.Failed(e); // Not a fault of the cannon's: its own repairs have to go on.
        }
    }

    private static void Shoot(GameObject body, Vector3 velocity)
    {
        Camera camera = MainCamera.camera;
        if (!camera)
        {
            return;
        }
        NitroxBridge.RemotePlayerIds(Friends);
        foreach (ushort id in Friends)
        {
            object friend = NitroxBridge.FindRemote(id);
            if (NitroxBridge.BodyOf(friend) != body)
            {
                continue;
            }
            float now = Time.unscaledTime;
            if (NitroxBridge.InVehicleOrChair(friend) || (ShotAt.TryGetValue(id, out float last) && now - last < OncePerBlast))
            {
                return;
            }
            ShotAt[id] = now;
            Transform eyes = camera.transform;
            float strength = ShoveRules.Strength(Vector3.Distance(eyes.position, body.transform.position));
            Vector3 way = ShoveRules.Way(velocity, body.transform.position - eyes.position, eyes.forward);
            if (strength > 0f)
            {
                PeerEvents.Send(PeerEvents.Shove, Push, new Vector3(id, strength, 0f), new Quaternion(way.x, way.y, way.z, 0f));
            }
            return;
        }
    }

    // ---------- You are shoved ----------

    private static void Received(ushort sender, byte data, Vector3 position, Quaternion rotation)
    {
        if (!NitroxBridge.InSession(out ushort me) || Mathf.RoundToInt(position.x) != me)
        {
            return; // Meant for somebody else.
        }
        switch (data)
        {
            case Push:
                Shoved(sender, position.y, new Vector3(rotation.x, rotation.y, rotation.z));
                break;
            case Felt:
                Haptics.Buzz(Haptics.Hand.Right, 0.12f, 50f, 0.7f, 0.1f); // The cannon is in this hand.
                break;
            case SwitchedOff when Refused.Add(sender):
                GameMessages.Show($"{NitroxBridge.NameOf(NitroxBridge.FindRemote(sender), sender)} has shoving switched off.",
                    logged: "A friend has shoving switched off.");
                break;
        }
    }

    private static void Shoved(ushort sender, float strength, Vector3 way)
    {
        if (!Playtime.ShoveFriends.Value)
        {
            Answer(sender, SwitchedOff);
            return;
        }
        float now = Time.unscaledTime;
        if (!Guard.On || now < _nextShove || !CanBeShoved() || !ShoveRules.IsSound(strength, way))
        {
            return;
        }
        _nextShove = now + ShoveRules.Pause;
        _way = way.normalized;
        _strength = Mathf.Clamp01(strength);
        _checkedIn = Time.frameCount;
        _for = 0f;
        Haptics.Buzz(Haptics.Hand.Both, 0.25f, 45f, Mathf.Lerp(0.5f, 1f, _strength));
        if (!_sound)
        {
            _sound = GameSounds.Asset(Bubbles);
        }
        FMODUWE.PlayOneShot(_sound, Player.main.transform.position, 1f);
        Answer(sender, Felt);
        if (now >= _nextNote)
        {
            _nextNote = now + NoteEvery;
            GameMessages.Show($"{NitroxBridge.NameOf(NitroxBridge.FindRemote(sender), sender)} gave you a shove.",
                logged: "A friend gave you a shove.");
        }
    }

    private static void Answer(ushort to, byte what) =>
        PeerEvents.Send(PeerEvents.Shove, what, new Vector3(to, 0f, 0f), Quaternion.identity);

    /// <summary>
    /// Only while you swim about freely. Not when you hold on to something, or it would tear you off it, not while you read
    /// a menu or your PDA, and not when your air is low: then nobody should be in your way.
    /// </summary>
    internal static bool CanBeShoved()
    {
        Player player = Player.main;
        return player && player.motorMode is Player.MotorMode.Dive or Player.MotorMode.Seaglide
            && player.GetMode() == Player.Mode.Normal && !player.cinematicModeActive && player.IsUnderwaterForSwimming()
            && !player.currentSub && !player.currentEscapePod && !player.currentMountedVehicle && player.IsAlive()
            && !WaitScreen.IsWaiting && HelmControls.HandsFree()
            && !HandDesk.Has(0) && !HandDesk.Has(1) && !GlideTow.Holds(0) && !GlideTow.Holds(1)
            && player.GetOxygenAvailable() > TroubleWatch.LowAirBelow(player.GetOxygenCapacity());
    }

    /// <summary>Called every frame.</summary>
    public static void Tick()
    {
        if (!Moving)
        {
            return;
        }
        if (CanBeShoved())
        {
            _checkedIn = Time.frameCount;
        }
        else
        {
            _for = float.PositiveInfinity;
        }
    }

    // Postfix on UnderwaterMotor.UpdateMove(), one physics step of your own swimming.
    public static void Move_Postfix(UnderwaterMotor __instance, ref Vector3 __result)
    {
        if (!Moving || !Guard.On)
        {
            return;
        }
        try
        {
            Rigidbody body = __instance.rb;
            if (body.isKinematic || Time.frameCount - _checkedIn > 2)
            {
                _for = float.PositiveInfinity; // Never pushed without being watched.
                return;
            }
            Vector3 speed = ShoveRules.Pushed(body.velocity, _way, _strength, _for, Time.deltaTime);
            if (speed.y > 0f)
            {
                speed.y *= GlideRope.Rise(body.position.y, Player.main.GetWaterLevel()); // Nobody is shot out of the water.
            }
            _for += Time.deltaTime;
            body.velocity = speed;
            __instance.vel = __result = speed;
        }
        catch (Exception e)
        {
            _for = float.PositiveInfinity;
            Guard.Failed(e);
        }
    }

    /// <summary>The session ended.</summary>
    public static void Reset()
    {
        _for = float.PositiveInfinity;
        _nextShove = 0f;
        ShotAt.Clear();
        Refused.Clear();
    }
}

/// <summary>The sums of a shove, without the game around them so that they can be tested.</summary>
internal static class ShoveRules
{
    // Not constants, so they can be tried out while the game runs.
    internal static float TopSpeed = 6f;     // Metres per second. A little faster than swimming with good fins.
    internal static float Gain = 22f;        // Metres per second, per second, once the soft start is over.
    internal static float Lasts = 0.45f;     // Seconds of pushing. After that the water slows you down, as always.
    internal static float SoftStart = 0.2f;  // Seconds.
    internal static float Pause = 3f;        // Seconds between two shoves.
    internal static float FullTo = 5f, FadesTo = 30f, Weakest = 0.3f;

    /// <summary>How hard, 0 to 1. Nothing beyond the last distance.</summary>
    internal static float Strength(float distance) =>
        distance > FadesTo ? 0f : Mathf.Lerp(1f, Weakest, (distance - FullTo) / (FadesTo - FullTo));

    /// <summary>
    /// Which way they go: where the blast throws things. That is nothing when they are too near for the game to say where
    /// it hit them. Then away from you, and if you are inside each other, straight ahead.
    /// </summary>
    internal static Vector3 Way(Vector3 thrown, Vector3 toThem, Vector3 ahead) =>
        thrown.sqrMagnitude > 0.01f ? thrown.normalized : toThem.sqrMagnitude > 0.01f ? toThem.normalized : ahead;

    /// <summary>Whether what arrived makes sense.</summary>
    internal static bool IsSound(float strength, Vector3 way) => strength > 0f && way.sqrMagnitude is > 0.25f and < 4f;

    /// <summary>
    /// Your speed after one more physics step. It only ever adds speed in the direction of the shove, and only as long as
    /// you are slower than the top speed in that direction, so being fast already makes nobody faster.
    /// </summary>
    /// <param name="since">How long the push already lasts.</param>
    internal static Vector3 Pushed(Vector3 speed, Vector3 way, float strength, float since, float dt)
    {
        float missing = TopSpeed * strength - Vector3.Dot(speed, way);
        if (missing <= 0f || since >= Lasts)
        {
            return speed;
        }
        float soft = Mathf.Clamp01((since + dt) / SoftStart);
        return speed + way * Mathf.Min(missing, Gain * strength * soft * dt);
    }
}
