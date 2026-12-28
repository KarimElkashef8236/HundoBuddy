using HundoBuddy.Halls;
using HundoBuddy.Pool;
using HundoBuddy.Tennis;

namespace HundoBuddy;

// The cue goes from one hand to the other without leaving the table: the bridge hand takes it at the fist, or a button does it.
internal sealed partial class PoolTable
{
    private static bool _wantsOtherHand; // Carried out before the next picture is read, or half of this one would show the old hand.

    private static bool MayChangeHands => !Cue.IsPlanted && Cue.Held < 0;

    private static void WatchHands(double now)
    {
        if (PoolHands.Wish == HandWish.InReach && MayChangeHands)
        {
            Haptics.InReach(PoolHands.IsLeft ? 1 : 0);
        }
        else if (PoolHands.Wish == HandWish.Takes)
        {
            AskOtherHand(now);
        }
    }

    private static void AskOtherHand(double now)
    {
        if (MayChangeHands)
        {
            _wantsOtherHand = !PoolHands.IsBridgeHandGone;
        }
        else if (PlayingHand.MayRefuse(now))
        {
            PlayingHand.Refused(PoolHands.IsLeft ? 1 : 0);
            PoolBoard.Tell(Cue.Held >= 0 ? "Put the ball down, then change hands" : "Lift the cue, then change hands");
            HandLog.Say("cue", "The other hand wanted it while the cue was laid on or a ball was carried.");
        }
    }

    /// <summary>Before the hands of a picture are read.</summary>
    /// <returns>True when the cue is in the other hand now, so no way leads there from its last place.</returns>
    private static bool ChangeHands()
    {
        bool isWanted = _wantsOtherHand && MayChangeHands;
        _wantsOtherHand = false;
        if (!isWanted)
        {
            return false;
        }
        bool isLeft = !PoolHands.IsLeft;
        HallHands.IsCueLeft = PoolHands.IsLeft = isLeft;
        Cue.Restart();
        PlayingHand.Keep(isLeft);
        PlayingHand.Taken(isLeft ? 0 : 1);
        PoolBoard.Tell(isLeft ? "Cue in your left hand. The right stick walks." : "Cue in your right hand. The left stick walks.");
        HandLog.Say("cue", $"It went to the {(isLeft ? "left" : "right")} hand.");
        _nextPanel = 0; // Its button names the other hand at once.
        return true;
    }

    /// <summary>The hand that has the cue from now on: the one that you chose the last time, if there is a controller in it.</summary>
    private static int HandFor(int hand)
    {
        if (!HallHands.Resolve())
        {
            return hand;
        }
        HallHands.Read(1 - hand, out HallHands.Reading other);
        return PlayingHand.For(hand, other.IsSeen);
    }
}
