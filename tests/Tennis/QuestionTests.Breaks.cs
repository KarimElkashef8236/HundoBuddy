using System;
using System.Linq;
using HundoBuddy.Tennis;

namespace HundoBuddyTests.Tennis;

using Pc = QuestionTable.Pc;
using Phase = HundoBuddy.Tennis.Phase; // The game has one, too.

// The same for "Ready", and for everything at once.
internal static partial class QuestionTests
{
    // ---------- "Ready" and the breaks ----------

    private static void Breaks()
    {
        var table = new QuestionTable();
        table.Play(Side.A);
        table.A.IsAlarm = true;
        table.Settle();
        bool isBreak = table.A.Page == PageKind.Break && table.B.Page == PageKind.Break;
        table.Press(table.A, PanelButton.Ready);
        bool hasCounted = table.A.Page == PageKind.BreakWaits && table.B.Page == PageKind.Break;
        table.Press(table.B, PanelButton.Ready);
        bool isStill = table.A.Phase == Phase.Paused && table.B.Page == PageKind.BreakWaits;
        table.A.IsAlarm = false;
        table.Settle();
        Check("Ready in an alarm counts at once and is seen, and the match goes on when the alarm is over",
            isBreak && hasCounted && isStill && table.GoesOn, $"{isBreak} {hasCounted} {isStill} {table}");

        table = new QuestionTable();
        table.Press(table.A, PanelButton.TimeOut);
        BothReady(table);
        bool isOver = table.GoesOn;
        table.Press(table.A, PanelButton.TimeOut);
        table.Press(table.B, PanelButton.Ready);
        table.B.IsWindowOpen = true;
        table.Settle();
        table.B.IsWindowOpen = false;
        table.Settle();
        bool isAskedAgain = table.B.Page == PageKind.Break; // His own menu, so he has to look again.
        BothReady(table);
        Check("whoever makes a new pause is asked again, and then it goes on", isOver && isAskedAgain && table.GoesOn, $"{isOver} {isAskedAgain} {table}");

        table = new QuestionTable(1);
        for (int i = 0; i < 11; i++)
        {
            table.Play(Side.A);
            BothReady(table);
        }
        table.A.IsWindowOpen = true;
        table.Settle();
        bool isOverStill = table.A.Phase == Phase.Over && table.B.Page == PageKind.Over;
        table.A.IsWindowOpen = false;
        table.Settle();
        Check("the menu after a match doesn't make a break of it", isOverStill && table.A.Page == PageKind.Over && table.GoesOn, table.ToString());
        table = new QuestionTable(1);
        table.Play(Side.A);
        Want(table, table.B, TennisPause.TimeOut, true);
        table.Press(table.A, PanelButton.Ready);
        bool waits = !table.GoesOn;
        table.Press(table.B, PanelButton.Ready);
        Check("Ready ends one's own time-out", waits && table.GoesOn, table.ToString());
    }

    // ---------- Anything at all ----------

    // Without those for the hand and the height, which a match hears nothing of.
    private static readonly PanelButton[] Presses = Enum.GetValues(typeof(PanelButton)).Cast<PanelButton>()
        .Where(button => button is not (PanelButton.None or PanelButton.Leave or PanelButton.GameMenu or PanelButton.LeftHand or PanelButton.RightHand
            or PanelButton.Sitting or PanelButton.Standing)).ToArray();

    /// <summary>
    /// Two people press what they like while messages are on their way. Then everything arrives and they only do what the
    /// panel asks of them: answer, or say "Ready". After that the next serve has to come, every time.
    /// </summary>
    private static void Anything()
    {
        var random = new Random(20261);
        int runs = TableTennisTests.IsLong ? 20000 : 600, stuck = 0, apart = 0, questions = 0, breaks = 0;
        string first = "";
        for (int run = 0; run < runs; run++)
        {
            var table = new QuestionTable((byte)(run % 2 == 0 ? 1 : 3));
            for (int points = random.Next(12); points > 0 && table.GoesOn && !table.Score.IsOver; points--)
            {
                table.Play(random.Next(4) == 0 ? Side.B : Side.A);
                BothReady(table);
            }
            for (int step = 0; step < 60; step++)
            {
                Step(table, random);
                questions += table.A.Chain.IsFixOpen ? 1 : 0;
                breaks += TennisPages.IsBreak(table.A.Phase) ? 1 : 0;
            }
            string before = Calm(table);
            for (int i = 0; i < 8 && !table.GoesOn; i++)
            {
                Oblige(table, table.A, random);
                Oblige(table, table.B, random);
            }
            if (!table.GoesOn)
            {
                first = stuck++ == 0 ? $" Run {run}: {before}, then {table}." : first;
            }
            table.Settle(); // The server may go on before the other one has heard that it does.
            apart += table.AreSame ? 0 : 1;
        }
        bool isWorthIt = questions > runs / 2 && breaks > runs; // Or they never got into anything that could go wrong.
        Check("two who press anything at any time never bring a match to a stop", stuck == 0 && apart == 0 && isWorthIt,
            $"{runs} matches, {stuck} stand still, {apart} differ, {questions} steps with a question, {breaks} in a break.{first}");
    }

    private static void Step(QuestionTable table, Random random)
    {
        Pc pc = random.Next(2) == 0 ? table.A : table.B;
        table.Frame(pc, random.NextDouble() * 2);
        switch (random.Next(8))
        {
            case 0:
                pc.IsWindowOpen = !pc.IsWindowOpen;
                break;
            case 1:
                pc.IsAlarm = !pc.IsAlarm;
                break;
            case 2 when pc.CanServe && random.Next(3) == 0:
                table.Pass(table.Other(pc)); // A rally needs both, so what he said before has come.
                if (pc.Chain.HasWord && pc.Phase == Phase.Hold)
                {
                    table.Play(random.Next(2) == 0 ? Side.A : Side.B);
                }
                break;
            case 3:
            case 4:
                table.Deliver(pc);
                break;
            default:
                pc.Press(Presses[random.Next(Presses.Length)]);
                break;
        }
    }

    private static string Calm(QuestionTable table)
    {
        foreach (Pc pc in new[] { table.A, table.B })
        {
            pc.IsAlarm = pc.IsWindowOpen = false;
        }
        table.Settle();
        return table.ToString();
    }

    private static void Oblige(QuestionTable table, Pc pc, Random random)
    {
        switch (pc.Page)
        {
            case PageKind.FixAsked:
                table.Press(pc, random.Next(2) == 0 ? PanelButton.Yes : PanelButton.NotYet);
                break;
            case PageKind.Break:
                table.Press(pc, PanelButton.Ready);
                break;
            case PageKind.WrongCall:
                table.Press(pc, PanelButton.Back);
                break;
            case PageKind.Sits:
                table.Press(pc, PanelButton.Keep);
                break;
            default:
                table.Settle();
                break;
        }
    }
}
