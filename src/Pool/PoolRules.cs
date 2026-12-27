using HundoBuddy.Tennis;

namespace HundoBuddy.Pool;

/// <summary>Whether a ball only counts that was meant. Obvious: a straight pot needs no word, anything else a pointed pocket.</summary>
internal enum CallRule : byte { Obvious, Off }

/// <summary>Who breaks the next rack.</summary>
internal enum BreakOrder : byte { InTurn, Winner, Loser }

/// <summary>Snooker's "foul and a miss": the balls may be put back. Fair: only when a straight way was open, three times at most.</summary>
internal enum MissRule : byte { Off, Fair, Full }

/// <summary>How long a match is. A setting, not sent: it is in the rules as racks, points or lives.</summary>
internal enum MatchLength : byte { Short, Normal, Long }

/// <summary>
/// What a match is played by. It travels with the start of the match and doesn't change in it: whoever's settings differ
/// plays by those of the one who began.
/// </summary>
internal struct PoolRules
{
    public PoolGame Game;
    public TableSize Table;
    public ClothSpeed Cloth;
    public CallRule Calls;
    public BreakOrder Order;
    public MissRule Miss;

    /// <summary>Racks or frames that each player needs. Two different numbers are a handicap.</summary>
    public byte RaceA, RaceB;

    /// <summary>Points that each player starts a frame of snooker or a match of straight pool with.</summary>
    public byte StartA, StartB;

    /// <summary>Straight pool: points to win.</summary>
    public byte TargetA, TargetB;

    /// <summary>Killer.</summary>
    public byte LivesA, LivesB;

    /// <summary>Snooker: 15, 10 or 6.</summary>
    public byte Reds;

    /// <summary>8-ball: the cue ball only comes behind the line after a foul, not anywhere.</summary>
    public bool IsLineAfterFoul;

    /// <summary>9-ball, 10-ball and straight pool: three fouls in a row cost the rack, or 16 points.</summary>
    public bool HasThreeFouls;

    /// <summary>9-ball: at the break three balls have to fall or cross the line.</summary>
    public bool HasThreeBall;

    /// <summary>Killer: the 8 gives a life.</summary>
    public bool HasExtraLife;

    /// <summary>A second touch of the tip is a foul, as on a real table.</summary>
    public bool IsStrict;

    /// <summary>As they are when nobody has changed a setting.</summary>
    public static PoolRules Usual(PoolGame game, MatchLength length = MatchLength.Normal)
    {
        bool isLong = length == MatchLength.Long, isShort = length == MatchLength.Short;
        byte race = game switch
        {
            _ when isShort => 1,
            PoolGame.NineBall or PoolGame.TenBall => (byte)(isLong ? 9 : 5),
            PoolGame.EightBall or PoolGame.Blackball => (byte)(isLong ? 5 : 3),
            PoolGame.Snooker or PoolGame.Speed => (byte)(isLong ? 3 : 1),
            _ => 1, // One match of straight pool goes to its points, one of Killer to the last life.
        };
        byte target = (byte)(isLong ? 100 : isShort ? 25 : 50), lives = (byte)(isLong ? 5 : isShort ? 2 : 3);
        return new PoolRules
        {
            Game = game, Table = TablePlan.Usual(game), Cloth = ClothSpeed.Normal, Miss = MissRule.Fair, RaceA = race, RaceB = race,
            TargetA = target, TargetB = target, LivesA = lives, LivesB = lives, Reds = 6, HasThreeFouls = true, HasExtraLife = true,
        };
    }

    public int Race(Side side) => side == Side.A ? RaceA : RaceB;
}
