using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace HundoBuddy.Pool;

/// <summary>
/// What a table is made of, as numbers: cloth, balls, rubber, slate and the noses of its cushions. They come out of
/// data/tables.txt bit for bit, because two PCs that read decimals may not get the same number.
/// </summary>
internal sealed class TableBody
{
    public double R = 0.028575, m = 0.163;
    public double muS = 0.20, muR = 0.010, spinDec = 10.0, eBed = 0.55, tBed = 0.0008;
    public double nap = 0, napRoll = 0.08, napDrift = 0.02, napSide = 0.03;
    public double eBB = 0.94, tBB = 0.000284, muA = 0.00995, muB = 0.108, muC = 1.088, muScale = 1.0;
    // Rubber: it gives back ec0 up to ecV m/s, then less by ec1, and from ecW on by ec2.
    public double h = 0.0363, ec0 = 0.95, ecV = 1.0, ec1 = 0.040, ecW = 1e9, ec2 = 0.040;
    // Its friction on the straight rails and at the jaws of the pockets. On the straight rails it gives way to the side as
    // well: eT of the slip there is thrown back. And its push meets a ball that many radii above the middle.
    public double muW = 0.14, muJ = 0.14, eT = 0.0, above = 0.0;
    public double L = 2.54, W = 1.27, rail = 0.15, top = 0.043;
    public double kBB, aBB, kBed, aBed, cR;
    private double ecAtW;
    // x0 y0 x1 y1 soft.
    public double[][] Segs = new double[0][];
    // cx cy r  d0x d0y d1x d1y (counter-clockwise, less than half a turn) soft.
    public double[][] Arcs = new double[0][];
    // cx cy r lip (cut of the slate, rounding) lx ly lr (liner) ox oy (axis).
    public double[][] Holes = new double[0][];
    // Of each nose, the lines first and then the arcs: the side of the table, 0 at the foot (+x), 1 on the left (+y), 2
    // at the head, 3 on the right; and whether it belongs to a pocket.
    public int[] RailOf = new int[0];
    public bool[] IsJaw = new bool[0];
    // Of each hole: where its jaws end at the liner, as the cosine from the axis. From there on round the back of the hole
    // the liner is a wall above the cloth, too.
    public double[] Mouth = new double[0];

    /// <summary>
    /// Reads one block of data/tables.txt: "name bits", "seg ...", "arc ...", "hole ..." up to "end". Numbers are
    /// the bits of a double in hex, because reading decimals is not exact in every .NET.
    /// </summary>
    public static TableBody Read(TextReader file)
    {
        TableBody p = new TableBody();
        var segs = new List<double[]>(); var arcs = new List<double[]>(); var holes = new List<double[]>();
        string line;
        while ((line = file.ReadLine()) != null && line != "end")
        {
            string[] c = line.Split(' ');
            double[] d = new double[c.Length - 1];
            for (int i = 0; i < d.Length; i++)
            {
                d[i] = Bits(c[i + 1]);
            }
            if (c[0] == "seg")
            {
                segs.Add(d);
            }
            else if (c[0] == "arc")
            {
                arcs.Add(d);
            }
            else if (c[0] == "hole")
            {
                holes.Add(d);
            }
            else
            {
                typeof(TableBody).GetField(c[0]).SetValue(p, d[0]);
            }
        }
        p.Segs = segs.ToArray(); p.Arcs = arcs.ToArray(); p.Holes = holes.ToArray();
        return p.Ready();
    }

    public static double Bits(string hex)
    {
        return BitConverter.Int64BitsToDouble(long.Parse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture));
    }

    /// <summary>What follows from the numbers.</summary>
    public TableBody Ready()
    {
        double ms = 0.5 * m;
        kBB = HertzK(ms, 1.0, tBB); aBB = Damping(eBB) * Math.Sqrt(ms * kBB);
        kBed = HertzK(m, 1.0, tBed); aBed = Damping(eBed) * Math.Sqrt(m * kBed);
        cR = Math.Sqrt(R * R - (h - R) * (h - R));
        ecAtW = ec0 / (1.0 + ec1 * (ecW - ecV));
        RailOf = new int[Segs.Length + Arcs.Length]; IsJaw = new bool[RailOf.Length];
        for (int k = 0; k < RailOf.Length; k++)
        {
            double x, y;
            if (k < Segs.Length)
            {
                double[] s = Segs[k];
                x = 0.5 * (s[0] + s[2]); y = 0.5 * (s[1] + s[3]);
            }
            else
            {
                double[] s = Arcs[k - Segs.Length];
                double mx = s[3] + s[5], my = s[4] + s[6], n = Math.Sqrt(mx * mx + my * my);
                x = s[0] + s[2] * mx / n; y = s[1] + s[2] * my / n;
            }
            double ax = (x < 0.0 ? -x : x) - 0.5 * L, ay = (y < 0.0 ? -y : y) - 0.5 * W;
            RailOf[k] = ay > ax ? (y > 0.0 ? 1 : 3) : x > 0.0 ? 0 : 2;
            IsJaw[k] = k >= Segs.Length || ax > 1e-6 || ay > 1e-6;
        }
        Mouth = new double[Holes.Length];
        for (int i = 0; i < Holes.Length; i++)
        {
            Mouth[i] = -0.3;
            foreach (double[] s in Segs)
            {
                AddEnd(i, s[0], s[1]); AddEnd(i, s[2], s[3]);
            }
            foreach (double[] s in Arcs)
            {
                AddEnd(i, s[0] + s[2] * s[3], s[1] + s[2] * s[4]); AddEnd(i, s[0] + s[2] * s[5], s[1] + s[2] * s[6]);
            }
        }
        return this;
    }

    private void AddEnd(int hole, double x, double y)
    {
        double[] H = Holes[hole];
        double dx = x - H[4], dy = y - H[5], d = Math.Sqrt(dx * dx + dy * dy);
        if (d > 0.95 * H[6] && d < 1.05 * H[6])
        {
            Mouth[hole] = (dx * H[7] + dy * H[8]) / d; // Those of the two jaws are the same.
        }
    }

    /// <summary>How much of its speed the rubber gives back to a ball that comes straight at it.</summary>
    public double Rubber(double speed)
    {
        return speed < ecV ? ec0 : speed < ecW ? ec0 / (1.0 + ec1 * (speed - ecV)) : ecAtW / (1.0 + ec2 * (speed - ecW));
    }

    /// <summary>
    /// The way from the nearest point of the noses to this place, over the cloth. Below 0: behind the nose, in the rubber.
    /// </summary>
    /// <param name="nx">The way out of the rubber, with a length of one.</param>
    public double ToNose(double x, double y, out double nx, out double ny, out int nose)
    {
        double best = double.MaxValue; bool isBehind = false; nx = 1.0; ny = 0.0; nose = -1;
        for (int k = 0; k < Segs.Length; k++)
        {
            // Walked so that the cloth is on the left of it.
            double[] s = Segs[k];
            double ex = s[2] - s[0], ey = s[3] - s[1], t = ((x - s[0]) * ex + (y - s[1]) * ey) / (ex * ex + ey * ey);
            t = t < 0.0 ? 0.0 : t > 1.0 ? 1.0 : t;
            double dx = x - (s[0] + t * ex), dy = y - (s[1] + t * ey), d = Math.Sqrt(dx * dx + dy * dy);
            if (d < best)
            {
                double l = Math.Sqrt(ex * ex + ey * ey);
                best = d; nose = k; isBehind = d > 1e-9 && ex * dy - ey * dx < 0.0;
                nx = d > 1e-9 ? dx / d : -ey / l; ny = d > 1e-9 ? dy / d : ex / l;
            }
        }
        for (int k = 0; k < Arcs.Length; k++)
        {
            // The rubber is inside the circle.
            double[] s = Arcs[k];
            double dx = x - s[0], dy = y - s[1], c = Math.Sqrt(dx * dx + dy * dy), d = c > s[2] ? c - s[2] : s[2] - c;
            if (d < best && c > 0.0 && s[3] * dy - s[4] * dx >= 0.0 && dx * s[6] - dy * s[5] >= 0.0)
            {
                best = d; nose = Segs.Length + k; isBehind = c < s[2];
                nx = dx / c; ny = dy / c;
                if (isBehind)
                {
                    nx = -nx; ny = -ny; // As with the lines: from the nose to the place.
                }
            }
        }
        if (isBehind)
        {
            nx = -nx; ny = -ny; best = -best;
        }
        return best;
    }

    /// <summary>Wood or rubber is there, and not the cloth or the opening of a pocket.</summary>
    public bool IsRail(double x, double y)
    {
        foreach (double[] H in Holes)
        {
            double dx = x - H[4], dy = y - H[5], d2 = dx * dx + dy * dy;
            if (d2 < H[6] * H[6])
            {
                return false;
            }
            if (dx * H[7] + dy * H[8] > 0.0)
            {
                return true; // Behind the pocket, where the noses end and can't tell.
            }
        }
        return ToNose(x, y, out _, out _, out _) < 0.0;
    }

    /// <summary>Puts a ball that lies in the rubber back to its nose. False when it doesn't.</summary>
    public bool KeepOff(PoolBall b)
    {
        double x = b.x < 0.0 ? -b.x : b.x, y = b.y < 0.0 ? -b.y : b.y;
        if (b.z > h || (x < 0.5 * L - R && y < 0.5 * W - R))
        {
            return false;
        }
        double d = ToNose(b.x, b.y, out double nx, out double ny, out _);
        if (d >= cR)
        {
            return false;
        }
        b.x += (cR - d + 1e-10) * nx; b.y += (cR - d + 1e-10) * ny;
        return true;
    }

    /// <summary>
    /// A ball that has come to rest right in front of a hole may be rounded over its edge. It is put back, or it would
    /// fall by itself at the next shot. One that lies further over the hole isn't touched, and falls.
    /// </summary>
    public void KeepUp(PoolBall b)
    {
        foreach (double[] H in Holes)
        {
            double dx = b.x - H[0], dy = b.y - H[1], d = Math.Sqrt(dx * dx + dy * dy), over = H[2] + H[3] - d;
            if (over > 0.0 && over < Rounding && d > 0.0)
            {
                b.x += (over + 1e-9) * dx / d; b.y += (over + 1e-9) * dy / d;
            }
        }
    }

    private const double Rounding = 0.00005; // Metres: a little more than a step of PoolLayout.

    public static double HertzK(double ms, double v, double T)
    {
        double d = T * v / 2.9432;
        return 1.25 * ms * v * v / (d * d * Math.Sqrt(d));
    }

    public static double Damping(double e)
    {
        double lo = 0.0, hi = 3.0;
        for (int i = 0; i < 40; i++)
        {
            double a = 0.5 * (lo + hi), x = 0.0, v = 1.0; const double h = 0.004;
            while (true)
            {
                double f = x > 0.0 ? x * Math.Sqrt(x) + a * Math.Sqrt(Math.Sqrt(x)) * v : 0.0;
                if (f < 0.0)
                {
                    f = 0.0;
                }
                v -= f * h;
                x += v * h;
                if (x <= 0.0 && v < 0.0)
                {
                    break;
                }
            }
            if (-v > e)
            {
                lo = a;
            }
            else
            {
                hi = a;
            }
        }
        return 0.5 * (lo + hi);
    }
}
