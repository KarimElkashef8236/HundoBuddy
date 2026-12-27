using System;

namespace HundoBuddy.Halls;

/// <summary>In which order the dark hall, the modelled room and its lamps come and go. Pure, so that it can be tested.</summary>
internal sealed class RoomSwap
{
    private float _since; // Seconds since it stands there, or how far its lamps are on their way down.
    private bool _isGoing;
    private float _from;

    /// <summary>The larger room is drawn instead of the dark hall.</summary>
    public bool IsRoom { get; private set; }

    /// <summary>How far the lamps are up.</summary>
    public float Level { get; private set; }

    /// <summary>The dark hall may fade now. While it is on the way out, only after the lamps are down and the room is gone.</summary>
    public bool MayFade { get; private set; } = true;

    /// <summary>Without them it comes and goes in one picture. The large dark hall has none.</summary>
    public bool HasLamps { get; set; } = true;

    /// <param name="isWanted">The hall is to be there.</param>
    /// <param name="isFull">The dark hall is fully there and the ship isn't drawn.</param>
    /// <param name="isReady">The model of the room is loaded. Without it the dark hall simply stays.</param>
    public void Step(bool isWanted, bool isFull, bool isReady, float seconds)
    {
        if (!isFull || !isReady)
        {
            Drop(); // Without the dark hall nothing hides the ship, and half of it would stand in the middle of the room.
            return;
        }
        if (!IsRoom)
        {
            if (isWanted)
            {
                IsRoom = true;
                MayFade = _isGoing = false;
                _since = 0f;
                Level = HasLamps ? 0f : 1f;
            }
            return;
        }
        if (_isGoing != !isWanted)
        {
            // Somebody has changed his mind on the way: on from here, never with a jump.
            _isGoing = !isWanted;
            _from = Level;
            _since = _isGoing ? 0f : HallRoom.DarkFor + Uneased(Level) * HallRoom.LampsUp;
        }
        _since += Math.Max(0f, seconds);
        if (!HasLamps)
        {
            Level = _isGoing ? 0f : 1f;
        }
        else if (_isGoing)
        {
            Level = _from * (1f - Share(_since, HallRoom.LampsDown));
        }
        else
        {
            Level = Eased(Share(_since - HallRoom.DarkFor, HallRoom.LampsUp));
        }
        if (_isGoing && Level <= 0f)
        {
            Drop();
        }
    }

    /// <summary>An alarm: all of it is gone at once.</summary>
    public void Drop()
    {
        IsRoom = _isGoing = false;
        MayFade = true;
        Level = _since = _from = 0f;
    }

    private static float Share(float now, float whole) => whole <= 0f ? 1f : Math.Max(0f, Math.Min(1f, now / whole));

    internal static float Eased(float share) => share * share * (3f - 2f * share);

    /// <summary>Backwards, close enough for a light: half the steps of a search are more than any eye sees.</summary>
    private static float Uneased(float level)
    {
        float low = 0f, high = 1f;
        for (int i = 0; i < 12; i++)
        {
            float middle = (low + high) / 2f;
            if (Eased(middle) < level)
            {
                low = middle;
            }
            else
            {
                high = middle;
            }
        }
        return high;
    }
}

/// <summary>What stands around the game.</summary>
internal enum HallWalls : byte { None, Dark, LargeDark, GamesRoom }

/// <summary>
/// From what the player has chosen, which game it is and what is ready, which walls stand and whose light holds. The dark
/// hall is the door between all of them: only behind it can one room become another without anything being seen of it.
/// </summary>
internal sealed class RoomSteps
{
    private readonly RoomSwap _large = new();

    /// <summary>The dark hall has to come, or to stay. When it has to go, whatever is larger has gone before.</summary>
    public bool IsHallUp { get; private set; }

    public HallWalls Walls { get; private set; }

    /// <summary>How far the lamps are up. Where there are none, everything has its full light.</summary>
    public float Level => Walls == HallWalls.GamesRoom ? _large.Level : 1f;

    /// <summary>Whose light the things of the game stand in. An alarm doesn't change it, or everything would be made anew.</summary>
    public Surroundings Around { get; private set; }

    /// <param name="isWanted">There may be walls. Not in an alarm, and not while a window of the game is open.</param>
    /// <param name="isFull">The dark hall is fully there and the ship isn't drawn.</param>
    /// <param name="isThere">Something of the dark hall is still to be seen.</param>
    /// <param name="isReady">The model of the games room.</param>
    /// <param name="isLargeReady">The large dark hall.</param>
    public void Step(bool isWanted, Surroundings chosen, bool isPool, bool isFull, bool isThere, bool isReady, bool isLargeReady, float seconds)
    {
        bool isUp = isWanted && chosen != Surroundings.Cyclops;
        HallWalls wish = !isUp ? HallWalls.None : chosen == Surroundings.GamesRoom && isReady ? HallWalls.GamesRoom
            : isPool && isLargeReady ? HallWalls.LargeDark : HallWalls.Dark;
        bool isStill = Walls == HallWalls.GamesRoom ? isReady : isLargeReady;
        if (_large.IsRoom)
        {
            _large.Step(wish == Walls, isFull, isStill, seconds);
        }
        if (!_large.IsRoom && wish > HallWalls.Dark)
        {
            // Right away, in the same picture in which the other one has gone.
            _large.HasLamps = wish == HallWalls.GamesRoom;
            _large.Step(true, isFull, true, 0f);
        }
        IsHallUp = isUp || _large.IsRoom;
        Walls = !_large.IsRoom ? isFull || isThere || isUp ? HallWalls.Dark : HallWalls.None
            : _large.HasLamps ? HallWalls.GamesRoom : HallWalls.LargeDark;
        if (isWanted)
        {
            Around = !isUp && !_large.IsRoom ? Surroundings.Cyclops
                : Walls == HallWalls.GamesRoom ? Surroundings.GamesRoom : Surroundings.DarkHall;
        }
    }

    /// <summary>An alarm, or the end: only the ship is left in this very picture.</summary>
    public void Drop()
    {
        _large.Drop();
        IsHallUp = false;
        Walls = HallWalls.None;
    }

    /// <summary>For a game that has only just begun.</summary>
    public void Start(Surroundings chosen)
    {
        Drop();
        Around = chosen == Surroundings.Cyclops ? Surroundings.Cyclops : Surroundings.DarkHall;
    }
}
