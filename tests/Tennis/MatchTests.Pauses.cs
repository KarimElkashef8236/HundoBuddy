using System;
using System.Collections.Generic;
using System.Linq;
using HundoBuddy.Tennis;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests.Tennis;

using Phase = HundoBuddy.Tennis.Phase; // Other parts of the game have these, too.

/// <summary>Breaks. Whatever is asked for and whenever, nobody may ever be locked in one.</summary>
internal static partial class MatchTests
{
    private const byte HeadsetOff = 40, Connection = 41, Menu = 42, TimeOut = 44;

    private static void RunPauses()
    {
        BothPause();
        PauseInRally();
        HeadsetIsOff();
        OldPause();
        OldSheet();
        PauseOfNobody();
        EarlyWishes();
    }

    private static bool AreBoth(TwoPcs game, Phase phase) => game.A.Match.Truth.Phase == phase && game.B.Match.Truth.Phase == phase;

    /// <summary>That both play again: some strokes are made. At match point the first of them can be the last.</summary>
    private static bool PlaysOn(TwoPcs game, double within = 8)
    {
        int strokes = 0, ends = 0;
        Action<TwoPcs.Pc, BadLink.Parcel> before = game.OnSaid;
        game.OnSaid = (_, parcel) =>
        {
            strokes += parcel.Type == Codec.HitEvent ? 1 : 0;
            ends += parcel.Type == Codec.EndEvent ? 1 : 0;
        };
        bool AreEnough() => strokes >= 3 || (strokes == 2 && ends == 2); // Or two serves that nobody returned.
        game.Run(within, AreEnough);
        game.OnSaid = before;
        return AreEnough() || (strokes > 0 && game.IsOver);
    }

    private static void BothPause()
    {
        var games = All(3 * Games, seed =>
        {
            var game = new TwoPcs(Clean(seed));
            game.Run(AFewRallies);
            game.Run(60, () => game.A.Match.Truth.Phase == Phase.Called);
            // Both press the button before either can hear of the other one.
            game.A.Match.Ask(AskKind.Pause, TimeOut);
            game.B.Match.Ask(AskKind.Pause, TimeOut);
            game.Run(1.0);
            bool isPaused = AreBoth(game, Phase.Paused);
            game.A.Match.Ask(AskKind.Clear, TimeOut);
            game.Run(4);
            bool holds = AreBoth(game, Phase.Paused);
            game.B.Match.Ask(AskKind.Clear, TimeOut);
            game.A.Match.Ask(AskKind.Ready);
            game.B.Match.Ask(AskKind.Ready);
            return (IsPaused: isPaused, Holds: holds, GoesOn: PlaysOn(game));
        });
        Check("tennis match: both ask for a break at once, and there is one", games.All(game => game.IsPaused));
        Check("tennis match: it lasts until both have had enough", games.All(game => game.Holds));
        Check("tennis match: both are ready at once, and it goes on", games.All(game => game.GoesOn));
    }

    private static void PauseInRally()
    {
        byte[] reasons = { TimeOut, Menu, HeadsetOff, Connection };
        var games = All(4 * Games, seed =>
        {
            byte why = reasons[seed % 4];
            var game = new TwoPcs(Clean(seed));
            game.Run(AFewRallies);
            game.Run(60, () => game.A.Match.Incoming != null && game.A.Match.Incoming.Card == 0 && game.A.Match.Truth.Strokes > 0);
            TwoPcs.Pc asks = seed % 8 < 4 ? game.A : game.B;
            Call call = default;
            game.OnSaid = (pc, parcel) => call = call.Verdict == Verdict.None && TryEnd(pc, parcel, out EndMessage end) ? end.Call : call;
            game.OnFrame = (pc, _) =>
            {
                foreach (News news in pc.News)
                {
                    call = call.Verdict == Verdict.None && news.Kind == NewsKind.Call ? news.Call : call;
                }
            };
            asks.Match.Ask(AskKind.Pause, why);
            game.Run(0.2);
            Verdict soon = call.Verdict;
            game.Run(30, () => AreBoth(game, Phase.Paused));
            bool isPaused = AreBoth(game, Phase.Paused) && call.Verdict != Verdict.None;
            asks.Match.Ask(AskKind.Clear, why);
            return (MayWait: why is TimeOut or Menu, Soon: soon, IsPaused: isPaused, GoesOn: PlaysOn(game));
        });
        Check("tennis match: a break that is asked for in a rally begins after it", games.All(game => game.IsPaused && (!game.MayWait || game.Soon != Verdict.Let)));
        Check("tennis match: but a headset that is taken off is a let at once", games.All(game => game.MayWait || game.Soon == Verdict.Let));
        Check("tennis match: and it goes on after each of them", games.All(game => game.GoesOn));
    }

    /// <summary>No pictures any more, only ticks.</summary>
    private static void HeadsetIsOff()
    {
        var games = All(5 * Games, seed =>
        {
            var game = new TwoPcs(Clean(seed, 5));
            game.Run(AFewRallies + 0.3 * seed);
            TwoPcs.Pc off = seed % 2 == 0 ? game.A : game.B, other = game.Other(off);
            if (seed % 5 == 0)
            {
                // The worst moment: his ball is in the air for the serve.
                bool isThrown = false;
                game.OnFrame = (pc, _) => isThrown |= pc == off && pc.News.Any(news => news.Kind == NewsKind.BallThrown);
                game.Run(60, () => isThrown);
                game.OnFrame = null;
            }
            off.IsGone = true;
            double since = game.Time, heardAfter = double.PositiveInfinity;
            off.Match.Ask(AskKind.Pause, HeadsetOff);
            for (int i = 0; i < 60; i++)
            {
                game.RunWithoutPictures(off, 0.1);
                heardAfter = other.Match.Truth.Phase == Phase.Paused ? Math.Min(heardAfter, game.Time - since) : heardAfter;
            }
            bool isPaused = AreBoth(game, Phase.Paused);
            off.IsGone = false;
            off.Match.Ask(AskKind.Clear, HeadsetOff);
            return (IsPaused: isPaused, HeardAfter: heardAfter, GoesOn: PlaysOn(game));
        });
        double slowest = games.Max(game => game.HeardAfter);
        Check("tennis match: a headset that is off stops the game soon, without a single picture", games.All(game => game.IsPaused) && slowest < 1.0, $"after {slowest:F1} s at the most");
        Check("tennis match: and it goes on when it is on again", games.All(game => game.GoesOn));
    }

    /// <summary>
    /// A break that was over before the friend had heard of it. He gets the whole match first, and then the old wish for the
    /// break. Once that began a break that nobody could end.
    /// </summary>
    private static void OldPause()
    {
        bool[] games = All(3 * Games, seed =>
        {
            Setting setting = Clean(seed);
            setting.Line.ForgetsEvents = true;
            var game = new TwoPcs(setting);
            game.Run(AFewRallies);
            game.Run(60, () => game.A.Match.Truth.Phase == Phase.Hold && game.A.Match.Truth.Word == Side.A);
            var lost = new List<BadLink.Parcel>();
            game.CutLine(4);
            game.OnSaid = (pc, parcel) =>
            {
                if (pc == game.A && parcel.Type == Codec.AskEvent && lost.Count == 0)
                {
                    lost.Add(parcel);
                }
            };
            // Two of them, for the copy of the last message gets there in any case.
            foreach (byte why in new[] { Connection, HeadsetOff })
            {
                game.A.Match.Ask(AskKind.Pause, why);
                game.A.Match.Ask(AskKind.Clear, why);
            }
            game.Run(8);
            foreach (BadLink.Parcel parcel in lost)
            {
                game.B.Match.OnEvent(parcel.Type, parcel.Data, parcel.Floats, game.B.Now);
            }
            bool isPaused = false;
            game.OnFrame = (pc, _) => isPaused |= pc.Match.Truth.Phase == Phase.Paused;
            game.Run(15);
            return lost.Count == 1 && !isPaused && PlaysOn(game);
        });
        Check("tennis match: a break that is long over never begins again", games.All(isFine => isFine), $"{games.Count(isFine => isFine)} of {games.Length}");
    }

    /// <summary>The same, but the old wish comes in a sheet that is older than the rule which ended it.</summary>
    private static void OldSheet()
    {
        var rules = new MatchRules { BestOf = 1, Serve = ServeRules.Normal, First = Side.B };
        TennisChain one = new(new Referee(rules), Side.A), two = new(new Referee(rules), Side.B);
        two.Ask(AskKind.Pause, Connection, FixTo.Let);
        two.Ask(AskKind.Clear, Connection, FixTo.Let);
        string old = two.ToSheet();
        bool isRuled = two.TryRuleAsk(out RuleMessage rule) && rule.What == RuleKind.Clear;
        var link = new ChainLink { Kind = LinkKind.Rule, Rule = rule };
        isRuled &= two.Commit(ref link) && one.Take(link, 0) == Arrival.Applied;
        one.TakeSheet(old, false);
        const char Open = ';';
        Check("tennis match: and not by an old sheet either", isRuled && old.Contains(Open) && !one.ToSheet().Contains(Open), one.ToSheet());
    }

    /// <summary>However it came about: a break that nobody wants any more ends by itself when both are ready.</summary>
    private static void PauseOfNobody()
    {
        bool[] games = All(3 * Games, seed =>
        {
            var game = new TwoPcs(Clean(seed, 5));
            game.Run(AFewRallies);
            game.Run(60, () => game.B.Match.Truth.Phase == Phase.Hold && game.B.Match.Truth.Word == Side.B);
            var ask = new AskMessage { What = AskKind.Pause, Why = Menu, Number = 40, About = Codec.NumberOf(game.B.Match.Count) };
            game.B.Match.OnEvent(Codec.AskEvent, ask.Number, Codec.Pack(ask, game.B.Match.Round), game.B.Now);
            game.Run(60, () => AreBoth(game, Phase.Paused)); // Only B knows of it, so it waits until B has the word between two rallies.
            return AreBoth(game, Phase.Paused) && PlaysOn(game, 16);
        });
        Check("tennis match: a break that nobody has asked for ends by itself", games.All(isFine => isFine), $"{games.Count(isFine => isFine)} of {games.Length}");
    }

    /// <summary>
    /// Both go on with an old match, but the line hangs before one of them has the friend's sheet. Meanwhile he presses this
    /// and that, and there is an alarm.
    /// </summary>
    private static void EarlyWishes()
    {
        var games = All(4 * Games, seed =>
        {
            const byte Ship = 43;
            var game = new TwoPcs(Clean(seed, 5));
            game.Run(AFewRallies);
            game.Run(60, () => AreBoth(game, Phase.Hold));
            TwoPcs.Pc waits = seed % 2 == 0 ? game.A : game.B;
            game.StartAnew(waits, waits.Match.ToSheet(), game.Other(waits).Match.ToSheet());
            game.CutLine(6);
            for (int i = 0; i < 5 + seed / 4 % 5; i++)
            {
                game.Run(0.4);
                waits.Match.Ask(i % 2 == 0 ? AskKind.Pause : AskKind.Clear, HeadsetOff);
            }
            waits.Match.Ask(AskKind.Clear, HeadsetOff);
            waits.Match.Ask(AskKind.Pause, Ship);
            bool isLong = seed % 4 < 2; // The alarm outlasts the wait.
            if (!isLong)
            {
                waits.Match.Ask(AskKind.Clear, Ship);
            }
            game.Run(10);
            bool holds = !isLong || AreBoth(game, Phase.Paused);
            if (isLong)
            {
                waits.Match.Ask(AskKind.Clear, Ship);
            }
            game.A.Match.Ask(AskKind.Ready);
            game.B.Match.Ask(AskKind.Ready);
            return (Holds: holds, GoesOn: PlaysOn(game));
        });
        Check("tennis match: an alarm that begins while an old match waits for the friend stops it", games.All(game => game.Holds));
        Check("tennis match: and one that is over by then, or later, locks nobody in", games.All(game => game.GoesOn), $"{games.Count(game => game.GoesOn)} of {games.Length}");
    }
}
