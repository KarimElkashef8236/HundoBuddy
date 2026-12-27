using System;

namespace HundoBuddy.Pool;

/// <summary>
/// From "that ball has to go that way" to a strike, without playing it: how the cue ball leaves the tip, slides and rolls
/// on the cloth, and how friction throws the other ball aside. Close enough that one real shot in the physics is enough to
/// put it right.
/// </summary>
internal sealed class PoolAim
{
    // The cue ball leaves so many times as fast as the tip, and less when it is met beside its middle. The spin that it
    // gets there is so many times its speed for each radius.
    private static double _leaves = 1.32, _slower = 1.92, _spins = 2.4;

    private readonly TablePlan _table;
    private readonly TableBody _body;

    public PoolAim(TablePlan table, TableBody body)
    {
        _table = table;
        _body = body;
    }

    /// <summary>The ball's speed for each m/s of the tip.</summary>
    /// <param name="high">Metres above the middle of the ball.</param>
    public double Leaves(double high)
    {
        double part = high / _body.R;
        return _leaves / (1 + _slower * part * part);
    }

    /// <summary>The speed and the forward spin (as metres a second of the skin) after a way over the cloth.</summary>
    public void Arrive(double speed, double spin, double far, out double then, out double thenSpin)
    {
        double g = PoolSim.G, slip = speed - spin, pull = (slip > 0 ? -1 : 1) * _body.muS * g,
            time = 2 * Math.Abs(slip) / (7 * _body.muS * g);
        double slides = speed * time + 0.5 * pull * time * time;
        if (far < slides)
        {
            then = Math.Sqrt(Math.Max(0, speed * speed + 2 * pull * far));
            thenSpin = spin - 2.5 * (then - speed);
            return;
        }
        double rolls = speed + pull * time;
        then = Math.Sqrt(Math.Max(0, rolls * rolls - 2 * _body.muR * g * (far - slides)));
        thenSpin = then;
    }

    /// <summary>The speed of the tip with which the cue ball has a certain speed after a way.</summary>
    public double TipSpeed(double wanted, double high, double far)
    {
        double low = 0.5 * wanted, most = 12 * Leaves(high), part = _spins * high / _body.R;
        for (int i = 0; i < 16; i++)
        {
            double middle = 0.5 * (low + most);
            Arrive(middle, part * middle, far, out double then, out _);
            if (then < wanted)
            {
                low = middle;
            }
            else
            {
                most = middle;
            }
        }
        return 0.5 * (low + most) / Leaves(high);
    }

    /// <summary>The speed that the cue ball needs at the other ball, so that this one still has some speed at its pocket.</summary>
    public double SpeedAtBall(double ballWay, double cut, double pace)
    {
        // The other ball slides at first and keeps five parts of seven.
        double leaves = 1.4 * Math.Sqrt(pace * pace + 2 * _body.muR * PoolSim.G * ballWay);
        return 2 * leaves / ((1 + _body.eBB) * Math.Max(0.15, cut));
    }

    /// <summary>
    /// Which way the cue ball has to be sent, so that the other ball leaves on the way that is wanted.
    /// </summary>
    /// <param name="tip">The tip's speed.</param>
    /// <returns>False when the cue ball would have to pass through the other one.</returns>
    public bool TryWay(double cueX, double cueY, double ballX, double ballY, double wayX, double wayY, double tip, double high,
        out double x, out double y)
    {
        double wide = 2 * _body.R, speed = tip * Leaves(high), spin = _spins * high / _body.R * speed, nx = wayX, ny = wayY;
        x = wayX;
        y = wayY;
        for (int i = 0; i < 4; i++)
        {
            double dx = ballX - wide * nx - cueX, dy = ballY - wide * ny - cueY, far = Math.Sqrt(dx * dx + dy * dy);
            if (far > 1e-4)
            {
                x = dx / far;
                y = dy / far;
            }
            Arrive(speed, spin, far, out double then, out double thenSpin);
            double along = x * nx + y * ny, aside = nx * y - ny * x; // Aside: above 0 when the cue ball comes past on the left.
            if (along < 0.05)
            {
                return false;
            }
            double skin = then * aside, up = thenSpin * along, slip = Math.Sqrt(skin * skin + up * up);
            double push = 0.5 * (1 + _body.eBB) * then * along;
            double rub = Math.Min(push * _body.muScale * (_body.muA + _body.muB * Math.Exp(-_body.muC * slip)), slip / 7);
            double thrown = slip > 1e-9 && push > 1e-9 ? rub * skin / slip / push : 0;
            nx = wayX + thrown * wayY; // The friction pulls it to the side that the cue ball goes to, so aim it to the other one.
            ny = wayY - thrown * wayX;
            double length = Math.Sqrt(nx * nx + ny * ny);
            nx /= length;
            ny /= length;
        }
        return true;
    }

    // ---------- The cue over rails and balls ----------

    // Metres of air under the cue, how thick it is at the tip and how much thicker it gets, and the least that anybody lifts it.
    private static double _air = 0.003, _tipHalf = 0.0065, _thicker = 0.006, _least = 0.03;

    /// <summary>
    /// How steep the cue has to stand to be free of the rail and of the balls behind the cue ball: its rise for each metre.
    /// </summary>
    /// <param name="x">Of the cue ball.</param>
    /// <param name="dx">The way of the shot over the cloth, length one.</param>
    /// <param name="high">Metres above the middle of the cue ball at which the tip meets it.</param>
    public double Rise(PoolLayout layout, double x, double y, double dx, double dy, double high)
    {
        double rise = _least, radius = _body.R, start = radius + high;
        // Backwards along the cue to the nose of the cushion. That is where the rail is nearest to it.
        double byX = dx > 1e-9 ? (x + 0.5 * _table.Length) / dx : dx < -1e-9 ? (x - 0.5 * _table.Length) / dx : 99;
        double byY = dy > 1e-9 ? (y + 0.5 * _table.Width) / dy : dy < -1e-9 ? (y - 0.5 * _table.Width) / dy : 99;
        double rail = Math.Max(0.01, Math.Min(byX, byY));
        if (rail < _table.CueLength)
        {
            rise = Math.Max(rise, (_table.RailTop + _air + _tipHalf + _thicker * rail - start) / rail);
        }
        for (int i = 1; i < PoolBalls.Most; i++)
        {
            if (!PoolBalls.Has(layout.On, i))
            {
                continue;
            }
            double ox = x - layout.XOf(i), oy = y - layout.YOf(i), behind = ox * dx + oy * dy, beside = Math.Abs(dx * oy - dy * ox);
            double reach = radius + _air + _tipHalf + _thicker * behind;
            if (behind > 0 && behind < _table.CueLength && beside < reach)
            {
                rise = Math.Max(rise, (radius + Math.Sqrt(reach * reach - beside * beside) - start) / Math.Max(0.01,
                    behind - 0.3 * radius));
            }
        }
        return rise;
    }
}
