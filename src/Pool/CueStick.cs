using System;

namespace HundoBuddy.Pool;

/// <summary>
/// The stick: M its mass, me the mass of the end that is pushed aside, e and T of the tip (T at 3.5 m/s). It follows samples
/// of a hand, and springs back from the ball as wood does.
/// </summary>
internal sealed class CueStick
{
    public double M, me, e, rt, mu, cosMax, k, a, grip = 40.0, zeta = 0.7, flex = 250.0;
    public int N, Ball, Touches;
    // Samples of the tracked cue.
    public readonly double[] t;
    private readonly double[] P, D;
    public double qx, qy, qz, ux, uy, uz, First = -1.0, Last = -1.0, J, Js, TipSpeed;
    // How deep the tip gets into the ball at most, metres and seconds. The softest tip gets 1.5 mm at 3.5 m/s, 4 at 12.
    private const double Deepest = 0.0015, DeeperBySpeed = 0.0004;
    // Up to 60 degrees beside its own line a moving stick still pushes. A hand that holds it still shakes: m/s.
    private const double Sideways = 1.7320508, Shaking = 0.1;
    // A ball that still goes on along the stick with more than this part of the speed it left with wasn't stopped by anything.
    private const double GoesOn = 0.6;
    private double before; // The push until this touch.
    public bool Touch;
    // The tip has been free of the ball, so it may push it now; and how fast the two came together.
    private bool isOut;
    private double meet;
    private double left;            // How fast the ball went along the stick when it left the tip last.
    private bool hasLeft, hasSlipped;
    private int i;
    // What At gives: tip centre, velocity, direction.
    public readonly double[] r = new double[9];

    public CueStick(int room)
    {
        t = new double[room]; P = new double[3 * room]; D = new double[3 * room];
    }

    public CueStick Kind(TableBody p, double M, double me, double e, double T, double rt, double wt, double mu)
    {
        this.M = M; this.me = me; this.e = e; this.rt = rt; this.mu = mu;
        cosMax = wt < rt ? Math.Sqrt(1.0 - (wt / rt) * (wt / rt)) : 0.0;
        double ms = p.m * M / (p.m + M);
        k = TableBody.HertzK(ms, 3.5, T); a = TableBody.Damping(e) * Math.Sqrt(ms * k);
        return this;
    }

    public void Clear()
    {
        N = 0; i = 0; qx = qy = qz = ux = uy = uz = 0.0; Touch = false; Touches = 0; First = Last = -1.0;
        J = Js = 0.0; isOut = hasLeft = hasSlipped = false; meet = 0.0; left = double.PositiveInfinity;
    }

    /// <summary>The ball has left the tip.</summary>
    public void Leave(PoolBall b)
    {
        Touch = false;
        left = Math.Max(0.0, b.vx * r[6] + b.vy * r[7] + b.vz * r[8]);
        hasSlipped = Miscue;
        hasLeft = true;
    }

    /// <summary>The end of the way that is known. After it the stick is gone.</summary>
    public double End => N > 0 ? t[N - 1] : 0.0;

    public void Sample(double time, double x, double y, double z, double dx, double dy, double dz)
    {
        double n = Math.Sqrt(dx * dx + dy * dy + dz * dz);
        t[N] = time; int j = 3 * N++;
        P[j] = x; P[j + 1] = y; P[j + 2] = z; D[j] = dx / n; D[j + 1] = dy / n; D[j + 2] = dz / n;
    }

    /// <summary>A sample whose direction already has the length 1 (time, x, y, z, dx, dy, dz).</summary>
    public void SampleRaw(double[] s)
    {
        t[N] = s[0]; int j = 3 * N++;
        for (int i = 0; i < 3; i++)
        {
            P[j + i] = s[1 + i]; D[j + i] = s[4 + i];
        }
    }

    /// <summary>
    /// Up to this time further samples can't change the curve. While samples still come in, call Step only if the
    /// tick ends before it.
    /// </summary>
    public double Known => N < 3 ? -1.0 : t[N - 2];

    public bool At(double time)
    {
        int n = N;
        if (n < 2 || time < t[0] || time >= t[n - 1])
        {
            return false;
        }
        if (time < t[i])
        {
            i = 0;
        }
        while (time >= t[i + 1])
        {
            i++;
        }
        double h = t[i + 1] - t[i], s = (time - t[i]) / h;
        int a = i > 0 ? i - 1 : 0, b = i + 2 < n ? i + 2 : n - 1;
        double h00 = (1.0 + 2.0 * s) * (1.0 - s) * (1.0 - s), h10 = s * (1.0 - s) * (1.0 - s);
        double h01 = s * s * (3.0 - 2.0 * s), h11 = s * s * (s - 1.0);
        double g = 6.0 * s * (s - 1.0) / h, g10 = (1.0 - s) * (1.0 - 3.0 * s), g11 = s * (3.0 * s - 2.0);
        double dt0 = t[i + 1] - t[a], dt1 = t[b] - t[i];
        for (int k = 0; k < 3; k++)
        {
            double p0 = P[3 * i + k], p1 = P[3 * i + 3 + k], d0 = D[3 * i + k];
            double m0 = (p1 - P[3 * a + k]) / dt0, m1 = (P[3 * b + k] - p0) / dt1;
            r[k] = h00 * p0 + h10 * h * m0 + h01 * p1 + h11 * h * m1;
            r[3 + k] = g * (p0 - p1) + g10 * m0 + g11 * m1;
            r[6 + k] = d0 + s * (D[3 * i + 3 + k] - d0);
        }
        double l = Math.Sqrt(r[6] * r[6] + r[7] * r[7] + r[8] * r[8]);
        r[6] /= l; r[7] /= l; r[8] /= l;
        r[0] -= rt * r[6]; r[1] -= rt * r[7]; r[2] -= rt * r[8];
        return true;
    }

    /// <summary>The hand brings the stick back to the tracked line.</summary>
    public void Relax(double h)
    {
        double dx = r[6], dy = r[7], dz = r[8];
        for (int turn = 0; turn < 2; turn++)
        {
            double wn = turn == 0 ? grip : flex;
            double q = qx * dx + qy * dy + qz * dz, u = ux * dx + uy * dy + uz * dz;
            double px, py, pz, vx, vy, vz, z;
            if (turn == 0)
            {
                px = q * dx; py = q * dy; pz = q * dz; vx = u * dx; vy = u * dy; vz = u * dz;
                z = zeta;
            }
            else
            {
                px = qx - q * dx; py = qy - q * dy; pz = qz - q * dz; vx = ux - u * dx; vy = uy - u * dy;
                vz = uz - u * dz; z = 0.1;
            }
            double f = 1.0 / (1.0 + 2.0 * z * wn * h + wn * wn * h * h);
            ux += (vx - wn * wn * h * px) * f - vx;
            uy += (vy - wn * wn * h * py) * f - vy;
            uz += (vz - wn * wn * h * pz) * f - vz;
        }
        qx += ux * h; qy += uy * h; qz += uz * h;
    }

    /// <summary>One step of the elastic contact between tip and ball. Returns the force.</summary>
    public double Force(TableBody p, PoolBall b, double h)
    {
        double R = p.R, dx = r[6], dy = r[7], dz = r[8];
        double nx = b.x - (r[0] + qx), ny = b.y - (r[1] + qy), nz = b.z - (r[2] + qz);
        double dist = Math.Sqrt(nx * nx + ny * ny + nz * nz), d = R + rt - dist;
        if (d <= 0.0)
        {
            isOut = true; meet = 0.0;
            return 0.0;
        }
        if (!isOut)
        {
            return 0.0;
        }
        nx /= dist; ny /= dist; nz /= dist;
        double ax = nx * dx + ny * dy + nz * dz;
        double Vx = r[3] + ux, Vy = r[4] + uy, Vz = r[5] + uz;
        double rx = b.vx - Vx, ry = b.vy - Vy, rz = b.vz - Vz;
        double un = -(rx * nx + ry * ny + rz * nz), sq = Math.Sqrt(d);
        if (meet == 0.0)
        {
            meet = un > 0.0 ? un : 1e-9;
            before = J;
            // Only the front of the tip pushes, and only along the stick: one that is swept sideways through the ball
            // is not a stroke. And a ball that nothing has stopped since it left isn't caught again: here the hand brings the
            // stick back to its full speed within 14 ms, a real one doesn't, and a ball struck beside its middle is slower
            // than the stick. Struck again, it would go off by twice the angle.
            double along = r[3] * dx + r[4] * dy + r[5] * dz, ahead = along > 0.0 ? along : 0.0,
                across = Math.Sqrt(Math.Max(0.0, r[3] * r[3] + r[4] * r[4] + r[5] * r[5] - along * along));
            isOut = ax > 0.0 && across <= Sideways * ahead + Shaking && b.vx * dx + b.vy * dy + b.vz * dz <= GoesOn * left;
        }
        // No hand is stopped by a ball that isn't there. Deeper, or with a longer push, than a stroke at this speed can
        // come: the tip goes through until it has been free again.
        if (!isOut || ax < 0.0 || d > Deepest + DeeperBySpeed * meet || J - before > 2.0 * M * meet)
        {
            isOut = false;
            return 0.0;
        }
        double F = k * d * sq + a * Math.Sqrt(sq) * un;
        if (F <= 0.0)
        {
            return 0.0;
        }
        double m = p.m, iM = 1.0 / M, ie = 1.0 / me, I = F * h;
        b.vx += I * nx / m; b.vy += I * ny / m; b.vz += I * nz / m;
        double ka = -I * (ax * (iM - ie)), kn = -I * ie;
        ux += ka * dx + kn * nx; uy += ka * dy + kn * ny; uz += ka * dz + kn * nz;
        Vx = r[3] + ux; Vy = r[4] + uy; Vz = r[5] + uz;
        rx = b.vx - Vx; ry = b.vy - Vy; rz = b.vz - Vz;
        un = rx * nx + ry * ny + rz * nz;
        double sx = rx - un * nx - R * (b.wy * nz - b.wz * ny);
        double sy = ry - un * ny - R * (b.wz * nx - b.wx * nz);
        double sz = rz - un * nz - R * (b.wx * ny - b.wy * nx);
        double e1x = dx - ax * nx, e1y = dy - ax * ny, e1z = dz - ax * nz;
        double l = Math.Sqrt(e1x * e1x + e1y * e1y + e1z * e1z);
        if (l > 1e-9)
        {
            e1x /= l; e1y /= l; e1z /= l;
        }
        else
        {
            if (nx * nx < 0.5)
            {
                e1x = 0.0; e1y = nz; e1z = -ny;
            }
            else
            {
                e1x = -nz; e1y = 0.0; e1z = nx;
            }
            double l2 = Math.Sqrt(e1x * e1x + e1y * e1y + e1z * e1z);
            e1x /= l2; e1y /= l2; e1z /= l2;
            l = 0.0;
        }
        double e2x = ny * e1z - nz * e1y, e2y = nz * e1x - nx * e1z, e2z = nx * e1y - ny * e1x;
        double im = 3.5 / m;
        double J1 = -(sx * e1x + sy * e1y + sz * e1z) / (im + ie + l * l * (iM - ie));
        double J2 = -(sx * e2x + sy * e2y + sz * e2z) / (im + ie);
        double Jt = Math.Sqrt(J1 * J1 + J2 * J2);
        // Outside the tip's face: edge or ferrule, no chalk.
        double lim = (ax >= cosMax ? mu : 0.15) * I;
        if (Jt > lim)
        {
            J1 *= lim / Jt; J2 *= lim / Jt; Js += I;
        }
        double tx = J1 * e1x + J2 * e2x, ty = J1 * e1y + J2 * e2y, tz = J1 * e1z + J2 * e2z;
        b.vx += tx / m; b.vy += ty / m; b.vz += tz / m;
        double q = 2.5 / (R * m);
        b.wx -= q * (ny * tz - nz * ty); b.wy -= q * (nz * tx - nx * tz); b.wz -= q * (nx * ty - ny * tx);
        double ta = tx * dx + ty * dy + tz * dz;
        ka = -ta * (iM - ie);
        ux += ka * dx - ie * tx; uy += ka * dy - ie * ty; uz += ka * dz - ie * tz;
        J += I;
        return F;
    }

    /// <summary>More than half of the push was given while the tip slid. What comes after the first touch changes nothing.</summary>
    public bool Miscue => hasLeft ? hasSlipped : Js > 0.5 * J;
}
