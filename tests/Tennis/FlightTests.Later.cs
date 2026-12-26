using System;
using HundoBuddy.Tennis;
using static HundoBuddyTests.Program;
using static HundoBuddyTests.Tennis.BallTests;

namespace HundoBuddyTests.Tennis;

// What a ball does after the 4 seconds that count: it goes on until it lies somewhere, but nobody hears of that who counts.
internal static partial class FlightTests
{
    private const double Picture = 1.0 / 90.0;

    // Popped up, into the net, or off the table: all that may still be on its way after 4 seconds.
    private static Launch Wild(Random random)
    {
        int kind = random.Next(3);
        return new Launch
        {
            P = new V3(Between(random, -1.8, -1.0), Between(random, -0.6, 0.6), Between(random, 0.05, 0.4)),
            V = kind == 0 ? new V3(Between(random, 0, 1.5), Between(random, -0.5, 0.5), Between(random, 1.5, 6))
                : kind == 1 ? new V3(Between(random, 3, 10), Between(random, -1.5, 1.5), Between(random, -0.5, 2.5))
                : new V3(Between(random, -3, 12), Between(random, -3, 3), Between(random, 0, 8)),
            W = new V3(Between(random, -100, 100), Between(random, -300, 300), Between(random, -100, 100)), By = Side.A, Kind = HitKind.Free,
        };
    }

    private static void Later()
    {
        const double Until = 30.0;
        var random = new Random(12);
        int count = TableTennisTests.IsLong ? 6000 : 300, late = 0, hangs = 0, aloft = 0, changed = 0, unordered = 0, unheard = 0, differs = 0;
        double worst = 0.0;
        string first = "";
        for (int i = 0; i < count; i++)
        {
            Launch start = Wild(random);
            One.Compute(start);
            Two.Compute(start);
            int events = One.EventCount;
            double end = One.End, still = 0.0;
            One.At(Flight.Longest - 0.05, out V3 last, out V3 lastSpeed, out _);
            late += end < Flight.Longest ? 0 : 1;
            for (double time = Flight.Longest - 0.05 + Picture; time < Until; time += Picture)
            {
                One.At(time, out V3 p, out V3 v, out _);
                if (random.Next(20) == 0)
                {
                    // Whoever looks now and then, and back a bit, sees the same.
                    Two.At(time + 0.1, out _, out _, out _);
                    Two.At(time, out V3 same, out V3 sameSpeed, out _);
                    differs += Same(p, same) && Same(v, sameSpeed) ? 0 : 1;
                }
                double way = (p - last).Len;
                worst = Math.Max(worst, way - (Math.Max(v.Len, lastSpeed.Len) + 9.81 * Picture) * Picture);
                still = way < 1e-5 && !Watcher.IsLying(p) ? still + Picture : 0.0;
                if (still > 0.03)
                {
                    first = first.Length > 0 ? first : $"at {p.x:F2}, {p.y:F2}, {p.z:F2} after {time:F1} s";
                    hangs++;
                    break;
                }
                last = p;
                lastSpeed = v;
            }
            aloft += Watcher.IsLying(last) ? 0 : 1;
            changed += One.EventCount != events || One.End != end ? 1 : 0;
            for (int k = Math.Max(1, events), all = One.EventsUntil(Until); k < all; k++)
            {
                unordered += One.Event(k).Time < One.Event(k - 1).Time ? 1 : 0;
            }
        }
        // Dropped on the table from high above, with little left to lose: it still bounces then, and is heard.
        for (int i = 0; i < 20; i++)
        {
            One.Compute(new Launch { P = new V3(-0.7 - 0.01 * i, 0, 1.4), By = Side.A, Kind = HitKind.Free });
            unheard += One.End < Flight.Longest || One.EventsUntil(8.0) > One.EventCount ? 0 : 1;
        }
        Check("tennis flight: after 4 s the ball goes on, and never hangs in the air", hangs == 0 && aloft == 0 && late > count / 5, $"{hangs} hang, {aloft} never lay down, of {late} that were on their way: {first}");
        Check("tennis flight: and there is no jump then either", worst < 0.001, $"{worst * 1000:F3} mm");
        Check("tennis flight: what counts doesn't change by that", changed == 0 && unordered == 0 && unheard == 0, $"{changed} changed, {unordered} events out of order, {unheard} not heard");
        Check("tennis flight: it goes the same way however one looks", differs == 0, $"{differs} differ");
        One.Compute(new Launch { P = new V3(-0.7, 0, 1.4), By = Side.A, Kind = HitKind.Free });
        double at = Flight.Longest;
        Check("tennis flight: and leaves no garbage", Allocates(() => One.At(at += Picture, out _, out _, out _)) == 0);
    }
}
