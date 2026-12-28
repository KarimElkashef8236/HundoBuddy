using System.Collections.Generic;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Finds the friend a throw is meant for, and the place on them where it should arrive: an empty hand they hold up, or their
/// chest. A swimming friend is somewhere else by then, so it goes to where they will be.
/// </summary>
internal static class ThrowAim
{
    private sealed class Pace
    {
        public ushort Friend;
        public readonly PaceMeter Meter = new();
        public Vector3 Now;
        public float At;
    }

    // Metres. A hand further down than this below the chest just hangs there. And a thing arrives in front of the chest.
    private static float _handDown = 0.35f, _inFront = 0.15f;

    private const float FastestFriend = 5f; // Metres per second that count, or a hitch sends the thing far away.
    private const float Smooth = 0.25f, Stale = 0.5f; // Seconds.

    private static readonly List<Pace> Paces = new();

    /// <summary>Every frame while you hold on to something that you may throw.</summary>
    public static void Watch(float now)
    {
        foreach (FriendBodies.Friend friend in FriendBodies.All)
        {
            if (!friend.Eyes)
            {
                continue;
            }
            Pace pace = PaceOf(friend.Id);
            if (pace == null)
            {
                Paces.Add(pace = new Pace { Friend = friend.Id });
            }
            if (now - pace.At > Stale)
            {
                pace.Meter.Clear();
                pace.Now = Vector3.zero;
            }
            Vector3 fresh = Vector3.ClampMagnitude(pace.Meter.Add(now, friend.Eyes.position), FastestFriend);
            pace.Now = Vector3.Lerp(pace.Now, fresh, Mathf.Clamp01((now - pace.At) / Smooth));
            pace.At = now;
        }
    }

    private static Pace PaceOf(ushort friend)
    {
        foreach (Pace pace in Paces)
        {
            if (pace.Friend == friend)
            {
                return pace;
            }
        }
        return null;
    }

    /// <summary>The friend that this throw is meant for. All places and speeds are in the axes of the flight.</summary>
    public static bool Find(Flight flight, Vector3 start, Vector3 speed, bool wet, out Vector3 target, out Vector3 bent, out float time)
    {
        target = default;
        bent = speed;
        time = 0f;
        float best = -2f;
        foreach (FriendBodies.Friend friend in FriendBodies.All)
        {
            if (!friend.Eyes || !HandOver.Can(friend.Id, HandOver.Catches))
            {
                continue;
            }
            Vector3 place = flight.InRoom(PlaceOn(friend, flight.InWorld(start)));
            if (!ThrowRules.Bend(speed, place - start, wet, out Vector3 toThem, out float takes))
            {
                continue;
            }
            Pace pace = flight.Room == FlightRoom.World ? PaceOf(friend.Id) : null; // Aboard they stand, or walk a step.
            if (pace != null)
            {
                Vector3 later = place + pace.Now * takes;
                if (ThrowRules.Bend(speed, later - start, wet, out Vector3 ahead, out float then))
                {
                    place = later;
                    toThem = ahead;
                    takes = then;
                }
            }
            float straight = Vector3.Dot(speed.normalized, (place - start).normalized);
            if (straight > best)
            {
                best = straight;
                target = place;
                bent = toThem;
                time = takes;
            }
        }
        return best > -2f;
    }

    private static Vector3 PlaceOn(FriendBodies.Friend friend, Vector3 from)
    {
        Vector3 chest = friend.Chest ? friend.Chest.position : friend.Eyes.position + Vector3.down * 0.35f;
        Vector3 place = chest + (from - chest).normalized * _inFront;
        if (!HandSync.DrawnHands.TryGetValue(friend.Id, out RemoteVrHands hands) || !hands)
        {
            return place;
        }
        float nearest = float.MaxValue;
        for (int side = 0; side < 2; side++)
        {
            bool left = side == 0;
            if (!hands.TryPalm(left, out Vector3 palm) || palm.y < chest.y - _handDown || FriendCarry.Shows(friend.Id, left) != TechType.None
                || (!left && FriendBodies.Held(friend)))
            {
                continue; // It hangs down, or it is full.
            }
            float far = Vector3.Distance(palm, from);
            if (far < nearest)
            {
                nearest = far;
                place = palm;
            }
        }
        return place;
    }

    public static void Reset() => Paces.Clear();
}
