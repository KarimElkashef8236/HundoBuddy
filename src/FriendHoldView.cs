using System;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// The friend you hold, at your hand on your own screen.
///
/// Their game moves them to where it sees your hand, and that is late, and then you see them late in turn. Swimming, they
/// would hang more than a metre behind the hand that has them, and with a Seaglide three. So as long as their game says
/// that they come along, they are drawn where they belong. That is also where their game puts them, a moment later.
/// </summary>
internal static class FriendHoldView
{
    private static float _glide = 0.5f;   // Seconds until they are there. Not a constant, so it can be tried out.

    private static GlideFriends.Friend _shown;
    private static float _shownSince;
    private static Vector3 _from;         // From where they belong to where they were drawn, when it began.

    /// <summary>Called once per frame, when everything is where it will be drawn, and before arms are posed.</summary>
    internal static void Place()
    {
        try
        {
            FriendHeld.Look();
            Show();
        }
        catch (Exception e)
        {
            FriendHold.Failed(e);
        }
    }

    private static void Show()
    {
        GlideFriends.Friend friend = FriendHold.Follows(Time.unscaledTime) && !GlideTow.IsOn ? FriendHold.Friend : null;
        // Aboard a ship or in a seat, the body belongs to that, and Nitrox moves it.
        if (friend == null || !friend.Body || !friend.Body.activeInHierarchy || friend.Body.transform.parent
            || !FriendHold.TryPlace(out Vector3 place, out Vector3 palm))
        {
            _shown = null;
            return;
        }
        if (!ReferenceEquals(friend, _shown))
        {
            _shown = friend;
            _shownSince = Time.time;
            _from = friend.Body.transform.position - place;
        }
        friend.Body.transform.position = place + _from * RideTrack.GlideLeft((Time.time - _shownSince) / _glide);
        if (friend.Smoother)
        {
            friend.Smoother.CarriedAt = Time.time;
        }
        else
        {
            friend.Smoother = friend.Body.GetComponent<RemoteMotionSmoother>();
        }
        if (FriendHold.HasTheirHand(out bool left) && HandSync.DrawnHands.TryGetValue(friend.Id, out RemoteVrHands hands) && hands)
        {
            hands.HangPalmAt(left, palm); // Hand in hand.
        }
    }

    internal static void Reset() => _shown = null;
}
