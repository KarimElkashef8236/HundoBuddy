using System;
using HundoBuddy.Tennis;

namespace HundoBuddy.Pool;

internal enum NoteKind : byte { Ball, Cushion, Bed, Cue, Free, Liner, Pocket, Off }

/// <summary>
/// Something that happened in a shot. They come in the order of their times, and the time is that of the first touch.
/// </summary>
internal struct ShotNote
{
    /// <summary>
    /// Speed: how fast the two came together, m/s. Where many balls push each other at once it is the speed at which two
    /// free balls would have to meet for the same push. Always above 0 for a contact. For a ball that is off: its own speed.
    /// </summary>
    public double Time, Speed;
    public NoteKind Kind;

    /// <summary>A is a ball. B is the other ball, the nose of a cushion, the pocket, or how many touches of the cue it makes.</summary>
    public int A, B;

    /// <summary>The middle of ball A at that moment, and for two balls that of ball B.</summary>
    public V3 At, Other;

    /// <summary>For a cushion: 0 at the foot (+x), 1 on the left (+y), 2 at the head, 3 on the right. Else -1.</summary>
    public int Rail;

    /// <summary>For a cushion: the side of a pocket, not the straight rail.</summary>
    public bool IsJaw;

    /// <summary>For the physics: not 0 while the two still push each other and the speed may rise.</summary>
    internal int Open;
}

/// <summary>
/// Balls, cushions, pockets and the cue, in steps of 1 ms, and of 5 millionths of a second where more than two things touch.
/// Only + - * / and Math.Sqrt on doubles decide a shot, in the same order everywhere, so two PCs get the same bits. Nothing
/// is allocated while a shot runs. The tests compare every bit with shots that were played before.
/// </summary>
internal sealed class PoolSim
{
    public const double G = 9.81, TickTime = 0.001, Lift = 0.03, Usep = 0.0005, MicroDt = 0.000005;
    public const int CushionSteps = 100, MaxStep = 16, MaxBalls = 32;
    private const int MaxNear = 32;
    // How deep and how long a ball is pressed into the rubber by another one before it comes back, metres and seconds.
    private const double Sink = 0.008, Pressed = 0.003;
    private const double Hint = 1e-12;
    // Contacts slower than this are written down once and not again and again while a ball lies there, m/s and seconds.
    private const double Faint = 0.02, Again = 0.02;
    private const int PressKey = MaxBalls * MaxBalls + 1;
    // A push from below that is steeper than this comes from the top of the rail and not from its nose.
    private const double OnTop = 0.5;
    // Metres. More than a ball gets into the rubber in one step at a pocket.
    private const double Shallow = 0.0005;
    // The slate goes round the hole to here on both sides, as the cosine from the axis. Behind it is only the liner.
    private const double SlateEnd = 0.15;
    // m/s. No wall moves a ball faster than this: where another one lies in the way, it would be put into that one.
    private const double Ease = 1.0;
    // What a ball that hangs over a hole is pushed with, m/s.
    private const double Nudge = 0.03;
    // Metres. Rubber presses for 3 ms or more: a ball this little above the cloth is pushed onto the slate meanwhile.
    private const double Hair = 0.0003;
    // Falling on cloth or wood slower than this makes no note, m/s.
    private const double Landing = 0.1;
    public readonly TableBody p;
    public PoolBall[] Balls;
    public CueStick Stick;
    public int Tick;
    public readonly ShotNote[] Notes = new ShotNote[4096];
    public int NoteCount;
    public int MicroTicks, EventTicks, RimTicks;
    private readonly PoolBall A = new PoolBall(), B = new PoolBall();
    // Left by GapOne: normal and restitution factor.
    private double nX, nY, nZ, soft, now;
    // Of the cushion that is hit: its friction, and the slip that it throws back. Slip leaves the last three.
    private double grip, backX, backY, backZ, slipX, slipY, slipZ;
    private readonly double[] v = new double[3], w = new double[3], o = new double[6], q = new double[6],
        v2 = new double[3], w2 = new double[3];
    private readonly PoolBall[] live = new PoolBall[MaxBalls], group = new PoolBall[MaxBalls];
    private int nLive, nGroup;
    private readonly double[] speed = new double[MaxBalls];
    private readonly int[] g = new int[MaxBalls], grp = new int[MaxBalls];
    private readonly int[] near = new int[MaxBalls * MaxNear], nearN = new int[MaxBalls], rim = new int[MaxBalls];
    private readonly int[] pairA = new int[MaxBalls * MaxBalls / 2], pairB = new int[MaxBalls * MaxBalls / 2];
    // Of each pair: the number of its note and one, 0 while it doesn't touch, and the push until now.
    private readonly int[] pairNote = new int[MaxBalls * MaxBalls / 2];
    private readonly double[] pairPush = new double[MaxBalls * MaxBalls / 2];
    // The same from tick to tick, for two balls by their places in Balls.
    private readonly int[] openNote = new int[MaxBalls * MaxBalls];
    private readonly double[] openPush = new double[MaxBalls * MaxBalls];
    // Balls that are being pressed into the rubber: the number of the note and one, the nose, the greatest speed.
    private readonly int[] pressNote = new int[MaxBalls], pressNose = new int[MaxBalls];
    private readonly double[] pressSpeed = new double[MaxBalls];
    // What the others have pushed each ball of the group in a step of 5 millionths of a second.
    private readonly double[] pushX = new double[MaxBalls], pushY = new double[MaxBalls], pushZ = new double[MaxBalls];
    // How much faster a ball can get in this tick, and in the next, because it is still pressed into another one, m/s.
    private readonly double[] rise = new double[MaxBalls], nextRise = new double[MaxBalls];
    private int open, ready;

    public PoolSim(TableBody p)
    {
        this.p = p;
    }

    public void Start(PoolBall[] balls, CueStick stick)
    {
        Balls = balls; Stick = stick; MicroTicks = EventTicks = RimTicks = 0;
        for (int i = 0; i < balls.Length; i++)
        {
            balls[i].Slot = i;
        }
        GoTo(0, 0);
        foreach (PoolBall b in balls)
        {
            // Whoever puts a ball over the hole, by hand or in a message: it falls, and doesn't hang in the air.
            if (b.Mode == BallMode.Rest && HoleDistance(b, out _) < 0.0)
            {
                b.Mode = BallMode.Rim;
            }
        }
    }

    /// <summary>Goes on from another moment, at which nothing touches. The balls have been put there already.</summary>
    public void GoTo(int tick, int notes)
    {
        Tick = tick; NoteCount = ready = notes; open = 0;
        Array.Clear(openNote, 0, openNote.Length); Array.Clear(pressNote, 0, pressNote.Length);
        Array.Clear(nextRise, 0, nextRise.Length);
    }

    /// <summary>No two things push each other right now, so the balls alone say how it goes on.</summary>
    public bool IsCalm => open == 0;

    /// <summary>
    /// So many of the notes are final. One whose balls still push each other isn't, and nor is any after it.
    /// </summary>
    public int Ready
    {
        get
        {
            while (ready < NoteCount && Notes[ready].Open == 0)
            {
                ready++;
            }
            return ready;
        }
    }

    /// <summary>The shot is over: nothing pushes any more, and all notes are final.</summary>
    public void EndNotes()
    {
        for (int i = ready; i < NoteCount; i++)
        {
            Notes[i].Open = 0;
        }
        GoTo(Tick, NoteCount);
    }

    private static V3 Middle(PoolBall b) => new V3(b.x, b.y, b.z);

    /// <summary>Returns the number of the note and one, or 0 when there is no room or it is said already.</summary>
    private int Log(double time, NoteKind kind, PoolBall a, int b, double u)
    {
        if (NoteCount == Notes.Length || (u < Faint && kind <= NoteKind.Bed && IsSaid(time, kind, a.Id, b)))
        {
            return 0;
        }
        Notes[NoteCount] = new ShotNote { Time = time, Speed = u, Kind = kind, A = a.Id, B = b, At = Middle(a), Rail = -1 };
        return ++NoteCount;
    }

    private bool IsSaid(double time, NoteKind kind, int a, int b)
    {
        for (int i = NoteCount - 1; i >= 0 && Notes[i].Time > time - Again; i--)
        {
            if (Notes[i].Kind == kind && Notes[i].A == a && Notes[i].B == b)
            {
                return true;
            }
        }
        return false;
    }

    private int LogBalls(double time, PoolBall a, PoolBall b, double u)
    {
        int note = Log(time, NoteKind.Ball, a, b.Id, u);
        if (note > 0)
        {
            Notes[note - 1].Other = Middle(b);
        }
        return note;
    }

    private int LogCushion(double time, PoolBall b, int nose, double u)
    {
        int note = Log(time, NoteKind.Cushion, b, nose, u);
        if (note > 0)
        {
            Notes[note - 1].Rail = p.RailOf[nose]; Notes[note - 1].IsJaw = p.IsJaw[nose];
        }
        return note;
    }

    /// <summary>Groups of balls are worked out one after the other, so what they say in one tick has to be put in order.</summary>
    private void SortNotes(int from)
    {
        bool moved = false; double latest = (Tick + 1) * TickTime;
        for (int i = from; i < NoteCount; i++)
        {
            if (Notes[i].Time > latest)
            {
                Notes[i].Time = latest; // By the last digit, and then it would come after the first one of the next tick.
            }
        }
        for (int i = from + 1; i < NoteCount; i++)
        {
            if (Notes[i].Time >= Notes[i - 1].Time)
            {
                continue;
            }
            ShotNote note = Notes[i]; int k = i;
            for (; k > from && Notes[k - 1].Time > note.Time; k--)
            {
                Notes[k] = Notes[k - 1];
            }
            Notes[k] = note; moved = true;
        }
        for (int i = from; moved && i < NoteCount; i++)
        {
            int key = Notes[i].Open;
            if (key >= PressKey)
            {
                pressNote[key - PressKey] = i + 1;
            }
            else if (key > 0)
            {
                openNote[key - 1] = i + 1;
            }
        }
    }

    /// <summary>
    /// Before a shot: pushes balls that overlap by the rounding of a message apart until they just touch, and out of the
    /// rubber. One that lies on the edge of a pocket is not pushed over it by the rounding.
    /// </summary>
    public static void Loosen(TableBody p, PoolBall[] balls)
    {
        double D = 2.0 * p.R;
        for (int turn = 0; turn < 500; turn++)
        {
            bool moved = false;
            for (int i = 0; i < balls.Length; i++)
            {
                for (int j = i + 1; j < balls.Length; j++)
                {
                    PoolBall a = balls[i], b = balls[j];
                    if (a.Mode >= BallMode.Down || b.Mode >= BallMode.Down)
                    {
                        continue;
                    }
                    double dx = b.x - a.x, dy = b.y - a.y, dz = b.z - a.z, d2 = dx * dx + dy * dy + dz * dz;
                    if (d2 >= D * D || d2 <= 0.0)
                    {
                        continue;
                    }
                    double d = Math.Sqrt(d2), k = (0.5 * (D - d) + 1e-10) / d;
                    a.x -= k * dx; a.y -= k * dy; a.z -= k * dz;
                    b.x += k * dx; b.y += k * dy; b.z += k * dz;
                    moved = true;
                }
            }
            foreach (PoolBall b in balls)
            {
                moved |= b.Mode < BallMode.Down && p.KeepOff(b);
            }
            if (!moved)
            {
                break;
            }
        }
        foreach (PoolBall b in balls)
        {
            if (b.Mode == BallMode.Rest)
            {
                p.KeepUp(b);
            }
        }
    }

    // ---------- Free motion ----------

    private void SpinDown(PoolBall b, double t)
    {
        double d = p.spinDec * t;
        if (b.wz > d)
        {
            b.wz -= d;
        }
        else if (b.wz < -d)
        {
            b.wz += d;
        }
        else
        {
            b.wz = 0.0;
        }
    }

    private void Free(PoolBall b, double t)
    {
        if (b.Mode == BallMode.Air)
        {
            b.x += b.vx * t; b.y += b.vy * t; b.z += b.vz * t - 0.5 * G * t * t;
            b.vz -= G * t;
            return;
        }
        if (b.Mode != BallMode.Table)
        {
            return;
        }
        double R = p.R, ux = b.vx - R * b.wy, uy = b.vy + R * b.wx, um = Math.Sqrt(ux * ux + uy * uy), left = t;
        if (um > 1e-9)
        {
            double ts = 2.0 * um / (7.0 * p.muS * G), s = ts < left ? ts : left;
            double ax = -p.muS * G * ux / um, ay = -p.muS * G * uy / um;
            b.x += b.vx * s + 0.5 * ax * s * s; b.y += b.vy * s + 0.5 * ay * s * s;
            b.vx += ax * s; b.vy += ay * s;
            double k = 2.5 / R * s;
            b.wx += k * ay; b.wy -= k * ax;
            left -= s;
            if (ts <= t)
            {
                b.wx = -b.vy / R; b.wy = b.vx / R;
            }
        }
        if (left > 0.0)
        {
            double u = Math.Sqrt(b.vx * b.vx + b.vy * b.vy);
            if (u > 0.0)
            {
                double ex = b.vx / u, ey = b.vy / u, a = p.muR * G, nx = 0.0, ny = 0.0;
                if (p.nap != 0.0)
                {
                    double c = b.wz * R / u;
                    c = c / (1.0 + (c > 0.0 ? c : -c));
                    double side = -a * p.napSide * ex * c, drift = a * p.napDrift;
                    nx = drift * (1.0 - ex * ex) - side * ey;
                    ny = -drift * ex * ey + side * ex;
                    a = a * (1.0 - p.napRoll * ex);
                }
                double ts = u / a, s = ts < left ? ts : left;
                b.x += (u * s - 0.5 * a * s * s) * ex + 0.5 * nx * s * s;
                b.y += (u * s - 0.5 * a * s * s) * ey + 0.5 * ny * s * s;
                if (ts <= left)
                {
                    b.vx = 0.0; b.vy = 0.0;
                }
                else
                {
                    b.vx += -a * s * ex + nx * s; b.vy += -a * s * ey + ny * s;
                }
                b.wx = -b.vy / R; b.wy = b.vx / R;
            }
        }
        SpinDown(b, t);
        if (b.vx == 0.0 && b.vy == 0.0 && b.wz == 0.0)
        {
            b.Mode = BallMode.Rest; b.wx = 0.0; b.wy = 0.0;
        }
    }

    // ---------- Contacts ----------

    private double MuBall(double s)
    {
        double x = p.muC * s;
        return p.muScale * (p.muA + p.muB / (1.0 + x * (1.0 + x * (0.5 + x * (0.16666666666666666
            + x * (0.041666666666666664 + x * 0.008333333333333333))))));
    }

    private double HitBalls(PoolBall a, PoolBall b)
    {
        double R = p.R, nx = b.x - a.x, ny = b.y - a.y, nz = b.z - a.z, d = Math.Sqrt(nx * nx + ny * ny + nz * nz);
        nx /= d; ny /= d; nz /= d;
        double rx = a.vx - b.vx, ry = a.vy - b.vy, rz = a.vz - b.vz, un = rx * nx + ry * ny + rz * nz;
        if (un <= 0.0)
        {
            return 0.0;
        }
        double wx = R * (a.wx + b.wx), wy = R * (a.wy + b.wy), wz = R * (a.wz + b.wz);
        double sx = rx - un * nx + (wy * nz - wz * ny), sy = ry - un * ny + (wz * nx - wx * nz),
            sz = rz - un * nz + (wx * ny - wy * nx);
        double s = Math.Sqrt(sx * sx + sy * sy + sz * sz), sep = p.eBB * un;
        if (sep < Usep)
        {
            sep = Usep;
        }
        double J = 0.5 * (un + sep), fx = J * nx, fy = J * ny, fz = J * nz, tx = 0.0, ty = 0.0, tz = 0.0;
        if (s > 1e-9)
        {
            double Jt = MuBall(s) * J, st = s / 7.0;
            if (st < Jt)
            {
                Jt = st;
            }
            tx = Jt * sx / s; ty = Jt * sy / s; tz = Jt * sz / s;
        }
        a.vx -= fx + tx; a.vy -= fy + ty; a.vz -= fz + tz;
        b.vx += fx + tx; b.vy += fy + ty; b.vz += fz + tz;
        double k = 2.5 / R, cx = k * (ny * tz - nz * ty), cy = k * (nz * tx - nx * tz), cz = k * (nx * ty - ny * tx);
        a.wx -= cx; a.wy -= cy; a.wz -= cz;
        b.wx -= cx; b.wy -= cy; b.wz -= cz;
        return un;
    }

    private void HitBed(PoolBall b)
    {
        double vn = -b.vz;
        if (vn <= 0.0)
        {
            return;
        }
        double R = p.R, up = p.eBed * vn;
        if (up < Lift)
        {
            up = 0.0;
        }
        double J = vn + up;
        b.vz = up;
        double ux = b.vx - R * b.wy, uy = b.vy + R * b.wx, u = Math.Sqrt(ux * ux + uy * uy);
        if (u > 1e-9)
        {
            double Jt = p.muS * J, st = u * 2.0 / 7.0;
            if (st < Jt)
            {
                Jt = st;
            }
            double fx = -Jt * ux / u, fy = -Jt * uy / u;
            b.vx += fx; b.vy += fy;
            double k = 2.5 / R;
            b.wx += k * fy; b.wy -= k * fx;
        }
    }

    /// <summary>How the skin of a ball moves along the nose that it touches.</summary>
    private void Slip(double nx, double ny, double nz, double vn, double[] v, double[] w)
    {
        double R = p.R;
        slipX = v[0] - vn * nx - R * (w[1] * nz - w[2] * ny);
        slipY = v[1] - vn * ny - R * (w[2] * nx - w[0] * nz);
        slipZ = v[2] - vn * nz - R * (w[0] * ny - w[1] * nx);
    }

    private double CushionRates(double nx, double ny, double nz, bool flat, double dP, double[] v, double[] w,
        double[] o)
    {
        double R = p.R, vn = v[0] * nx + v[1] * ny + v[2] * nz;
        Slip(nx, ny, nz, vn, v, w);
        double sx = slipX + backX, sy = slipY + backY, sz = slipZ + backZ;
        double s = Math.Sqrt(sx * sx + sy * sy + sz * sz), fx = 0.0, fy = 0.0, fz = 0.0;
        if (s > 1e-12)
        {
            double mu = grip, st = s / (3.5 * dP);
            if (st < mu)
            {
                mu = st;
            }
            fx = -mu * sx / s; fy = -mu * sy / s; fz = -mu * sz / s;
        }
        double k = 2.5 / R, ax = nx + fx, ay = ny + fy, az = nz + fz;
        double bx = -k * (ny * fz - nz * fy), by = -k * (nz * fx - nx * fz), bz = -k * (nx * fy - ny * fx);
        if (flat && az < 0.0 && v[2] <= 0.0)
        {
            double N = -az;
            az = 0.0;
            double ux = v[0] - R * w[1], uy = v[1] + R * w[0], u = Math.Sqrt(ux * ux + uy * uy);
            if (u > 1e-12)
            {
                double mu = p.muS, st = u / (3.5 * dP * N);
                if (st < mu)
                {
                    mu = st;
                }
                double gx = -mu * N * ux / u, gy = -mu * N * uy / u;
                ax += gx; ay += gy;
                bx += k * gy; by -= k * gx;
            }
        }
        o[0] = ax; o[1] = ay; o[2] = az; o[3] = bx; o[4] = by; o[5] = bz;
        return vn;
    }

    private double HitCushion(PoolBall b, double nx, double ny, double nz, bool flat, double soft, bool isJaw)
    {
        v[0] = b.vx; v[1] = b.vy; v[2] = b.vz; w[0] = b.wx; w[1] = b.wy; w[2] = b.wz;
        double v0 = -(v[0] * nx + v[1] * ny + v[2] * nz);
        if (v0 <= 0.0)
        {
            return 0.0;
        }
        // Never 0, for a ball that comes down on top of the nose.
        double back = isJaw ? 0.0 : p.eT, flatPart = Math.Max(nx * nx + ny * ny, 1e-12);
        Slip(nx, ny, nz, -v0, v, w);
        if (!flat)
        {
            // Only along the rail: a ball in the air climbs up a rail that throws its topspin back as well.
            double along = (slipY * nx - slipX * ny) / flatPart;
            slipX = -along * ny; slipY = along * nx; slipZ = 0.0;
        }
        grip = isJaw ? p.muJ : p.muW; backX = back * slipX; backY = back * slipY; backZ = back * slipZ;
        double e = p.Rubber(v0) * soft;
        double dP = v0 * (1.0 + e) / CushionSteps, work = 0.0, goal = -1.0, vn;
        for (int turn = 0; turn < 4 * CushionSteps; turn++)
        {
            vn = CushionRates(nx, ny, nz, flat, dP, v, w, o);
            double rate = o[0] * nx + o[1] * ny + o[2] * nz, h = dP;
            bool last = false;
            if (goal < 0.0)
            {
                if (vn + rate * h >= 0.0)
                {
                    h = rate > 0.0 ? -vn / rate : 0.0; last = true;
                }
            }
            else
            {
                double need = goal - work;
                if (vn * h + 0.5 * rate * h * h >= need)
                {
                    h = need > 0.0 ? 2.0 * need / (vn + Math.Sqrt(vn * vn + 2.0 * rate * need)) : 0.0;
                    last = true;
                }
            }
            for (int i = 0; i < 3; i++)
            {
                v2[i] = v[i] + 0.5 * h * o[i]; w2[i] = w[i] + 0.5 * h * o[3 + i];
            }
            double vm = CushionRates(nx, ny, nz, flat, dP, v2, w2, q);
            for (int i = 0; i < 3; i++)
            {
                v[i] += h * q[i]; w[i] += h * q[3 + i];
            }
            if (goal < 0.0)
            {
                work -= vm * h;
                if (last)
                {
                    goal = e * e * work; work = 0.0;
                }
            }
            else
            {
                work += vm * h;
                if (last)
                {
                    break;
                }
            }
        }
        vn = v[0] * nx + v[1] * ny + v[2] * nz;
        if (vn < Usep)
        {
            double c = Math.Sqrt(nx * nx + ny * ny);
            if (c > 0.0)
            {
                v[0] += (Usep - vn) * nx / c; v[1] += (Usep - vn) * ny / c;
            }
        }
        // The rubber folds round the ball, so that its push also turns it, away from the rail. Only here at the end: the
        // friction above would take that turn back at once, and high-speed films show that it stays.
        double turned = 2.5 / p.R * p.above * ((v[0] - b.vx) * nx + (v[1] - b.vy) * ny) / flatPart;
        double tx = -turned * ny, ty = turned * nx, spin = 0.2 * p.R * p.R;
        double gain = spin * ((2.0 * w[0] + tx) * tx + (2.0 * w[1] + ty) * ty);
        double most = 0.25 * (b.vx * b.vx + b.vy * b.vy + b.vz * b.vz - v[0] * v[0] - v[1] * v[1] - v[2] * v[2])
            + 0.5 * spin * (b.wx * b.wx + b.wy * b.wy + b.wz * b.wz - w[0] * w[0] - w[1] * w[1] - w[2] * w[2]);
        if (gain > most)
        {
            // It grazes the rail and turns that way already: at most half of what the rest of the hit has cost it.
            double part = most > 0.0 ? most / gain : 0.0;
            tx *= part; ty *= part;
        }
        b.vx = v[0]; b.vy = v[1]; b.vz = v[2]; b.wx = w[0] + tx; b.wy = w[1] + ty; b.wz = w[2];
        return v0;
    }

    // ---------- Geometry ----------

    private double HoleDistance(PoolBall b, out int which)
    {
        double best = 1e9; which = -1;
        for (int i = 0; i < p.Holes.Length; i++)
        {
            double[] H = p.Holes[i];
            double dx = b.x - H[0], dy = b.y - H[1], d = Math.Sqrt(dx * dx + dy * dy) - H[2] - H[3];
            if (d < best)
            {
                best = d; which = i;
            }
        }
        return best;
    }

    private bool Outside(PoolBall b)
    {
        return b.x > 0.5 * p.L || b.x < -0.5 * p.L || b.y > 0.5 * p.W || b.y < -0.5 * p.W;
    }

    /// <summary>Its middle is above the rail: over the wood or the rubber, not over the opening of a pocket.</summary>
    private bool OverRail(PoolBall b)
    {
        return b.z > p.top && Outside(b) && p.IsRail(b.x, b.y);
    }

    /// <summary>
    /// How far a ball is from a nose. The rail is a body: from the height of the nose up to its top it is a wall, and on
    /// top it has an edge, over which a ball that hops can roll.
    /// </summary>
    private double GapOne(PoolBall a, int k)
    {
        double dz = a.z < p.h ? a.z - p.h : a.z > p.top ? a.z - p.top : 0.0, dx, dy, so;
        if (k < p.Segs.Length)
        {
            double[] s = p.Segs[k];
            double ex = s[2] - s[0], ey = s[3] - s[1],
                t = ((a.x - s[0]) * ex + (a.y - s[1]) * ey) / (ex * ex + ey * ey);
            t = t < 0.0 ? 0.0 : (t > 1.0 ? 1.0 : t);
            dx = a.x - (s[0] + t * ex); dy = a.y - (s[1] + t * ey); so = s[4];
        }
        else
        {
            double[] s = p.Arcs[k - p.Segs.Length];
            dx = a.x - s[0]; dy = a.y - s[1];
            if (s[3] * dy - s[4] * dx < 0.0 || dx * s[6] - dy * s[5] < 0.0)
            {
                return 1.0;
            }
            double c = Math.Sqrt(dx * dx + dy * dy);
            if (c <= s[2])
            {
                return 1.0;
            }
            double f = 1.0 - s[2] / c;
            dx *= f; dy *= f; so = s[7];
        }
        double d = Math.Sqrt(dx * dx + dy * dy + dz * dz);
        if (d <= 0.0)
        {
            return 1.0;
        }
        nX = dx / d; nY = dy / d; nZ = dz / d; soft = so;
        if (d < p.R && dz <= 0.0)
        {
            // Pressed into the rubber: the push is that of the nose where the ball came to it.
            double flat = Math.Sqrt(dx * dx + dy * dy);
            nZ = dz / p.R;
            double c = flat > 0.0 ? Math.Sqrt(1.0 - nZ * nZ) / flat : 0.0;
            nX = c * dx; nY = c * dy;
        }
        return d - p.R;
    }

    private int NearNoses(PoolBall b, double reach, int slot)
    {
        int n = 0, at = slot * MaxNear;
        for (int k = 0; k < p.Segs.Length; k++)
        {
            double[] s = p.Segs[k];
            double ex = s[2] - s[0], ey = s[3] - s[1],
                t = ((b.x - s[0]) * ex + (b.y - s[1]) * ey) / (ex * ex + ey * ey);
            t = t < 0.0 ? 0.0 : (t > 1.0 ? 1.0 : t);
            double dx = b.x - (s[0] + t * ex), dy = b.y - (s[1] + t * ey), lim = p.R + reach;
            if (dx * dx + dy * dy < lim * lim && n < MaxNear)
            {
                near[at + n++] = k;
            }
        }
        for (int k = 0; k < p.Arcs.Length; k++)
        {
            double[] s = p.Arcs[k];
            double dx = b.x - s[0], dy = b.y - s[1], lim = p.R + reach + s[2];
            if (dx * dx + dy * dy < lim * lim && n < MaxNear)
            {
                near[at + n++] = p.Segs.Length + k;
            }
        }
        nearN[slot] = n;
        return n;
    }

    private double Room(PoolBall b)
    {
        double x = b.x > 0.0 ? b.x : -b.x, y = b.y > 0.0 ? b.y : -b.y, r = 0.5 * p.L - x - p.R, c = 0.5 * p.W - y - p.R;
        if (c < r)
        {
            r = c;
        }
        int k; double d = HoleDistance(b, out k);
        return d < r ? d : r;
    }

    // ---------- Time of the next contact in a tick ----------

    private double GapPair(PoolBall a, PoolBall b, double t, double D2)
    {
        A.Set(a); B.Set(b); Free(A, t); Free(B, t);
        double dx = B.x - A.x, dy = B.y - A.y, dz = B.z - A.z;
        return dx * dx + dy * dy + dz * dz - D2;
    }

    private double ToiPair(PoolBall a, PoolBall b, double h)
    {
        double D2 = 4.0 * p.R * p.R, dx = b.x - a.x, dy = b.y - a.y, dz = b.z - a.z;
        double f = dx * dx + dy * dy + dz * dz - D2,
            d = 2.0 * (dx * (b.vx - a.vx) + dy * (b.vy - a.vy) + dz * (b.vz - a.vz));
        if (d < 0.0)
        {
            if (f <= 1e-13)
            {
                return 0.0;
            }
            double t = 0.0;
            for (int i = 0; i < 20; i++)
            {
                t -= f / d;
                if (t > h || t < 0.0)
                {
                    return -1.0;
                }
                A.Set(a); B.Set(b); Free(A, t); Free(B, t);
                dx = B.x - A.x; dy = B.y - A.y; dz = B.z - A.z;
                f = dx * dx + dy * dy + dz * dz - D2;
                if (f <= 1e-13)
                {
                    return t;
                }
                d = 2.0 * (dx * (B.vx - A.vx) + dy * (B.vy - A.vy) + dz * (B.vz - A.vz));
                if (d >= 0.0)
                {
                    return -1.0;
                }
            }
            return t;
        }
        if (f > 1e-7)
        {
            return -1.0;
        }
        if (GapPair(a, b, h, D2) >= 0.0)
        {
            return -1.0;
        }
        double lo = 0.0, hi = h;
        for (int i = 0; i < 30; i++)
        {
            double t = 0.5 * (lo + hi);
            if (GapPair(a, b, t, D2) >= 0.0)
            {
                lo = t;
            }
            else
            {
                hi = t;
            }
        }
        return lo;
    }

    private double GapNose(PoolBall b, double t, int k)
    {
        A.Set(b); Free(A, t); return GapOne(A, k);
    }

    private double ToiNose(PoolBall b, int k, double h)
    {
        double f = GapOne(b, k);
        if (f > 0.5)
        {
            return -1.0;
        }
        double vn = b.vx * nX + b.vy * nY + b.vz * nZ;
        if (vn < 0.0)
        {
            if (f <= 1e-12)
            {
                return 0.0;
            }
            double t = 0.0;
            for (int i = 0; i < 20; i++)
            {
                t -= f / vn;
                if (t > h || t < 0.0)
                {
                    return -1.0;
                }
                f = GapNose(b, t, k);
                if (f > 0.5)
                {
                    return -1.0;
                }
                if (f <= 1e-12)
                {
                    return t;
                }
                vn = A.vx * nX + A.vy * nY + A.vz * nZ;
                if (vn >= 0.0)
                {
                    return -1.0;
                }
            }
            return t;
        }
        if (f > 1e-6)
        {
            return -1.0;
        }
        double end = GapNose(b, h, k);
        if (f < 0.0)
        {
            // In the rubber still and on its way out. Only when it turns round it is a new touch.
            return end < 0.0 && A.vx * nX + A.vy * nY + A.vz * nZ < 0.0 ? h : -1.0;
        }
        if (end >= 0.0)
        {
            return -1.0;
        }
        double lo = 0.0, hi = h;
        for (int i = 0; i < 30; i++)
        {
            double t = 0.5 * (lo + hi);
            if (GapNose(b, t, k) >= 0.0)
            {
                lo = t;
            }
            else
            {
                hi = t;
            }
        }
        return lo;
    }

    // ---------- A tick, contact by contact ----------

    private void Settle(PoolBall b)
    {
        double low = b.z - b.zb - p.R;
        if (low < 1e-6)
        {
            if (b.vz < 0.0)
            {
                HitBed(b);
            }
            if (b.vz <= Lift)
            {
                b.vz = 0.0; b.z = b.zb + p.R; b.Mode = BallMode.Table; return;
            }
        }
        b.Mode = BallMode.Air;
    }

    private static void Wake(PoolBall b)
    {
        if (b.Mode == BallMode.Rest)
        {
            b.Mode = BallMode.Table;
        }
    }

    private void TickEvents(double h, double t0)
    {
        EventTicks++;
        double left = h; bool parted = false;
        for (int turn = 0; turn < 60; turn++)
        {
            double best = left; int what = 0, who = -1, k = -1;
            if (nGroup == 2 && !parted)
            {
                double t = ToiPair(group[0], group[1], best);
                if (t >= 0.0)
                {
                    best = t; what = 1;
                }
            }
            for (int n = 0; n < nGroup; n++)
            {
                PoolBall b = group[n];
                if (b.Mode == BallMode.Rest)
                {
                    continue;
                }
                for (int j = 0; j < nearN[n]; j++)
                {
                    double t = ToiNose(b, near[n * MaxNear + j], best);
                    if (t >= 0.0 && (t < best || what == 0))
                    {
                        best = t; what = 2; who = n; k = near[n * MaxNear + j];
                    }
                }
                if (b.Mode == BallMode.Air)
                {
                    double top = p.R + (OverRail(b) ? p.top : 0.0), f = b.z - top, t;
                    if (f > 0.0)
                    {
                        t = (b.vz + Math.Sqrt(b.vz * b.vz + 2.0 * G * f)) / G;
                    }
                    else
                    {
                        t = b.vz < 0.0 ? 0.0 : h;
                    }
                    if (t < best)
                    {
                        best = t; what = 3; who = n;
                    }
                }
            }
            for (int n = 0; n < nGroup; n++)
            {
                Free(group[n], best);
            }
            left -= best;
            if (what == 0)
            {
                return;
            }
            double at = t0 + h - left;
            if (what == 1)
            {
                PoolBall a = group[0], b = group[1];
                double u = HitBalls(a, b);
                if (u <= 0.0)
                {
                    parted = true; continue; // They don't come together after all.
                }
                LogBalls(at, a, b, u);
                Wake(a); Wake(b); Settle(a); Settle(b);
            }
            else if (what == 2)
            {
                PoolBall b = group[who];
                GapOne(b, k);
                if (!Bounce(b, k, at, b.z - b.zb - p.R < Hair))
                {
                    Forget(who, k); continue; // It runs along the rubber and doesn't press on it.
                }
                Settle(b);
            }
            else
            {
                PoolBall b = group[who];
                b.zb = OverRail(b) ? p.top : 0.0;
                b.z = b.zb + p.R;
                double u = -b.vz;
                Settle(b);
                Log(at, NoteKind.Bed, b, -1, u);
            }
        }
        for (int n = 0; n < nGroup; n++)
        {
            Free(group[n], left);
        }
    }

    /// <summary>A nose that this ball of the group has nothing more to do with in this tick.</summary>
    private void Forget(int slot, int nose)
    {
        int at = slot * MaxNear;
        for (int j = 0; j < nearN[slot]; j++)
        {
            if (near[at + j] == nose)
            {
                near[at + j] = near[at + --nearN[slot]];
                return;
            }
        }
    }

    // ---------- Rubber ----------

    /// <summary>The ball comes back from the nose that GapOne has just looked at. False when it isn't moving into it.</summary>
    private bool Bounce(PoolBall b, int nose, double time, bool flat)
    {
        V3 at = Middle(b);
        double u = HitCushion(b, nX, nY, nZ, flat, soft, p.IsJaw[nose]);
        if (u <= 0.0)
        {
            return false;
        }
        int slot = b.Slot;
        if (pressNote[slot] > 0 && pressNose[slot] == nose)
        {
            pressSpeed[slot] = u > pressSpeed[slot] ? u : pressSpeed[slot];
            EndPress(slot);
            return true;
        }
        int note = LogCushion(time, b, nose, u);
        if (note > 0)
        {
            Notes[note - 1].At = at;
        }
        return true;
    }

    /// <summary>
    /// Another ball or the cue pushes this one into the rubber right now. Rubber is much slower than balls: it gives way
    /// until the push is over, and then throws the ball back once, with its whole speed. (It used to bounce at every
    /// step of the push, a hundred times and each time as softly as rubber can, so that it lost next to nothing.)
    /// </summary>
    private bool IsPressed(PoolBall b, int i, int nose, double f, double vn)
    {
        if (pushX[i] * nX + pushY[i] * nY + pushZ[i] * nZ >= 0.0 || f <= -Sink)
        {
            return false;
        }
        int slot = b.Slot;
        if (pressNote[slot] == 0)
        {
            int note = LogCushion(now, b, nose, Faint); // Its speed is known at the end.
            if (note == 0)
            {
                return false;
            }
            Notes[note - 1].Open = PressKey + slot;
            pressNote[slot] = note; pressNose[slot] = nose; pressSpeed[slot] = 0.0; open++;
        }
        else if (now - Notes[pressNote[slot] - 1].Time > Pressed)
        {
            return false;
        }
        pressSpeed[slot] = -vn > pressSpeed[slot] ? -vn : pressSpeed[slot];
        return true;
    }

    private void EndPress(int slot)
    {
        int note = pressNote[slot] - 1;
        Notes[note].Speed = pressSpeed[slot]; Notes[note].Open = 0;
        pressNote[slot] = 0; open--;
    }

    // ---------- A tick with elastic contacts: three and more balls, or the cue ----------

    /// <param name="onCue">The place in the group of the ball that the cue meets.</param>
    private void TickMicro(double h, double t0, CueStick cue, int onCue)
    {
        MicroTicks++;
        const double dt = MicroDt;
        int steps = (int)(h / dt + 0.5), nPairs = 0;
        double R = p.R, m = p.m, D = 2.0 * R, im = 1.0 / m, k = 2.5 / (R * m), vmax = 0.0;
        for (int i = 0; i < nGroup; i++)
        {
            double u = group[i].Speed + rise[group[i].Slot];
            if (u > vmax)
            {
                vmax = u;
            }
        }
        if (cue != null)
        {
            cue.At(t0);
            double u = 2.5 * Math.Sqrt(cue.r[3] * cue.r[3] + cue.r[4] * cue.r[4] + cue.r[5] * cue.r[5]);
            if (u > vmax)
            {
                vmax = u;
            }
        }
        double lim = D + 2.0 * vmax * h + 0.0005;
        for (int i = 0; i < nGroup; i++)
        {
            for (int j = i + 1; j < nGroup; j++)
            {
                PoolBall a = group[i], b = group[j];
                double dx = b.x - a.x, dy = b.y - a.y, dz = b.z - a.z;
                if (dx * dx + dy * dy + dz * dz < lim * lim)
                {
                    int key = a.Slot * MaxBalls + b.Slot;
                    pairA[nPairs] = i; pairB[nPairs] = j;
                    pairNote[nPairs] = openNote[key]; pairPush[nPairs++] = openPush[key];
                }
            }
        }
        for (int i = 0; i < nGroup; i++)
        {
            PoolBall b = group[i];
            Wake(b);
            if (b.Mode == BallMode.Table)
            {
                b.vz = 0.0;
            }
            NearNoses(b, vmax * h + 0.0005, i);
            int which; double d = HoleDistance(b, out which);
            rim[i] = d < vmax * h + 0.0005 ? which : -1;
        }
        for (int step = 0; step < steps; step++)
        {
            now = t0 + step * dt;
            for (int i = 0; i < nGroup; i++)
            {
                group[i].vz -= G * dt;
                pushX[i] = 0.0; pushY[i] = 0.0; pushZ[i] = 0.0;
            }
            for (int c = 0; c < nPairs; c++)
            {
                PoolBall a = group[pairA[c]], b = group[pairB[c]];
                double nx = b.x - a.x, ny = b.y - a.y, nz = b.z - a.z, d2 = nx * nx + ny * ny + nz * nz;
                if (d2 >= D * D)
                {
                    if (pairNote[c] > 0)
                    {
                        EndPair(c);
                    }
                    continue;
                }
                double d = Math.Sqrt(d2);
                nx /= d; ny /= d; nz /= d;
                d = D - d;
                double rx = a.vx - b.vx, ry = a.vy - b.vy, rz = a.vz - b.vz, un = rx * nx + ry * ny + rz * nz;
                int ia = pairA[c], ib = pairB[c];
                // Also when the push is over but the two are still in each other: then it isn't time to come back yet.
                pushX[ia] -= Hint * nx; pushY[ia] -= Hint * ny; pushZ[ia] -= Hint * nz;
                pushX[ib] += Hint * nx; pushY[ib] += Hint * ny; pushZ[ib] += Hint * nz;
                double sq = Math.Sqrt(d), F = p.kBB * d * sq + p.aBB * Math.Sqrt(sq) * un;
                if (F <= 0.0)
                {
                    continue;
                }
                if (pairNote[c] == 0 && (un > 0.0 || d > 1e-6))
                {
                    double since = un > 0.0 ? now - d / un : now; // The touch was between two steps.
                    BeginPair(c, since > t0 ? since : t0, a, b, un);
                }
                double J = F * dt, wx = R * (a.wx + b.wx), wy = R * (a.wy + b.wy), wz = R * (a.wz + b.wz);
                double sx = rx - un * nx + (wy * nz - wz * ny), sy = ry - un * ny + (wz * nx - wx * nz),
                    sz = rz - un * nz + (wx * ny - wy * nx);
                double sl = Math.Sqrt(sx * sx + sy * sy + sz * sz), fx = J * nx, fy = J * ny, fz = J * nz;
                if (sl > 1e-9)
                {
                    double Jt = MuBall(sl) * J, st = sl * m / 7.0;
                    if (st < Jt)
                    {
                        Jt = st;
                    }
                    double tx = Jt * sx / sl, ty = Jt * sy / sl, tz = Jt * sz / sl;
                    fx += tx; fy += ty; fz += tz;
                    double cx = k * (ny * tz - nz * ty), cy = k * (nz * tx - nx * tz), cz = k * (nx * ty - ny * tx);
                    a.wx -= cx; a.wy -= cy; a.wz -= cz;
                    b.wx -= cx; b.wy -= cy; b.wz -= cz;
                }
                a.vx -= fx * im; a.vy -= fy * im; a.vz -= fz * im;
                b.vx += fx * im; b.vy += fy * im; b.vz += fz * im;
                pairPush[c] += J;
                pushX[ia] -= fx; pushY[ia] -= fy; pushZ[ia] -= fz;
                pushX[ib] += fx; pushY[ib] += fy; pushZ[ib] += fz;
            }
            if (cue != null && cue.At(t0 + step * dt))
            {
                PoolBall b = Balls[cue.Ball];
                double wasX = b.vx, wasY = b.vy, wasZ = b.vz;
                if (cue.Force(p, b, dt) > 0.0)
                {
                    pushX[onCue] += m * (b.vx - wasX); pushY[onCue] += m * (b.vy - wasY); pushZ[onCue] += m * (b.vz - wasZ);
                    if (!cue.Touch)
                    {
                        cue.Touch = true; cue.Touches++;
                        double at = t0 + step * dt;
                        cue.TipSpeed = (cue.r[3] + cue.ux) * cue.r[6] + (cue.r[4] + cue.uy) * cue.r[7] + (cue.r[5]
                            + cue.uz) * cue.r[8];
                        if (cue.First < 0.0)
                        {
                            cue.First = at;
                        }
                        Log(at, NoteKind.Cue, b, cue.Touches, cue.TipSpeed > Faint ? cue.TipSpeed : Faint);
                    }
                    cue.Last = t0 + step * dt;
                }
                else if (cue.Touch)
                {
                    cue.Leave(b); Log(t0 + step * dt, NoteKind.Free, b, cue.Touches, b.Speed);
                }
                cue.Relax(dt);
            }
            for (int i = 0; i < nGroup; i++)
            {
                PoolBall b = group[i];
                bool isOver = OverRail(b);
                if (rim[i] >= 0 && !isOver)
                {
                    PocketContact(b, rim[i], dt);
                }
                else
                {
                    double top = isOver ? p.top : 0.0;
                    b.zb = top;
                    double d = top + R - b.z;
                    if (d > 0.0)
                    {
                        double sq = Math.Sqrt(d), F = p.kBed * d * sq - p.aBed * Math.Sqrt(sq) * b.vz;
                        if (F > 0.0)
                        {
                            double J = F * dt * im; b.vz += J; Rub(b, J, dt);
                        }
                    }
                }
                for (int j = 0; j < nearN[i]; j++)
                {
                    int c = near[i * MaxNear + j];
                    double f = GapOne(b, c), vn = b.vx * nX + b.vy * nY + b.vz * nZ;
                    if (f < 0.0 && nZ > OnTop)
                    {
                        BedContact(b, nX, nY, nZ, f, dt);
                    }
                    else if (f < 0.0 && vn < 0.0 && !IsPressed(b, i, c, f, vn))
                    {
                        Bounce(b, c, now, b.z - R < Hair);
                    }
                }
                b.x += b.vx * dt; b.y += b.vy * dt; b.z += b.vz * dt;
            }
        }
        for (int c = 0; c < nPairs; c++)
        {
            PoolBall a = group[pairA[c]], b = group[pairB[c]];
            int key = a.Slot * MaxBalls + b.Slot;
            double nx = b.x - a.x, ny = b.y - a.y, nz = b.z - a.z, d = D - Math.Sqrt(nx * nx + ny * ny + nz * nz);
            if (d > 1e-6)
            {
                // Two balls that are pressed together so far fly apart with this speed. What they can reach then has to
                // be in the group already, or they get into it without a push and are thrown out much too fast.
                double u = Math.Sqrt(1.6 * p.kBB * im * d * d * Math.Sqrt(d));
                nextRise[a.Slot] = u > nextRise[a.Slot] ? u : nextRise[a.Slot];
                nextRise[b.Slot] = u > nextRise[b.Slot] ? u : nextRise[b.Slot];
            }
            else if (pairNote[c] > 0)
            {
                EndPair(c); // So little that the next tick needn't be one of this kind: see OneTick.
            }
            openNote[key] = pairNote[c]; openPush[key] = pairPush[c];
        }
        for (int i = 0; i < nGroup; i++)
        {
            PoolBall b = group[i];
            double low = b.z - b.zb - R; int which;
            if (rim[i] >= 0 && HoleDistance(b, out which) < 0.0)
            {
                b.Mode = BallMode.Rim; Hang(b, which, t0 + h);
            }
            else if (-2e-5 < low && low < 2e-5 && -Lift < b.vz && b.vz < Lift)
            {
                b.z = b.zb + R; b.vz = 0.0; b.Mode = BallMode.Table; Still(b);
            }
            else
            {
                b.Mode = BallMode.Air;
            }
        }
    }

    private void BeginPair(int c, double time, PoolBall a, PoolBall b, double un)
    {
        pairPush[c] = 0.0;
        pairNote[c] = LogBalls(time, a, b, un > Faint ? un : Faint);
        if (pairNote[c] > 0)
        {
            Notes[pairNote[c] - 1].Speed = un > 0.0 ? un : 0.0;
            Notes[pairNote[c] - 1].Open = a.Slot * MaxBalls + b.Slot + 1;
            open++;
        }
    }

    private void EndPair(int c)
    {
        EndNote(pairNote[c] - 1, pairPush[c]);
        pairNote[c] = 0;
    }

    private void EndNote(int note, double push)
    {
        double u = push / (0.5 * p.m * (1.0 + p.eBB));
        Notes[note].Speed = u > Notes[note].Speed ? u : Notes[note].Speed; Notes[note].Open = 0;
        open--;
    }

    /// <summary>A ball that is gone doesn't push any more. Else its last note stayed open, and all after it with it.</summary>
    private void EndContacts(int slot)
    {
        for (int other = 0; other < MaxBalls; other++)
        {
            int key = slot < other ? slot * MaxBalls + other : other * MaxBalls + slot;
            if (openNote[key] > 0)
            {
                EndNote(openNote[key] - 1, openPush[key]);
                openNote[key] = 0;
            }
        }
        if (pressNote[slot] > 0)
        {
            EndPress(slot);
        }
    }

    private void Rub(PoolBall b, double J, double dt)
    {
        double R = p.R, ux = b.vx - R * b.wy, uy = b.vy + R * b.wx, u = Math.Sqrt(ux * ux + uy * uy), k = 2.5 / R;
        bool roll = true;
        if (u > 1e-12)
        {
            double Jt = p.muS * J, st = u * 2.0 / 7.0;
            if (st < Jt)
            {
                Jt = st;
            }
            else
            {
                roll = false;
            }
            double fx = -Jt * ux / u, fy = -Jt * uy / u;
            b.vx += fx; b.vy += fy;
            b.wx += k * fy; b.wy -= k * fx;
        }
        if (roll)
        {
            double s = Math.Sqrt(b.vx * b.vx + b.vy * b.vy), d = p.muR * J, f = s > d ? 1.0 - d / s : 0.0;
            b.vx *= f; b.vy *= f; b.wx *= f; b.wy *= f;
        }
        SpinDown(b, dt);
    }

    private void Still(PoolBall b)
    {
        if (b.vx * b.vx + b.vy * b.vy < 1e-10 && b.wz == 0.0 && (b.wx * b.wx + b.wy * b.wy) * p.R * p.R < 1e-10)
        {
            b.vx = b.vy = b.vz = b.wx = b.wy = b.wz = 0.0;
            b.Mode = BallMode.Rest;
        }
    }

    // ---------- Pocket ----------

    private void PocketContact(PoolBall b, int hole, double dt)
    {
        double[] H = p.Holes[hole];
        double R = p.R, dx = b.x - H[0], dy = b.y - H[1], d = Math.Sqrt(dx * dx + dy * dy), rl = H[3], edge = H[2] + rl;
        double ex = d > 1e-12 ? dx / d : 1.0, ey = d > 1e-12 ? dy / d : 0.0;
        bool isBehind = ex * H[7] + ey * H[8] >= SlateEnd;
        if (!isBehind && b.z <= -rl)
        {
            if (d > H[2] - R)
            {
                WallContact(b, ex, ey, d - H[2] + R, dt);
            }
        }
        else if (!isBehind && d >= edge)
        {
            if (b.z > 0.0 && b.z <= R)
            {
                BedContact(b, 0.0, 0.0, 1.0, b.z - R, dt);
            }
        }
        else
        {
            // The rounded lip of the slate, from the middle of its rounding. It is only there on the side of the table: a
            // ball that flies to the back of the hole must not come out again over a lip that isn't there. Where it ends
            // it is round, too, so that a ball which comes back beside it meets it bit by bit.
            if (isBehind)
            {
                Along(H[7], H[8], SlateEnd, dx, dy, out ex, out ey);
            }
            double ax = dx - ex * edge, ay = dy - ey * edge, a = Math.Sqrt(ax * ax + ay * ay), c = b.z > -rl ? b.z + rl : 0.0,
                s = Math.Sqrt(a * a + c * c), reach = R + rl;
            if (s < reach && c > rl)
            {
                BedContact(b, ax / s, ay / s, c / s, s - reach, dt);
            }
            else if (s < reach && a > 0.0)
            {
                // Its middle is below the cloth: from here on the lip counts as wall and sends it down.
                WallContact(b, -ax / a, -ay / a, Math.Sqrt(reach * reach - c * c) - a, dt);
            }
        }
        dx = b.x - H[4]; dy = b.y - H[5];
        d = Math.Sqrt(dx * dx + dy * dy);
        if (d <= H[6] - R || d <= 0.0)
        {
            return;
        }
        double front = dx * H[7] + dy * H[8], mouth = p.Mouth[hole], up = b.z - p.top, side;
        if (front > mouth * d)
        {
            ex = dx / d; ey = dy / d; side = H[6] - d;
        }
        else
        {
            // Beside the liner: only its end is there, an upright edge. Without it a ball that rolls round it under the
            // rubber would be in the wall all at once.
            Along(H[7], H[8], mouth, dx, dy, out ex, out ey);
            ex = H[6] * ex - dx; ey = H[6] * ey - dy;
            side = Math.Sqrt(ex * ex + ey * ey);
            if (side >= R || side <= 0.0)
            {
                return;
            }
            ex /= side; ey /= side;
        }
        if (up <= 0.0)
        {
            WallContact(b, ex, ey, R - side, dt);
        }
        else if (side > 0.0)
        {
            // Over the edge of the wood round the pocket.
            double s = Math.Sqrt(up * up + side * side);
            if (s < R)
            {
                BedContact(b, -ex * side / s, -ey * side / s, up / s, s - R, dt);
            }
        }
    }

    /// <summary>The way with this cosine to an axis, on that side of it on which a place is.</summary>
    private static void Along(double axisX, double axisY, double cosine, double x, double y, out double wayX, out double wayY)
    {
        double sine = Math.Sqrt(1.0 - cosine * cosine);
        sine = y * axisX - x * axisY > 0.0 ? sine : -sine;
        wayX = cosine * axisX - sine * axisY; wayY = cosine * axisY + sine * axisX;
    }

    private void WallContact(PoolBall b, double ex, double ey, double f, double dt)
    {
        // the liner leans 15 degrees and sends the ball down.
        const double c = 0.9659258262890683, t = -0.25881904510252074;
        double nx = -ex * c, ny = -ey * c, vn = b.vx * nx + b.vy * ny + b.vz * t;
        if (vn < 0.0)
        {
            double J = -1.30 * vn;
            b.vx += J * nx; b.vy += J * ny; b.vz += J * t;
            b.wx *= 0.7; b.wy *= 0.7; b.wz *= 0.7;
            if (vn < -0.1)
            {
                Log(now, NoteKind.Liner, b, -1, -vn);
            }
        }
        f = f < Ease * dt ? f : Ease * dt;
        b.x -= ex * f; b.y -= ey * f;
    }

    private void BedContact(PoolBall b, double nx, double ny, double nz, double f, double dt)
    {
        double R = p.R, vn = b.vx * nx + b.vy * ny + b.vz * nz;
        if (vn < 0.0)
        {
            if (vn < -Landing && nz > OnTop)
            {
                Log(now, NoteKind.Bed, b, -1, -vn);
            }
            double up = -p.eBed * vn;
            if (up < Lift)
            {
                up = 0.0;
            }
            double J = up - vn;
            b.vx += J * nx; b.vy += J * ny; b.vz += J * nz;
            vn = up;
            if (nz > 0.999999)
            {
                Rub(b, J, dt);
            }
            else
            {
                double sx = b.vx - vn * nx - R * (b.wy * nz - b.wz * ny);
                double sy = b.vy - vn * ny - R * (b.wz * nx - b.wx * nz);
                double sz = b.vz - vn * nz - R * (b.wx * ny - b.wy * nx);
                double u = Math.Sqrt(sx * sx + sy * sy + sz * sz);
                if (u > 1e-12)
                {
                    double Jt = p.muS * J, st = u * 2.0 / 7.0;
                    if (st < Jt)
                    {
                        Jt = st;
                    }
                    double fx = -Jt * sx / u, fy = -Jt * sy / u, fz = -Jt * sz / u;
                    b.vx += fx; b.vy += fy; b.vz += fz;
                    double k = 2.5 / R;
                    b.wx -= k * (ny * fz - nz * fy); b.wy -= k * (nz * fx - nx * fz); b.wz -= k * (nx * fy - ny * fx);
                }
            }
        }
        b.x -= f * nx; b.y -= f * ny; b.z -= f * nz;
    }

    /// <summary>
    /// The middle of this ball is over the hole. If it hangs there, another ball or the two jaws hold it: it gets a push,
    /// and if that doesn't help it counts as fallen, as the rules say.
    /// </summary>
    private void Hang(PoolBall b, int pocket, double time)
    {
        if (b.Speed >= 0.002)
        {
            b.Still = 0; return;
        }
        if (++b.Still <= 200)
        {
            return;
        }
        b.Still = 0;
        double[] H = p.Holes[pocket];
        double dx = H[0] - b.x, dy = H[1] - b.y, d = Math.Sqrt(dx * dx + dy * dy);
        if (++b.Hung > 2 || d <= 0.0)
        {
            Fall(b, pocket, time);
        }
        else
        {
            b.vx = Nudge * dx / d; b.vy = Nudge * dy / d;
        }
    }

    private void Fall(PoolBall b, int pocket, double time)
    {
        b.Mode = BallMode.Down; b.Pocket = pocket;
        Log(time, NoteKind.Pocket, b, pocket, b.Speed > Nudge ? b.Speed : Nudge);
    }

    /// <summary>
    /// Two balls that have moved into each other in a step of TickRim: back to the moment of the touch, and from there on
    /// with their new speeds. Left in each other, they would be flung apart in the next tick.
    /// </summary>
    private void Meet(PoolBall a, PoolBall b, double time, double dt)
    {
        double x = b.x - a.x, y = b.y - a.y, z = b.z - a.z, d2 = x * x + y * y + z * z, D = 2.0 * p.R;
        if (d2 >= D * D || d2 <= 0.0)
        {
            return;
        }
        double d = Math.Sqrt(d2), un = ((a.vx - b.vx) * x + (a.vy - b.vy) * y + (a.vz - b.vz) * z) / d;
        if (un > 0.0)
        {
            double back = D - d < un * dt ? (D - d) / un : dt;
            Shift(a, -back); Shift(b, -back);
            double u = HitBalls(a, b);
            if (u > 0.0)
            {
                LogBalls(time - back, a, b, u);
            }
            Wake(a); Wake(b);
            Shift(a, back); Shift(b, back);
            x = b.x - a.x; y = b.y - a.y; z = b.z - a.z; d2 = x * x + y * y + z * z;
        }
        if (d2 < D * D && d2 > 0.0)
        {
            // Not by their own speeds: a wall of the pocket has moved one of them.
            d = Math.Sqrt(d2);
            double k = (0.5 * (D - d) + 1e-10) / d;
            a.x -= k * x; a.y -= k * y; a.z -= k * z;
            b.x += k * x; b.y += k * y; b.z += k * z;
        }
    }

    private static void Shift(PoolBall b, double t)
    {
        b.x += b.vx * t; b.y += b.vy * t; b.z += b.vz * t;
    }

    private void TickRim(double h, double t0)
    {
        double R = p.R, vmax = 0.3; int which;
        RimTicks++;
        for (int i = 0; i < nGroup; i++)
        {
            double u = group[i].Speed;
            if (u > vmax)
            {
                vmax = u;
            }
        }
        int n = 8;
        while (vmax * h > 0.0004 * n && n < 64)
        {
            n *= 2;
        }
        double dt = h / n;
        for (int i = 0; i < nGroup; i++)
        {
            PoolBall b = group[i];
            NearNoses(b, vmax * h + 0.0005, i);
            double d = HoleDistance(b, out which);
            rim[i] = d < vmax * h + 0.0005 || b.Mode == BallMode.Rim ? which : -1;
        }
        for (int step = 0; step < n; step++)
        {
            now = t0 + step * dt;
            for (int i = 0; i < nGroup; i++)
            {
                PoolBall b = group[i];
                if (b.Mode == BallMode.Rest)
                {
                    continue;
                }
                b.vz -= G * dt;
                bool isOver = OverRail(b);
                if (rim[i] >= 0 && !isOver)
                {
                    PocketContact(b, rim[i], dt);
                }
                else
                {
                    b.zb = isOver ? p.top : 0.0;
                    if (b.z - b.zb - R <= 0.0)
                    {
                        BedContact(b, 0.0, 0.0, 1.0, b.z - b.zb - R, dt);
                    }
                }
                for (int j = 0; j < nearN[i]; j++)
                {
                    int c = near[i * MaxNear + j];
                    double f = GapOne(b, c);
                    if (f < 0.0 && nZ > OnTop)
                    {
                        BedContact(b, nX, nY, nZ, f, dt);
                    }
                    else if (f < 0.0)
                    {
                        double outX = f * nX, outY = f * nY;
                        if (b.vx * nX + b.vy * nY + b.vz * nZ < 0.0)
                        {
                            Bounce(b, c, now, b.z - R < Hair && HoleDistance(b, out which) > 0.0);
                        }
                        if (f > -Shallow)
                        {
                            b.x -= outX; b.y -= outY; // Deeper only after a press, and then it comes out by itself.
                        }
                    }
                }
            }
            for (int i = 0; i < nGroup; i++)
            {
                PoolBall b = group[i];
                if (b.Mode != BallMode.Rest)
                {
                    b.x += b.vx * dt; b.y += b.vy * dt; b.z += b.vz * dt;
                }
            }
            if (nGroup == 2)
            {
                Meet(group[0], group[1], now + dt, dt);
            }
        }
        for (int i = 0; i < nGroup; i++)
        {
            PoolBall b = group[i];
            if (b.Mode == BallMode.Rest)
            {
                continue;
            }
            if (HoleDistance(b, out which) < 0.0 && rim[i] >= 0)
            {
                b.Mode = BallMode.Rim; Hang(b, which, t0 + h);
            }
            else
            {
                double low = b.z - b.zb - R;
                if (-2e-6 < low && low < 2e-6 && -Lift < b.vz && b.vz < Lift)
                {
                    b.z = b.zb + R; b.vz = 0.0; b.Mode = BallMode.Table; Still(b);
                }
                else
                {
                    b.Mode = BallMode.Air;
                }
            }
        }
    }

    // ---------- Choice of the step ----------

    /// <summary>
    /// Goes on by 1, 2, 4, 8 or 16 ticks of 1 ms. False when everything is at rest and the cue's path is over.
    /// </summary>
    /// <param name="most">Not further than so many ticks: then the cue comes again. At least 1.</param>
    public bool Step(int most = MaxStep)
    {
        double t0 = Tick * TickTime;
        bool cued = Stick != null && Stick.At(t0), moving = false;
        if (Stick != null && Stick.Touch && !cued)
        {
            Stick.Leave(Balls[Stick.Ball]); Log(t0, NoteKind.Free, Balls[Stick.Ball], Stick.Touches, Balls[Stick.Ball].Speed);
        }
        nLive = 0;
        foreach (PoolBall b in Balls)
        {
            if (b.Mode >= BallMode.Down)
            {
                continue;
            }
            live[nLive++] = b;
            if (b.Mode != BallMode.Rest)
            {
                moving = true;
            }
        }
        if (!moving && !cued)
        {
            return false;
        }
        int n = 0;
        if (!cued)
        {
            n = MaxStep;
            double tight = 1e9;
            for (int i = 0; i < nLive; i++)
            {
                PoolBall b = live[i];
                if (b.Mode == BallMode.Rest)
                {
                    continue;
                }
                if (b.Mode != BallMode.Table || b.zb > 0.0)
                {
                    n = 0; break;
                }
                double u = b.Speed + 0.04, t = Room(b) / u;
                if (t < tight)
                {
                    tight = t;
                }
                for (int j = 0; j < nLive; j++)
                {
                    PoolBall c = live[j];
                    if (c == b)
                    {
                        continue;
                    }
                    double dx = c.x - b.x, dy = c.y - b.y, dz = c.z - b.z,
                        f = Math.Sqrt(dx * dx + dy * dy + dz * dz) - 2.0 * p.R;
                    t = f / (u + (c.Mode != BallMode.Rest ? c.Speed + 0.04 : 0.0));
                    if (t < tight)
                    {
                        tight = t;
                    }
                }
                if (tight < 2.0 * TickTime)
                {
                    n = 0; break;
                }
            }
            while (n > 1 && n * TickTime > tight)
            {
                n >>= 1;
            }
            if (n > most)
            {
                n = most;
            }
            if (n <= 1)
            {
                n = 0;
            }
        }
        if (n > 0)
        {
            for (int i = 0; i < nLive; i++)
            {
                if (live[i].Mode != BallMode.Rest)
                {
                    Free(live[i], n * TickTime);
                }
            }
            Tick += n;
            return true;
        }
        OneTick(cued, t0);
        Tick++;
        return true;
    }

    private void Join(int i, int j)
    {
        int a = g[i], b = g[j], lo = a < b ? a : b;
        for (int k = 0; k < nLive; k++)
        {
            if (g[k] == a || g[k] == b)
            {
                g[k] = lo;
            }
        }
    }

    /// <param name="reach">How far the two can come to each other in this step if one is thrown back by a cushion or the cloth. Else 0.</param>
    private bool CanTouch(PoolBall a, PoolBall b, double h, double reach)
    {
        double dx = b.x - a.x, dy = b.y - a.y, dz = b.z - a.z, d = Math.Sqrt(dx * dx + dy * dy + dz * dz),
            gap = d - 2.0 * p.R;
        if (gap < reach - 1e-6)
        {
            return true;
        }
        double c = (dx * (a.vx - b.vx) + dy * (a.vy - b.vy) + dz * (a.vz - b.vz)) / d + rise[a.Slot] + rise[b.Slot];
        return gap < c * h + (a.Mode == BallMode.Table && a.vx == 0.0 && a.vy == 0.0 ? 0.0 : 0.00001);
    }

    private void OneTick(bool cued, double t0)
    {
        const double h = TickTime;
        int N = nLive, onCue = -1, which, first = NoteCount;
        double vcue = 0.0;
        for (int i = 0; i < N; i++)
        {
            int slot = live[i].Slot;
            rise[slot] = nextRise[slot]; nextRise[slot] = 0.0;
            speed[i] = live[i].Mode != BallMode.Rest ? live[i].Speed + rise[slot] : 0.0; g[i] = i;
        }
        if (cued)
        {
            CueStick c = Stick; PoolBall b = Balls[c.Ball];
            if (b.Mode < BallMode.Down)
            {
                vcue = Math.Sqrt(c.r[3] * c.r[3] + c.r[4] * c.r[4] + c.r[5] * c.r[5]) + Math.Sqrt(c.ux * c.ux
                    + c.uy * c.uy + c.uz * c.uz);
                double dx = b.x - c.r[0] - c.qx, dy = b.y - c.r[1] - c.qy, dz = b.z - c.r[2] - c.qz;
                if (Math.Sqrt(dx * dx + dy * dy + dz * dz) < p.R + c.rt + (vcue + b.Speed) * h + 0.0005)
                {
                    for (int i = 0; i < N; i++)
                    {
                        if (live[i] == b)
                        {
                            onCue = i;
                        }
                    }
                }
            }
        }
        bool again = onCue >= 0;
        for (int i = 0; i < N; i++)
        {
            PoolBall b = live[i];
            if (b.Mode == BallMode.Rest)
            {
                continue;
            }
            bool isThrown = b.x > 0.5 * p.L - 2.0 * p.R || b.x < 2.0 * p.R - 0.5 * p.L || b.y > 0.5 * p.W - 2.0 * p.R || b.y < 2.0 * p.R - 0.5 * p.W
                || (b.Mode == BallMode.Air && b.vz < 0.0 && b.z - b.zb - p.R < (speed[i] + 0.01) * h);
            for (int j = 0; j < N; j++)
            {
                if (j != i && g[i] != g[j] && CanTouch(b, live[j], h, isThrown ? (speed[i] + speed[j]) * h : 0.0))
                {
                    Join(i, j); again = true;
                }
            }
        }
        while (again)
        {
            again = Grow(N, onCue, vcue, h);
        }
        for (int i = 0; i < N; i++)
        {
            if (g[i] != i)
            {
                continue;
            }
            nGroup = 0; double u = 0.0; int cueIn = -1;
            for (int j = 0; j < N; j++)
            {
                if (g[j] == i)
                {
                    grp[nGroup] = j; group[nGroup++] = live[j];
                    if (speed[j] > u)
                    {
                        u = speed[j];
                    }
                    if (j == onCue)
                    {
                        cueIn = nGroup - 1;
                    }
                }
            }
            if (nGroup == 1 && live[i].Mode == BallMode.Rest && i != onCue)
            {
                continue;
            }
            u += 0.02;
            bool pressed = false;
            for (int x = 0; x < nGroup; x++)
            {
                for (int y = x + 1; y < nGroup; y++)
                {
                    PoolBall a = group[x], b = group[y];
                    double dx = a.x - b.x, dy = a.y - b.y, dz = a.z - b.z, lim = 2.0 * p.R - 1e-6;
                    if (dx * dx + dy * dy + dz * dz < lim * lim)
                    {
                        pressed = true;
                    }
                }
            }
            bool edge = false;
            for (int x = 0; x < nGroup; x++)
            {
                PoolBall b = group[x];
                // Still in the slate, into which the cue or another ball has driven it: the rest of the push is to come.
                pressed |= b.Mode == BallMode.Air && b.z - b.zb - p.R < -1e-6;
                int noses = NearNoses(b, (u + 0.02) * h + 1e-5, x);
                for (int y = 0; y < noses && nGroup == 2 && !pressed; y++)
                {
                    // It comes to the rubber before the other ball has let go of it: that is a contact of three, too.
                    double f = GapOne(b, near[x * MaxNear + y]);
                    pressed = f < u * p.tBB && nZ <= OnTop;
                }
                // At a hole, or so high that it can come over the edge of the rail.
                if (b.Mode == BallMode.Rim || (b.Mode != BallMode.Rest && HoleDistance(b, out which) < (u + 0.02) * h)
                    || (noses > 0 && b.z + (b.vz > 0.0 ? b.vz * h : 0.0) > p.h))
                {
                    edge = true;
                }
            }
            if (nGroup > 2 || pressed || cueIn >= 0)
            {
                TickMicro(h, t0, cueIn >= 0 ? Stick : null, cueIn);
            }
            else if (edge)
            {
                TickRim(h, t0);
            }
            else
            {
                TickEvents(h, t0);
            }
        }
        if (cued && onCue < 0)
        {
            Stick.Relax(h);
        }
        for (int i = 0; i < N; i++)
        {
            PoolBall b = live[i];
            if (pressNote[b.Slot] > 0 && (GapOne(b, pressNose[b.Slot]) >= 0.0 || b.vx * nX + b.vy * nY + b.vz * nZ >= 0.0))
            {
                EndPress(b.Slot); // Another ball has taken it out of the rubber again.
            }
            if (b.Mode == BallMode.Table && b.zb > 0.0 && !OverRail(b))
            {
                b.Mode = BallMode.Air; b.zb = 0.0;
            }
            if (b.Mode == BallMode.Rim && b.z < -1.2 * p.R)
            {
                HoleDistance(b, out which);
                Fall(b, which, t0 + h);
            }
            else if (b.Mode < BallMode.Down && (b.x > 0.5 * p.L + p.rail || b.x < -0.5 * p.L - p.rail
                || b.y > 0.5 * p.W + p.rail || b.y < -0.5 * p.W - p.rail || (b.Mode == BallMode.Rest && b.zb > 0.0)))
            {
                // Over the outer edge, or it stays lying on the rail.
                b.Mode = BallMode.Off;
                Log(t0 + h, NoteKind.Off, b, -1, b.Speed);
            }
            if (b.Mode >= BallMode.Down)
            {
                EndContacts(b.Slot);
            }
        }
        SortNotes(first);
    }

    /// <summary>
    /// A ball inside a group can be pushed on as fast as the group's fastest one: takes in what that could reach.
    /// </summary>
    private bool Grow(int N, int onCue, double vcue, double h)
    {
        for (int k = 0; k < N; k++)
        {
            int n = 0; double u = 0.0;
            for (int i = 0; i < N; i++)
            {
                if (g[i] == k)
                {
                    n++;
                    if (speed[i] > u)
                    {
                        u = speed[i];
                    }
                    if (i == onCue && 2.0 * vcue > u)
                    {
                        u = 2.0 * vcue;
                    }
                }
            }
            if (n < 2 && !(n == 1 && k == onCue))
            {
                continue;
            }
            u += 0.02;
            for (int i = 0; i < N; i++)
            {
                if (g[i] != k)
                {
                    continue;
                }
                bool joined = false;
                for (int j = 0; j < N; j++)
                {
                    if (g[j] == k)
                    {
                        continue;
                    }
                    PoolBall a = live[i], b = live[j];
                    double dx = a.x - b.x, dy = a.y - b.y, dz = a.z - b.z, lim = 2.0 * p.R + (u + speed[j]) * h;
                    if (dx * dx + dy * dy + dz * dz < lim * lim)
                    {
                        Join(i, j); joined = true;
                    }
                }
                if (joined)
                {
                    return true;
                }
            }
        }
        return false;
    }
}
