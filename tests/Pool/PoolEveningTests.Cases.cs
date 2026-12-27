using System;
using System.Collections.Generic;
using HundoBuddy;
using HundoBuddy.Halls;
using HundoBuddy.Pool;
using HundoBuddy.Tennis;

namespace HundoBuddyTests.Pool;

// What can happen to two friends in a submarine in the middle of a game (POOL.md 14). Each time the same match has to go
// on afterwards on both PCs, or somebody has to be told why not.
internal static partial class PoolEveningTests
{
    private static readonly PoolButton[] AllGames = { PoolButton.EightBall, PoolButton.NineBall, PoolButton.Snooker, PoolButton.TenBall, PoolButton.Straight,
        PoolButton.Blackball, PoolButton.Killer, PoolButton.Speed };

    /// <summary>A match of the two that has been going on for a few shots.</summary>
    private static EveningPair Playing(int seed, PoolButton game, int shots = 3)
    {
        var pair = new EveningPair(seed, isLowerFirst: seed % 2 == 0);
        pair.Agree(game);
        if (!pair.Until(() => pair.A.Match.Version >> 8 >= shots && pair.B.Match.Version >> 8 >= shots, 300))
        {
            pair.Faults.Add($"no {shots} shots: {pair}");
        }
        return pair;
    }

    /// <summary>The match goes on: both have the same, and somebody strikes again.</summary>
    private static string GoesOn(EveningPair pair, int number, double within = 40)
    {
        PoolGame game = pair.A.Match?.Rules.Game ?? PoolGame.Practice;
        if (game == PoolGame.Practice || !pair.Until(() => pair.IsSame && pair.A.Match.Rules.Game == game, within))
        {
            return $"{number}: they don't have the same match: {pair} ";
        }
        int shot = pair.A.Match.Version >> 8;
        bool isStruck = pair.Until(() => (byte)((pair.A.Match.Version >> 8) - shot) >= 2 && pair.IsSame || pair.A.Match.Now.Phase == PoolPhase.Match, 200);
        return isStruck ? "" : $"{number}: nobody strikes any more: {pair} ";
    }

    /// <summary>In the middle of a shot, once of this player and once of the other one.</summary>
    private static void UntilShotOf(EveningPair pair, Side who) =>
        pair.Until(() => pair.A.Match.Moment == PoolMoment.Shot && pair.B.Match.Moment == PoolMoment.Shot && pair.A.Match.Now.Turn == who
            && pair.A.Match.Run.Known > 0.5, 200);

    private static void FriendGoes()
    {
        string bad = "", crashed = "";
        int cases = 0;
        for (int i = 0; i < 16; i++)
        {
            EveningPair pair = Playing(100 + i, AllGames[i % 8]);
            UntilShotOf(pair, i % 4 < 2 ? Side.A : Side.B);
            int before = pair.A.Match.Version >> 8;
            bool isCrash = i % 2 == 1;
            if (isCrash)
            {
                pair.B.IsOn = false;
            }
            else
            {
                pair.B.Evening.Leave();
            }
            pair.Run(20);
            if (pair.A.Match.Now.Phase == PoolPhase.Match)
            {
                continue; // It was the last shot.
            }
            cases++;
            bool waits = pair.A.Evening.IsCut && pair.A.Page == PoolPage.Cut && pair.A.Match.Moment == PoolMoment.Rest;
            int then = pair.A.Match.Version;
            pair.Run(280);
            waits &= pair.A.Match.Version == then && pair.A.Match.Version >> 8 >= before;
            if (isCrash)
            {
                pair.RestartB();
                pair.Run(3);
            }
            pair.B.Take();
            string wrong = (waits ? "" : $"{i}: it doesn't wait: {pair} ") + GoesOn(pair, i) + pair.Wrong;
            bad += isCrash ? "" : wrong;
            crashed += isCrash ? wrong : "";
        }
        Check("the friend hangs up his cue in the middle of a shot and comes back after 5 minutes: the match goes on", bad.Length == 0 && cases > 12,
            $"{cases} times {bad}");
        Check("his game crashes in the middle of a shot, and he comes back without knowing anything: the match goes on", crashed.Length == 0, crashed);
    }

    /// <summary>Both are thrown out of the hall: the ship is destroyed, or both die. They meet again in another ship.</summary>
    private static void BothGo()
    {
        string bad = "";
        for (int i = 0; i < 8; i++)
        {
            EveningPair pair = Playing(130 + i, AllGames[(i * 3) % 8]);
            UntilShotOf(pair, i % 2 == 0 ? Side.A : Side.B);
            pair.A.Evening.Leave();
            pair.Run(i % 3);
            pair.B.Evening.Leave();
            pair.A.IsAboard = pair.B.IsAboard = false;
            pair.Run(60);
            pair.A.IsAboard = pair.B.IsAboard = true;
            pair.Run(1);
            (i % 4 < 2 ? pair.A : pair.B).Take();
            pair.Run(i % 5);
            (i % 4 < 2 ? pair.B : pair.A).Take();
            pair.Run(8);
            bad += GoesOn(pair, i) + pair.Wrong;
        }
        Check("both have to leave the ship in the middle of a shot, and the match goes on in the next one", bad.Length == 0, bad);
    }

    /// <summary>An alarm, the menu, or a headset that lies on the table: nobody strikes, and nothing is lost.</summary>
    private static void Stops()
    {
        string bad = "";
        for (int i = 0, seed = 150; i < 9; i++, seed++)
        {
            EveningPair pair = Playing(seed, AllGames[i % 8]);
            UntilShotOf(pair, i % 2 == 0 ? Side.A : Side.B);
            switch (i % 3)
            {
                case 0: // Water comes in. Both see the alarm.
                    pair.A.IsStopped = pair.B.IsStopped = true;
                    pair.Run(25);
                    int shot = pair.A.Match.Version;
                    pair.Run(60);
                    bad += pair.A.Match.Moment != PoolMoment.Rest || pair.A.Match.Version != shot ? $"{i}: somebody plays in an alarm: {pair} " : "";
                    pair.A.IsStopped = pair.B.IsStopped = false;
                    break;
                case 1: // The headset is off for ten minutes.
                    pair.B.HasPictures = false;
                    pair.Run(600);
                    if (pair.A.News.Exists(news => news.Kind == PoolNewsKind.MatchOver))
                    {
                        i--; // It was his friend's turn, who has potted all that was left: another evening.
                        continue;
                    }
                    bad += pair.B.Match.Version >> 8 > (pair.A.Match.Version >> 8) + 1 ? $"{i}: he plays without his headset " : "";
                    pair.B.HasPictures = true;
                    break;
                default: // The line is dead for a minute, and nobody does anything about it.
                    pair.Cut(60);
                    pair.Run(30);
                    bad += pair.A.Evening.IsCut && pair.A.Page == PoolPage.Cut ? "" : $"{i}: nobody says that the line is dead: {pair} ";
                    pair.Run(31);
                    break;
            }
            bad += GoesOn(pair, i) + pair.Wrong;
        }
        Check("an alarm, a headset that is off for ten minutes, a dead line: the match goes on", bad.Length == 0, bad);
    }

    /// <summary>
    /// His PC stands still for a few seconds just when one more match begins, in which it is known who breaks. Then the match
    /// and its first strike arrive in one picture, before he has seen anything of it.
    /// </summary>
    private static void Stalls()
    {
        string bad = "";
        int cases = 0;
        for (int i = 0; i < 16; i++)
        {
            var pair = new EveningPair(340 + i); // The lower number starts the match, so A has it first.
            pair.Agree(AllGames[i % 8]);
            byte number = pair.A.Match.Number;
            pair.A.Evening.Talk.Offer(pair.A.Match.Rules, pair.A.Match.Me, 0, pair.A.Match.Me, pair.A.Now); // As "One more match" does it.
            pair.Until(() => pair.A.Match.Number != number, 20);
            pair.IsBStuck = true;
            bool isStruck = pair.Until(() => pair.A.Match.Moment == PoolMoment.Shot, 20);
            pair.Run(0.2);
            pair.IsBStuck = false;
            pair.Run(0.2);
            cases += isStruck && pair.B.Match.Number != number ? 1 : 0;
            double begins = pair.B.Match.RunBegan - pair.B.Shown;
            bad += pair.B.Match.Moment == PoolMoment.Shot && begins < 0.5 ? "" : $"{i}: the break is seen in {begins:0} s ";
            bad += GoesOn(pair, i) + pair.Wrong;
        }
        Check("his PC stands still until the match has begun and the break is struck: he sees it, and the match goes on", bad.Length == 0 && cases == 16,
            $"{cases} times {bad}");
    }

    /// <summary>The line is dead, and I hit a few balls alone until it is back.</summary>
    private static void AloneMeanwhile()
    {
        string bad = "";
        for (int i = 0; i < 8; i++)
        {
            EveningPair pair = Playing(170 + i, AllGames[i % 8]);
            pair.Cut(90);
            pair.Run(20);
            EveningPc one = i % 2 == 0 ? pair.A : pair.B;
            one.Press(PoolButton.PlayAlone);
            pair.Run(2);
            bad += one.Evening.IsKnockUp && one.Match.MayStrike ? "" : $"{i}: he can't play alone: {pair} ";
            pair.Run(69);
            bad += pair.Until(() => pair.IsSame && pair.A.Match.Rules.Game != PoolGame.Practice, 40) ? GoesOn(pair, i) : $"{i}: not together again: {pair} ";
            bad += pair.Wrong;
        }
        Check("alone while the line is dead, and then the old match goes on by itself", bad.Length == 0, bad);
    }

    /// <summary>
    /// The same, but I have pressed "Practice" as well, or have even chosen other balls to practise with. The friend waits at
    /// our table all the time, so the match has to come back by itself all the same.
    /// </summary>
    private static void PracticeMeanwhile()
    {
        string bad = "";
        for (int i = 0; i < 12; i++)
        {
            EveningPair pair = Playing(180 + i, AllGames[i % 8]);
            pair.Cut(i % 2 == 0 ? 12 : 90);
            pair.Run(9);
            EveningPc one = i % 4 < 2 ? pair.A : pair.B;
            one.Press(PoolButton.PlayAlone, PoolButton.Practice);
            one.Practises = 1;
            bad += pair.Until(() => one.Shots > 0 && one.Match.Moment == PoolMoment.Rest && one.Evening.IsAt, 60) ? "" : $"{i}: he can't practise: {pair} ";
            if (i % 3 == 0 && !one.Evening.IsShared)
            {
                one.Press(PoolButton.NewRack);
            }
            else if (i % 3 == 1 && !one.Evening.IsShared)
            {
                one.Press(PanelButton.NextPage);
                one.ReadPanel();
                if (Array.IndexOf(one.Buttons, (PanelButton)PoolButton.OtherGame) >= 0)
                {
                    one.Press(PoolButton.OtherGame, PoolButton.Snooker, PoolButton.Practice);
                }
            }
            bad += pair.Until(() => pair.IsSame && pair.A.Match.Rules.Game != PoolGame.Practice, 140) ? GoesOn(pair, i) : $"{i}: not together again: {pair} ";
            bad += pair.Wrong;
        }
        Check("practice while the line is dead, and then the old match goes on by itself", bad.Length == 0, bad);

        EveningPair apart = Playing(198, PoolButton.EightBall);
        apart.Cut(12);
        apart.Run(9);
        string dead = Words(apart.B);
        apart.A.Press(PoolButton.PlayAlone);
        apart.A.Out.Eats = apart.B.Out.Eats = parcel => // His PC never asks for the match, whatever the reason.
            parcel.Type == PeerEvents.PoolTable && PoolCodec.TryRead(parcel.Floats, out PoolTableMessage message) && message.Word == PoolTableWord.Offer;
        apart.Run(20);
        string alone = Words(apart.B);
        Check("the friend reads that there is no word, or that somebody plays on alone, as it is", dead == "Waiting for Ada/No word from your friend. The game waits."
            && alone == "Ada plays on alone/Your friend plays on alone. The game waits." && apart.Wrong.Length == 0, $"{dead}; {alone} {apart.Wrong}");

        // Ben goes, and Cleo practises with his cue. The game still waits for Ben, and not for her.
        EveningPair third = Playing(199, PoolButton.EightBall).WithThird();
        third.Run(2);
        third.B.IsOn = false;
        third.Until(() => third.A.Page == PoolPage.Cut && third.A.Match.Moment == PoolMoment.Rest, 40);
        third.C.Take();
        third.C.Press(PoolButton.Practice);
        third.Run(12);
        string other = Words(third.A);
        Check("another friend takes the free cue while the game waits: nobody mixes the two up", other == "Waiting for Ben/No word from your friend. The game waits."
            && third.A.Evening.FriendsName == "Cleo" && third.Wrong.Length == 0, $"{other} {third} {third.Wrong}");
    }

    /// <summary>
    /// The match is over when the line dies, and one of the two plays on alone. There is no game that waits, so nobody may
    /// say so, and the two come together again without a button, whatever he has begun in the meantime.
    /// </summary>
    private static void OverMeanwhile()
    {
        string bad = "";
        double longest = 0;
        int asked = 0;
        for (int i = 0; i < 32; i++)
        {
            var pair = new EveningPair(360 + i, isLowerFirst: i % 2 == 0);
            pair.Agree(AllGames[i % 6]);
            pair.A.Plays = pair.B.Plays = false;
            (EveningPc one, EveningPc other) = i % 8 < 4 ? (pair.A, pair.B) : (pair.B, pair.A);
            one.Match.Do(one.Match.Me, PoolWish.GiveUp);
            pair.Until(() => pair.IsSame && one.Match.Now.Phase == PoolPhase.Over, 10);
            while (one.Match.Now.Phase == PoolPhase.Over && pair.Time < 200)
            {
                one.Match.Do(one.Match.Me, PoolWish.NextRack);
                pair.Until(() => pair.IsSame && one.Match.Now.Phase != PoolPhase.Over, 10);
                one.Match.Do(one.Match.Me, PoolWish.GiveUp);
                pair.Until(() => pair.IsSame && one.Match.Now.Phase >= PoolPhase.Over, 10);
            }
            bool isOver = pair.IsSame && other.Match.Now.Phase == PoolPhase.Match;
            pair.Cut(20);
            if (i % 4 is 1 or 2)
            {
                one.Press(PoolButton.OneMore);
            }
            pair.Run(9);
            string words = Words(other);
            bad += isOver && words.EndsWith("/No word from your friend.") && !words.StartsWith("Waiting") ? "" : $"{i}: {isOver} \"{words}\" ";
            one.Press(PoolButton.PlayAlone);
            pair.Run(1);
            if (i % 4 == 1)
            {
                one.Press(PoolButton.Withdraw);
            }
            else if (i % 4 == 3)
            {
                one.Press(PoolButton.OtherGame, PoolButton.NineBall, PoolButton.Practice); // He asks for his own rack as soon as he can.
            }
            pair.Until(() => pair.Time > other.Out.CutUntil, 20);
            double from = pair.Time;
            other.Plays = other.Answers = i % 4 == 2; // "One more match" is still asked, and only that needs a yes.
            one.Answers = false;
            bool isTogether = pair.Until(() =>
            {
                words = Words(other);
                bad += words.Contains("waits") || words.Contains("goes on") ? $"{i}: \"{words}\" " : "";
                asked += other.Page == PoolPage.Asked ? 1 : 0;
                return pair.IsSame && (i % 4 != 2 || one.Match.Rules.Game != PoolGame.Practice);
            }, 30);
            longest = Math.Max(longest, pair.Time - from);
            bad += (isTogether ? "" : $"{i}: not together again: {pair} ") + pair.Wrong;
        }
        Check("the match is over, the line dies, and one plays on alone: they share the balls again by themselves", bad.Length == 0 && asked > 0,
            $"after {longest:0.0} s at most {bad}");
    }

    /// <summary>
    /// The line is dead, one plays on alone and asks for another game. The friend still waits at the old one when he gets the
    /// question: he can say yes or no, and with a no the old one still waits.
    /// </summary>
    private static void AsksMeanwhile()
    {
        string bad = "";
        for (int i = 0; i < 12; i++)
        {
            EveningPair pair = Playing(400 + i, AllGames[new[] { 0, 2, 4, 5 }[i % 4]]); // None that can be over with the break.
            pair.A.Answers = pair.B.Answers = false;
            (EveningPc one, EveningPc other) = i % 4 < 2 ? (pair.A, pair.B) : (pair.B, pair.A);
            pair.Cut(20);
            pair.Until(() => one.Page == PoolPage.Cut && one.Match.Moment == PoolMoment.Rest, 19);
            one.Press(PoolButton.PlayAlone, PoolButton.OtherGame, PoolButton.NineBall, PoolButton.WithFriend, PoolButton.Start);
            bool isAsked = pair.Until(() => other.Page == PoolPage.Asked, 30);
            string words = Words(other);
            bad += isAsked && words.EndsWith("/Your friend wants to play 9-ball.") ? "" : $"{i}: he isn't asked: {words} {pair} ";
            if (!isAsked)
            {
                continue;
            }
            uint kept = other.Match.Kept;
            if (i % 3 == 0)
            {
                other.Press(PanelButton.Yes);
                bad += pair.Until(() => pair.IsSame && one.Match.Rules.Game == PoolGame.NineBall && one.Match.Kept != kept, 20) ? GoesOn(pair, i)
                    : $"{i}: no new game: {pair} ";
            }
            else
            {
                other.Press(PanelButton.NotYet);
                pair.Run(3);
                bad += other.Page == PoolPage.Cut && other.Match.Kept == kept ? "" : $"{i}: his game doesn't wait any more: {pair} ";
                if (i % 3 == 1)
                {
                    one.Press(PanelButton.GoOn);
                }
                bad += pair.Until(() => pair.IsSame && one.Match.Rules.Game != PoolGame.Practice, 20) ? GoesOn(pair, i) : $"{i}: the old game is lost: {pair} ";
            }
            bad += pair.Wrong;
        }
        Check("one asks for another game while the friend waits at the old one: he can answer, and after a no the old one goes on", bad.Length == 0, bad);
    }

    /// <summary>
    /// The line dies with the first shot of a match, so only one of them has a match that is worth keeping. The other one plays
    /// on alone, and his PC knows nothing any more that could go on. Then the match has to be asked for by the one who has it.
    /// </summary>
    private static void OneHasIt()
    {
        string bad = "";
        int cases = 0;
        for (int i = 0; i < 12; i++)
        {
            var pair = new EveningPair(420 + i, isLowerFirst: i % 2 == 0);
            pair.Agree(AllGames[new[] { 0, 2, 4, 5 }[i % 4]]);
            pair.Until(() => pair.A.Match.MayStrike || pair.B.Match.MayStrike, 20);
            pair.Cut(25);
            pair.Until(() => pair.A.Shots + pair.B.Shots > 0, 15);
            pair.Run(1);
            (EveningPc one, EveningPc other) = pair.A.Shots == 0 ? (pair.A, pair.B) : (pair.B, pair.A);
            if (one.Shots > 0 || other.Shots == 0 || !pair.Until(() => one.Page == PoolPage.Cut && other.Match.Moment == PoolMoment.Rest, 20))
            {
                continue;
            }
            cases++;
            one.Press(PoolButton.PlayAlone);
            if (i % 3 == 1)
            {
                one.Press(PoolButton.Practice);
            }
            int shot = other.Match.Version >> 8;
            one.Answers = i % 3 == 1; // Balls that he has chosen himself aren't taken from him without a question.
            other.Answers = false;
            bool isTogether = pair.Until(() => pair.IsSame && one.Match.Rules.Game != PoolGame.Practice, 60);
            bad += isTogether && one.Match.Version >> 8 >= shot ? GoesOn(pair, i) : $"{i}: the match is lost: {pair} ";
            bad += pair.Wrong;
        }
        Check("only one of them has the first shot of a match: it goes on by itself all the same", bad.Length == 0 && cases >= 6, $"{cases} times {bad}");

        bad = "";
        for (int i = 0; i < 8; i++)
        {
            // He comes back into a match that has no shot yet, and the line dies before he has got the balls of it.
            var pair = new EveningPair(440 + i, isLowerFirst: i % 2 == 0);
            pair.Agree(AllGames[i % 7]); // Not speed pool: there somebody can strike at once.
            pair.B.IsOn = false;
            pair.Run(3);
            pair.RestartB();
            pair.A.Out.Eats = parcel => parcel.Type == 0;
            pair.B.Take();
            bool isEmpty = pair.Until(() => pair.B.Evening.IsShared && pair.B.Match.IsEmpty, 20);
            pair.Cut(15);
            pair.Until(() => pair.A.Page == PoolPage.Cut, 14);
            isEmpty &= pair.A.Press(PoolButton.PlayAlone) && pair.B.Match.IsEmpty;
            pair.A.Out.Eats = null;
            pair.A.Answers = pair.B.Answers = false;
            bool isTogether = pair.Until(() => pair.IsSame && pair.A.Match.Layout.On != 0 && pair.B.Match.Layout.On != 0, 40)
                && pair.A.Match.Rules.Game == PoolGame.Practice; // Nobody has the old one, so it isn't made up anew.
            bad += (isEmpty && isTogether ? "" : $"{i}: {isEmpty} {pair} ") + pair.Wrong;
        }
        Check("the line dies before he has the balls of the match that he comes to: nobody waits for a match that isn't there", bad.Length == 0, bad);
    }

    private static string Words(EveningPc pc)
    {
        pc.ReadPanel();
        PoolPage page = pc.Evening.Page(new PoolAround { HasSeenDanger = true }, out PoolPageFacts facts);
        return pc.Evening.Board(pc.Shown, out _).Main + "/" + PoolPages.Title(page, facts);
    }

    /// <summary>A match against the computer isn't thrown away because a friend comes, and he isn't ignored.</summary>
    private static void FriendDisturbs()
    {
        string bad = "";
        for (int i = 0; i < 6; i++)
        {
            var pair = new EveningPair(190 + i, isLowerFirst: i % 2 == 0);
            pair.Run(1);
            EveningPc me = pair.A;
            me.Answers = false;
            me.Take();
            pair.Run(1);
            me.Press(PoolButton.OtherGame, PoolButton.NineBall, PoolButton.Hard, PoolButton.Start);
            pair.Until(() => me.Shots >= 3, 200);
            pair.B.Take();
            bool isAsked = pair.Until(() => me.Page == PoolPage.Asked, 10);
            bad += isAsked && me.Match.Rules.Game == PoolGame.NineBall ? "" : $"{i}: nobody asks me: {pair} ";
            me.Press(i % 3 == 0 ? PanelButton.NotYet : PanelButton.Yes);
            if (i % 3 == 0)
            {
                int shot = me.Shots;
                bad += pair.Until(() => me.Shots > shot + 2, 200) && !me.Evening.IsShared ? "" : $"{i}: my match has stopped: {pair} ";
                bad += string.Join("", pair.B.Lines).Contains("not yet") ? "" : $"{i}: he wasn't told ";
                continue;
            }
            bad += pair.Until(() => pair.IsSame, 20) ? "" : $"{i}: they don't share: {pair} ";
            pair.B.Evening.Leave();
            pair.Run(3);
            me.ReadPanel();
            bad += me.Evening.HasKept && me.Page == PoolPage.Alone && me.Buttons[0] == PanelButton.GoOn ? "" : $"{i}: my match is lost: {pair} ";
            me.Press(PanelButton.GoOn);
            int shots = me.Shots;
            bad += me.Match.Rules.Game == PoolGame.NineBall && pair.Until(() => me.Shots > shots + 2, 200) ? "" : $"{i}: it doesn't go on: {pair} ";
            bad += pair.Wrong;
        }
        Check("a friend comes to a match against the computer: I am asked, and my match can go on later", bad.Length == 0, bad);
    }

    /// <summary>I hang up my cue against the computer and come back: "Go on". The session ends: nothing of it is left.</summary>
    private static void Kept()
    {
        var pair = new EveningPair(200);
        pair.B.IsOn = false;
        EveningPc me = pair.A;
        me.Take();
        pair.Run(1);
        me.Press(PoolButton.OtherGame, PoolButton.Snooker, PoolButton.Easy, PoolButton.Reds10, PoolButton.LargeTable, PoolButton.Start);
        pair.Until(() => me.Shots >= 4, 300);
        PoolMatch match = me.Match;
        me.Evening.Leave();
        pair.Run(300);
        me.Take();
        pair.Run(1);
        bool isOffered = me.Page == PoolPage.Alone && me.Buttons[0] == PanelButton.GoOn;
        me.Press(PanelButton.GoOn);
        int shots = me.Shots;
        bool isSame = ReferenceEquals(match, me.Match) && match.Rules.Reds == 10 && match.Rules.Table == TableSize.Snooker12;
        bool goesOn = pair.Until(() => me.Shots >= shots + 3, 300);
        Check("a match against the computer is kept while I am away", isOffered && isSame && goesOn && match.Thinking < 60, $"{isOffered} {isSame} {pair}");
        me.Evening.Leave();
        me.Evening.Clear();
        me.Take();
        pair.Run(1);
        Check("the session ends, and nothing of it is left", !me.Evening.HasKept && me.Buttons[0] == (PanelButton)PoolButton.Snooker && pair.Wrong.Length == 0,
            $"{me.Page} {string.Join(" ", me.Buttons)} {pair.Wrong}");
    }

    /// <summary>I hang up my cue while the computer aims. When the match goes on, it aims anew, and I see and hear its stroke.</summary>
    private static void LeftAtBall()
    {
        string bad = "";
        for (int i = 0; i < 6; i++)
        {
            var pair = new EveningPair(203 + i);
            pair.B.IsOn = false;
            EveningPc me = pair.A;
            me.Take();
            pair.Run(1);
            me.Press(PoolButton.OtherGame, PoolButton.EightBall, i % 2 == 0 ? PoolButton.Normal : PoolButton.Hard, PoolButton.Start);
            if (!pair.Until(() => me.Shots >= 2 && me.Evening.Robot.IsAtBall && me.Match.Moment == PoolMoment.Rest, 300))
            {
                bad += $"{i}: the computer never aims: {pair} ";
                continue;
            }
            PoolMatch match = me.Match;
            if (i % 3 == 2)
            {
                me.Press(PanelButton.NextPage);
                me.Evening.Leave();
                pair.Run(0.5);
            }
            else
            {
                me.Evening.Leave();
                pair.Run(30);
            }
            me.Take();
            pair.Run(1);
            me.Press(PanelButton.GoOn);
            int shots = me.Shots;
            double wentOn = me.Shown;
            bool isStruck = pair.Until(() => me.Shots > shots, 60);
            bad += isStruck && ReferenceEquals(match, me.Match) && match.RunBegan > wentOn + 0.5 ? "" : $"{i}: struck {match.RunBegan - wentOn:0.0} s after it went on: {pair} ";
            bad += pair.Wrong;
        }
        Check("a match that was put away while the computer aimed goes on with a stroke that is seen", bad.Length == 0, bad);
    }

    /// <summary>One of them is in another Cyclops, or has an older HundoBuddy: they aren't at one table, and nothing waits for him.</summary>
    private static void Apart()
    {
        var pair = new EveningPair(210);
        pair.B.IsAboard = false;
        pair.Run(1);
        pair.A.Take();
        pair.B.Take();
        pair.Run(20);
        bool isApart = !pair.A.Evening.IsShared && !pair.B.Evening.IsShared && !pair.A.Evening.Talk.HasOpponent && pair.A.Evening.Talk.End == Side.A
            && pair.B.Evening.Talk.End == Side.A;
        pair.A.ReadPanel();
        isApart &= pair.A.Page == PoolPage.Alone;
        pair.B.IsAboard = true; // He brings his cue over.
        bool isTogether = pair.Until(() => pair.IsSame, 30);
        Check("two Cyclopses with a table each, and then both are in one", isApart && isTogether && pair.Wrong.Length == 0, $"{isApart} {pair} {pair.Wrong}");

        EveningPair playing = Playing(212, PoolButton.EightBall);
        UntilShotOf(playing, Side.B);
        playing.B.IsAboard = false; // He has died and wakes at home. His own PC takes the cue away from him a moment later.
        playing.Run(2);
        playing.B.Evening.Leave();
        playing.Run(40);
        bool waits = playing.A.Evening.IsCut;
        playing.B.IsAboard = true;
        playing.Run(1);
        playing.B.Take();
        string on = GoesOn(playing, 0);
        Check("he dies, wakes at home and swims back: the match has waited", waits && on.Length == 0 && playing.Wrong.Length == 0, $"{waits} {on}{playing.Wrong}");
    }

    /// <summary>The rules of whoever offers count for both, and nobody else's settings change them.</summary>
    private static void Settings()
    {
        var pair = new EveningPair(220);
        pair.A.Evening.Wants = new PoolWants { Length = MatchLength.Long, Cloth = ClothSpeed.Slow, IsStrict = true };
        pair.B.Evening.Wants = new PoolWants { Length = MatchLength.Short, Cloth = ClothSpeed.Fast, IsCalled = true };
        pair.Agree(PoolButton.EightBall);
        PoolRules a = pair.A.Match.Rules, b = pair.B.Match.Rules;
        Check("the rules of whoever offers count for both", a.Equals(b) && b.RaceA == 5 && b.Cloth == ClothSpeed.Slow && b.IsStrict && b.Calls == CallRule.Off
            && pair.Wrong.Length == 0, $"{b.RaceA} {b.Cloth} {b.IsStrict} {pair.Wrong}");
        PoolEvening evening = pair.A.Evening;
        evening.Wants = new PoolWants { Cloth = ClothSpeed.Normal };
        ClothSpeed snooker = evening.RulesFor(PoolGame.Snooker).Cloth, nine = evening.RulesFor(PoolGame.NineBall).Cloth;
        evening.Wants = new PoolWants { Cloth = ClothSpeed.Slow };
        Check("snooker has a fast cloth unless somebody wants a slow one", snooker == ClothSpeed.Fast && nine == ClothSpeed.Normal
            && evening.RulesFor(PoolGame.Snooker).Cloth == ClothSpeed.Slow);
    }

    /// <summary>What the button says names whoever plays next. That isn't a friend in a match against the computer.</summary>
    private static void Safety()
    {
        var alone = new EveningPair(225);
        alone.B.IsOn = false;
        alone.A.Take();
        alone.Run(1);
        alone.A.Press(PoolButton.OtherGame, PoolButton.EightBall, PoolButton.Easy, PoolButton.Start);
        string computer = SafetyOf(alone, alone.A), friend = SafetyOf(Playing(226, PoolButton.EightBall), null);
        Check("the button Safety says who plays next", computer == "Safety: the computer plays next, whatever falls"
            && friend is "Safety: Ada plays next, whatever falls" or "Safety: Ben plays next, whatever falls", $"{computer}; {friend}");
    }

    /// <summary>I play the computer, and my friend takes the other cue. He reads why my balls aren't his, and one question later we play.</summary>
    private static void BesideTheComputer()
    {
        var pair = new EveningPair(227);
        EveningPc me = pair.A, friend = pair.B;
        me.Take();
        pair.Run(1);
        string alone = me.Evening.Board(me.Shown, out _).Small;
        me.Press(PoolButton.OtherGame, PoolButton.EightBall, PoolButton.Easy, PoolButton.Start);
        pair.Run(20);
        me.Answers = false; // I am asked, and don't look at the panel.
        friend.Take();
        bool isAskedAtOnce = pair.Until(() => me.Page == PoolPage.Asked, 6);
        pair.Run(12);
        PoolWords.Lines reads = friend.Evening.Board(friend.Shown, out _);
        bool goesOn = me.Evening.Robot != null && !me.Evening.IsShared;
        friend.Press(PoolButton.OtherGame, PoolButton.EightBall, PoolButton.WithFriend, PoolButton.Start);
        bool isAsked = pair.Until(() => me.Page == PoolPage.Asked, 20);
        me.Answers = true; // He may have asked twice by now: for the balls, and for 8-ball. A yes only counts for what is on my panel.
        bool isShared = pair.Until(() => me.Evening.IsShared && friend.Evening.IsShared && me.Match.Rules.Game == PoolGame.EightBall, 20);
        Check("he takes the other cue while I play the computer: the board says why he has balls of his own", alone == "Or just hit some balls"
            && reads.Main == "Choose a game on the panel" && reads.Small.EndsWith("has a game of their own") && isAskedAtOnce && goesOn, $"{reads.Main} / {reads.Small} {isAskedAtOnce} {goesOn}");
        Check("and when he asks and I say yes, we play each other", isAsked && isShared && me.Evening.Robot == null && pair.Wrong.Length == 0,
            $"{isAsked} {isShared} {pair.Wrong}");
    }

    /// <param name="who">Null: whoever's turn it is.</param>
    private static string SafetyOf(EveningPair pair, EveningPc who)
    {
        EveningPc one = null;
        pair.Until(() =>
        {
            one = who ?? (pair.A.Match.MayStrike ? pair.A : pair.B);
            return one.Match.MayStrike && one.Match.Now.Phase == PoolPhase.Shot;
        }, 200);
        one.Lines.Clear();
        one.Press(PanelButton.NextPage);
        one.Press(PoolButton.Safety);
        one.Step(one.Now);
        return string.Join("/", one.Lines);
    }

    /// <summary>From the pool to the tennis and back, ten times. The talk is what makes both go in the same moment.</summary>
    private static void Switches()
    {
        string bad = "";
        EveningPair pair = Playing(230, PoolButton.NineBall).Bad();
        for (int i = 0; i < 10; i++)
        {
            EveningPc asks = i % 2 == 0 ? pair.A : pair.B, asked = asks.Friend;
            HallKind to = i % 2 == 0 ? HallKind.Tennis : HallKind.Pool;
            asks.Outside.Clear();
            asked.Outside.Clear();
            asks.Evening.Talk.AskSwitch(to, asks.Now);
            bool isAgreed = pair.Until(() =>
            {
                if (to == HallKind.Pool && asked.Outside.Exists(news => news.Kind == PoolTalkKind.FriendWantsSwitch) && asked.Evening.Talk.DoesFriendOffer)
                {
                    asked.Evening.Talk.Answer(true, asked.Now); // The panel of the tennis asks him.
                }
                return Agreed(asks, to) && Agreed(asked, to);
            }, 30);
            bad += isAgreed ? "" : $"{i}: they didn't agree: {pair} ";
            foreach (EveningPc pc in new[] { pair.A, pair.B })
            {
                if (to == HallKind.Tennis)
                {
                    pc.Evening.Leave();
                }
                else
                {
                    pc.Take();
                }
            }
            pair.Run(4);
            if (to == HallKind.Pool)
            {
                pair.Until(() => pair.A.Evening.IsShared && pair.B.Evening.IsShared, 10); // The line is bad.
                Side one = pair.A.Evening.Talk.Place, other = pair.B.Evening.Talk.Place;
                bad += one != Side.None && one == Sides.Other(other) ? "" : $"{i}: they stand at {one} and {other} ";
                bad += GoesOn(pair, i);
            }
        }
        Check("from the pool to the tennis and back ten times, and it is still the same match", bad.Length == 0 && pair.Wrong.Length == 0, bad + pair.Wrong);
    }

    /// <summary>He wants to go over to the table tennis, and mine is switched off. Nobody goes, and both know something of it.</summary>
    private static void NoTennis()
    {
        EveningPair pair = Playing(235, PoolButton.EightBall);
        pair.B.Evening.HasNoTennis = true;
        pair.A.Lines.Clear();
        pair.B.Lines.Clear();
        pair.A.Evening.Talk.AskSwitch(HallKind.Tennis, pair.A.Now);
        bool isAsked = pair.Until(() => pair.B.Page == PoolPage.Asked, 3);
        bool isTold = pair.A.Lines.Contains("Ben: not yet") && pair.B.Lines.Contains("Ada wants table tennis, but yours is off");
        bool isOver = Agreed(pair.A, HallKind.Tennis) || Agreed(pair.B, HallKind.Tennis) || pair.A.Evening.Talk.IsMySwitchOpen;
        string on = GoesOn(pair, 0);
        Check("the friend wants table tennis, and mine is off: he hears no, and we play on", !isAsked && isTold && !isOver && on.Length == 0 && pair.Wrong.Length == 0,
            $"{isAsked} {isTold} {isOver} {string.Join("/", pair.A.Lines)} {string.Join("/", pair.B.Lines)} {on}{pair.Wrong}");
    }

    private static bool Agreed(EveningPc pc, HallKind to) => pc.Outside.Exists(news => news.Kind == PoolTalkKind.SwitchAgreed && news.To == to);

    /// <summary>Whole matches of two over a line that loses a fifth, from the buttons to the winner, and one more.</summary>
    private static void Together()
    {
        string bad = "";
        int shots = 0;
        for (int i = 0; i < AllGames.Length; i++)
        {
            var pair = new EveningPair(240 + i, isLowerFirst: i % 2 == 0);
            pair.A.Evening.Wants = new PoolWants { Length = MatchLength.Short, Cloth = ClothSpeed.Normal, IsCalled = i % 2 == 0, IsStrict = i % 3 == 0 };
            pair.Bad();
            pair.Agree(AllGames[i]);
            bool isOver = pair.Until(() => pair.IsSame && pair.A.Match.Now.Phase == PoolPhase.Match, 3600);
            bad += isOver && pair.A.Match.Now.Winner == pair.B.Match.Now.Winner ? "" : $"{AllGames[i]}: {pair} ";
            shots += pair.A.Shots;
            pair.Run(3);
            pair.B.Press(PoolButton.OneMore);
            byte number = pair.B.Match.Number;
            bad += pair.Until(() => pair.IsSame && pair.B.Match.Number != number && pair.A.Match.Now.Phase < PoolPhase.Over, 30) ? GoesOn(pair, i)
                : $"{AllGames[i]}: not one more: {pair} ";
            bad += pair.Wrong;
        }
        Check("every game with a friend over a bad line, from the buttons to the winner, and one more", bad.Length == 0, $"{shots} shots {bad}");
    }

    /// <summary>
    /// Two who press whatever is on the panel, hang up their cues and take them again, while the line drops, alarms come and
    /// one of the games crashes. Whatever they have made of it: afterwards two calm people can play a match.
    /// </summary>
    private static void Monkeys()
    {
        string bad = "";
        int pressed = 0, shots = 0;
        var pages = new HashSet<PoolPage>();
        for (int i = 0; i < 12; i++)
        {
            var pair = new EveningPair(260 + i, isLowerFirst: i % 2 == 0).Bad();
            var random = new Random(260 + i);
            foreach (EveningPc pc in new[] { pair.A, pair.B })
            {
                pc.Evening.Wants = new PoolWants { Length = MatchLength.Short, Cloth = ClothSpeed.Normal, IsCalled = true };
            }
            for (int minute = 0; minute < 12; minute++)
            {
                foreach (EveningPc pc in new[] { pair.A, pair.B })
                {
                    pc.Presses = 0.7;
                    pc.Practises = 0.2;
                    pc.Walks = 0.01;
                    pc.IsStopped = random.Next(8) == 0;
                    pc.HasPictures = random.Next(12) != 0;
                    pc.IsAboard = random.Next(12) != 0;
                    pc.Answers = random.Next(3) != 0;
                    if (!pc.IsAboard)
                    {
                        pc.Evening.Leave();
                    }
                }
                if (random.Next(5) == 0)
                {
                    pair.Cut(15);
                }
                for (int second = 0; second < 40; second++)
                {
                    pair.Run(1);
                    pages.Add(pair.A.Page);
                    pages.Add(pair.B.Page);
                }
                if (random.Next(10) == 0)
                {
                    pair.B.IsOn = false;
                    pair.Run(5);
                    shots += pair.B.Shots;
                    pressed += pair.B.Pressed;
                    pair.RestartB();
                }
            }
            string was = pair.ToString();
            foreach (EveningPc pc in new[] { pair.A, pair.B })
            {
                pc.Presses = pc.Walks = pc.Practises = 0;
                pc.IsStopped = false;
                pc.HasPictures = pc.IsAboard = pc.Answers = true;
                shots += pc.Shots;
                pressed += pc.Pressed;
                pc.Evening.Leave();
            }
            pair.Good();
            pair.Run(5);
            pair.A.Take();
            pair.B.Take();
            bool isShared = pair.Until(() => pair.IsSame, 40);
            bad += isShared ? "" : $"{i}: they don't come together: {pair} after {was} ";
            bad += isShared && pair.A.Match.Rules.Game != PoolGame.Practice ? GoesOn(pair, i) : "";
            bad += pair.Wrong;
        }
        Check("two who press every button, come, go and crash: nobody is stuck, and then they can play", bad.Length == 0 && pages.Count >= 14,
            $"{pressed} buttons, {shots} shots, {pages.Count} pages {bad}");
    }
}
