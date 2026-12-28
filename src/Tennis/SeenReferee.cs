using System;
using System.Collections.Generic;

namespace HundoBuddy.Tennis;

/// <summary>
/// The referee of a match that somebody else plays, for the board: it only knows what it was told (SeenScore) and never
/// decides anything. At the ball machine there is none, and it says that it is one.
/// </summary>
internal sealed class SeenReferee : IReferee
{
    private readonly List<string> _games = new(SeenGames.Most);
    private SeenScore _now = AtMachine;

    private static SeenScore AtMachine => new() { Rules = new MatchRules { Mode = PlayMode.Machine, BestOf = 1, First = Side.A } };

    public MatchRules Rules => _now.Rules;
    public Phase Phase => _now.Phase;
    public ScoreNow Score => _now.Score;
    public MatchFacts Facts => default;
    public Side Word => Side.None;
    public Side LastHitter => _now.LastHitter;
    public Side Turn => Side.None;
    public int Strokes => _now.Strokes;
    public bool IsSecondServe => _now.IsSecondServe;
    public bool AreEndsChanged => _now.AreEndsChanged;
    public Call LastCall => _now.LastCall;
    public IReadOnlyList<string> Games => _games;

    /// <summary>The last stroke: km/h, and turns a second.</summary>
    public int Kmh => _now.Kmh;
    public int Turns => _now.Turns;

    public void Clear()
    {
        _now = AtMachine;
        _games.Clear();
    }

    public void Take(in SeenScore score) => _now = score;

    public void Take(in SeenGames games)
    {
        _games.Clear();
        for (int i = 0; i < games.Count; i++)
        {
            _games.Add($"{games.Points[2 * i]}:{games.Points[2 * i + 1]}");
        }
    }

    // Nobody asks a referee who only looks on for any of these.
    public Call Step(in RefereeEvent e) => default;
    public IReferee Clone() => throw new NotSupportedException();
    public void CopyFrom(IReferee other) => throw new NotSupportedException();
    public uint Checksum() => 0;
    public string ToSheet() => "";
    public bool TryReadSheet(string sheet) => false;
}
