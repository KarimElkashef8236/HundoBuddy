using System;
using HundoBuddy.Tennis;

namespace HundoBuddyTests.Tennis;

using Pc = QuestionTable.Pc;
using Phase = HundoBuddy.Tennis.Phase; // The game has one, too.

/// <summary>
/// "Wrong call?", "Ready" and the breaks, on both PCs at once. A match must never stand still because of a page that
/// nobody can see or answer: so in every state of a question both have to see it, both can end it, and after that the
/// next serve can come.
/// </summary>
internal static partial class QuestionTests
{
    private static void Check(string name, bool ok, string detail = "") => Program.Check("tennis question: " + name, ok, detail);

    public static void Run()
    {
        Walk();
        Said();
        LastPoints();
        LeftAndBack();
        CanChange();
        Breaks();
        Anything();
    }

    /// <summary>B has lost a point and says that it was his.</summary>
    private static QuestionTable Asked(Action<QuestionTable> before = null)
    {
        var table = new QuestionTable();
        table.Play(Side.A);
        before?.Invoke(table);
        table.Press(table.B, PanelButton.WrongCall);
        table.Press(table.B, PanelButton.MyPoint);
        return table;
    }

    /// <summary>A is asked, B waits, and nobody serves meanwhile.</summary>
    private static bool IsSeen(QuestionTable table) => table.A.Page == PageKind.FixAsked && table.B.Page == PageKind.FixWaits
        && table.A.Chain.IsFixOpen && table.B.Chain.IsFixOpen && !table.GoesOn;

    /// <summary>Whoever is in a break says "Ready", as people do.</summary>
    private static void BothReady(QuestionTable table)
    {
        table.Press(table.A, PanelButton.Ready);
        table.Press(table.B, PanelButton.Ready);
    }

    // ---------- Every state of the question ----------

    // What may happen while it is open, and what the pages have to survive.
    private static readonly (string Name, Action<QuestionTable> Do)[] Meanwhile =
    {
        ("nothing else", _ => { }),
        ("no answer for ten minutes", table =>
        {
            for (int i = 0; i < 600; i++)
            {
                table.Frame(table.A, 0.5);
                table.Frame(table.B, 0.5);
            }
            table.Settle();
        }),
        ("a time-out of whoever asks", table => Pause(table, table.B, TennisPause.TimeOut)),
        ("an alarm", table => Pause(table, table.A, TennisPause.Ship)),
        ("a headset taken off", table => Pause(table, table.A, TennisPause.Headset)),
        ("a cut line", table => Pause(table, table.B, TennisPause.Connection)),
        ("the menu of whoever is asked", table => Pause(table, table.A, TennisPause.Away)),
        ("the menu of whoever asks", table => Pause(table, table.B, TennisPause.Away)),
        ("two pauses at once", table =>
        {
            Want(table, table.A, TennisPause.Ship, true);
            Pause(table, table.B, TennisPause.TimeOut);
            Want(table, table.A, TennisPause.Ship, false);
        }),
        ("a dropped toss", table => table.DropToss()),
        ("a dropped toss and a pause", table =>
        {
            table.DropToss();
            Pause(table, table.A, TennisPause.Away);
        }),
    };

    private static readonly (string Name, Action<QuestionTable> Do, bool IsFixed)[] Ends =
    {
        ("yes", table => table.Press(table.A, PanelButton.Yes), true),
        ("no", table => table.Press(table.A, PanelButton.NotYet), false),
        ("taken back", table => table.Press(table.B, PanelButton.Back), false),
    };

    private static void Want(QuestionTable table, Pc pc, byte why, bool isPause)
    {
        pc.Wishes.Want(why, isPause, pc.Phase);
        table.Settle();
    }

    private static void Pause(QuestionTable table, Pc pc, byte why)
    {
        Want(table, pc, why, true);
        Want(table, pc, why, false);
    }

    private static void Walk()
    {
        string unseen = "", stuck = "", wrong = "";
        foreach ((string what, Action<QuestionTable> happens) in Meanwhile)
        {
            foreach ((string how, Action<QuestionTable> ends, bool isFixed) in Ends)
            {
                QuestionTable table = Asked();
                happens(table);
                unseen += IsSeen(table) ? "" : $" {what}: {table}.";
                ends(table);
                BothReady(table);
                stuck += table.GoesOn && table.A.Page == PageKind.Points && table.B.Page == PageKind.Points ? "" : $" {what}, {how}: {table}.";
                wrong += table.AreSame && table.Score.B == (isFixed ? 1 : 0) && table.Score.A == (isFixed ? 0 : 1) ? "" : $" {what}, {how}: {table.Score.A}:{table.Score.B}.";
            }
            // And while the point is still being called, before the next one may serve.
            QuestionTable early = Asked(table => table.IsNextHeld = true);
            early.IsNextHeld = false;
            early.Settle();
            happens(early);
            unseen += IsSeen(early) ? "" : $" early, {what}: {early}.";
        }
        Check("whatever happens meanwhile, whoever is asked sees it, and whoever asks sees that it is open", unseen == "", unseen);
        Check("yes, no or taken back: after each of them the next serve can come", stuck == "", stuck);
        Check("only a yes changes the point", wrong == "", wrong);

        QuestionTable after = Asked(table =>
        {
            Pause(table, table.A, TennisPause.TimeOut);
            BothReady(table);
        });
        Check("it can also be asked after a pause", IsSeen(after), after.ToString());
        after = Asked(table => table.DropToss());
        Check("and after a dropped toss", IsSeen(after), after.ToString());
        after = Asked(table => Want(table, table.A, TennisPause.TimeOut, true));
        bool isSeen = IsSeen(after);
        after.Press(after.A, PanelButton.Yes);
        bool isBreak = after.A.Page == PageKind.Break && after.Score.B == 1;
        BothReady(after);
        Check("and in one, which goes on after the answer", isSeen && isBreak && after.GoesOn, after.ToString());
    }

    /// <summary>What crosses on the wire, and what the asker is told.</summary>
    private static void Said()
    {
        QuestionTable table = Asked();
        table.Press(table.A, PanelButton.NotYet);
        int refused = table.B.Refusals;
        table = Asked();
        table.Press(table.B, PanelButton.Back);
        int takenBack = table.B.Refusals;
        table = Asked();
        table.Press(table.A, PanelButton.Yes);
        Check("a no is told, once, and nothing else is taken for one", refused == 1 && takenBack == 0 && table.B.Refusals == 0, $"{refused} {takenBack} {table.B.Refusals}");

        table = Asked();
        table.Press(table.B, PanelButton.Back);
        bool isGone = table.A.Page == PageKind.Points;
        table.Press(table.B, PanelButton.WrongCall);
        table.Press(table.B, PanelButton.PlayAgain);
        Check("a question that was taken back is gone on both, and the next one is shown as what it is",
            isGone && IsSeen(table) && table.A.WrongCall.Theirs == FixTo.Let, $"{isGone} {table} {table.A.WrongCall.Theirs}");

        table = Asked();
        table.A.Press(PanelButton.Yes); // Both at the same moment.
        table.B.Press(PanelButton.Back);
        table.Settle();
        Check("a yes and a second thought at once leave nothing open", table.GoesOn && table.AreSame, table.ToString());

        table = new QuestionTable();
        table.Play(Side.A);
        foreach (Pc pc in new[] { table.A, table.B })
        {
            table.Press(pc, PanelButton.WrongCall);
        }
        table.B.Press(PanelButton.MyPoint);
        table.A.Press(PanelButton.PlayAgain); // Worse for himself, so nobody has to agree.
        table.Settle();
        Check("two questions at once end, too", table.GoesOn && table.AreSame, table.ToString());

        table = new QuestionTable();
        table.Play(Side.A);
        table.Press(table.B, PanelButton.WrongCall);
        table.B.Press(PanelButton.MyPoint);
        table.Frame(table.B); // It is on its way while the server throws the ball up and strikes it.
        table.Server.Say(table.Server.Player.Hit(HitKind.Serve, 0));
        table.Settle();
        Check("one that comes after the next serve is over on both", !table.A.Chain.IsFixOpen && !table.B.Chain.IsFixOpen && !table.A.WrongCall.IsTheirs
            && !table.B.WrongCall.IsMine && table.B.Refusals == 0, table.ToString());

        table = new QuestionTable();
        table.Play(Side.A);
        bool isSame = !table.A.WrongCall.WouldChange(Side.A, FixTo.A) && !table.B.WrongCall.WouldChange(Side.B, FixTo.A)
            && table.B.WrongCall.WouldChange(Side.B, FixTo.B) && table.B.WrongCall.WouldChange(Side.B, FixTo.Let);
        table.Press(table.A, PanelButton.WrongCall);
        table.Press(table.A, PanelButton.MyPoint);
        Check("nobody has to agree to what was called already", isSame && table.GoesOn && !table.A.Chain.IsFixOpen, table.ToString());
    }

    /// <summary>The points that end a game or the match.</summary>
    private static void LastPoints()
    {
        string wrong = "";
        foreach (byte bestOf in new byte[] { 1, 3 })
        {
            foreach ((string how, Action<QuestionTable> ends, bool isFixed) in Ends)
            {
                foreach (bool isPaused in new[] { false, true })
                {
                    var table = new QuestionTable(bestOf);
                    for (int i = 0; i < 11; i++)
                    {
                        table.Play(Side.A);
                        BothReady(table); // They change ends in the middle of the last game.
                    }
                    bool isOver = table.A.Phase == Phase.Over;
                    table.Press(table.B, PanelButton.WrongCall);
                    table.Press(table.B, PanelButton.MyPoint);
                    if (isPaused)
                    {
                        Pause(table, table.A, TennisPause.Ship);
                    }
                    bool isSeen = IsSeen(table) && isOver == (bestOf == 1);
                    ends(table);
                    BothReady(table);
                    bool isRight = isFixed ? table.Score.A == 10 && table.Score.B == 1 && table.Server.CanServe : table.GoesOn && table.Score.GamesA == 1;
                    wrong += isSeen && isRight && table.AreSame ? "" : $" best of {bestOf}, {how}{(isPaused ? " after an alarm" : "")}: {table.Score.A}:{table.Score.B} {table}.";
                }
            }
        }
        Check("the last point of a game and of a match can be asked about, answered, and it goes on", wrong == "", wrong);
    }

    /// <summary>The friend leaves in the middle of it, and another day they go on.</summary>
    private static void LeftAndBack()
    {
        QuestionTable table = Asked();
        string sheet = table.A.Chain.ToSheet();
        table.B.WrongCall.Clear(); // His game is over: the computer plays now.
        bool isGone = !table.B.WrongCall.IsMine && !table.B.WrongCall.CanChange;
        var again = new QuestionTable();
        bool isTaken = again.A.Chain.TakeSheet(sheet, false) && again.B.Chain.TakeSheet(sheet, false);
        again.Settle();
        bool isSeen = IsSeen(again);
        again.Press(again.A, PanelButton.Yes);
        BothReady(again);
        Check("a match that was left with a question open goes on with it, and it can be answered",
            isGone && isTaken && isSeen && again.GoesOn && again.Score.B == 1, $"{isGone} {isTaken} {isSeen} {again}");
    }

    /// <summary>Whether the button is there at all.</summary>
    private static void CanChange()
    {
        var trial = new Referee(default);
        var table = new QuestionTable();
        bool atStart = WrongCall.CanBeChanged(table.A.Chain.Truth, trial);
        table.Play(Side.A);
        bool afterPoint = WrongCall.CanBeChanged(table.A.Chain.Truth, trial);
        Pause(table, table.A, TennisPause.Away);
        bool inBreak = WrongCall.CanBeChanged(table.A.Chain.Truth, trial) && TennisPages.Has(table.A.Buttons, PanelButton.WrongCall);
        BothReady(table);
        bool afterBreak = WrongCall.CanBeChanged(table.A.Chain.Truth, trial) && TennisPages.Has(table.B.Buttons, PanelButton.WrongCall);
        table.DropToss();
        bool afterToss = TennisPages.Has(table.B.Buttons, PanelButton.WrongCall);
        table.Server.Say(table.Server.Player.Hit(HitKind.Serve, 0));
        table.Settle();
        bool inRally = WrongCall.CanBeChanged(table.A.Chain.Truth, trial);
        Check("the last point can be corrected until the next serve, also after a pause and a dropped toss",
            !atStart && afterPoint && inBreak && afterBreak && afterToss && !inRally, $"{atStart} {afterPoint} {inBreak} {afterBreak} {afterToss} {inRally}");

        var easy = new Referee(ChainPlayer.Rules(HundoBuddy.Tennis.PlayMode.Match, ServeRules.Easy, 3, Side.A));
        Serve(easy, true);
        bool isPoint = easy.Score.A == 1 && WrongCall.CanBeChanged(easy, trial);
        easy.Step(new RefereeEvent { Kind = Fact.Next });
        Serve(easy, false);
        Check("but not after a first serve that went wrong, because nobody means the point before it",
            isPoint && easy.IsSecondServe && !WrongCall.CanBeChanged(easy, trial), $"{isPoint} {easy.IsSecondServe}");
        var free = new Referee(new MatchRules { Mode = HundoBuddy.Tennis.PlayMode.Free, BestOf = 1, First = Side.A });
        Check("and not where nobody counts", !WrongCall.CanBeChanged(free, trial));
    }

    /// <summary>A serves, and nobody gets the ball.</summary>
    private static void Serve(Referee referee, bool isGood)
    {
        referee.Step(new RefereeEvent { Kind = Fact.Toss, Who = Side.A });
        referee.Step(new RefereeEvent { Kind = Fact.Hit, Who = Side.A, GoesOver = isGood });
        if (isGood)
        {
            referee.Step(new RefereeEvent { Kind = Fact.Court, Who = Side.A });
            referee.Step(new RefereeEvent { Kind = Fact.Court, Who = Side.B });
        }
        referee.Step(new RefereeEvent { Kind = Fact.Floor });
    }
}
