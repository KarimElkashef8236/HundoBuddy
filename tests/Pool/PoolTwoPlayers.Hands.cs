using System;
using System.Collections.Generic;
using HundoBuddy.Pool;
using HundoBuddy.Tennis;

namespace HundoBuddyTests.Pool;

/// <summary>
/// The same with real strokes: trembling hands, all three cues, slow pushes, steep cues, balls right in front, and the
/// second touches that come of it, over the bad line.
/// </summary>
internal static partial class PoolTwoPlayers
{
    /// <summary>The hands of one player. They play for him whenever it is his turn.</summary>
    private sealed class Player
    {
        private readonly PoolPc _pc;
        private readonly Random _chance;
        private readonly double _dt;
        private MadeUpHands _hands;
        private CueInput _input;
        private bool _isNew, _isDown;
        private double _ends, _restSince = double.NaN;

        public readonly MyCue Cue = new();
        public readonly int[] Struck = new int[3];
        public CueHabits Habits = new() { MayJump = true, HasSecondTouch = true };
        public int Touches, Pushes, Strikes, Misses;

        public Player(PoolPc pc, int seed, double dt)
        {
            _pc = pc;
            _dt = dt;
            _chance = new Random(seed);
            // He asks, answers and calls as before, but strikes and puts with his hands.
            pc.Strikes = pc.Puts = 0;
        }

        public void Step()
        {
            PoolMatch match = _pc.Match;
            if (_hands == null && match.MayStrike)
            {
                _restSince = double.IsNaN(_restSince) ? _pc.Shown : _restSince;
                if (_pc.Shown - _restSince > 0.3)
                {
                    Begin(match);
                }
            }
            if (_hands == null)
            {
                _input.Shown = _pc.Shown;
                _input.Seconds = _dt;
                _input.IsPlantHeld = false;
            }
            else
            {
                _hands.Picture();
                _input.Shown = _pc.Shown;
                _input.Seconds = _dt;
                _input.IsNewPath = _isNew;
                _isNew = false;
            }
            int before = match.Run.Touches;
            _pc.Do("hands", () => Cue.Step(_input, default, match, Habits, true));
            if (Cue.HasStruck)
            {
                Strikes++;
                Struck[(int)Cue.Scene.Cue]++;
                Pushes += Cue.StruckWith < 0.8 ? 1 : 0;
            }
            Touches += (Cue.Feel & CueFeel.Touched) != 0 && match.Run.Touches > before ? 1 : 0;
            _isDown |= Cue.HasStruck;
            if (_hands != null && _hands.Now > _ends)
            {
                Misses += _isDown ? 0 : 1;
                _hands = null;
                _restSince = double.NaN;
            }
        }

        private void Begin(PoolMatch match)
        {
            PoolSituation now = match.Now;
            if (now.Phase == PoolPhase.Choice)
            {
                _pc.Do("choice", () => match.Do(match.Me, PoolWish.Choose, (PoolChoice)(1 << _chance.Next(6))));
                return;
            }
            if (now.Hand != CueBallHand.No)
            {
                double x = -1 + 0.5 * _chance.NextDouble(), y = 0.4 * _chance.NextDouble() - 0.2;
                _pc.Do("put", () => match.Put(match.Me, PoolBalls.Cue, x, y));
            }
            if (!PoolBalls.Has(match.Layout.On, PoolBalls.Cue))
            {
                return;
            }
            var wanted = (CueKind)_chance.Next(3);
            for (int i = 0; i < 3 && Cue.Scene.Cue != wanted; i++)
            {
                Cue.TryNextCue();
            }
            PoolStrike aim = _pc.Aim();
            V3 way = aim.Way;
            double level = Math.Sqrt(way.x * way.x + way.y * way.y);
            _hands = new MadeUpHands(_chance.Next()) { Rate = 1 / _dt, Uneven = 0, Missing = 0, Way = new V3(way.x / level, way.y / level, 0) };
            _hands.Scene.Table = TablePlan.Of(match.Rules.Table);
            _hands.Scene.Layout.CopyFrom(match.Layout);
            _hands.PutBall(match.Layout.XOf(0), match.Layout.YOf(0));
            _hands.Scene.MayStrike = false; // These are only the hands. The stroke is made of them by his own cue.
            _hands.Side = (_chance.NextDouble() - 0.5) * 0.032;
            _hands.High = (_chance.NextDouble() - 0.5) * 0.032;
            bool isSteep = _chance.Next(5) == 0;
            if (isSteep)
            {
                double steep = (20 + 40 * _chance.NextDouble()) * Math.PI / 180;
                _hands.BridgeBehind = 0.15;
                _hands.LineHigh = _hands.Radius + _hands.High + Math.Tan(steep) * _hands.BridgeBehind;
                _hands.FistBehind = Math.Max(0.45, 0.32 / Math.Cos(steep));
            }
            _hands.Disturb = (double time, ref CueInput input) =>
            {
                input.IsHighHeld = isSteep;
                input.Bridge.z += isSteep ? 0.02 : 0;
                input.IsPlantHeld &= time < _ends - 0.1;
                _input = input;
            };
            bool isPush = _chance.Next(4) == 0 && !isSteep;
            double speed = isPush ? 0.1 + 0.6 * _chance.NextDouble() : now.Phase == PoolPhase.Break ? 4 + 3 * _chance.NextDouble() : 0.8 + 4 * _chance.NextDouble();
            double touch = isPush ? PoolPushTests.Through(_hands, speed, 0.05 + 0.2 * _chance.NextDouble(), true) : _hands.Swing(speed, (MadeUpHands.Kind)_chance.Next(3));
            _ends = touch + (isPush ? 0.3 / speed : 0.4) + 0.2;
            _isNew = true;
            _isDown = false;
        }
    }

    private static void ByHand()
    {
        if (!HasReferee || !HasTouch)
        {
            return;
        }
        string bad = "";
        int shots = 0, touches = 0, pushes = 0, misses = 0, same = 0, other = 0, films = 0, others = 0;
        var struck = new int[3];
        var pairs = new List<PoolPair>();
        for (int i = 0; i < 8; i++)
        {
            var pair = new PoolPair(700 + i, RealA, RealB) { Dt = 1 / (i % 2 == 0 ? 72.0 : 90.0) };
            pairs.Add(pair);
            PoolRules rules = Rules(Games[i % Games.Length], 9);
            rules.IsStrict = i % 4 == 1;
            pair.Bad().Begin(rules);
            var players = new[] { new Player(pair.A, 2 * (700 + i) + 1, pair.Dt), new Player(pair.B, 2 * (700 + i) + 2, pair.Dt) };
            for (double end = pair.Time + 200; pair.Time < end;)
            {
                pair.Step();
                players[0].Step();
                players[1].Step();
            }
            pair.A.Plays = pair.B.Plays = false;
            bool isSame = pair.Until(() => pair.IsSame, 60);
            (int s, int o) = pair.Compare();
            (int f, int g) = pair.CompareFilms();
            (same, other, films, others, shots) = (same + s, other + o, films + f, others + g, shots + pair.A.Shots);
            foreach (Player player in players)
            {
                touches += player.Touches;
                pushes += player.Pushes;
                misses += player.Misses;
                for (int cue = 0; cue < 3; cue++)
                {
                    struck[cue] += player.Struck[cue];
                }
            }
            bad += isSame && pair.A.Shots > 10 ? "" : $"{i} {Games[i % Games.Length]}: {pair} {pair.First} {pair.A.Shots} shots ";
        }
        Check("whole matches by hand, with every cue and second touches", bad.Length == 0 && touches > 60 && Math.Min(struck[0], Math.Min(struck[1], struck[2])) > 20,
            $"{shots} shots ({struck[0]} {struck[1]} {struck[2]} with each cue, {pushes} pushes), {touches} further touches, {misses} missed; "
            + $"{same} states the same, {other} not, {films} films the same, {others} not {bad}");
        CheckJump("no ball jumps in matches by hand", pairs.ToArray());
    }
}
