using System;
using System.Globalization;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// "This vehicle is parked at this place of this ship, since then": as a message to the other players and as a line in
/// HundoBuddy's own file.
///
/// Both use half of Nitrox's ids, see ShipId. The time is the one all players share, in thousandths of a second. It
/// settles everything that could be seen differently in two games. News that is older than what is known already changes
/// nothing, and whoever still holds a vehicle that has left since is told so. When two vehicles are parked at one place
/// at the same moment, both games let go of the same one.
/// </summary>
internal readonly struct HullNews
{
    internal enum Kind
    {
        /// <summary>"My game can do this, and it has told you everything it knows of."</summary>
        Hello,
        Arrives,
        /// <summary>It was parked before you came.</summary>
        Holds,
        Leaves,
        /// <summary>Torn off, or gone in some other way. It doesn't move out to the side.</summary>
        Lost,
    }

    private const int Kinds = (int)Kind.Lost + 1;

    public readonly long Vehicle, Ship, Time;
    public readonly int Place;

    public HullNews(long vehicle, long ship, int place, long time)
    {
        Vehicle = vehicle;
        Ship = ship;
        Place = place;
        Time = time;
    }

    public static long Thousandths(double seconds) => (long)(seconds * 1000d);

    /// <summary>Which of two vehicles keeps a place: the one that came first, and never both or none.</summary>
    public bool Outranks(HullNews other) => Time != other.Time ? Time < other.Time : Vehicle < other.Vehicle;

    public bool SamePlace(HullNews other) => Ship == other.Ship && Place == other.Place;

    /// <summary>When it left, if this news is too old to be true. Otherwise 0.</summary>
    /// <param name="left">When this game saw it leave last, or 0.</param>
    /// <param name="mine">You sit in it right now.</param>
    public long LeftSince(long left, bool mine) => mine || left >= Time ? Math.Max(left, Time + 1) : 0;

    // ---------- As a message ----------

    public void Pack(Kind kind, out byte data, out Vector3 position, out Quaternion rotation)
    {
        data = (byte)((int)kind << 4 | Place);
        position = ShipId.Pack(Ship, (int)(Time / 1000 % ShipId.Limit));
        Vector3 rest = ShipId.Pack(Vehicle, (int)(Time % 1000));
        rotation = new Quaternion(rest.x, rest.y, rest.z, 0f);
    }

    /// <summary>False when it is something a later HundoBuddy says. A greeting has nothing in it but its kind.</summary>
    public static bool Unpack(byte data, Vector3 position, Quaternion rotation, out Kind kind, out HullNews news)
    {
        kind = (Kind)(data >> 4);
        news = default;
        if (kind == Kind.Hello)
        {
            return true;
        }
        int place = data & 15;
        if ((int)kind >= Kinds || place >= HullPlaces.Count || !ShipId.Unpack(position, out long ship, out int seconds)
            || !ShipId.Unpack(new Vector3(rotation.x, rotation.y, rotation.z), out long vehicle, out int rest) || rest >= 1000)
        {
            return false;
        }
        news = new HullNews(vehicle, ship, place, seconds * 1000L + rest);
        return true;
    }

    // ---------- As a line in the file ----------

    /// <summary>The vehicle itself is the name of the line.</summary>
    public string Write() => string.Format(CultureInfo.InvariantCulture, "{0:x} {1} {2}", Ship, Place, Time);

    public static bool Read(long vehicle, string line, out HullNews news)
    {
        news = default;
        string[] parts = (line ?? "").Split(' ');
        if (parts.Length != 3 || !long.TryParse(parts[0], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out long ship)
            || !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out int place) || place >= HullPlaces.Count
            || !long.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out long time) || ship <= 0)
        {
            return false;
        }
        news = new HullNews(vehicle, ship, place, time);
        return true;
    }
}

/// <summary>
/// When to go by your own file after joining. A friend who has been playing knows better what is parked where, so he may
/// speak first. When nobody is there who can tell, or you all come at once after the server was started, the file has to
/// do. It also has to for a vehicle that he doesn't mention: he may have been away when you parked it.
/// Pure code, for testing.
/// </summary>
internal sealed class HullMemoryCheck
{
    private const float Settle = 10f;     // Seconds. By then HundoBuddy has found the other players.
    private const float FriendTime = 10f; // Seconds for a friend to say what is parked.

    private const float Near = 6f;       // Metres between where the server has it and its place on the ship.
    private const float Sinks = 80f;     // Metres. A Prawn Suit goes down while the world is still loading around you.

    private float _here, _withFriend;

    /// <summary>Called about once a second in a session, until it is time.</summary>
    /// <param name="told">Whether a friend's game has said that it told you everything.</param>
    public bool Tick(float seconds, bool anyFriend, bool told)
    {
        _here += seconds;
        _withFriend = anyFriend ? _withFriend + seconds : 0f;
        return told || (_here >= Settle && (!anyFriend || _withFriend >= FriendTime));
    }

    /// <summary>Whether a vehicle is where your file says, or was until it began to sink.</summary>
    /// <param name="off">From its place on the ship to where it is, in the world.</param>
    public static bool IsThere(Vector3 off, bool suit) =>
        off.x * off.x + off.z * off.z < Near * Near && off.y < Near && off.y > (suit ? -Sinks : -Near);
}
