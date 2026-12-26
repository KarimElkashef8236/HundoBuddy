using System.Collections.Generic;
using HundoBuddy.Tennis;

namespace HundoBuddyTests.Tennis;

using Phase = HundoBuddy.Tennis.Phase; // The game has a Phase, too.

/// <summary>A referee that says whatever a test wants, for what the boards write.</summary>
internal sealed class FakeReferee : IReferee
{
    public MatchRules Rules { get; set; } = new() { Mode = PlayMode.Match, BestOf = 3, First = Side.A };
    public Phase Phase { get; set; }
    public ScoreNow Score { get; set; } = new() { Server = Side.A };
    public MatchFacts Facts => default;
    public Side Word => Side.None;
    public Side LastHitter { get; set; }
    public Side Turn => Side.None;
    public int Strokes { get; set; }
    public bool IsSecondServe { get; set; }
    public bool AreEndsChanged => false;
    public Call LastCall { get; set; }
    public IReadOnlyList<string> Games { get; set; } = new List<string>();

    public Call Step(in RefereeEvent e) => default;

    public IReferee Clone() => this;

    public void CopyFrom(IReferee other)
    {
    }

    public uint Checksum() => 0;

    public string ToSheet() => "";

    public bool TryReadSheet(string sheet) => false;
}
