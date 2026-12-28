using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Hop on: take hold of a friend who has a Seaglide (see FriendHold), and when its motor runs, it pulls you both.
///
/// Only your own game moves you, and only through the speed of your ordinary swimming, once per physics step, right
/// after the game has worked it out (see FriendHoldMotor). So terrain and hulls stop you as always. Your friend's game does
/// nothing for it, so they don't need HundoBuddy; with it, they feel a tug.
///
/// A Seaglide goes close past rocks. Brushing one used to end it at once, a quarter of a second was enough. Now it only
/// ends when something really keeps you back: it has to last, and the gap has to grow as well.
/// </summary>
internal static class GlideTow
{
    internal const byte LetsGo = 0, HoldsOn = 1;  // What an older HundoBuddy says when its player holds on to you.
    internal const float TooFar = 6f;        // Metres. Only a wall between you or a jump gets you there; see the tests.
    private const float SteadyTime = 0.1f;   // Seconds, for the friend's speed.
    private const float Under = 0.4f;        // Metres below the surface.
    private const float Jump = 30f;          // Metres per second. Faster, they were moved.
    private const float NoteEvery = 60f;

    // Not constants, so they can be tried out while the game runs.
    internal static float HeldUp = 0.8f;     // Seconds against something solid,
    internal static float HeldBack = 1.6f;   // and metres to the spot you hang on to.
    private static float _above = 0.4f;      // You hang this far above them, not in their legs.

    private static GlideFriends.Friend _friend;
    private static int _checkedIn;                 // The frame in which Tick last found everything in order.
    private static Vector3 _place, _speed, _ahead; // Where they are, how fast, and which way from you they belong.
    private static float _heldUp, _nextNote;

    public static void Register() => PeerEvents.Listen(PeerEvents.Tow, Received);

    /// <summary>Whether a friend's Seaglide has you.</summary>
    internal static bool IsOn => _friend != null;

    /// <summary>Whether the next step of the physics belongs to it. Never without being watched.</summary>
    internal static bool Pulls => _friend != null && Time.frameCount - _checkedIn <= 2;

    /// <summary>Why it can't go on, or None.</summary>
    internal static FriendHoldEnd End =>
        _friend != null && IsHeldBack(_heldUp, ToFriend(Player.main.transform.position).magnitude) ? FriendHoldEnd.HeldUp
            : FriendHoldEnd.None;

    /// <summary>Whether something solid really keeps you from going along.</summary>
    /// <param name="touched">For how long you have been against it.</param>
    /// <param name="gap">From you to the spot you hang on to.</param>
    internal static bool IsHeldBack(float touched, float gap) => touched > HeldUp && gap > HeldBack;

    /// <summary>From now on this friend's Seaglide pulls you. Null for nobody.</summary>
    internal static void Pull(GlideFriends.Friend friend)
    {
        if (ReferenceEquals(friend, _friend))
        {
            return;
        }
        _friend = friend;
        if (friend == null)
        {
            return;
        }
        _place = friend.Body.transform.position;
        _speed = Vector3.zero;
        Vector3 way = ToFriend(Player.main.transform.position);
        _ahead = way.sqrMagnitude > 0.01f ? way.normalized : Vector3.forward;
        _heldUp = 0f;
        _checkedIn = Time.frameCount;
    }

    /// <summary>Called every frame: how fast they go.</summary>
    public static void Tick(float now)
    {
        if (_friend == null || !_friend.Body || !Player.main)
        {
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
        if (!_friend.Body)
        {
            return Vector3.zero; // FriendHold ends it.
        }
        Vector3 spot = _friend.Body.transform.position + Vector3.up * _above;
        spot.y = Mathf.Min(spot.y, Player.main.GetWaterLevel() - Under);
        return spot - me;
    }

    /// <summary>Your speed after one step of the physics.</summary>
    /// <param name="touched">You ran into something since the last one.</param>
    internal static Vector3 Step(Vector3 me, Vector3 mine, bool touched, float time)
    {
        _heldUp = Mathf.Max(0f, _heldUp + (touched ? time : -0.5f * time));
        Vector3 way = ToFriend(me);
        if (way.sqrMagnitude > TooFar * TooFar)
        {
            return mine; // FriendHold ends it.
        }
        _ahead = GlideRope.Swing(_ahead, _speed, time);
        Vector3 speed = GlideRope.Pull(mine, _speed, way, _ahead, time);
        if (speed.y > 0f)
        {
            speed.y *= GlideRope.Rise(me.y, Player.main.GetWaterLevel());
        }
        return speed;
    }

    // A friend with an older HundoBuddy holds on to somebody, or lets go. Everyone hears it, so it says whom.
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

    /// <summary>The session ended.</summary>
    public static void Reset() => _friend = null;
}
