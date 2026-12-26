using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Water skiing: shoot the hook of the Prawn Suit into the Cyclops and let it tow you.
///
/// In the game, that hook pulls the suit against the ship as hard as it can, and pulls the ship towards the suit. With two
/// players the ship is moved by your friend's game, so it doesn't budge in yours, but the copy of your hook in his game
/// caught the ship as well and pulled at it. Now a hook in a living Cyclops is a rope. Only the suit is pulled, only in
/// your own game, and softly (see ShipRopeRules). The hook stays at its place on the hull in both games. Hooks in anything
/// else work as ever.
///
/// The trigger holds the rope, as the game has it. The left stick makes it shorter and longer. Bumping lightly into the
/// ship does no damage while you are on the rope: the game goes by how fast you are, not by how fast you hit, and behind a
/// fast ship every touch would be a crash.
/// </summary>
internal static class ShipRope
{
    private const float RepeatEvery = 2f, Forget = 5f, PeaceEvery = 0.1f, NoteEvery = 60f, AfterMenu = 0.25f;
    private const float Longest = 60f; // Metres. No place on a ship is further from its middle.

    private sealed class Line
    {
        public ushort Friend;
        public bool Mine, Right, Peace;
        public ExosuitGrapplingArm Arm;
        public GrapplingHook Hook;
        public Exosuit Suit;
        public HangThing Ship;
        public readonly HangMotion Moves = new(); // The suit's.
        public Vector3 Place;                     // Of the hook, in the axes of the ship.
        public Quaternion Turn;
        public float Length, Pull, Reel, Marked, HeardAt, NextPeace;
        public float MenuAt = -1f;                // When a menu was last open. Below zero, that is settled.
        public DealDamageOnImpact SuitBumps, ShipBumps;
    }

    private static readonly HookGuard Guard = new("the rope between the Prawn Suit and the Cyclops");
    private static readonly List<Line> Lines = new();
    private static readonly HashSet<GrapplingHook> Foreign = new(); // Flying hooks from other players' suits.
    private static readonly Dictionary<ushort, float> Noted = new();

    private static AccessTools.FieldRef<GrapplingHook, FixedJoint> _joint;
    private static AccessTools.FieldRef<GrapplingHook, bool> _static;
    private static AccessTools.FieldRef<GrapplingHook, Collider> _caught;
    private static ConfigEntry<bool> _on;
    private static float _nextRepeat;
    private static bool _explained;

    public static void Bind(ConfigFile config) => _on = config.Bind("Vehicles", "WaterSkiing", true,
        "Shoot the grappling hook of the Prawn Suit into the Cyclops, and it tows you on a rope. Left stick forward makes the rope "
        + "shorter, back makes it longer. Let go of the trigger to end it. Off, the hook pulls you against the ship as in the game.");

    public static void Register()
    {
        try
        {
            _joint = AccessTools.FieldRefAccess<GrapplingHook, FixedJoint>("fixedJoint");
            _static = AccessTools.FieldRefAccess<GrapplingHook, bool>("staticAttached");
            _caught = AccessTools.FieldRefAccess<GrapplingHook, Collider>("attachedCollider");
        }
        catch (Exception e)
        {
            Plugin.Log.LogWarning($"The Cyclops can't tow a Prawn Suit in this version of the game: {e.Message}");
            return;
        }
        PeerEvents.Listen(PeerEvents.Ski, Received);
        Hooks.Add(Hooks.Game, "ExosuitGrapplingArm", "FixedUpdate", typeof(ShipRope), prefix: nameof(Arm_Prefix));
        Hooks.Add(Hooks.Game, "GrapplingHook", "OnCollisionEnter", typeof(ShipRope), prefix: nameof(Hit_Prefix));
        if (Hooks.SubmersedVr)
        {
            Hooks.Add(Hooks.Submersed, "SubmersedVR.ExosuitGrapplingActiveArmHaptics", "Postfix", typeof(ShipRope),
                prefix: nameof(Buzz_Prefix));
        }
    }

    private static Line Of(ExosuitGrapplingArm arm)
    {
        foreach (Line line in Lines)
        {
            if (ReferenceEquals(line.Arm, arm))
            {
                return line;
            }
        }
        return null;
    }

    // ---------- Hooks ----------

    // Prefix on ExosuitGrapplingArm.FixedUpdate(), which pulls suit and ship together. Nitrox sends where the hook is
    // after it, also when this one has done the work.
    public static bool Arm_Prefix(ExosuitGrapplingArm __instance, GrapplingHook ___hook, Exosuit ___exosuit)
    {
        if (!Guard.On || !___hook || !___exosuit)
        {
            return true;
        }
        try
        {
            bool mine = ___exosuit.GetPilotingMode();
            if (!mine && ___hook.flying)
            {
                Foreign.Add(___hook);
            }
            else if (Foreign.Count > 0)
            {
                Foreign.Remove(___hook);
            }
            Line line = Of(__instance);
            if (line == null && mine && ___hook.attached)
            {
                line = Catch(__instance, ___hook, ___exosuit);
            }
            if (line == null)
            {
                return true;
            }
            if (!Holds(line))
            {
                Finish(line);
                return true;
            }
            __instance.grapplingLoopSound.Play();
            __instance.rope.SetIsHooked();
            if (line.Mine)
            {
                Tow(line, Time.deltaTime);
            }
            return false;
        }
        catch (Exception e)
        {
            Guard.Failed(e);
            return true;
        }
    }

    // Prefix on GrapplingHook.OnCollisionEnter(Collision). The hook of a friend's suit is a copy, and his game says what it
    // holds. If the copy took hold of the ship by itself, it would pull at the ship you are steering.
    public static bool Hit_Prefix(GrapplingHook __instance, Collision __0)
    {
        if (!Guard.On || !Foreign.Contains(__instance) || !__0.rigidbody || !__0.rigidbody.TryGetComponent(out SubRoot ship)
            || !ship.isCyclops)
        {
            return true;
        }
        __instance.collision.enabled = false; // Until it is shot again. Nor should it push.
        return false;
    }

    // Prefix on SubmersedVR's own postfix, which shakes the controller most of the time while the hook holds something.
    // That is fine for a moment, but not for a long ride.
    public static bool Buzz_Prefix(ExosuitGrapplingArm __0) => !Guard.On || Of(__0) == null;

    // ---------- Your own rope ----------

    private static Line Catch(ExosuitGrapplingArm arm, GrapplingHook hook, Exosuit suit)
    {
        Collider part = _caught(hook);
        if (!_on.Value || !part || !part.attachedRigidbody || !part.attachedRigidbody.TryGetComponent(out SubRoot _)
            || !NitroxBridge.InSession(out _))
        {
            return null;
        }
        HangThing ship = HangThing.Of(part.attachedRigidbody);
        if (ship is not { Kind: HangKind.Hull })
        {
            return null;
        }
        var line = new Line
        {
            Mine = true,
            Right = ReferenceEquals(suit.GetArm(1), arm),
            Arm = arm,
            Hook = hook,
            Suit = suit,
            Ship = ship,
            Place = ship.FromWorld(hook.transform.position),
            Turn = Quaternion.Inverse(ship.Rotation) * hook.transform.rotation,
        };
        // Held by a joint, the hook would pull at the ship. So it counts as being stuck in a rock, and is moved along.
        if (_joint(hook))
        {
            JointHelper.Disconnect(_joint(hook), destroyHelper: true);
            _joint(hook) = null;
        }
        _static(hook) = true;
        MainGameController.Instance?.DeregisterHighFixedTimestepBehavior(hook);
        UWE.Utils.SetIsKinematicAndUpdateInterpolation(hook.rb, isKinematic: true);
        hook.collision.enabled = false;
        line.Length = Mathf.Clamp(Vector3.Distance(hook.transform.position, Middle(suit)), ShipRopeRules.Shortest, ShipRopeRules.Longest);
        line.Marked = line.Length;
        Begin(line);
        Say(line, on: true);
        _nextRepeat = Time.unscaledTime + RepeatEvery;
        if (!_explained)
        {
            _explained = true;
            GameMessages.Show(Hooks.SubmersedVr
                ? "Left stick forward: shorter rope. Back: longer. Let go of the trigger to end it."
                : "Walk forward: shorter rope. Back: longer. Let go of the button to end it.");
        }
        return line;
    }

    /// <summary>The shoulders of the suit. Not the arm, which swings about.</summary>
    private static Vector3 Middle(Exosuit suit) => suit.transform.position + Vector3.up;

    /// <summary>One step of the physics.</summary>
    private static void Tow(Line line, float time)
    {
        Rigidbody body = line.Suit.useRigidbody;
        HangMotion ship = line.Ship.Motion;
        if (!ship.Sure || body.isKinematic)
        {
            return;
        }
        Vector3 rope = ship.At(line.Place, Time.fixedTime) - (body.position + Vector3.up);
        float distance = rope.magnitude;
        if (distance - line.Length > ShipRopeRules.Slips)
        {
            Drop(line, "The rope slipped off the Cyclops.");
            return;
        }
        float stick = HelmControls.HandsFree() ? GameInput.GetMoveDirection().z : 0f;
        line.Reel = ShipRopeRules.ReelSpeed(stick, line.Reel, time);
        line.Length = ShipRopeRules.NewLength(line.Length, distance, line.Reel, time);
        if (Mathf.Abs(line.Length - line.Marked) >= 1f)
        {
            line.Marked = line.Length;
            Haptics.Buzz(line.Right ? Haptics.Hand.Right : Haptics.Hand.Left, 0.02f, 150f, 0.35f);
        }
        bool slack = line.Pull <= 0f;
        Vector3 force = ShipRopeRules.Force(rope, body.velocity, ship.SpeedAt(line.Place), line.Length, body.drag, ref line.Pull, time);
        if (slack && line.Pull > 0f)
        {
            Haptics.Buzz(line.Right ? Haptics.Hand.Right : Haptics.Hand.Left, 0.12f, 50f, 0.6f);
        }
        if (!line.Suit.IsUnderwater())
        {
            force.y = Mathf.Min(force.y, 0f); // It pulls you across the water, not into the air. The game does the same.
        }
        body.AddForce(force, ForceMode.Acceleration);
    }

    private static void Drop(Line line, string why)
    {
        End(line);
        ((IExosuitArm)line.Arm).ResetArm(); // Nitrox tells the others.
        if (why != null)
        {
            GameMessages.Show(why);
        }
    }

    /// <summary>It can't go on: the ship is gone, the suit has docked or its pilot has left, or nothing more is heard.</summary>
    private static void Finish(Line line)
    {
        if (line.Mine && line.Arm && line.Hook && !line.Hook.transform.parent)
        {
            Drop(line, null);
        }
        else
        {
            End(line);
        }
    }

    /// <summary>
    /// Whether you let go of the trigger while a menu or the PDA was open. The game doesn't look at the triggers then, and
    /// the ship would tow you on and on. Just after it closes, the game says that no button is held, so this waits a bit.
    /// </summary>
    private static bool LetGoInMenu(Line line, float now)
    {
        if (!HelmControls.HandsFree())
        {
            line.MenuAt = now;
            return false;
        }
        if (line.MenuAt < 0f || now - line.MenuAt < AfterMenu)
        {
            return false;
        }
        line.MenuAt = -1f;
        return !GameInput.GetButtonHeld(line.Right ? GameInput.Button.RightHand : GameInput.Button.LeftHand);
    }

    // ---------- Both games ----------

    private static bool Holds(Line line) =>
        line.Arm && line.Hook && line.Suit && line.Ship.IsThere && !line.Hook.transform.parent && !line.Suit.docked
        && (line.Mine ? line.Hook.attached && line.Suit.GetPilotingMode() : Time.unscaledTime - line.HeardAt < Forget);

    private static void Begin(Line line)
    {
        line.SuitBumps = line.Suit.GetComponent<DealDamageOnImpact>();
        line.ShipBumps = line.Ship.Body.GetComponent<DealDamageOnImpact>();
        Lines.Add(line);
    }

    private static void End(Line line)
    {
        if (Lines.Remove(line))
        {
            KeepPeace(line, false);
            if (line.Mine)
            {
                Say(line, on: false);
            }
        }
    }

    // While there is peace, it is made anew every time: VehicleLaunch has its own, and ends both when it is through.
    private static void KeepPeace(Line line, bool peace)
    {
        if (!peace && !line.Peace)
        {
            return;
        }
        line.Peace = peace;
        GameObject ship = line.Ship.Body ? line.Ship.Body.gameObject : null, suit = line.Suit ? line.Suit.gameObject : null;
        if (line.SuitBumps && ship)
        {
            if (peace)
            {
                line.SuitBumps.AddException(ship);
            }
            else
            {
                line.SuitBumps.RemoveException(ship);
            }
        }
        if (line.ShipBumps && suit)
        {
            if (peace)
            {
                line.ShipBumps.AddException(suit);
            }
            else
            {
                line.ShipBumps.RemoveException(suit);
            }
        }
    }

    /// <summary>Called once per frame, when everything is where it will be drawn, and before the rope is.</summary>
    public static void Place()
    {
        for (int i = Lines.Count - 1; i >= 0; i--)
        {
            Line line = Lines[i];
            if (!Holds(line))
            {
                Finish(line);
                continue;
            }
            line.Ship.Look();
            line.Moves.See(line.Suit.transform.position, line.Suit.transform.rotation, Time.time);
            line.Hook.transform.SetPositionAndRotation(line.Ship.ToWorld(line.Place), line.Ship.Rotation * line.Turn);
            if (Time.unscaledTime >= line.NextPeace)
            {
                line.NextPeace = Time.unscaledTime + PeaceEvery;
                Vector3 beside = line.Ship.FromWorld(line.Suit.transform.position);
                float bump = (line.Moves.Speed - line.Ship.Motion.SpeedAt(beside)).magnitude;
                KeepPeace(line, bump < ShipRopeRules.LightBump);
            }
        }
    }

    /// <summary>Called every frame.</summary>
    public static void Tick()
    {
        if (Lines.Count == 0)
        {
            return;
        }
        float now = Time.unscaledTime;
        bool say = now >= _nextRepeat;
        if (say)
        {
            _nextRepeat = now + RepeatEvery;
        }
        for (int i = Lines.Count - 1; i >= 0; i--)
        {
            Line line = Lines[i];
            if (!line.Mine || !Holds(line))
            {
                continue;
            }
            if (LetGoInMenu(line, now))
            {
                Drop(line, null);
            }
            else if (say)
            {
                Say(line, on: true);
            }
        }
    }

    // ---------- Messages ----------

    private static void Say(Line line, bool on)
    {
        if (line.Ship.Id != Guid.Empty)
        {
            Vector3 ship = ShipId.Pack(ShipId.From(line.Ship.Id), 0);
            PeerEvents.Send(PeerEvents.Ski, Pack(on, line.Right), line.Place, new Quaternion(ship.x, ship.y, ship.z, line.Length));
        }
    }

    internal static byte Pack(bool on, bool right) => (byte)((on ? 1 : 0) | (right ? 2 : 0));

    internal static void Unpack(byte data, out bool on, out bool right)
    {
        on = (data & 1) != 0;
        right = (data & 2) != 0;
    }

    private static void Received(ushort sender, byte data, Vector3 position, Quaternion rotation)
    {
        Unpack(data, out bool on, out bool right);
        Line line = null;
        foreach (Line other in Lines)
        {
            if (!other.Mine && other.Friend == sender && other.Right == right)
            {
                line = other;
            }
        }
        if (!on || !Guard.On)
        {
            if (line != null)
            {
                End(line);
            }
            return;
        }
        if (line != null)
        {
            line.HeardAt = Time.unscaledTime;
            return;
        }
        if (position.sqrMagnitude > Longest * Longest || !ShipId.Unpack(new Vector3(rotation.x, rotation.y, rotation.z), out long id, out _)
            || NitroxBridge.Vehicles.Of(NitroxBridge.FindRemote(sender)) is not Exosuit suit || !suit
            || suit.GetArm(right ? 1 : 0) is not ExosuitGrapplingArm arm || Find(id) is not HangThing ship)
        {
            return; // Not here yet. They say it again.
        }
        var hook = arm.rope && arm.rope.attachPoint ? arm.rope.attachPoint.GetComponent<GrapplingHook>() : null;
        if (!hook)
        {
            return;
        }
        // It stays a flying hook, or Nitrox's messages about it would be about a hook that can't be moved.
        if (hook.transform.parent)
        {
            hook.transform.parent = null; // You joined while they were at it.
            hook.SetFlying(isFlying: true);
        }
        if (!arm.rope.isHooked && !arm.rope.isLaunching)
        {
            arm.rope.LaunchHook(ShipRopeRules.Longest);
        }
        if (_joint(hook))
        {
            JointHelper.Disconnect(_joint(hook), destroyHelper: true);
            _joint(hook) = null;
        }
        hook.collision.enabled = false;
        line = new Line
        {
            Friend = sender,
            Right = right,
            Arm = arm,
            Hook = hook,
            Suit = suit,
            Ship = ship,
            Place = position,
            Turn = Quaternion.Inverse(ship.Rotation) * hook.transform.rotation,
            HeardAt = Time.unscaledTime,
        };
        Begin(line);
        if (ship.IsMine(Player.main))
        {
            Notice(sender);
        }
    }

    private static HangThing Find(long id)
    {
        foreach (SubRoot ship in UnityEngine.Object.FindObjectsOfType<SubRoot>()) // Only when a rope is new.
        {
            if (ShipHome.IsLivingShip(ship) && ShipId.Of(ship) == id)
            {
                return HangThing.Of(ship.GetComponent<Rigidbody>());
            }
        }
        return null;
    }

    private static void Notice(ushort friend)
    {
        Haptics.Buzz(Haptics.Hand.Both, 0.15f, 40f, 0.7f);
        if (Noted.TryGetValue(friend, out float at) && Time.unscaledTime - at < NoteEvery)
        {
            return;
        }
        Noted[friend] = Time.unscaledTime;
        GameMessages.Show($"{NitroxBridge.NameOf(NitroxBridge.FindRemote(friend), friend)} is water skiing behind the Cyclops.",
            logged: "A friend is water skiing behind the Cyclops.");
    }

    /// <summary>The session ended.</summary>
    public static void Reset()
    {
        for (int i = Lines.Count - 1; i >= 0; i--)
        {
            KeepPeace(Lines[i], false);
        }
        Lines.Clear();
        Foreign.Clear();
        Noted.Clear();
        _explained = false;
    }
}
