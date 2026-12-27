using System;
using System.Collections.Generic;
using HundoBuddy.Tennis;

namespace HundoBuddyTests.Tennis;

/// <summary>The players and the bad line between them.</summary>
internal static partial class TalkTests
{
    private sealed class Letter
    {
        public double At;
        public ushort From;
        public TableMessage Message;
    }

    private sealed class Player
    {
        public ushort Id;
        public TennisTalk Talk;
        public bool IsThere = true, IsAboard = true, IsBallDead = true, IsOff;
        public uint MatchId;
        public byte Round;
        public MatchRules Rules;
        public int Starts, Taken, Refused, Invited, Offers;
        public readonly List<Letter> Coming = new();
        public readonly Dictionary<ushort, double> LineFreeAt = new();
    }

    private sealed class Room
    {
        public readonly List<Player> Players = new();
        public double Now = 100;
        private readonly Random _chance;
        private readonly double _least, _most;

        /// <summary>The share of messages that never arrive, and of those that come twice.</summary>
        public double Lost, Doubled;

        /// <summary>Which ones never arrive.</summary>
        public Predicate<TableMessage> Loses = _ => false;

        public Room(int seed, int players, double least = 0.02, double most = 0.25)
        {
            _chance = new Random(seed);
            _least = least;
            _most = most;
            for (int i = 0; i < players; i++)
            {
                Add((ushort)(10 + i * 3), seed * 7 + i);
            }
            foreach (Player player in Players)
            {
                player.Talk.SayHello(true);
            }
        }

        public Player this[int i] => Players[i];

        private void Add(ushort id, int seed) => Players.Add(new Player { Id = id, Talk = new TennisTalk(seed) { Me = id, Help = HelpLevel.ALittle } });

        public void Run(double seconds, Action<Player> act = null)
        {
            for (double until = Now + seconds; Now < until; Now += Tick)
            {
                foreach (Player player in Players)
                {
                    if (player.IsThere)
                    {
                        act?.Invoke(player);
                        Step(player);
                    }
                }
            }
        }

        private void Step(Player player)
        {
            var ids = new List<ushort>();
            foreach (Player other in Players)
            {
                if (other != player && other.IsThere)
                {
                    ids.Add(other.Id);
                    player.Talk.SetAboard(other.Id, IsWith(player, other), Now);
                }
            }
            player.Talk.Keep(ids);
            for (int i = 0; i < player.Coming.Count; i++)
            {
                if (player.Coming[i].At <= Now)
                {
                    Letter letter = player.Coming[i];
                    player.Coming.RemoveAt(i--);
                    if (player.IsOff)
                    {
                        player.Talk.HearWhileOff(letter.Message);
                        continue;
                    }
                    player.Talk.Hear(letter.From, letter.Message, IsWith(player, Players.Find(p => p.Id == letter.From)), Now);
                    Listen(player);
                }
            }
            player.Talk.Tick(Now, player.IsBallDead);
            Listen(player);
            while (player.Talk.TryMessage(out TableMessage said))
            {
                if (!Codec.TryRead((byte)said.What, Codec.Pack(said), out TableMessage message))
                {
                    throw new InvalidOperationException($"The other game wouldn't take this {said.What}.");
                }
                bool isLost = Loses(message);
                foreach (Player other in Players)
                {
                    if (other != player && other.IsThere && !isLost)
                    {
                        // Slow, but one after the other, as Nitrox's events are.
                        other.LineFreeAt.TryGetValue(player.Id, out double free);
                        double at = Math.Max(free, Now + _least + _chance.NextDouble() * (_most - _least));
                        other.LineFreeAt[player.Id] = at;
                        for (int i = Lost > 0 && _chance.NextDouble() < Lost ? 0 : Doubled > 0 && _chance.NextDouble() < Doubled ? 2 : 1; i > 0; i--)
                        {
                            other.Coming.Add(new Letter { At = at, From = player.Id, Message = message });
                        }
                    }
                }
            }
        }

        /// <summary>Nothing gets through for a while, as when the wireless hangs. Nothing is lost, either.</summary>
        public void Block(double seconds)
        {
            foreach (Player player in Players)
            {
                foreach (Player other in Players)
                {
                    player.LineFreeAt[other.Id] = Now + seconds;
                }
                foreach (Letter letter in player.Coming)
                {
                    letter.At = Math.Max(letter.At, Now + seconds);
                }
            }
        }

        private static bool IsWith(Player a, Player b) => a.IsAboard && b.IsAboard;

        private static void Listen(Player player)
        {
            while (player.Talk.TryNews(out TalkNews news))
            {
                switch (news.Kind)
                {
                    case TalkKind.Start:
                        player.Starts++;
                        player.MatchId = news.MatchId;
                        player.Round = news.Round;
                        player.Rules = news.Rules;
                        break;
                    case TalkKind.Taken:
                        player.Taken++;
                        break;
                    case TalkKind.FriendSaidNo:
                        player.Refused++;
                        break;
                    case TalkKind.FriendWaits:
                        player.Invited++;
                        break;
                    case TalkKind.FriendOffers:
                        player.Offers++;
                        break;
                }
            }
        }

        /// <summary>What is wrong now that nothing has happened for a while. Null: nothing.</summary>
        public string Trouble()
        {
            Player a = null, b = null;
            foreach (Player player in Players)
            {
                if (!player.IsThere || !player.IsAboard || player.Talk.End == Side.None)
                {
                    continue;
                }
                ref Player place = ref player.Talk.End == Side.A ? ref a : ref b;
                if (place != null)
                {
                    return $"{place.Id} and {player.Id} both stand at {player.Talk.End}";
                }
                place = player;
            }
            if (a == null || b == null)
            {
                Player one = a ?? b;
                return one != null && (one.Talk.HasMatch || one.Talk.HasOpponent) ? $"{one.Id} plays with nobody" : null;
            }
            if (!a.Talk.HasMatch || !b.Talk.HasMatch || a.Talk.Opponent != b.Id || b.Talk.Opponent != a.Id)
            {
                return $"{a.Id} and {b.Id} stand there and don't play: {a.Talk.HasMatch} {b.Talk.HasMatch}";
            }
            return a.MatchId != b.MatchId || a.Round != b.Round || a.Rules.First != b.Rules.First || a.Rules.Mode != b.Rules.Mode || a.Rules.BestOf != b.Rules.BestOf
                ? $"{a.Id} plays {a.MatchId}/{a.Round} and {b.Id} plays {b.MatchId}/{b.Round}" : null;
        }
    }
}
