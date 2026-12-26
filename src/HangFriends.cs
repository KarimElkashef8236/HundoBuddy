using System;
using System.Collections.Generic;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Friends who hang on to something, at the right place of it on your screen.
///
/// Nitrox sends where a swimmer is, and that comes a moment late, as does the place of the thing they hold. In your own
/// Seamoth nothing is late, though. So a friend on its back floated some metres behind it, further the faster you went.
/// Now their game says what they hold and where, in the axes of the thing, and here they are put there every frame. Their
/// hand lies on the spot they hold.
///
/// Whoever drives it feels a short buzz and gets a line of text. What somebody holds is said again every two seconds, so
/// it reaches a player who joins later, and it is over when nothing more is heard.
/// </summary>
internal static class HangFriends
{
    private const float RepeatEvery = 2f, PlaceEvery = 0.1f, PlaceAtLeast = 0.5f, Forget = 5f;
    private const float Moved = 0.01f;     // Metres. Less isn't worth a message.
    private const float Longest = 60f;     // Metres. No ship is longer.
    private const float NoteEvery = 60f;

    // Not constants, so they can be tried out while the game runs. Seconds.
    private static float _glide = 0.5f, _smooth = 0.12f;

    private sealed class Friend
    {
        public ushort Id;
        public HangThing Thing;
        public bool Left, ByHand, Known;
        public Vector3 Place, Wrist, ShownPlace, ShownWrist; // In the axes of the thing.
        public GameObject Body;
        public RemoteMotionSmoother Smoother;
        public float HeardAt, StartedAt;
        public Vector3 From;               // From where they belong to where they were drawn, when it began.
    }

    private static readonly List<Friend> Friends = new();
    private static readonly Dictionary<ushort, float> Noted = new();

    private static HangThing _mine;
    private static int _hand;              // -1 when you only stand or lie on it.
    private static float _nextRepeat, _nextPlace, _placedAt;
    private static Vector3 _sentPlace, _sentWrist;

    public static void Register()
    {
        PeerEvents.Listen(PeerEvents.Hang, Received);
        PeerEvents.Listen(PeerEvents.HangPlace, PlaceReceived);
    }

    // ---------- Telling ----------

    /// <summary>You took hold of something, or let go of it.</summary>
    public static void Tell(HangThing thing, int hand, bool on)
    {
        _mine = on ? thing : null;
        _hand = hand;
        _nextRepeat = Time.unscaledTime + RepeatEvery;
        _nextPlace = 0f;
        _placedAt = 0f;
        Say(thing, on);
    }

    /// <summary>You are on the back of something. Called every frame while that is so.</summary>
    public static void Ride(HangThing thing)
    {
        if (!ReferenceEquals(_mine, thing) || _hand >= 0)
        {
            Tell(thing, -1, on: true);
        }
    }

    public static void StopRiding()
    {
        if (_mine != null && _hand < 0)
        {
            Tell(_mine, -1, on: false);
        }
    }

    private static void Say(HangThing thing, bool on)
    {
        if (thing.Id != Guid.Empty)
        {
            ItemId.Pack(thing.Id, (float)thing.Kind, out Vector3 position, out Quaternion rotation);
            PeerEvents.Send(PeerEvents.Hang, Pack(on, _hand), position, rotation);
        }
    }

    internal static byte Pack(bool on, int hand) => (byte)((on ? 1 : 0) | (hand == 1 ? 2 : 0) | (hand >= 0 ? 4 : 0));

    internal static void Unpack(byte data, out bool on, out bool left, out bool byHand)
    {
        on = (data & 1) != 0;
        left = (data & 2) == 0;
        byHand = (data & 4) != 0;
    }

    /// <summary>Called every frame.</summary>
    public static void Tick()
    {
        float now = Time.unscaledTime;
        if (_mine == null || _mine.Id == Guid.Empty || !_mine.IsThere || !Player.main)
        {
            return;
        }
        if (now >= _nextRepeat)
        {
            _nextRepeat = now + RepeatEvery;
            Say(_mine, on: true);
        }
    }

    /// <summary>
    /// Says where on it you are. Only when both are where they will be drawn: earlier in the frame, the ship is still where
    /// it was before, and you would seem to be 12 cm further ahead at full speed.
    /// </summary>
    private static void TellPlace()
    {
        float now = Time.unscaledTime;
        if (_mine == null || _mine.Id == Guid.Empty || !_mine.IsThere || !Player.main || now < _nextPlace)
        {
            return;
        }
        Vector3 place = _mine.FromWorld(Player.main.transform.position);
        Vector3 wrist = _hand >= 0 ? HangHands.WristOf(_hand) : Vector3.zero;
        if (now - _placedAt > PlaceAtLeast || (place - _sentPlace).sqrMagnitude > Moved * Moved
            || (wrist - _sentWrist).sqrMagnitude > Moved * Moved)
        {
            _nextPlace = now + PlaceEvery;
            _placedAt = now;
            _sentPlace = place;
            _sentWrist = wrist;
            PeerEvents.Send(PeerEvents.HangPlace, 0, place, new Quaternion(wrist.x, wrist.y, wrist.z, 0f));
        }
    }

    // ---------- Hearing ----------

    private static void Received(ushort sender, byte data, Vector3 position, Quaternion rotation)
    {
        Unpack(data, out bool on, out bool left, out bool byHand);
        Friend friend = Of(sender);
        if (!on || !ItemId.Unpack(position, rotation, out Guid id, out _))
        {
            End(friend);
            return;
        }
        bool same = friend != null && friend.Thing.Id == id && friend.Thing.IsThere;
        if (!same)
        {
            End(friend);
            GameObject found = NitroxBridge.FindObject(id);
            HangThing thing = found ? HangThing.Of(found.GetComponent<Rigidbody>()) : null;
            if (thing == null)
            {
                return; // Not here yet. They say it again.
            }
            friend = new Friend { Id = sender, Thing = thing, StartedAt = Time.time };
            Friends.Add(friend);
            if (byHand && thing.IsMine(Player.main))
            {
                Notice(friend);
            }
        }
        friend.Left = left;
        friend.ByHand = byHand;
        friend.HeardAt = Time.unscaledTime;
        GameObject body = NitroxBridge.BodyOf(NitroxBridge.FindRemote(sender));
        if (body && !ReferenceEquals(body, friend.Body))
        {
            friend.Body = body;
            friend.Smoother = body.GetComponent<RemoteMotionSmoother>();
        }
    }

    private static void PlaceReceived(ushort sender, byte data, Vector3 position, Quaternion rotation)
    {
        Friend friend = Of(sender);
        var wrist = new Vector3(rotation.x, rotation.y, rotation.z);
        if (friend == null || position.sqrMagnitude > Longest * Longest || wrist.sqrMagnitude > Longest * Longest)
        {
            return;
        }
        friend.Place = position;
        friend.Wrist = wrist;
        friend.HeardAt = Time.unscaledTime;
        if (!friend.Known)
        {
            friend.Known = true;
            friend.ShownPlace = position;
            friend.ShownWrist = wrist;
            friend.StartedAt = Time.time;
            friend.From = friend.Body ? friend.Body.transform.position - friend.Thing.ToWorld(position) : Vector3.zero;
        }
    }

    private static Friend Of(ushort id)
    {
        foreach (Friend friend in Friends)
        {
            if (friend.Id == id)
            {
                return friend;
            }
        }
        return null;
    }

    private static void Notice(Friend friend)
    {
        Haptics.Buzz(Haptics.Hand.Both, 0.15f, 40f, 0.7f);
        if (Noted.TryGetValue(friend.Id, out float at) && Time.unscaledTime - at < NoteEvery)
        {
            return;
        }
        Noted[friend.Id] = Time.unscaledTime;
        string what = Holding(friend.Thing.Kind);
        GameMessages.Show($"{NitroxBridge.NameOf(NitroxBridge.FindRemote(friend.Id), friend.Id)} {what}", logged: $"A friend {what}");
    }

    internal static string Holding(HangKind kind) => kind switch
    {
        HangKind.Seamoth => "is holding on to your Seamoth.",
        HangKind.Prawn => "is riding on your Prawn Suit.",
        _ => "is holding on to the outside of the Cyclops.",
    };

    private static void End(Friend friend)
    {
        if (friend == null)
        {
            return;
        }
        Friends.Remove(friend);
        if (friend.ByHand && friend.Thing.IsThere && friend.Thing.IsMine(Player.main))
        {
            Haptics.Buzz(Haptics.Hand.Both, 0.06f, 40f, 0.4f);
        }
    }

    // ---------- Showing ----------

    /// <summary>Called once per frame, when everything is where it will be drawn, and before arms are posed.</summary>
    public static void Place()
    {
        TellPlace();
        for (int i = Friends.Count - 1; i >= 0; i--)
        {
            Friend friend = Friends[i];
            if (Time.unscaledTime - friend.HeardAt > Forget || !friend.Thing.IsThere)
            {
                End(friend);
                continue;
            }
            // Aboard a ship or in a seat, the body belongs to that, and Nitrox moves it.
            if (friend.Known && friend.Body && friend.Body.activeInHierarchy && !friend.Body.transform.parent)
            {
                Show(friend);
            }
        }
    }

    private static void Show(Friend friend)
    {
        float share = 1f - Mathf.Exp(-Time.deltaTime / _smooth);
        friend.ShownPlace = Vector3.Lerp(friend.ShownPlace, friend.Place, share);
        friend.ShownWrist = Vector3.Lerp(friend.ShownWrist, friend.Wrist, share);
        float left = RideTrack.GlideLeft((Time.time - friend.StartedAt) / _glide);
        Vector3 at = friend.Thing.ToWorld(friend.ShownPlace) + friend.From * left;
        friend.Body.transform.position = at;
        if (friend.Smoother)
        {
            friend.Smoother.CarriedAt = Time.time;
        }
        else
        {
            friend.Smoother = friend.Body.GetComponent<RemoteMotionSmoother>();
        }
        if (friend.ByHand && HandSync.DrawnHands.TryGetValue(friend.Id, out RemoteVrHands hands) && hands)
        {
            hands.HangAt(friend.Left, friend.Thing.ToWorld(friend.ShownWrist));
        }
    }

    /// <summary>The session ended.</summary>
    public static void Reset()
    {
        Friends.Clear();
        Noted.Clear();
        _mine = null;
    }
}
