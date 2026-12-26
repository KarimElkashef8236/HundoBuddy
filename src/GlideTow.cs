using System;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Hop on: close your empty hand on the back or shoulder of a friend who holds a Seaglide, and it pulls you both.
///
/// Only your own game moves you, and only through the speed of your ordinary swimming, once per physics step, right
/// after the game has worked it out. So terrain and hulls stop you as always, and where the game doesn't let you swim,
/// nothing pulls either. Your friend's game does nothing for it, so they don't need HundoBuddy; with it, they feel a tug.
///
/// It is over at once when your hand opens. It also ends when you are held up by something, when the friend is too far
/// away, puts the Seaglide away or goes inside, and when anything else happens to you: a creature, a cutscene, death.
/// </summary>
internal static class GlideTow
{
    private const byte LetsGo = 0, HoldsOn = 1;
    private const float Nearby = 3f;         // Only then the grips are looked at.
    internal const float TooFar = 6f;        // Metres. Only a wall between you or a jump gets you there; see the tests.
    private const float HeldUp = 0.25f;      // Seconds against something solid.
    private const float SteadyTime = 0.1f;   // Seconds, for the friend's speed.
    private const float Under = 0.4f;        // Metres below the surface.
    private const float Jump = 30f;          // Metres per second. Faster, they were moved.
    private const float NoteEvery = 60f;
    private const int MaxFailures = 5;

    // Not constants, so they can be tried out while the game runs.
    private static float _reach = 0.42f;     // From your wrist to the middle of their chest: back, shoulders and tank.
    private static float _reachHand = 0.2f;  // From your wrist to the palm of their free hand.
    private static float _above = 0.4f;      // You hang this far above them, not in their legs.

    private static readonly bool[] Closed = { true, true }; // Left and right. Only closing it nearby counts.
    private static GlideFriends.Friend _friend;
    private static int _hand, _checkedIn;    // The frame in which Tick last found everything in order.
    private static Vector3 _place, _speed, _ahead; // Where they are, how fast, and which way from you they belong.
    private static float _heldUp, _nextNote;
    private static bool _explained;
    private static int _failures;

    /// <summary>Holding on takes a hand that can close, so it needs SubmersedVR. Being held on to doesn't.</summary>
    public static void Register()
    {
        PeerEvents.Listen(PeerEvents.Tow, Received);
        if (Hooks.SubmersedVr)
        {
            Hooks.Add(Hooks.Game, "UnderwaterMotor", "UpdateMove", typeof(GlideTow),
                prefix: nameof(Move_Prefix), postfix: nameof(Move_Postfix));
        }
    }

    /// <summary>Whether this hand holds on to a friend. 0 left, 1 right.</summary>
    public static bool Holds(int hand) => _friend != null && _hand == hand;

    /// <summary>Whether this friend's Seaglide pulls you, or would if this hand closed now.</summary>
    public static bool Wants(int hand, ushort friend)
    {
        if (_friend != null)
        {
            return _friend.Id == friend;
        }
        Player player = Player.main;
        if (!Hooks.SubmersedVr || _failures > MaxFailures || !GlideTogether.HoldOn.Value || !player || !CanBePulled(player))
        {
            return false;
        }
        GlideFriends.Friend near = Nearest(player.transform.position);
        return near != null && near.Id == friend && Touches(hand, near);
    }

    /// <summary>Called every frame.</summary>
    public static void Tick(float now)
    {
        if (!Hooks.SubmersedVr || _failures > MaxFailures || (_friend == null && GlideFriends.All.Count == 0))
        {
            return;
        }
        try
        {
            Player player = Player.main;
            bool able = GlideTogether.HoldOn.Value && player && CanBePulled(player);
            if (_friend != null)
            {
                Follow(able, player);
                return;
            }
            GlideFriends.Friend near = able ? Nearest(player.transform.position) : null;
            if (near == null || !HelmWheelInput.Ready())
            {
                Closed[0] = Closed[1] = true;
                return;
            }
            for (int hand = 0; hand < 2; hand++)
            {
                bool closed = HelmWheelInput.Closed(hand);
                if (closed && !Closed[hand] && _friend == null && IsFree(hand, player) && Touches(hand, near))
                {
                    HoldOn(near, hand, player.transform.position);
                }
                Closed[hand] = closed;
            }
        }
        catch (Exception e)
        {
            Failed(e);
        }
    }

    /// <summary>Whether you are swimming with nothing else going on.</summary>
    private static bool CanBePulled(Player player) =>
        player.motorMode == Player.MotorMode.Dive && player.GetMode() == Player.Mode.Normal && !player.cinematicModeActive
        && !player.currentSub && !player.currentEscapePod && !player.currentMountedVehicle && player.IsAlive() && !WaitScreen.IsWaiting;

    private static GlideFriends.Friend Nearest(Vector3 me)
    {
        GlideFriends.Friend nearest = null;
        float best = Nearby * Nearby;
        foreach (GlideFriends.Friend friend in GlideFriends.All)
        {
            if (friend.Swims && friend.Body && friend.Chest && friend.Holds)
            {
                float distance = (friend.Body.transform.position - me).sqrMagnitude;
                if (distance < best)
                {
                    best = distance;
                    nearest = friend;
                }
            }
        }
        return nearest;
    }

    private static bool IsFree(int hand, Player player)
    {
        if (HandDesk.Busy(hand))
        {
            return false;
        }
        if (hand == 0)
        {
            PDA pda = player.GetPDA();
            return !(pda && pda.isOpen);
        }
        return Inventory.main && Inventory.main.GetHeld() == null;
    }

    private static bool Touches(int hand, GlideFriends.Friend friend)
    {
        if (!HandSync.LocalHands(out Transform left, out Transform right))
        {
            return false;
        }
        Vector3 mine = (hand == 0 ? left : right).position;
        if ((friend.Chest.position - mine).sqrMagnitude < _reach * _reach)
        {
            return true;
        }
        return HandSync.DrawnHands.TryGetValue(friend.Id, out RemoteVrHands theirs) && theirs && theirs.TryPalm(true, out Vector3 palm)
            && (palm - mine).sqrMagnitude < _reachHand * _reachHand;
    }

    private static void HoldOn(GlideFriends.Friend friend, int hand, Vector3 me)
    {
        _friend = friend;
        _hand = hand;
        _place = friend.Body.transform.position;
        _speed = Vector3.zero;
        Vector3 way = ToFriend(me);
        _ahead = way.sqrMagnitude > 0.01f ? way.normalized : Vector3.forward;
        _heldUp = 0f;
        _checkedIn = Time.frameCount;
        Haptics.Buzz((Haptics.Hand)hand, 0.1f, 50f, 0.7f);
        PeerEvents.Send(PeerEvents.Tow, HoldsOn, new Vector3(friend.Id, 0f, 0f), Quaternion.identity);
        if (!_explained)
        {
            _explained = true;
            GameMessages.Show($"You are holding on to {NitroxBridge.NameOf(friend.Remote, friend.Id)}. Open your hand to let go.",
                logged: "You are holding on to a friend's Seaglide.");
        }
    }

    /// <summary>While you hold on: whether that is still so, and how fast they go.</summary>
    private static void Follow(bool able, Player player)
    {
        bool opened = !HelmWheelInput.Closed(_hand);
        if (opened || !able || !_friend.Body || !_friend.Swims || !_friend.Holds || _heldUp > HeldUp || !IsFree(_hand, player)
            || ToFriend(player.transform.position).sqrMagnitude > TooFar * TooFar)
        {
            LetGo(opened);
            return;
        }
        Vector3 place = _friend.Body.transform.position;
        float time = Time.deltaTime;
        if (time > 0f)
        {
            Vector3 speed = (place - _place) / time;
            if (speed.sqrMagnitude < Jump * Jump)
            {
                _speed = Vector3.Lerp(_speed, speed, 1f - Mathf.Exp(-time / SteadyTime));
            }
        }
        _place = place;
        _checkedIn = Time.frameCount;
    }

    /// <summary>From you to the spot you hang on to. Always under water: with your head out, you would stop swimming.</summary>
    private static Vector3 ToFriend(Vector3 me)
    {
        Vector3 spot = _friend.Body.transform.position + Vector3.up * _above;
        spot.y = Mathf.Min(spot.y, Player.main.GetWaterLevel() - Under);
        return spot - me;
    }

    private static void LetGo(bool opened)
    {
        ushort friend = _friend.Id;
        int hand = _hand;
        _friend = null;
        Closed[0] = Closed[1] = true;
        if (!opened) // You didn't do it yourself, so your hand should know.
        {
            Haptics.Buzz((Haptics.Hand)hand, 0.05f, 80f, 0.7f);
            Haptics.Buzz((Haptics.Hand)hand, 0.05f, 80f, 0.7f, 0.12f);
        }
        PeerEvents.Send(PeerEvents.Tow, LetsGo, new Vector3(friend, 0f, 0f), Quaternion.identity);
    }

    // Prefix on UnderwaterMotor.UpdateMove(), one physics step of your own swimming. The grips are "up" and "down" as
    // well, so while one of them holds on, your buttons don't steer.
    public static void Move_Prefix(ref Vector3 ___movementInputDirection, bool ___recentlyCollided, out bool __state)
    {
        __state = _friend != null && Time.frameCount - _checkedIn <= 2; // Never pulls without being watched.
        if (__state)
        {
            ___movementInputDirection = Vector3.zero;
            _heldUp = Mathf.Max(0f, _heldUp + (___recentlyCollided ? Time.deltaTime : -0.5f * Time.deltaTime));
        }
    }

    public static void Move_Postfix(UnderwaterMotor __instance, ref Vector3 __result, bool __state)
    {
        if (!__state || _friend == null || !_friend.Body)
        {
            return;
        }
        try
        {
            Rigidbody body = __instance.rb;
            Vector3 me = body.position;
            Vector3 way = ToFriend(me);
            if (body.isKinematic || way.sqrMagnitude > TooFar * TooFar)
            {
                return; // Tick ends it.
            }
            _ahead = GlideRope.Swing(_ahead, _speed, Time.deltaTime);
            Vector3 speed = GlideRope.Pull(body.velocity, _speed, way, _ahead, Time.deltaTime);
            if (speed.y > 0f)
            {
                speed.y *= GlideRope.Rise(me.y, Player.main.GetWaterLevel());
            }
            body.velocity = speed;
            body.drag = 0f; // The rope is all that slows you down. The game sets this anew in its next step.
            __instance.vel = __result = speed;
        }
        catch (Exception e)
        {
            Failed(e);
        }
    }

    // A friend holds on to somebody, or lets go. Everyone hears it, so it says whom.
    private static void Received(ushort sender, byte data, Vector3 position, Quaternion rotation)
    {
        if (!NitroxBridge.InSession(out ushort me) || Mathf.RoundToInt(position.x) != me || !GlideTogether.Held())
        {
            return;
        }
        Haptics.Buzz(Haptics.Hand.Both, data == HoldsOn ? 0.15f : 0.06f, 40f, data == HoldsOn ? 0.7f : 0.4f);
        if (data == HoldsOn && Time.unscaledTime >= _nextNote)
        {
            _nextNote = Time.unscaledTime + NoteEvery;
            GameMessages.Show($"{NitroxBridge.NameOf(NitroxBridge.FindRemote(sender), sender)} is holding on to you.",
                logged: "A friend is holding on to you.");
        }
    }

    /// <summary>The session ended. There is nobody left to tell.</summary>
    public static void Reset()
    {
        _friend = null;
        _explained = false;
        Closed[0] = Closed[1] = true;
    }

    private static void Failed(Exception e)
    {
        _failures++;
        _friend = null;
        Plugin.LogOnce("glide-tow", $"Holding on to a friend's Seaglide failed, so you let go: {e}");
    }
}
