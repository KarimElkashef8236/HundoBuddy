using System;
using System.Collections.Generic;
using System.Linq;
using HundoBuddy.Tennis;

namespace HundoBuddyTests.Tennis;

using Phase = HundoBuddy.Tennis.Phase; // Other tests have one, too.

/// <summary>
/// two_pcs of design_rules.py with the real messages: two chains over a bad line, and two players who want something at the
/// worst moments. Events come in order, and a lost one holds up all behind it. The copies in the stream come when they
/// like, or not at all. While the line is cut everything is gone for good, events too.
/// </summary>
internal sealed class ChainTwoPcs
{
    private const byte Round = 2;

    private sealed class Pc
    {
        public ChainPlayer Player;
        public readonly List<ChainMail> Events = new(), Stream = new(), Mail = new();
        public readonly HashSet<byte> Waits = new();
        public bool IsWaiting; // Started anew, and has no sheet yet.
        public double EventsUntil, NextBeat, NextCopy, NextSheet;
    }

    public int Links, Asked, Cuts, Sheets, Restarts;
    public Referee Result { get; private set; }

    private readonly Random _random;
    private readonly MatchRules _rules;
    private readonly Pc[] _pcs = new Pc[2];
    private readonly Dictionary<int, string> _given = new();
    private readonly Dictionary<int, uint> _sums = new();
    private readonly double _way, _loss;
    private readonly bool _isCut, _restarts;
    private double _now, _cutFrom, _cutUntil;

    public ChainTwoPcs(int seed, bool isCut, bool restarts = false, PlayMode mode = PlayMode.Match)
    {
        _random = new Random(seed);
        _isCut = isCut;
        _restarts = restarts;
        _rules = ChainPlayer.Rules(mode, (ServeRules)_random.Next(3), _random.Next(2) == 0 ? (byte)1 : (byte)3, _random.Next(2) == 0 ? Side.A : Side.B);
        _way = new[] { 0.01, 0.03, 0.06, 0.15 }[_random.Next(4)];
        _loss = new[] { 0.0, 0.02, 0.05 }[_random.Next(3)];
        _cutFrom = isCut ? 2 + 30 * _random.NextDouble() : double.MaxValue;
        _cutUntil = _cutFrom + 1;
        _pcs[0] = new Pc { Player = new ChainPlayer(_rules, Side.A, _random) };
        _pcs[1] = new Pc { Player = new ChainPlayer(_rules, Side.B, _random) };
    }

    private bool Chance(double chance) => _random.NextDouble() < chance;

    /// <summary>Plays to the end. Returns what went wrong, or null.</summary>
    public string Play(int most = 200000, int mostLinks = int.MaxValue)
    {
        string wrong = null;
        for (int i = 0; i < most && wrong == null; i++)
        {
            _now += 0.004 + 0.016 * _random.NextDouble();
            Line();
            wrong = Turn(0) ?? Turn(1);
            if (Links >= mostLinks || (IsOver(0) && IsOver(1) && !_isCut))
            {
                return wrong ?? Settle();
            }
            if (IsOver(0) && IsOver(1))
            {
                return wrong ?? Settle();
            }
        }
        return wrong ?? $"never finished, {_pcs[0].Player.Chain.Truth.Phase} after {_pcs[0].Player.Chain.Count}";
    }

    private bool IsOver(int pc) => _pcs[pc].Player.Chain.Truth.Phase == Phase.Over;

    /// <summary>Nobody does anything new. Then both must have the same after a few seconds, and nothing may be stuck.</summary>
    private string Settle()
    {
        _cutFrom = double.MaxValue;
        _cutUntil = double.MinValue;
        string wrong = null;
        for (int i = 0; i < 1500 && wrong == null; i++)
        {
            _now += 0.012;
            wrong = Turn(0, true) ?? Turn(1, true);
        }
        TennisChain a = _pcs[0].Player.Chain, b = _pcs[1].Player.Chain;
        Result = (Referee)a.Truth;
        return wrong ?? (a.Count != b.Count || a.Truth.Checksum() != b.Truth.Checksum() ? $"different at the end: {a.Count} and {b.Count}"
            : a.IsStuck(_now) || b.IsStuck(_now) ? "stuck at the end"
            : AsksOf(a.ToSheet()) is var asks && asks.Split(';').Any(ask => ask.Length > 0 && !IsWrongCall(ask)) && !ChainRules.IsRally(a.Truth.Phase) ? $"never answered: {asks}"
            : asks != AsksOf(b.ToSheet()) ? $"other open asks: {a.ToSheet()} and {b.ToSheet()}" : null);
    }

    /// <summary>Without the newest number of each side and without its order: only whose, which and what.</summary>
    private static string AsksOf(string sheet)
    {
        string[] asks = sheet.Substring(sheet.LastIndexOf('|')).Split(';');
        asks[0] = "";
        for (int i = 1; i < asks.Length; i++)
        {
            asks[i] = string.Join(",", asks[i].Split(','), 0, 5);
        }
        Array.Sort(asks, string.CompareOrdinal);
        return string.Join(";", asks);
    }

    /// <summary>Only these wait for the friend's yes, and may be open for ever.</summary>
    private static bool IsWrongCall(string ask) => ask.Split(',')[2] == ((int)AskKind.Fix).ToString();

    private void Line()
    {
        if (_now < _cutFrom)
        {
            return;
        }
        foreach (Pc pc in _pcs)
        {
            pc.Events.Clear();
            pc.Stream.Clear();
            pc.Mail.Clear();
        }
        if (_now >= _cutUntil)
        {
            Cuts++;
            if (_restarts && Chance(0.5))
            {
                StartAnew(_random.Next(2));
            }
            _cutFrom = _now + 2 + 60 * _random.NextDouble();
            _cutUntil = _cutFrom + new[] { 0.3, 1, 3, 4.5 }[_random.Next(4)];
        }
    }

    /// <summary>His game was closed. He knows nothing any more, not even which reasons for a pause he had.</summary>
    private void StartAnew(int index)
    {
        Restarts++;
        Pc pc = _pcs[index];
        pc.Player = new ChainPlayer(_rules, pc.Player.Me, _random);
        pc.Waits.Clear();
        pc.Waits.UnionWith(new byte[] { 40, 42, 43, 44 });
        pc.IsWaiting = true;
        int left = _pcs[1 - index].Player.Chain.Count; // What only he had is gone, and its numbers are given again.
        for (int i = left + 1; _given.Remove(i); i++)
        {
            _sums.Remove(i);
        }
        Mail(pc, _pcs[1 - index]);
        Mail(_pcs[1 - index], pc);
    }

    // ---------- Sending ----------

    private double Delay => _way + 0.015 * _random.NextDouble() + 0.5 * _way * -Math.Log(1 - _random.NextDouble());

    private void Send(Pc to, ChainMail mail)
    {
        double at = _now + Delay + (Chance(_loss) ? 0.025 + 4.2 * _way : 0);
        mail.At = to.EventsUntil = Math.Max(to.EventsUntil, at);
        for (int i = Chance(0.05) ? 2 : 1; i > 0; i--)
        {
            to.Events.Add(mail);
        }
    }

    private void Mail(Pc from, Pc to)
    {
        Sheets++;
        to.Mail.Add(new ChainMail { At = _now + 2 * Delay, Sheet = from.Player.Chain.ToSheet() });
        from.NextSheet = _now + 1;
    }

    private void SendAsk(Pc to, AskMessage ask) => Send(to, new ChainMail { Type = Codec.AskEvent, Data = ask.Number, Numbers = Codec.Pack(ask, Round) });

    private void Ask(Pc pc, Pc to, AskKind what, byte why, FixTo fix = default)
    {
        if (pc.Player.Chain.Ask(what, why, fix) != 0)
        {
            Asked++;
            SendAsk(to, pc.Player.Chain.LastAsk);
        }
    }

    private void Background(Pc pc, Pc to)
    {
        TennisChain chain = pc.Player.Chain;
        if (_now >= pc.NextCopy && chain.TryCopy(out ChainLink copy))
        {
            pc.NextCopy = _now + 0.016;
            if (!Chance(_loss))
            {
                ChainMail mail = ChainPlayer.Pack(copy, Round);
                mail.At = _now + Delay;
                to.Stream.Add(mail);
            }
        }
        if (_now >= pc.NextBeat)
        {
            pc.NextBeat = _now + 2;
            var beat = new BeatMessage { N = Codec.NumberOf(chain.Count), Checksum = chain.Truth.Checksum() };
            Send(to, new ChainMail { Type = Codec.BeatEvent, Data = beat.N, Numbers = Codec.Pack(beat, Round) });
            for (int next = 0; chain.TryOpenAsk(ref next, out AskMessage ask);)
            {
                SendAsk(to, ask);
            }
        }
        if (_now >= pc.NextSheet && (chain.IsStuck(_now) || pc.IsWaiting))
        {
            Mail(pc, to);
        }
    }

    // ---------- One frame of a PC ----------

    private string Turn(int index, bool isQuiet = false)
    {
        Pc pc = _pcs[index], friend = _pcs[1 - index];
        TennisChain chain = pc.Player.Chain;
        string wrong = Receive(pc, pc.Stream) ?? Receive(pc, pc.Events) ?? Receive(pc, pc.Mail);
        while (wrong == null && chain.TryNextHeld(out ChainLink held))
        {
            wrong = After(chain.Take(held, _now), chain);
        }
        Background(pc, friend);
        if (wrong != null)
        {
            return wrong;
        }
        // At a ping of 300 ms a lost message can come more than a second after the copy of the next one.
        if (!_isCut && _way < 0.1 && chain.IsStuck(_now))
        {
            return $"stuck without a cut: {chain.Problem}";
        }
        if (pc.IsWaiting)
        {
            return null;
        }
        if (!isQuiet && chain.Truth.Phase != Phase.Over)
        {
            Wish(pc, friend);
        }
        return !chain.HasWord ? null : chain.MustEndFirst(out EndMessage end) ? Say(pc, friend, new ChainLink { Kind = LinkKind.End, End = end })
            : chain.TryRuleAsk(out RuleMessage rule) ? Say(pc, friend, new ChainLink { Kind = LinkKind.Rule, Rule = rule })
            : !isQuiet && Chance(0.15) ? Play(pc, friend) : null;
    }

    private string Receive(Pc pc, List<ChainMail> mails)
    {
        for (int i = 0; i < mails.Count;)
        {
            ChainMail mail = mails[i];
            if (mail.At > _now)
            {
                i++;
                continue;
            }
            mails.RemoveAt(i);
            string wrong = Open(pc, mail);
            if (wrong != null)
            {
                return wrong;
            }
        }
        return null;
    }

    private string Open(Pc pc, in ChainMail mail)
    {
        TennisChain chain = pc.Player.Chain;
        if (mail.Sheet != null)
        {
            chain.TakeSheet(mail.Sheet, pc.Player.Me == Side.B);
            pc.IsWaiting = false;
            return Compare(chain);
        }
        if (pc.IsWaiting)
        {
            return null; // In the game the round is another one then, and none of this can be read.
        }
        if (mail.Type == Codec.AskEvent)
        {
            Codec.TryRead(mail.Data, mail.Numbers, Round, out AskMessage ask);
            chain.TakeAsk(ask);
            return null;
        }
        if (mail.Type == Codec.BeatEvent)
        {
            Codec.TryRead(mail.Data, mail.Numbers, Round, out BeatMessage beat);
            return After(chain.TakeBeat(beat.N, beat.Checksum, _now), chain);
        }
        return !ChainPlayer.TryOpen(mail, Round, Sides.Other(pc.Player.Me), out ChainLink link) ? "a message that can't be read" : After(chain.Take(link, _now), chain);
    }

    private string After(Arrival arrival, TennisChain chain) => arrival == Arrival.Trouble ? "trouble: " + chain.Problem : arrival == Arrival.Applied ? Compare(chain) : null;

    private string Compare(TennisChain chain)
    {
        uint sum = chain.Truth.Checksum();
        return chain.Count == 0 || (_sums.TryGetValue(chain.Count, out uint first) && first == sum) ? null : $"another match after message {chain.Count}";
    }

    private string Say(Pc pc, Pc to, ChainLink link)
    {
        TennisChain chain = pc.Player.Chain;
        if (!chain.Commit(ref link))
        {
            return "refused: " + chain.Problem;
        }
        Links++;
        string text = $"{pc.Player.Me} {link.Kind} {link.Rule.What}";
        if (_given.TryGetValue(chain.Count, out string other))
        {
            return $"message {chain.Count} was given twice: {other} and {text}";
        }
        _given[chain.Count] = text;
        _sums[chain.Count] = chain.Truth.Checksum();
        Send(to, ChainPlayer.Pack(link, Round));
        return null;
    }

    private string Play(Pc pc, Pc friend)
    {
        if (pc.Player.Chain.Truth.Phase is Phase.Paused or Phase.Interval or Phase.Ends or Phase.Over || (pc.Player.Chain.IsFixOpen && pc.Player.Chain.Truth.Phase == Phase.Hold))
        {
            return null;
        }
        ChainLink link = pc.Player.Next();
        string wrong = Say(pc, friend, link);
        return wrong ?? (pc.Player.Chain.Truth.Checksum() == pc.Player.Preview.Checksum() ? null : "Preview has another result than Truth");
    }

    // ---------- What players want ----------

    private void Wish(Pc pc, Pc friend)
    {
        TennisChain chain = pc.Player.Chain;
        if (Chance(0.004))
        {
            byte why = (byte)(40 + _random.Next(5));
            switch (_random.Next(20))
            {
                case < 9 when why != 41:
                    pc.Waits.Add(why);
                    Ask(pc, friend, AskKind.Pause, why);
                    break;
                case < 17:
                    Ask(pc, friend, AskKind.Fix, 0, (FixTo)_random.Next(4));
                    break;
                case < 19:
                    Ask(pc, friend, AskKind.TakeBall, 0);
                    break;
                default:
                    if (Chance(0.02))
                    {
                        Ask(pc, friend, AskKind.Stop, 0);
                    }
                    break;
            }
        }
        foreach (byte why in new List<byte>(pc.Waits))
        {
            if (Chance(0.02))
            {
                pc.Waits.Remove(why);
                Ask(pc, friend, AskKind.Clear, why);
            }
        }
        if (chain.Truth.Phase is Phase.Paused or Phase.Interval or Phase.Ends && Chance(0.02))
        {
            Ask(pc, friend, AskKind.Ready, 0);
        }
        if (chain.FriendWants(out _) && Chance(0.02))
        {
            Ask(pc, friend, Chance(0.6) ? AskKind.Agree : AskKind.Withdraw, 1);
        }
    }
}
