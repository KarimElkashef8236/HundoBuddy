using System;
using System.Collections.Generic;
using System.Linq;
using HundoBuddy;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests;

/// <summary>
/// Creatures killed by a player whose game isn't moving them: the order of steps, and then whole fights between
/// three players with random delays, on a small copy of Nitrox 1.8.1's rules for who owns a creature.
/// </summary>
internal static class KillTests
{
    public static void Run()
    {
        Steps();
        Fights();
    }

    private static KillClaim.Step LastCheck(KillClaim claim, int checks, bool ours = true)
    {
        var step = KillClaim.Step.Wait;
        for (int i = 0; i < checks && step == KillClaim.Step.Wait; i++) step = claim.Check(ours);
        return step;
    }

    private static void Steps()
    {
        const KillClaim.Step Wait = KillClaim.Step.Wait, TakeOver = KillClaim.Step.TakeOver, Finish = KillClaim.Step.Finish, Stop = KillClaim.Step.Stop;

        var claim = new KillClaim();
        bool ok = LastCheck(claim, 1000, false) == Wait && claim.Answered(false, false) == TakeOver && LastCheck(claim, 1000, false) == Wait
                  && claim.Answered(true, false) == Wait && LastCheck(claim, KillClaim.SettleChecks - 1) == Wait && claim.Check(true) == Finish;
        Check("kill: takes the creature over, waits a moment, then finishes it", ok);
        Check("kill: finishes only once", LastCheck(claim, 1000) == Wait && claim.Answered(true, true) == Wait);

        claim = new KillClaim();
        Check("kill: a creature nobody has is left alone", claim.Answered(true, false) == Stop && LastCheck(claim, 1000) == Wait);

        claim = new KillClaim();
        Check("kill: one the server had just given to us is finished", claim.Answered(true, true) == Wait && LastCheck(claim, KillClaim.SettleChecks) == Finish);

        claim = new KillClaim();
        claim.Answered(false, false);
        Check("kill: one another player is holding is left alone", claim.Answered(false, false) == Stop && LastCheck(claim, 1000) == Wait);

        claim = new KillClaim();
        claim.Answered(false, false);
        claim.Answered(true, false);
        LastCheck(claim, 3);
        Check("kill: stops when somebody else settles it first", claim.Check(false) == Stop && LastCheck(claim, 1000) == Wait);
    }

    /// <summary>One creature, a server and three players. Messages between a player and the server stay in order.</summary>
    private sealed class Fight
    {
        private const int Nobody = -1;

        private sealed class Game
        {
            public bool HundoBuddy, Owns, Dead, ToldItDied;
            public KillClaim Claim;
            public int Delay, NextCheck;
        }

        private readonly Game[] _games;
        private readonly List<(int At, Action Do)> _messages = new();
        private bool _exists = true, _exclusive;
        private int _owner, _now;
        public int Respawners;

        public Fight(int owner, params (bool HundoBuddy, int Delay)[] players)
        {
            _games = players.Select(p => new Game { HundoBuddy = p.HundoBuddy, Delay = p.Delay }).ToArray();
            _owner = owner;
            _games[owner].Owns = true;
        }

        public bool AllAgreeItDied => !_exists && Respawners == 1 && _games.All(g => g.Dead && !g.Owns);
        public bool StillAlive => _exists && Respawners == 0;

        private void Send(int player, Action action) => _messages.Add((_now + _games[player].Delay, action));

        private void Request(int player, bool exclusive) => Send(player, () =>
        {
            bool granted = _owner == Nobody || _owner == player || (exclusive && !_exclusive);
            if (granted)
            {
                _owner = player;
                _exclusive = exclusive;
                foreach (int other in Others(player)) Send(other, () => _games[other].Owns = false);
            }
            Send(player, () => Answer(player, granted));
        });

        private IEnumerable<int> Others(int player) => Enumerable.Range(0, _games.Length).Where(i => i != player);

        private void Answer(int player, bool granted)
        {
            Game g = _games[player];
            KillClaim.Step step = g.Claim?.Answered(granted, g.Owns) ?? KillClaim.Step.Wait;
            if (step == KillClaim.Step.TakeOver) Request(player, true);
            if (step == KillClaim.Step.Stop) g.Claim = null;
            // A grant for a creature that is already gone means nothing to Nitrox.
            g.Owns |= granted && !g.ToldItDied && step != KillClaim.Step.Stop;
        }

        private void OwnersDeath(int player)
        {
            Game g = _games[player];
            if (!g.ToldItDied) Respawners++;
            g.Owns = false;
            Send(player, () =>
            {
                _owner = Nobody;
                if (!_exists) return;
                _exists = false;
                foreach (int other in Others(player))
                {
                    Send(other, () =>
                    {
                        Game o = _games[other];
                        o.Dead = o.ToldItDied = true;
                        o.Owns = false;
                        o.Claim = null;
                    });
                }
            });
        }

        private void Kill(int player)
        {
            Game g = _games[player];
            if (g.Dead) return;
            g.Dead = true;
            if (g.Owns)
            {
                OwnersDeath(player);
            }
            else if (g.HundoBuddy)
            {
                g.Claim = new KillClaim();
                Request(player, false);
            }
        }

        /// <param name="kills">When each player lands the last blow, in milliseconds. Negative for never.</param>
        public void Play(int[] kills)
        {
            for (_now = 0; _now < 6000; _now += 5)
            {
                foreach ((int At, Action Do) message in _messages.Where(m => m.At <= _now).ToArray())
                {
                    _messages.Remove(message);
                    message.Do();
                }
                for (int i = 0; i < _games.Length; i++)
                {
                    Game g = _games[i];
                    if (kills[i] >= 0 && kills[i] / 5 * 5 == _now) Kill(i);
                    if (g.Claim == null || _now < g.NextCheck) continue;
                    g.NextCheck = _now + 100;
                    KillClaim.Step step = g.Claim.Check(g.Owns);
                    if (step == KillClaim.Step.Wait) continue;
                    g.Claim = null;
                    if (step == KillClaim.Step.Finish) OwnersDeath(i);
                }
            }
        }
    }

    private static void Fights()
    {
        var random = new Random(7);
        int wrong = 0, unchanged = 0;
        for (int n = 0; n < 5000; n++)
        {
            int Delay() => 5 + random.Next(195);
            // Player 0 has HundoBuddy, isn't the owner and always lands a last blow. The others may, around the same time.
            int Blow() => random.Next(3) == 0 ? -1 : random.Next(1500);
            var fight = new Fight(1, (true, Delay()), (random.Next(2) == 0, Delay()), (random.Next(2) == 0, Delay()));
            fight.Play(new[] { random.Next(1500), Blow(), Blow() });
            if (!fight.AllAgreeItDied) wrong++;

            var stock = new Fight(1, (false, Delay()), (true, Delay()), (true, Delay()));
            stock.Play(new[] { random.Next(1500), -1, -1 });
            if (stock.StillAlive) unchanged++;
        }
        Check("kill: in 5,000 fights everyone agrees it died, with one respawn", wrong == 0, $"{wrong} went wrong");
        Check("kill: a killer without HundoBuddy sees what Nitrox always did", unchanged == 5000);
    }
}
