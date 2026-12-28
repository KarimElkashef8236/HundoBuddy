using System;

namespace HundoBuddy.Tennis;

/// <summary>
/// Who looks on, and at whom. Whoever does so says it again and again, and that he has gone is only the silence after it: so
/// nobody can be forgotten here, whatever happens to him. As long as nobody looks on, nothing is sent for him either.
/// </summary>
internal sealed partial class TennisTalk
{
    // Seconds.
    private static double _saysLooksOn = 3, _saysLacks = 1; // How often he says so, and how often when something is missing there.
    private static double _looksFor = 8;                    // After his last word. Two of them may be late.

    private double _nextLooksOn;
    private ushort _looksAt;
    private bool _isOnlookerNew;

    /// <summary>Somebody aboard looks on at my game.</summary>
    public bool HasOnlooker(double now)
    {
        foreach (Friend friend in _friends)
        {
            if (friend.IsAboard && now < friend.LooksUntil)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>True once whenever somebody new looks on, or lacks something: then everything has to be said again.</summary>
    public bool TakeNewOnlooker()
    {
        bool isNew = _isOnlookerNew;
        _isOnlookerNew = false;
        return isNew;
    }

    /// <summary>I look on at this player. May be called in every frame, and says it only as often as needed.</summary>
    /// <param name="lacks">Something is missing here that only comes once.</param>
    public void SayLooksOn(ushort player, bool lacks, double now)
    {
        if (_looksAt == player && now < _nextLooksOn && (!lacks || now < _nextLooksOn - _saysLooksOn + _saysLacks))
        {
            return;
        }
        _looksAt = player;
        _nextLooksOn = now + _saysLooksOn;
        Say(TableKind.LooksOn, player, lacks);
    }

    /// <summary>I look at nobody any more. The next one hears it at once.</summary>
    public void StopLooking()
    {
        _looksAt = 0;
        _nextLooksOn = 0;
    }

    private void LooksOn(Friend friend, in TableMessage message, double now)
    {
        if (message.Version != Version || message.MatchId != Me)
        {
            return; // At the other one of us two.
        }
        _isOnlookerNew |= message.DoesAsk || now >= friend.LooksUntil;
        friend.LooksUntil = now + _looksFor;
    }

    /// <summary>Somebody at the table at whom I could look: the same one as before, as long as he is there.</summary>
    /// <param name="mayBe">Whether that player's HundoBuddy can show it.</param>
    public bool TryPlayer(ushort before, Predicate<ushort> mayBe, out ushort player)
    {
        player = 0;
        bool isAny = false;
        foreach (Friend friend in _friends)
        {
            if (!IsHere(friend) || friend.End == Side.None || !mayBe(friend.Id))
            {
                continue;
            }
            if (!isAny || friend.Id == before || (player != before && friend.Id < player))
            {
                player = friend.Id;
                isAny = true;
            }
        }
        return isAny;
    }

    /// <summary>At which end this player stands. None: not at the table of my ship.</summary>
    public Side EndOf(ushort id) => Find(id) is Friend friend && IsHere(friend) ? friend.End : Side.None;
}
