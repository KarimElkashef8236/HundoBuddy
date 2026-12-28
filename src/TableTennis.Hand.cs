using System;
using HundoBuddy.Halls;
using HundoBuddy.Tennis;

namespace HundoBuddy;

// The bat goes from one hand to the other without leaving the table: with the free hand at its handle, or with a button.
internal static partial class TableTennis
{
    private const double BallIsNear = 1.0, MeansTheBall = 0.5; // Metres from the bat, and seconds.

    private static double _ballNearAt = double.NegativeInfinity;

    private static void WatchHands(double now)
    {
        // The same grip takes a ball from the bat or out of the air. Only one that has been in the palm for a while is no reason to close it.
        if (Game.Picture is { HasBall: true } seen && Game.Match is not { IsInPalm: true } && (seen.Ball - seen.MyBat.Place).Len < BallIsNear)
        {
            _ballNearAt = now;
        }
        bool isForBat = now - _ballNearAt > MeansTheBall;
        HandWish wish = TennisHands.Wish;
        if (wish == HandWish.InReach && isForBat && Game.MayChangeHands)
        {
            Haptics.InReach(TennisHands.IsLeft ? 1 : 0);
        }
        else if (wish == HandWish.Takes && isForBat)
        {
            ChangeHands(now, "at the bat");
        }
        else if (wish == HandWish.Takes)
        {
            HandLog.Say("bat", "The other hand closed at it, but a ball was near and it may have meant that.");
        }
    }

    /// <summary>Everything that belongs to a hand changes with it: how the bat sits, the free hand's ball, the panel's side.</summary>
    private static void ChangeHands(double now, string how)
    {
        int free = TennisHands.IsLeft ? 1 : 0;
        if (!TennisHands.HasFreeHand || !TennisStand.IsLocked)
        {
            return;
        }
        if (!Game.MayChangeHands)
        {
            if (PlayingHand.MayRefuse(now))
            {
                PlayingHand.Refused(free);
                Say("Change hands after the rally");
                HandLog.Say("bat", "The other hand wanted the bat in the middle of a rally.");
            }
            return;
        }
        KeepTuning(); // First: what was tuned belongs to the hand that had it.
        TennisHands.IsLeft = free == 0;
        LoadFit();
        PlayingHand.Keep(free == 0);
        PlayingHand.Taken(free);
        Say(free == 0 ? "Bat in your left hand, panel on your right" : "Bat in your right hand, panel on your left");
        HandLog.Say("bat", $"It went to the {(free == 0 ? "left" : "right")} hand, {how}.");
    }

    /// <summary>The hand that has the bat from now on: the one that you chose the last time, if there is a controller in it.</summary>
    private static int HandFor(int hand)
    {
        try
        {
            return PlayingHand.For(hand, TennisHands.Resolve() && TennisSteam.Hands[1 - hand].IsTracked);
        }
        catch (Exception e)
        {
            Plugin.LogOnce("tennis-hand", $"SteamVR couldn't be asked for the other controller. {e}");
            return hand; // The one that took it.
        }
    }
}
