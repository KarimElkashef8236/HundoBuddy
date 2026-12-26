using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace HundoBuddy.Tennis;

/// <summary>
/// Who won each point, in order, and the score that follows from it.
///
/// The score itself is never stored and never sent. Two PCs with the same list have the same score, the same server and
/// the same ends, and a point that is taken back needs nothing but a shorter list, even after the end of a game or a match.
/// </summary>
internal sealed class RefereePoints
{
    private const int Target = 11, Ahead = 2, Deuce = 2 * (Target - 1), ChangeAt = Target / 2, MostGames = 7;
    private const int Most = 5000; // Of a list that comes from outside.

    private readonly int[] _gamesA = new int[MostGames], _gamesB = new int[MostGames];
    private readonly List<string> _texts = new(MostGames);
    private readonly int[] _textA = new int[MostGames], _textB = new int[MostGames];
    private byte[] _sides = new byte[128];
    private MatchRules _rules;
    private int _games, _counted;

    public RefereePoints(in MatchRules rules) => Start(rules);

    public int Count { get; private set; }

    public ScoreNow Score { get; private set; }

    /// <summary>The last point ended a game.</summary>
    public bool IsNewGame => Count > 0 && Score.A + Score.B == 0;

    /// <summary>False for a list that goes on after somebody has won the match.</summary>
    public bool IsPossible => _counted == Count;

    public int GameCount => _games;

    public Side this[int index] => (Side)_sides[index];

    /// <summary>What a game ended with, as "11:7". Made anew only when a game is.</summary>
    public IReadOnlyList<string> Games
    {
        get
        {
            while (_texts.Count > _games)
            {
                _texts.RemoveAt(_texts.Count - 1);
            }
            for (int i = 0; i < _games; i++)
            {
                if (i < _texts.Count && _textA[i] == _gamesA[i] && _textB[i] == _gamesB[i])
                {
                    continue;
                }
                string text = _gamesA[i].ToString(CultureInfo.InvariantCulture) + ":" + _gamesB[i].ToString(CultureInfo.InvariantCulture);
                if (i < _texts.Count)
                {
                    _texts[i] = text;
                }
                else
                {
                    _texts.Add(text);
                }
                _textA[i] = _gamesA[i];
                _textB[i] = _gamesB[i];
            }
            return _texts;
        }
    }

    public void PointsOf(int game, out int a, out int b)
    {
        a = _gamesA[game];
        b = _gamesB[game];
    }

    /// <summary>An empty list under these rules.</summary>
    public void Start(in MatchRules rules)
    {
        _rules = rules;
        Count = 0;
        CountUp();
    }

    public void Add(Side winner)
    {
        Push(winner);
        CountUp();
    }

    public void DropLast()
    {
        if (Count > 0)
        {
            Count--;
            CountUp();
        }
    }

    public void CopyFrom(RefereePoints other)
    {
        _rules = other._rules;
        if (_sides.Length < other.Count)
        {
            _sides = new byte[other._sides.Length];
        }
        Array.Copy(other._sides, _sides, other.Count);
        Count = other.Count;
        CountUp();
    }

    private void Push(Side winner)
    {
        if (Count == _sides.Length)
        {
            Array.Resize(ref _sides, Count * 2);
        }
        _sides[Count++] = (byte)winner;
    }

    /// <summary>Plays the whole list through from the start.</summary>
    private void CountUp()
    {
        int need = _rules.BestOf / 2 + 1, a = 0, b = 0, wonA = 0, wonB = 0;
        _games = 0;
        for (_counted = 0; _counted < Count && wonA < need && wonB < need; _counted++)
        {
            if (this[_counted] == Side.A)
            {
                a++;
            }
            else
            {
                b++;
            }
            if (Math.Max(a, b) >= Target && Math.Abs(a - b) >= Ahead)
            {
                _gamesA[_games] = a;
                _gamesB[_games] = b;
                _games++;
                wonA += a > b ? 1 : 0;
                wonB += b > a ? 1 : 0;
                a = b = 0;
            }
        }
        var score = new ScoreNow { GamesA = wonA, GamesB = wonB, A = a, B = b, IsOver = wonA >= need || wonB >= need };
        if (score.IsOver)
        {
            score.Winner = wonA > wonB ? Side.A : Side.B;
            score.Server = Sides.Other(_rules.First); // Who may start the next match, and has the word until then.
        }
        else
        {
            int total = a + b, turns = total < Deuce ? total / 2 : Deuce / 2 + total - Deuce; // From 10:10 on they take turns.
            score.Server = (_games + turns) % 2 == 0 ? _rules.First : Sides.Other(_rules.First);
            bool isLastGame = _games == _rules.BestOf - 1;
            score.AreEndsChanged = _rules.ChangeEnds && (_games % 2 == 1) != (isLastGame && Math.Max(a, b) >= ChangeAt);
        }
        Score = score;
    }

    // ---------- As text ----------

    /// <summary>"21.f3a601": how many, then four points in each letter, with 1 for A and the first one lowest.</summary>
    public void Write(StringBuilder into)
    {
        into.Append(Count.ToString(CultureInfo.InvariantCulture)).Append('.');
        for (int i = 0; i < Count; i += 4)
        {
            int four = 0;
            for (int k = 0; k < 4 && i + k < Count; k++)
            {
                four |= this[i + k] == Side.A ? 1 << k : 0;
            }
            into.Append("0123456789abcdef"[four]);
        }
    }

    /// <summary>False, and empty, when it isn't a list that can be played under these rules.</summary>
    public bool TryRead(string text, in MatchRules rules)
    {
        Start(rules);
        int dot = text.IndexOf('.');
        if (dot < 1 || !int.TryParse(text.Substring(0, dot), NumberStyles.None, CultureInfo.InvariantCulture, out int count)
            || count > Most || text.Length != dot + 1 + (count + 3) / 4)
        {
            return false;
        }
        bool isGood = true;
        for (int i = 0; i < (count + 3) / 4 * 4; i++)
        {
            int four = "0123456789abcdef".IndexOf(text[dot + 1 + i / 4]);
            bool isA = (four >> i % 4 & 1) == 1;
            isGood &= four >= 0 && (i < count || !isA);
            if (i < count)
            {
                Push(isA ? Side.A : Side.B);
            }
        }
        CountUp();
        if (isGood && IsPossible)
        {
            return true;
        }
        Start(rules);
        return false;
    }
}
