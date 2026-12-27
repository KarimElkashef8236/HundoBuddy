using System;

namespace HundoBuddy.Pool;

/// <summary>
/// Where the balls lie while nothing moves. Whole numbers in steps of a 32768th of a metre (0.03 mm), so that both PCs
/// have exactly the same table and a check number can prove it. Balls that touch may lie into each other by half a step;
/// <see cref="PoolSim.Loosen"/> parts them before each shot, on both PCs in the same way.
/// </summary>
internal sealed class PoolLayout
{
    /// <summary>Steps in a metre. A power of two, so that going to metres is exact.</summary>
    public const int Steps = 32768;

    /// <summary>What a ball takes in a message: whether it is there, x from -2 to 2 m, y from -1 to 1 m.</summary>
    public const int BitsX = 17, BitsY = 16;

    public readonly int[] X = new int[PoolBalls.Most], Y = new int[PoolBalls.Most];

    /// <summary>One bit for each ball that lies on the cloth.</summary>
    public uint On;

    public double XOf(int ball) => (double)X[ball] / Steps;

    public double YOf(int ball) => (double)Y[ball] / Steps;

    /// <summary>Puts a ball there, rounded. Its place from now on is XOf and YOf, not what was given.</summary>
    public void Put(int ball, double x, double y)
    {
        X[ball] = Whole(x, 1 << (BitsX - 1));
        Y[ball] = Whole(y, 1 << (BitsY - 1));
        On |= PoolBalls.Bit(ball);
    }

    public void Take(int ball) => On &= ~PoolBalls.Bit(ball);

    public void Clear() => On = 0;

    public void CopyFrom(PoolLayout other)
    {
        Array.Copy(other.X, X, X.Length);
        Array.Copy(other.Y, Y, Y.Length);
        On = other.On;
    }

    /// <summary>16 bits that differ when one ball lies one step elsewhere. Both PCs compare them before each shot.</summary>
    public int Check()
    {
        uint hash = 2166136261;
        for (int ball = 0; ball < X.Length; ball++)
        {
            bool isOn = PoolBalls.Has(On, ball);
            hash = (hash ^ (uint)(isOn ? X[ball] + 70000 : 1)) * 16777619;
            hash = (hash ^ (uint)(isOn ? Y[ball] + 70000 : 2)) * 16777619;
        }
        return (int)((hash >> 16) ^ (hash & 0xFFFF));
    }

    /// <summary>The nearest distance from this place to the middle of a ball on the cloth, in metres.</summary>
    /// <param name="but">Balls that don't count.</param>
    public double Nearest(double x, double y, uint but, out int ball)
    {
        double least = double.MaxValue;
        ball = -1;
        for (int i = 0; i < X.Length; i++)
        {
            if (!PoolBalls.Has(On & ~but, i))
            {
                continue;
            }
            double dx = XOf(i) - x, dy = YOf(i) - y, square = dx * dx + dy * dy;
            if (square < least)
            {
                least = square;
                ball = i;
            }
        }
        return ball < 0 ? double.MaxValue : Math.Sqrt(least);
    }

    private static int Whole(double metres, int limit)
    {
        double steps = Math.Floor(metres * Steps + 0.5);
        return steps > limit - 1 ? limit - 1 : steps > -limit ? (int)steps : -limit;
    }
}
