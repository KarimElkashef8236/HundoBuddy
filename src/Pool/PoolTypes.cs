using System;
using HundoBuddy.Tennis;

namespace HundoBuddy.Pool;

/// <summary>What is played. The numbers are sent and never change.</summary>
internal enum PoolGame : byte
{
    EightBall = 0, NineBall = 1, TenBall = 2, Straight = 3, Blackball = 4, Snooker = 5, Killer = 6, Speed = 7, Practice = 8,
}

/// <summary>The tables. The numbers are sent and never change. Carom has no pockets and is for practice only.</summary>
internal enum TableSize : byte { Pool8 = 0, Pool9 = 1, English7 = 2, Snooker9 = 3, Snooker12 = 4, Carom10 = 5 }

/// <summary>How far a ball rolls.</summary>
internal enum ClothSpeed : byte { Slow, Normal, Fast }

/// <summary>Which balls lie on a table: how they look and how large they are.</summary>
internal enum BallSet : byte { Pool, Blackball, Snooker, Carom }

/// <summary>What the player strikes with. Usual is the cue that belongs to the table.</summary>
internal enum CueKind : byte { Usual = 0, Break = 1, Jump = 2, LowSquirt = 3 }

/// <summary>What may be done with the cue ball before the shot.</summary>
internal enum CueBallHand : byte
{
    /// <summary>It is played where it lies.</summary>
    No = 0,
    /// <summary>Where it lies, or behind the line.</summary>
    Optional = 1,
    /// <summary>Behind the line. At snooker in the D.</summary>
    Line = 2,
    Anywhere = 3,
}

/// <summary>The computer player.</summary>
internal enum PoolLevel : byte { Easy, Normal, Hard }

/// <summary>Numbers of the balls, the same in the physics, the rules, the messages and the looks. 0 is the cue ball.</summary>
internal static class PoolBalls
{
    /// <summary>One more than the highest number.</summary>
    public const int Most = 22;
    public const int Cue = 0, Eight = 8, FirstColour = 16;
    /// <summary>The colours of snooker. The reds are 1 to 15.</summary>
    public const int Yellow = 16, Green = 17, Brown = 18, Blue = 19, Pink = 20, Black = 21;
    /// <summary>Solids or reds of blackball, and stripes or yellows, as one bit for each ball.</summary>
    public const uint Low = 0x00FE, High = 0xFE00, Reds = 0xFFFE, Colours = 0x3F0000;

    public static uint Bit(int ball) => 1u << ball;

    public static bool Has(uint balls, int ball) => (balls >> ball & 1) != 0;

    public static int Count(uint balls)
    {
        int count = 0;
        for (; balls != 0; balls &= balls - 1)
        {
            count++;
        }
        return count;
    }

    /// <summary>The lowest number in it. -1 when there is none.</summary>
    public static int Lowest(uint balls)
    {
        for (int ball = 0; ball < Most; ball++)
        {
            if (Has(balls, ball))
            {
                return ball;
            }
        }
        return -1;
    }

    /// <summary>What a ball is worth at snooker: a red 1, yellow 2, and so on to black 7.</summary>
    public static int Worth(int ball) => ball < FirstColour ? 1 : ball - 14;
}

/// <summary>
/// From the axes of the pool table to Unity's: x along the table, y across and z up are Unity's x, z and y there. Two of
/// them change places, so this is a mirror and not a turning: whatever says "round an axis" changes its sign. The tennis
/// table has other axes. Never mix the two.
/// </summary>
internal static class PoolAxes
{
    public static UnityEngine.Vector3 ToUnity(V3 v) => new((float)v.x, (float)v.z, (float)v.y);

    public static V3 ToTable(UnityEngine.Vector3 v) => new(v.x, v.z, v.y);

    /// <summary>A spin, in radians a second round each axis.</summary>
    public static UnityEngine.Vector3 SpinToUnity(V3 w) => new(-(float)w.x, -(float)w.z, -(float)w.y);

    public static UnityEngine.Quaternion ToUnity(Rot way) => new(-(float)way.x, -(float)way.z, -(float)way.y, (float)way.w);

    public static Rot ToTable(UnityEngine.Quaternion way) => new(-way.x, -way.z, -way.y, way.w);
}
