using System;
using System.Collections.Generic;
using HundoBuddy.Tennis;

namespace HundoBuddyTests.Tennis;

using Phase = HundoBuddy.Tennis.Phase; // Other parts of the game have these, too.

/// <summary>
/// Nobody may ever be stuck. Two players press anything that their panels show, at any moment, over a line that is late,
/// loses and doubles messages, and breaks. They take the headset off, open the menu, walk away, leave and come back,
/// switch the table off, and their PCs crash. Again and again both come to their senses and do only what the panel offers. Then a ball has to be
/// served within a few seconds.
/// </summary>
internal static class StuckTests
{
    private static void Check(string name, bool ok, string detail = "") => Program.Check("tennis stuck: " + name, ok, detail);

    private const double Frame = 1.0 / StuckSeat.Rate;
    private const double Patience = 25;      // Seconds until a ball is served, with everything that lies before it.
    private const double LongestDark = 12;   // Seconds in which the panel is dark and nothing is heard of the rally.
    private const double LongestEmpty = 0.1; // Seconds. A new game begins without a page and has one in the next frame.
    private const double LongestDead = 5;    // Seconds until a button has done something that can be seen.
    private const double LongestWayOut = 4;  // Seconds to Leave after the rally, when the friend does nothing at all.
    private const double LongestAlone = 13;  // Seconds until a friend's goodbye that got lost is found out. He is asked every 4 s.

    // These change what is on their own page, or nothing that this test can see.
    private static readonly PanelButton[] Quiet =
    {
        PanelButton.Lower, PanelButton.Higher, PanelButton.Undo, PanelButton.Reset, PanelButton.Machine, PanelButton.BuzzEarlier, PanelButton.BuzzLater,
        PanelButton.SoundEarlier, PanelButton.SoundLater, PanelButton.BatLess, PanelButton.BatMore, PanelButton.PenGrip,
        PanelButton.FistGrip,
    };

    /// <summary>What the two evenings of one test have been through.</summary>
    private sealed class Tally
    {
        public int Presses, Peaces, Matches, WarmUps, Kept, Cuts, Crashes;
        public double Longest, Sum, Seconds;
        public string LongestWas = "";
        public readonly HashSet<PanelButton> Buttons = new();
        public readonly HashSet<PageKind> Pages = new();

        public override string ToString() => $"{Presses} presses in {Seconds:F0} s, {Peaces} times back to a serve, after {Sum / Math.Max(1, Peaces):F1} s and "
            + $"{Longest:F1} s at most ({LongestWas}), {Matches} matches written down, {Kept} old ones gone on with, {Cuts} cuts, {Crashes} crashes, "
            + $"{WarmUps} times back to the warm-up";
    }

    private sealed class Evening
    {
        private readonly Random _chance;
        private readonly LineKind _line;
        private readonly Tally _tally;
        private readonly StuckSeat[] _seats;
        private readonly double[] _next = new double[2], _back = new double[2], _dark = new double[2], _empty = new double[2];
        private readonly int[] _count = new int[2];
        private readonly List<string> _story = new();
        private double _time = 100, _alarmUntil, _cutUntil, _pace;
        private uint _kept = 1000;
        private readonly (PanelButton Button, object Before, double At)[] _pressed = new (PanelButton, object, double)[2];

        public string Trouble { get; private set; }

        public Evening(int seed, Tally tally)
        {
            _chance = new Random(seed);
            _tally = tally;
            _line = new LineKind
            {
                Ping = 0.02 + 0.2 * _chance.NextDouble(), Jitter = 0.01 * _chance.NextDouble(), Loss = 0.1 * _chance.NextDouble(),
                IsDoubled = seed % 3 == 1, ForgetsEvents = seed % 4 == 2,
            };
            double lost = seed % 2 == 0 ? 0 : 0.05;
            var ann = new StuckSeat(1, "Ann", _line, lost, 0, seed * 5);
            var ben = new StuckSeat(2, "Ben", _line, lost, 3.7, seed * 5 + 3) { Friend = ann };
            ann.Friend = ben;
            _seats = new[] { ann, ben };
        }

        private bool OneIn(double seconds) => _chance.NextDouble() < Frame / seconds;

        /// <summary>The same, but less often in an evening on which less happens.</summary>
        private bool Sometimes(double seconds) => OneIn(seconds * _pace);

        private void Note(string what)
        {
            _story.Add($"{_time:F1} {what}");
            if (_story.Count > 14)
            {
                _story.RemoveAt(0);
            }
        }

        public void Run(int peaces)
        {
            for (int i = 0; i < peaces && Trouble == null; i++)
            {
                KeepAnOldMatch();
                _pace = Math.Pow(8, _chance.NextDouble()); // From wild to nearly peaceful.
                double length = 5 + 25 * _chance.NextDouble();
                for (double until = _time + length; _time < until && Trouble == null;)
                {
                    foreach (StuckSeat seat in _seats)
                    {
                        DoAnything(seat);
                    }
                    Step();
                }
                MakePeace();
            }
            foreach (StuckSeat seat in _seats)
            {
                foreach (KeyValuePair<uint, List<string>> match in seat.Log)
                {
                    _tally.Matches++;
                    if (match.Value.Count > 1 && Trouble == null)
                    {
                        Trouble = $"{seat.Name}'s log has match {match.Key} {match.Value.Count} times: {string.Join(", ", match.Value)}";
                    }
                }
            }
            _tally.Seconds += _time - 100;
        }

        private void Step()
        {
            _time += Frame;
            for (int i = 0; i < 2; i++)
            {
                StuckSeat seat = _seats[i];
                seat.IsAlarm = _time < _alarmUntil;
                seat.Step(_time);
                if (_pressed[i].Before != null && !_pressed[i].Before.Equals(Seen(seat)))
                {
                    _pressed[i].Before = null;
                }
                if (!seat.IsAt || seat.IsHeadsetOff)
                {
                    _dark[i] = _empty[i] = _pressed[i].At = _time;
                    continue;
                }
                _tally.Pages.Add(seat.Buttons.Page);
                Watch(seat, i);
            }
        }

        /// <summary>Whether there is anything to press at all. In a rally there isn't, but every rally ends.</summary>
        private void Watch(StuckSeat seat, int i)
        {
            int count = seat.Game.Match?.Count ?? 0;
            if (!seat.Buttons.IsDim || count != _count[i] || _time < _cutUntil)
            {
                _count[i] = count;
                _dark[i] = _time;
            }
            if (seat.Buttons.IsDim || seat.IsWindowOpen || Array.Exists(seat.Buttons.Buttons, seat.Buttons.CanPress))
            {
                _empty[i] = _time;
            }
            _pressed[i].At = _time < _cutUntil ? _time : _pressed[i].At;
            if (_pressed[i].Before != null && _time - _pressed[i].At > LongestDead)
            {
                Stuck($"{seat.Name}'s button {_pressed[i].Button} does nothing");
            }
            if (_time - _empty[i] > LongestEmpty || _time - _dark[i] > LongestDark)
            {
                Stuck(_time - _dark[i] > LongestDark ? $"{seat.Name}'s panel stays dark" : $"{seat.Name} has nothing to press");
            }
        }

        /// <summary>All that somebody could notice after he has pressed something.</summary>
        private static object Seen(StuckSeat seat) => (seat.IsAt, seat.IsWindowOpen, seat.Game.Kind, seat.Buttons.Page, seat.Game.Phase,
            seat.Game.Match, seat.Game.Machine);

        private void Stuck(string what) => Trouble ??= $"{what} at {_time:F1}: {_seats[0]}; {_seats[1]}. Before: {string.Join(", ", _story)}";

        // ---------- Anything ----------

        private void DoAnything(StuckSeat seat)
        {
            int i = seat == _seats[0] ? 0 : 1;
            if (seat.IsGone || !seat.IsAt)
            {
                if (_time > _back[i])
                {
                    Return(seat);
                }
                return;
            }
            if (Sometimes(100))
            {
                Note($"{seat.Name} crashes");
                _tally.Crashes++;
                seat.Crash();
                _back[i] = _time + 6 * _chance.NextDouble();
                return;
            }
            if (Sometimes(100))
            {
                Note($"{seat.Name} switches the table off");
                seat.SwitchOff();
                _back[i] = _time + 6 * _chance.NextDouble();
                return;
            }
            if (Sometimes(40))
            {
                CutLine();
            }
            if (Sometimes(40))
            {
                _alarmUntil = _time + 6 * _chance.NextDouble();
                Note("alarm");
            }
            Toggle(seat, ref seat.IsHeadsetOff, 30, 3, "headset");
            Toggle(seat, ref seat.IsFar, 30, 6, "far");
            Toggle(seat, ref seat.IsWindowOpen, 40, 2, "window");
            if (OneIn(3))
            {
                seat.PullTrigger();
            }
            if (seat.IsHeadsetOff || _time < _next[i])
            {
                return;
            }
            // Sometimes twice within a moment, and sometimes not for a while.
            _next[i] = _time + (_chance.Next(4) == 0 ? 0.05 : _chance.Next(4) == 0 ? 6 : 1.5) * _pace * _chance.NextDouble();
            PanelButton[] buttons = seat.Buttons.Buttons;
            PanelButton button = buttons.Length == 0 ? PanelButton.None : buttons[_chance.Next(buttons.Length)];
            if (button == PanelButton.Leave && _chance.Next(8) > 0)
            {
                button = buttons[0]; // Whoever always leaves never sees the end of a match.
            }
            if (Array.IndexOf(buttons, PanelButton.WrongCall) >= 0 && _chance.Next(3) == 0)
            {
                button = PanelButton.WrongCall;
            }
            if (_chance.Next(2) == 0 && Array.Find(buttons, one => one is PanelButton.GoOn or PanelButton.Yes or PanelButton.Ready) is var on and not PanelButton.None)
            {
                button = on;
            }
            Press(seat, button);
            _back[i] = _time + 5 * _chance.NextDouble();
        }

        private void Return(StuckSeat seat)
        {
            Note($"{seat.Name} is back");
            if (seat.IsGone)
            {
                seat.ComeBack();
            }
            if (seat.IsOff)
            {
                seat.SwitchOn();
            }
            seat.TakeBat();
        }

        private void Toggle(StuckSeat seat, ref bool isOn, double every, double lasts, string what)
        {
            if (isOn ? OneIn(lasts) : Sometimes(every))
            {
                isOn = !isOn;
                Note($"{seat.Name} {what} {(isOn ? "on" : "off")}");
            }
        }

        private void Press(StuckSeat seat, PanelButton button)
        {
            PageKind page = seat.Buttons.Page;
            object before = Seen(seat);
            if (seat.Press(button))
            {
                _pressed[seat == _seats[0] ? 0 : 1] = (button, Array.IndexOf(Quiet, button) < 0 ? before : null, _time);
                _tally.Presses++;
                _tally.Buttons.Add(button);
                _tally.WarmUps += button == PanelButton.WarmUp ? 1 : 0;
                _tally.Kept += button == PanelButton.GoOn ? 1 : 0;
                Note($"{seat.Name} {button} on {page}");
            }
        }

        private void CutLine()
        {
            double length = _chance.Next(3) == 0 ? 12 * _chance.NextDouble() : 2 * _chance.NextDouble();
            _tally.Cuts++;
            _cutUntil = Math.Max(_cutUntil, _time + length); // What was sent in a longer cut only comes after that.
            Note($"cut for {length:F1}");
            foreach (StuckSeat seat in _seats)
            {
                seat.Out.Time = seat.Out.CutFrom = _time;
                seat.Out.CutUntil = _cutUntil;
                seat.Out.Break();
            }
        }

        /// <summary>A match of another day that is nearly over, so that its end and everything after it comes up often.</summary>
        private void KeepAnOldMatch()
        {
            if (_chance.Next(3) == 0)
            {
                return;
            }
            string kept = KeeperTests.OldMatch(_kept++, _chance.Next(4), _chance.Next(2) == 0);
            int who = _chance.Next(5); // The file of one of them may have gone.
            for (int i = 0; i < 2; i++)
            {
                if (who != i && _seats[i].Game.Kind != GameKind.Points)
                {
                    _seats[i].Book.Keep("Ann", "Ben", kept);
                }
            }
        }

        // ---------- Peace ----------

        /// <summary>Nothing happens to them any more, and both only press what leads on. A ball has to come.</summary>
        private void MakePeace()
        {
            if (Trouble != null)
            {
                return;
            }
            Note("peace");
            _alarmUntil = 0;
            while (_time < _cutUntil)
            {
                Step();
            }
            foreach (StuckSeat seat in _seats)
            {
                seat.IsHeadsetOff = seat.IsWindowOpen = false;
                if (!seat.IsAt)
                {
                    Return(seat);
                }
            }
            if (_chance.Next(4) == 0)
            {
                GetAway(_seats[_chance.Next(2)]);
            }
            double start = _time;
            string from = $"{_seats[0]}; {_seats[1]}";
            bool wantsYes = _chance.Next(3) > 0;
            var next = new[] { _time + 0.5, _time + 0.8 };
            bool isServed = false;
            while (!isServed && Trouble == null)
            {
                for (int i = 0; i < 2; i++)
                {
                    if (_time >= next[i])
                    {
                        next[i] = _time + 0.7 + 0.6 * _chance.NextDouble();
                        GoOn(_seats[i], ref wantsYes);
                    }
                }
                Step();
                isServed = IsServed();
                if (_time - start > Patience)
                {
                    Stuck($"no serve {Patience:F0} s after {from}");
                }
            }
            _tally.Peaces++;
            _tally.Sum += _time - start;
            if (_time - start > _tally.Longest)
            {
                _tally.Longest = _time - start;
                _tally.LongestWas = from;
            }
        }

        /// <summary>The friend has fallen asleep and answers nothing. Then there must be a way out, and it must be a short one.</summary>
        private void GetAway(StuckSeat seat)
        {
            double start = _time, next = _time;
            if (_chance.Next(3) == 0)
            {
                Note($"{seat.Name} switches the table off");
                seat.SwitchOff();
            }
            for (int presses = 0; seat.IsAt && Trouble == null;)
            {
                if (seat.Buttons.IsDim)
                {
                    start = _time; // Two robots can play for a long time. Watch() looks after that.
                }
                else if (_time >= next)
                {
                    next = _time + 0.5;
                    PanelButton[] buttons = seat.Buttons.Buttons;
                    Press(seat, Array.Find(buttons, one => one is PanelButton.Leave or PanelButton.NotYet) is var leave and not PanelButton.None ? leave
                        : Array.IndexOf(buttons, PanelButton.Back) >= 0 ? PanelButton.Back : PanelButton.NextPage);
                    presses++;
                }
                Step();
                if (presses > 5 || _time - start > LongestWayOut)
                {
                    Stuck($"no way out for {seat.Name}");
                }
            }
            // The one who stays must not go on waiting for him.
            StuckSeat stays = seat.Friend;
            for (double until = _time + LongestAlone; _time < until && stays.Talk.HasOpponent;)
            {
                Step();
            }
            if (stays.Talk.HasOpponent || (stays.IsAt && stays.Game.Kind is GameKind.WarmUp or GameKind.Points))
            {
                Stuck($"{stays.Name} still waits for {seat.Name}");
            }
            Return(seat);
        }

        /// <summary>Both see the same ball in play, in the same match.</summary>
        private bool IsServed()
        {
            TennisGame a = _seats[0].Game, b = _seats[1].Game;
            return _seats[0].IsAt && _seats[1].IsAt && a.Kind == b.Kind && a.Kind is GameKind.WarmUp or GameKind.Points && _seats[0].Talk.HasMatch
                && _seats[1].Talk.HasMatch && a.Match.MatchId == b.Match.MatchId && a.Match.Round == b.Match.Round && a.Match.Count == b.Match.Count
                && a.Phase == b.Phase && a.Phase is Phase.Served or Phase.Cross or Phase.In or Phase.Fly
                && a.Match.Truth.Score.A == b.Match.Truth.Score.A && a.Match.Truth.Score.B == b.Match.Truth.Score.B;
        }

        /// <summary>What somebody presses who wants to play and only knows what is on his panel.</summary>
        private void GoOn(StuckSeat seat, ref bool wantsYes)
        {
            switch (seat.Buttons.Page)
            {
                case PageKind.AllFree:
                    Press(seat, PanelButton.AllFree);
                    break;
                case PageKind.FixAsked:
                case PageKind.Asked:
                    Press(seat, wantsYes ? PanelButton.Yes : PanelButton.NotYet);
                    wantsYes = true;
                    break;
                case PageKind.Sits:
                    Press(seat, PanelButton.Keep);
                    break;
                case PageKind.Times:
                case PageKind.TimesMore:
                case PageKind.WrongCall:
                    Press(seat, PanelButton.Back);
                    break;
                case PageKind.StandHere:
                    Press(seat, PanelButton.StandHere);
                    break;
                case PageKind.LookAhead:
                    seat.PullTrigger();
                    break;
                case PageKind.Break:
                    Press(seat, PanelButton.Ready);
                    break;
                case PageKind.Over:
                    Press(seat, _chance.Next(2) == 0 ? PanelButton.Again : PanelButton.WarmUp);
                    break;
            }
        }
    }

    public static void Run()
    {
        var tally = new Tally();
        string trouble = null;
        int evenings = TableTennisTests.IsLong ? 40 : 6;
        for (int seed = 0; seed < evenings && trouble == null; seed++)
        {
            var evening = new Evening(seed, tally);
            evening.Run(TableTennisTests.IsLong ? 20 : 6);
            trouble = evening.Trouble is string what ? $"evening {seed}: {what}" : null;
        }
        Check("whatever two players press, there is always a way on, and then a ball comes", trouble == null, trouble ?? tally.ToString());
        Check("and that was nearly everything that there is", !TableTennisTests.IsLong || (tally.Pages.Count >= 21 && tally.Buttons.Count >= 28),
            $"{tally.Pages.Count} pages, {tally.Buttons.Count} buttons");
    }
}
