using System;
using System.Collections.Generic;
using System.Linq;
using HundoBuddy.Pool;
using HundoBuddy.Tennis;
using HundoBuddyTests.Tennis;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests.Pool;

/// <summary>Which contacts are heard, how loud, and that a break doesn't become noise.</summary>
internal static class PoolHearingTests
{
    private static readonly TablePlan Nine = TablePlan.Of(TableSize.Pool9), Snooker = TablePlan.Of(TableSize.Snooker12);

    public static void Run()
    {
        Tones();
        Break();
        Order();
        ALongShot();
    }

    private static ShotNote Note(NoteKind kind, double time, double speed, int a = 1, int b = 2) =>
        new() { Kind = kind, Time = time, Speed = speed, A = a, B = b };

    private static List<PoolHeard> All(PoolHearing hearing, double until = 1000.0)
    {
        var all = new List<PoolHeard>();
        while (hearing.TryNext(until, out PoolHeard heard))
        {
            all.Add(heard);
        }
        return all;
    }

    private static PoolHeard[] Of(TablePlan table, V3 at, params ShotNote[] notes)
    {
        var hearing = new PoolHearing();
        foreach (ShotNote note in notes)
        {
            hearing.Hear(note, at, table);
        }
        return All(hearing).ToArray();
    }

    private static void Tones()
    {
        var middle = new V3(0.2, 0.1, 0.0286);
        PoolHeard[] one = Of(Nine, middle, Note(NoteKind.Ball, 0.5, 2.0));
        Check("pool: two balls that meet are heard once, at that moment and from that place", one.Length == 1 && one[0].Tone == PoolTone.Ball
            && one[0].Time == 0.5 && one[0].Speed == 2f && one[0].At.x == 0.2 && Math.Abs(one[0].Loud - PoolBank.Loud(2.0)) < 1e-6);
        Check("pool: a contact that nobody would hear is silent", Of(Nine, middle, Note(NoteKind.Ball, 0.5, 0.029), Note(NoteKind.Cushion, 0.6, 0.0),
            Note(NoteKind.Ball, 0.7, double.NaN)).Length == 0);
        foreach (TableSize size in Enum.GetValues(typeof(TableSize)))
        {
            PoolTone wanted = size is TableSize.Pool8 or TableSize.Pool9 or TableSize.English7 ? PoolTone.Gully : PoolTone.Pocket;
            PoolHeard[] fall = Of(TablePlan.Of(size), middle, Note(NoteKind.Pocket, 1.0, 1.2));
            Check($"pool: a ball falls into the {(wanted == PoolTone.Gully ? "gully" : "net")} of {size}", fall.Length == 1
                && fall[0].Tone == wanted);
        }
        Check("pool: the first touch of the tip isn't heard twice", Of(Nine, middle, Note(NoteKind.Cue, 0.004, 3.0, 0, 1),
            Note(NoteKind.Free, 0.006, 3.0, 0, 1)).Length == 0);
        Check("pool: the second touch of the tip is heard", Of(Nine, middle, Note(NoteKind.Cue, 0.004, 3.0, 0, 1),
            Note(NoteKind.Cue, 0.09, 1.0, 0, 2))
            .Select(h => h.Tone).SequenceEqual(new[] { PoolTone.Tip }));
        Check("pool: a jumped ball lands on the cloth", Of(Nine, middle, Note(NoteKind.Bed, 0.4, 0.8)).Single().Tone == PoolTone.BallDown);
        var wood = new V3(0.3, Nine.Width / 2 + 0.08, 0.06);
        Check("pool: or on the wood", Of(Nine, wood, Note(NoteKind.Bed, 0.4, 0.8)).Single().Tone == PoolTone.Rail);
        var past = new V3(Nine.OuterLength / 2 + 0.02, 0.0, 0.10);
        PoolHeard[] floor = Of(Nine, past, Note(NoteKind.Off, 0.4, 2.0));
        double fallen = Math.Sqrt(2.0 * (Nine.BedHeight + 0.10 - Nine.Radius) / 9.81);
        Check("pool: a ball that flies off is heard on the floor, when it has fallen that far", floor.Length == 3
            && floor.All(h => h.Tone == PoolTone.Floor)
            && Math.Abs(floor[0].Time - 0.4 - fallen) < 1e-9 && floor[1].Loud < floor[0].Loud && floor[2].Loud < floor[1].Loud
            && Math.Abs(floor[0].At.z + Nine.BedHeight - Nine.Radius) < 1e-9, string.Join(" ", floor.Select(h => h.Time.ToString("0.000"))));
    }

    /// <summary>A real break by the physics of the game, and one that is worse than any real one.</summary>
    private static void Break()
    {
        var hearing = new PoolHearing();
        var random = new Random(8);
        double time = 0.2;
        var given = new List<ShotNote>();
        for (int i = 0; i < 200; i++)
        {
            time += random.NextDouble() * 0.001;
            given.Add(Note(i % 9 == 8 ? NoteKind.Cushion : NoteKind.Ball, time, 0.05 + 6.0 * random.NextDouble() * random.NextDouble()));
        }
        foreach (ShotNote note in given)
        {
            hearing.Hear(note, default, Nine);
        }
        List<PoolHeard> all = All(hearing);
        int most = all.Max(h => all.Count(o => o.Time >= h.Time && o.Time < h.Time + PoolHearing.Moment));
        // Two moments next to each other can lie in one stretch of 8 ms.
        Check("pool: a break never has more than four sounds in a moment", all.Count > 20 && all.Count <= 4 * (int)Math.Ceiling(0.1 / 0.008 + 1)
            && most <= 8, $"{all.Count} of 200, {most}");
        float loudest = all.Max(h => h.Loud);
        Check("pool: the loudest contact of a break is among them", all.Any(h => h.Speed == (float)given.Max(n => n.Speed)));
        Check("pool: what is left out makes it up to 3 dB louder and never more",
            all.All(h => h.Loud <= PoolBank.Loud(h.Speed) * 1.4126 && h.Loud >= PoolBank.Loud(h.Speed) * 0.9999)
            && all.Any(h => h.Loud > PoolBank.Loud(h.Speed) * 1.05), $"{loudest:0.00}");
        ShotNote[] five = Enumerable.Range(0, 5).Select(i => Note(NoteKind.Ball, 0.3 + 0.001 * i, 1.0 + i)).ToArray();
        PoolHeard[] kept = Of(Nine, default, five);
        Check("pool: of five at once the softest is left out", kept.Length == 4 && kept.All(h => h.Speed > 1.5f)
            && kept.Select(h => h.Time).SequenceEqual(kept.Select(h => h.Time).OrderBy(t => t)));
        var pots = Enumerable.Range(0, 6).Select(i => Note(NoteKind.Ball, 0.3 + 0.0005 * i, 5.0)).Append(Note(NoteKind.Pocket, 0.3035,
            0.5)).ToArray();
        Check("pool: a ball that falls is heard through all of it", Of(Nine, default, pots).Any(h => h.Tone == PoolTone.Gully));
    }

    private static void Order()
    {
        var hearing = new PoolHearing();
        hearing.Hear(Note(NoteKind.Ball, 0.100, 1.0), default, Nine);
        Check("pool: a moment that isn't over is waited for", !hearing.TryNext(0.104, out _));
        hearing.Hear(Note(NoteKind.Ball, 0.105, 3.0), default, Nine);
        bool hasFirst = hearing.TryNext(0.109, out PoolHeard first), hasSecond = hearing.TryNext(0.109, out PoolHeard second),
            hasThird = hearing.TryNext(9.0, out _);
        Check("pool: then it comes in the order of time, and only once", hasFirst && hasSecond && !hasThird && first.Time == 0.100
            && second.Time == 0.105);
        // A ball lies on the floor much later than it left the table, and others go on meanwhile.
        hearing.Restart();
        hearing.Hear(Note(NoteKind.Off, 0.2, 2.0), new V3(1.5, 0.0, 0.1), Nine);
        for (int i = 0; i < 12; i++)
        {
            hearing.Hear(Note(NoteKind.Cushion, 0.25 + 0.1 * i, 1.0), default, Nine);
        }
        List<PoolHeard> all = All(hearing);
        Check("pool: the floor and the cushions stay in order", all.Count == 15
            && all.Zip(all.Skip(1), (x, y) => x.Time <= y.Time).All(is_ => is_), $"{all.Count}");
        // The same shot in small steps gives the same sounds as all at once.
        var random = new Random(3);
        var notes = new List<ShotNote>();
        double time = 0.0;
        for (int i = 0; i < 300; i++)
        {
            time += random.NextDouble() * 0.02;
            notes.Add(Note((NoteKind)random.Next(0, 3), time, 4.0 * random.NextDouble()));
        }
        var whole = new PoolHearing();
        notes.ForEach(n => whole.Hear(n, default, Nine));
        var steps = new PoolHearing();
        var bits = new List<PoolHeard>();
        int next = 0;
        for (double until = 0.0; until < time + 0.1; until += 0.0139)
        {
            for (; next < notes.Count && notes[next].Time <= until; next++)
            {
                steps.Hear(notes[next], default, Nine);
            }
            bits.AddRange(All(steps, until));
        }
        Check("pool: picture by picture gives the same sounds as all at once", All(whole).Select(h => (h.Time, h.Loud,
            h.Tone)).SequenceEqual(bits.Select(h => (h.Time, h.Loud, h.Tone))));
        whole.Hear(Note(NoteKind.Ball, 5.0, 1.0), default, Nine);
        whole.Restart();
        Check("pool: a new shot begins in silence", !whole.TryNext(1000.0, out _));
    }

    private static void ALongShot()
    {
        var hearing = new PoolHearing();
        var random = new Random(5);
        double time = 0.1;
        while (time < 6.0)
        {
            hearing.Hear(Note(NoteKind.Ball, time, 0.05 + 2.0 * random.NextDouble()), default, Snooker);
            time += 0.010;
        }
        List<PoolHeard> all = All(hearing);
        int most = all.Where(h => h.Time >= 0.1 + PoolHearing.Burst).Max(h => all.Count(o => o.Time >= h.Time && o.Time < h.Time + 1.0));
        Check("pool: after the first moment at most 24 sounds a second", most <= PoolHearing.EachSecond && all.Count > 100,
            $"{most}, {all.Count} in all");
        // Many soft ones leave room for a loud one.
        hearing.Restart();
        hearing.Hear(Note(NoteKind.Ball, 0.0, 1.0), default, Snooker);
        for (int i = 0; i < 60; i++)
        {
            hearing.Hear(Note(NoteKind.Ball, 0.2 + 0.01 * i, 0.06), default, Snooker);
        }
        hearing.Hear(Note(NoteKind.Ball, 0.85, 5.0), default, Snooker);
        Check("pool: a loud contact is heard after a crowd of soft ones", All(hearing).Any(h => h.Speed == 5f));
        double used = FlightTests.Allocates(() =>
        {
            hearing.Restart();
            for (int i = 0; i < 100; i++)
            {
                hearing.Hear(Note(NoteKind.Ball, 0.01 * i, 1.0), default, Snooker);
                hearing.TryNext(0.01 * i, out _);
            }
        });
        Check("pool: hearing makes no garbage", used == 0, $"{used} bytes");
    }
}
