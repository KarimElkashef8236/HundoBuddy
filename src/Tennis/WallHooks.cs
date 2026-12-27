using System;
using System.Collections.Generic;

namespace HundoBuddy.Tennis;

/// <summary>
/// The two bats on the games wall, or the two cues: which of them somebody has in the hand. The one that you take is the
/// one that goes, and it is the same one that comes back.
/// </summary>
internal sealed class WallHooks
{
    private const int Nobody = -1, Me = -2; // Everybody else goes by his number in Nitrox.

    private readonly int[] _with = { Nobody, Nobody };

    /// <summary>Whether this one is on the wall now.</summary>
    public bool Hangs(int which) => _with[which] == Nobody;

    /// <summary>Every frame.</summary>
    /// <param name="isMine">I have one in the hand.</param>
    /// <param name="friends">The friends who have one.</param>
    /// <param name="myPick">The one that my hand has closed around. -1: nobody knows, and then any will do.</param>
    /// <param name="friendsPick">The same for a friend. Asked once, when he is new.</param>
    public void Follow(bool isMine, List<ushort> friends, int myPick, Func<ushort, int> friendsPick)
    {
        for (int i = 0; i < _with.Length; i++)
        {
            bool isStillOut = _with[i] == Me ? isMine : _with[i] >= 0 && friends.Contains((ushort)_with[i]);
            if (!isStillOut)
            {
                _with[i] = Nobody;
            }
        }
        if (isMine && !Has(Me))
        {
            Give(Me, myPick);
        }
        foreach (ushort friend in friends)
        {
            if (!Has(friend))
            {
                Give(friend, friendsPick(friend));
            }
        }
    }

    /// <summary>Nobody has any of them.</summary>
    public void Clear() => _with[0] = _with[1] = Nobody;

    private bool Has(int who) => _with[0] == who || _with[1] == who;

    /// <summary>When both are out already, there is a third player, and his comes from nowhere.</summary>
    private void Give(int who, int pick)
    {
        int which = pick >= 0 && Hangs(pick) ? pick : Hangs(0) ? 0 : Hangs(1) ? 1 : -1;
        if (which >= 0)
        {
            _with[which] = who;
        }
    }
}
