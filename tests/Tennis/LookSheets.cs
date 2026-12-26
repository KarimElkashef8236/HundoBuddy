using System.Collections.Generic;
using System.Globalization;
using System.IO;
using HundoBuddy.Tennis;
using UnityEngine;

namespace HundoBuddyTests.Tennis;

using Phase = HundoBuddy.Tennis.Phase; // The game has a Phase, too.

/// <summary>The boards and the panel as lists of boxes and texts, for the pictures of LookPictures.</summary>
internal static class LookSheets
{
    public static void Write(string folder)
    {
        Board(folder, "board_new", new FakeReferee { Phase = Phase.Hold }, "");
        Board(folder, "board_point", new FakeReferee
        {
            Phase = Phase.Called, Score = new ScoreNow { A = 10, B = 8, GamesA = 1, GamesB = 1, Server = Side.B }, Strokes = 6,
            LastCall = new Call { Verdict = Verdict.Point, For = Side.A },
        }, "Double bounce", "Last ball 43 km/h");
        Board(folder, "board_serve", new FakeReferee
        {
            Phase = Phase.Hold, Score = new ScoreNow { A = 10, B = 8, GamesA = 1, GamesB = 1, Server = Side.B },
            LastCall = new Call { Verdict = Verdict.Point, For = Side.A },
        }, "Double bounce", null, "WWWWWWWWWWWWWWWWWWWW");
        Board(folder, "board_long", new FakeReferee { Phase = Phase.Fly, Score = new ScoreNow { A = 7, B = 9, Server = Side.A }, Strokes = 18 }, "");
        Board(folder, "board_over", new FakeReferee
        {
            Phase = Phase.Over, Score = new ScoreNow { A = 11, B = 6, GamesA = 3, GamesB = 1, Winner = Side.A, IsOver = true }, Games = new[] { "11:7", "9:11", "12:10", "11:6" },
        }, "");
        Board(folder, "board_alarm", new FakeReferee { Phase = Phase.Paused, Score = new ScoreNow { A = 7, B = 9, Server = Side.A }, LastCall = new Call { Why = 41 } },
            "Pause: friend is reconnecting", null, "Ben", "Your ship is under attack!");
        Board(folder, "board_warm", new FakeReferee { Rules = new MatchRules { Mode = PlayMode.Free }, Strokes = 23 }, "", "Record: 47");
        int number = 0;
        foreach ((string title, PanelButton[] buttons) in PanelTests.Sets)
        {
            var layout = new TennisPanelLayout();
            layout.Set(buttons);
            for (int page = 0; page < layout.Pages; page++)
            {
                Panel(folder, $"panel_{number++:00}", title, buttons, layout, page);
            }
        }
    }

    private sealed class Sheet
    {
        private readonly List<string> _lines = new();

        public Sheet(float width, float height) => _lines.Add($"size|{Say(width)}|{Say(height)}");

        private static string Say(float number) => number.ToString("0.###", CultureInfo.InvariantCulture);

        public void Box(float x, float y, float width, float height, string color) =>
            _lines.Add($"box|{Say(x)}|{Say(y)}|{Say(width)}|{Say(height)}|{color}");

        public void Text(TennisBoardLayout.Spot at, string color, string text, bool wraps = false, float side = 1f)
        {
            if (!string.IsNullOrEmpty(text))
            {
                _lines.Add($"text|{Say(side * at.X)}|{Say(at.Y)}|{Say(at.Width)}|{Say(at.Height)}|{Say(at.Letters)}|{color}|{wraps}|{text}");
            }
        }

        public void Save(string folder, string name) => File.WriteAllLines(Path.Combine(folder, name + ".sheet"), _lines.ToArray());
    }

    private static void Board(string folder, string name, FakeReferee referee, string reason, string extra = null, string friend = "Ben", string alarm = null)
    {
        const float Width = TennisBoardLayout.Width, Height = TennisBoardLayout.Height, Line = TennisBoardLayout.Line;
        var sheet = new Sheet(Width, Height);
        sheet.Box(0, 0, Width, Height, "Paper");
        sheet.Box(0, (Height - Line) / 2, Width, Line, "Edge");
        sheet.Box(0, -(Height - Line) / 2, Width, Line, "Edge");
        TennisWords.Lines lines = TennisWords.Say(referee, "Ann", friend, reason, extra);
        ScoreNow score = referee.Score;
        sheet.Text(TennisBoardLayout.Name, "Letters", "Ann");
        sheet.Text(TennisBoardLayout.Name, "Letters", friend, false, -1f);
        if (referee.Rules.Mode == PlayMode.Match)
        {
            bool isWon = referee.Phase == Phase.Called && referee.LastCall.For == Side.A;
            sheet.Text(TennisBoardLayout.Points, isWon ? "Won" : "Letters", score.A.ToString());
            sheet.Text(TennisBoardLayout.Points, "Letters", score.B.ToString(), false, -1f);
            sheet.Text(TennisBoardLayout.Games, "Letters", $"{score.GamesA}:{score.GamesB}");
            sheet.Text(TennisBoardLayout.GamesWord, "Quiet", "Games");
            TennisBoardLayout.Spot dot = TennisBoardLayout.Serve;
            if (!score.IsOver)
            {
                sheet.Box(score.Server == Side.A ? dot.X : -dot.X, dot.Y, dot.Width, -dot.Height, "Won"); // Less than 0: round.
            }
        }
        else
        {
            sheet.Text(TennisBoardLayout.Count, "Letters", referee.Strokes.ToString());
        }
        sheet.Text(TennisBoardLayout.Main, "Letters", lines.Main);
        sheet.Text(TennisBoardLayout.Small, "Quiet", lines.Small);
        if (alarm != null)
        {
            TennisBoardLayout.Spot band = TennisBoardLayout.Alarm;
            sheet.Box(band.X, band.Y, band.Width, band.Height, "Red");
            sheet.Text(new TennisBoardLayout.Spot(band.X, band.Y, band.Width - 60f, band.Height, band.Letters), "White", alarm);
        }
        sheet.Save(folder, name);
    }

    private static void Panel(string folder, string name, string title, PanelButton[] buttons, TennisPanelLayout layout, int page)
    {
        var sheet = new Sheet(TennisPanelLayout.Width + 4f, TennisPanelLayout.Height + 4f);
        sheet.Box(0, 0, TennisPanelLayout.Width + 1.5f, TennisPanelLayout.Height + 1.5f, "PanelEdge");
        sheet.Box(0, 0, TennisPanelLayout.Width - 1.5f, TennisPanelLayout.Height - 1.5f, "PanelPaper");
        sheet.Text(layout.TitleSpot(page), "PanelLetters", title, true);
        for (int place = 0; place < TennisPanelLayout.Places; place++)
        {
            PanelButton button = layout.At(page, place);
            if (button != PanelButton.None)
            {
                Plate(sheet, layout.SpotOf(page, place), TennisWords.Button(button, buttons));
            }
        }
        if (layout.HasBack)
        {
            Plate(sheet, TennisPanelLayout.BackSpot, TennisWords.Button(PanelButton.Back));
        }
        if (layout.HasMore)
        {
            Plate(sheet, TennisPanelLayout.MoreSpot, TennisWords.Button(PanelButton.NextPage));
        }
        sheet.Save(folder, name);
    }

    private static void Plate(Sheet sheet, TennisBoardLayout.Spot at, string words)
    {
        sheet.Box(at.X, at.Y, at.Width, at.Height, "Rest");
        sheet.Text(new TennisBoardLayout.Spot(at.X, at.Y, at.Width - 10f, at.Height - 4f, at.Letters), "PanelLetters", words, true);
    }
}
