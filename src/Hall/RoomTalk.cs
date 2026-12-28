using HundoBuddy.Tennis;

namespace HundoBuddy.Halls;

/// <summary>
/// Which room whoever plays pool has around him, for whoever looks on from inside the hall. The table tennis says it with its
/// game. What the pool says to onlookers is as 0.9.0 has it, with no place for this, so it goes on its own beside that.
/// </summary>
internal static class RoomTalk
{
    private static double _again = 2, _countsFor = 7; // Seconds. Three of them may get lost.

    private static Surroundings _said, _heard;
    private static double _nextAt, _heardAt = double.NegativeInfinity;
    private static ushort _from;

    /// <summary>Every frame while I play pool. When it changes at once, and then again and again: somebody may just have come.</summary>
    /// <param name="hasOnlooker">Nothing is sent while nobody looks on.</param>
    public static void Say(bool hasOnlooker, Surroundings room, double now)
    {
        if (!hasOnlooker)
        {
            _nextAt = 0;
        }
        else if (room != _said || now >= _nextAt)
        {
            _said = room;
            _nextAt = now + _again;
            TennisWire.SendSeen(SeenKind.Room, Codec.PackRoom((byte)room));
        }
    }

    public static void Hear(ushort sender, in Seven floats, double now)
    {
        if (Codec.TryReadRoom(floats, out byte room) && room <= (byte)Surroundings.GamesRoom)
        {
            _from = sender;
            _heard = (Surroundings)room;
            _heardAt = now;
        }
    }

    /// <summary>Null: he hasn't said it.</summary>
    public static Surroundings? Of(ushort player, double now) => player == _from && now - _heardAt < _countsFor ? _heard : null;

    public static void Clear()
    {
        _nextAt = 0;
        _heardAt = double.NegativeInfinity;
    }
}
