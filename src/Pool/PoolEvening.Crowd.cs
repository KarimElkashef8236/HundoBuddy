using HundoBuddy.Tennis;

namespace HundoBuddy.Pool;

// Whoever stands in the ship without a cue and looks on: at my balls, or I at those of a friend. See PoolOnlooker.
internal sealed partial class PoolEvening
{
    // Seconds between two sheets, and until I send one again because he hasn't said that he has it.
    private static double _tellsAfter = 0.15, _tellsAgain = 1;

    private readonly IPoolCrowd _crowd;
    private int _crowdHas = -1; // What was sent last, and when I sent or looked last. See TellCrowd.
    private double _crowdAt = double.NegativeInfinity;

    /// <summary>A friend looks on while I play, so he gets my cue and the other one, too.</summary>
    public bool HasCrowd { get; private set; }

    /// <summary>What I see of a friend's match while I have no cue.</summary>
    public PoolOnlooker Onlooker { get; }

    /// <summary>
    /// Every frame. Strikes go to him by themselves, and here follows how the match stands: after each change, once the balls
    /// lie still, and again until he says that he has it.
    /// </summary>
    private void TellCrowd(double now)
    {
        HasCrowd = IsAt && _crowd != null && Talk.HasOnlooker(now);
        if (!IsAt)
        {
            return;
        }
        PoolMatch match = _now.Match;
        match.Crowd = HasCrowd ? _crowd : null;
        if (!HasCrowd)
        {
            _crowdHas = -1;
            return;
        }
        if (match.IsEmpty || match.Moment is PoolMoment.Shot or PoolMoment.Waits || now - _crowdAt < _tellsAfter)
        {
            return;
        }
        // The same match can go on under another number, or without the friend.
        int state = match.Version | (match.Number << 16) | (_now.Robot != null ? 1 << 24 : 0) | ((int)LastGame << 25);
        bool isNew = state != _crowdHas;
        if (!isNew && now - _crowdAt < _tellsAgain)
        {
            return;
        }
        _crowdHas = state;
        _crowdAt = now;
        if (isNew || Talk.DoesOnlookerLack(match.Number, match.Kept, now))
        {
            _crowd.Lies(PoolOnlooker.Write(match, _now.Robot != null, LastGame));
        }
    }

    /// <summary>Every frame.</summary>
    /// <param name="isNear">I stand in the ship where I can see the table, and play nothing myself.</param>
    /// <returns>True while there is somebody to look at. His balls may still be on their way.</returns>
    public bool LookOn(double now, bool isNear)
    {
        if (IsAt || !isNear || !Talk.TryPlayer(Onlooker.IsLooking ? Onlooker.Player : (ushort)0, out ushort player, out Side end))
        {
            LookAway();
            return false;
        }
        Onlooker.Look(player, end, now);
        return true;
    }

    /// <summary>The board for somebody who looks on.</summary>
    /// <param name="hint">What he can do. It is there whenever the referee says nothing.</param>
    public PoolWords.Lines SeenBoard(double shown, string hint) =>
        Onlooker.Board(shown, SeenName(Sides.Other(Onlooker.Match.Me)), SeenName(Onlooker.Match.Me), hint);

    /// <summary>Whose name is on that side of the board while I look on. Whom I look at is always the other side.</summary>
    public string SeenName(Side side)
    {
        PoolMatch match = Onlooker.Match;
        if (side != match.Me)
        {
            return _nameOf(Onlooker.Player);
        }
        return Onlooker.IsAgainstComputer ? Computer : match.Rules.Game != PoolGame.Practice && Talk.PlayerBeside(Onlooker.Player) is ushort other
            ? _nameOf(other) : "";
    }

    private void LookAway()
    {
        if (Onlooker.IsLooking)
        {
            Onlooker.Away();
            _films.Drop();
        }
    }
}
