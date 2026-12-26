using System;
using System.Linq;
using HundoBuddy.Tennis;

namespace HundoBuddyTests.Tennis;

/// <summary>The sounds at the table, and the clock that brings them out in time.</summary>
internal static class SoundTests
{
    public static void Run()
    {
        Samples();
        Choice();
        Clock();
        TakenBack();
    }

    /// <summary>Told 120 ms ahead, and then the ball goes another way.</summary>
    private static void TakenBack()
    {
        var ahead = new SoundsAhead<string>();
        string Take(double at) => ahead.TryTake(at, out string sound) ? sound : "";
        string TakeAfter(double stroke)
        {
            string all = "";
            while (ahead.TryTakeAfter(stroke, out string sound))
            {
                all += sound + " ";
            }
            return all;
        }
        ahead.TellTouch(10.10, "net");
        ahead.TellTouch(10.13, "table");
        ahead.TellStroke(10.10 + 0.02, "bat");
        ahead.TellTouch(10.15, "floor");
        string taken = $"{Take(10.15)} {Take(10.15)} {Take(10.10)} {Take(10.2)}";
        Check("a wall, the floor and the net can be taken back, each once", taken == "floor  net ", taken);
        Check("and the own stroke is still heard, a moment sooner or later", ahead.IsHeardAlready(10.117) && !ahead.IsHeardAlready(10.117));
        Check("the bounce was left alone, too", Take(10.13) == "table");

        ahead.TellStroke(20.10, "bat");
        ahead.TellTouch(20.12, "table");
        Check("a stroke that doesn't come is silent, and the bounce behind it isn't", Take(20.10) == "bat" && !ahead.IsHeardAlready(20.10) && Take(20.12) == "table");

        ahead.TellTouch(30.00, "table");
        ahead.TellTouch(30.08, "net");
        ahead.TellStroke(30.05, "bat");
        ahead.TellTouch(30.11, "table");
        ahead.TellTouch(30.12, "floor");
        taken = TakeAfter(30.045);
        Check("after a stroke nothing is heard of where the ball would have gone", taken == "net table floor ", taken);
        Check("but the bat is, and what was before it", ahead.IsHeardAlready(30.045) && Take(30.00) == "table");
        ahead.TellStroke(40.0, "bat");
        Check("one that nobody knew before still has to be heard", !ahead.IsHeardAlready(40.2));
        for (int i = 0; i < 50; i++)
        {
            ahead.TellTouch(50 + 0.02 * i, "" + i);
        }
        Check("a ball that rattles pushes only old ones out", TakeAfter(50.9).Split(' ').Length == 5 && Take(50.5) == "");
        ahead.TellStroke(60, "bat");
        ahead.TellTouch(60, "net");
        ahead.Clear();
        Check("and nothing is left for the next time", Take(60) == "" && !ahead.IsHeardAlready(60));

        int kinds = WiringTests.Calls(WiringTests.Of(typeof(TennisSound), "Hear")).Count(one => one.Name == "TellTouch");
        Check("table, net and floor are all remembered", kinds == 3, $"{kinds}");
    }

    private static void Check(string name, bool ok, string detail = "") => Program.Check("tennis sound: " + name, ok, detail);

    private static double[] Of(TennisNote note)
    {
        byte[] packed = TennisNotes.Make(note);
        var samples = new double[packed.Length / 2];
        for (int i = 0; i < samples.Length; i++)
        {
            samples[i] = BitConverter.ToInt16(packed, 2 * i) / 32768.0;
        }
        return samples;
    }

    /// <summary>How strong one frequency is (Goertzel).</summary>
    private static double Strength(double[] samples, double hertz)
    {
        double turn = 2 * Math.Cos(2 * Math.PI * hertz / TennisNotes.Rate), last = 0, before = 0;
        foreach (double sample in samples)
        {
            double now = sample + turn * last - before;
            before = last;
            last = now;
        }
        return Math.Sqrt(Math.Max(0, last * last + before * before - turn * last * before));
    }

    private static double Highest(double[] samples)
    {
        double best = 0, most = 0;
        for (double hertz = 60; hertz < 8000; hertz += 15)
        {
            double strength = Strength(samples, hertz);
            if (strength > most)
            {
                most = strength;
                best = hertz;
            }
        }
        return best;
    }

    private static void Samples()
    {
        var wanted = new (TennisNote Note, double Seconds, double From, double To)[]
        {
            (TennisNote.BatHard, 0.045, 1100, 1300), (TennisNote.BatHardToo, 0.045, 1100, 1320), (TennisNote.BatSoft, 0.045, 880, 1000),
            (TennisNote.BatSoftToo, 0.045, 880, 1030), (TennisNote.Table, 0.025, 1400, 1600), (TennisNote.TableToo, 0.025, 1400, 1600),
            (TennisNote.TableThree, 0.025, 1400, 1600), (TennisNote.Net, 0.080, 60, 500), (TennisNote.Cord, 0.020, 2400, 2600),
            (TennisNote.Floor, 0.040, 450, 550), (TennisNote.Tone, 0.420, 510, 535),
        };
        string wrong = "";
        foreach ((TennisNote note, double seconds, double from, double to) in wanted)
        {
            double[] samples = Of(note);
            double highest = Highest(samples), length = samples.Length / (double)TennisNotes.Rate;
            wrong += Math.Abs(length - seconds) < 1e-4 && highest >= from && highest <= to ? "" : $" {note}: {length:0.000} s, {highest:0} Hz";
        }
        Check("each has its length and its pitch", wrong == "" && wanted.Length == TennisNotes.Count, wrong);
        bool ok = true;
        foreach (TennisNote note in Enum.GetValues(typeof(TennisNote)))
        {
            double[] samples = Of(note);
            double most = samples.Max(Math.Abs);
            ok &= Math.Abs(samples[0]) < 0.001 && Math.Abs(samples[samples.Length - 1]) < 0.001 && most is > 0.5 and < 0.85;
        }
        Check("none begins or ends with a click, none is cut off", ok);
        double[] net = Of(TennisNote.Net);
        double low = 0, high = 0;
        for (double hertz = 50; hertz < 6000; hertz += 12.5)
        {
            double strength = Strength(net, hertz);
            low += hertz <= 500 ? strength * strength : 0;
            high += hertz > 500 ? strength * strength : 0;
        }
        Check("the net is dull", low > 6 * high, $"{100 * low / (low + high):0} % below 500 Hz");
        Check("a hard stroke is brighter than a soft one", Strength(Of(TennisNote.BatHard), 2310) > 2 * Strength(Of(TennisNote.BatSoft), 2300));
    }

    private static void Choice()
    {
        TennisNote hard = TennisNotes.OfBat(9, 10, 0.2, out float pitch);
        bool ok = hard == TennisNote.BatHard && pitch == 1f && TennisNotes.OfBat(9, 10, 0.7, out _) == TennisNote.BatHardToo;
        Check("a hard stroke", ok);
        Check("a soft one", TennisNotes.OfBat(2, 5, 0.2, out pitch) == TennisNote.BatSoft && pitch == 1f);
        Check("a brushed one is soft and lower", TennisNotes.OfBat(5, 60, 0.2, out pitch) == TennisNote.BatSoft && pitch == 0.85f);
        double before = 0;
        ok = true;
        for (double strength = 0; strength <= 20; strength += 0.5)
        {
            double loud = TennisNotes.Loud(strength);
            ok &= loud >= before && loud is > 0.1 and <= 1.0001;
            before = loud;
        }
        Check("harder is louder", ok && before > 0.99 && TennisNotes.Loud(double.NaN) is > 0f and <= 1f);
        Check("twelve half tones are an octave", Math.Abs(TennisNotes.Higher(12) - 2) < 1e-6 && Math.Abs(TennisNotes.Higher(0) - 1) < 1e-6);
    }

    private static void Clock()
    {
        // The mixer goes in blocks of 1024 samples, and each picture asks at another moment.
        const double Block = 1024.0 / 48000.0;
        var random = new Random(3);
        var clock = new MixerClock();
        Check("the clock isn't known at first", !clock.IsKnown);
        double now = 5, worst = 0;
        for (int i = 0; i < 2000; i++)
        {
            now += 0.009 + 0.004 * random.NextDouble();
            double real = now * 1.00002 + 77; // Two clocks never run quite alike.
            clock.Feed(now, Math.Floor(real / Block) * Block);
            if (i > 60)
            {
                worst = Math.Max(worst, Math.Abs(clock.At(now) - real));
            }
        }
        Check("and then it is right to 3 ms", clock.IsKnown && worst < 0.003, $"{worst * 1000:0.0} ms");
        // The game stood still for two seconds, and the mixer with it.
        double after = 0;
        for (int i = 0; i < 200; i++)
        {
            now += 0.011;
            double real = now + 77 - 2;
            clock.Feed(now, Math.Floor(real / Block) * Block);
            after = i > 60 ? Math.Max(after, Math.Abs(clock.At(now) - real)) : after;
        }
        Check("also after a pause", after < 0.003, $"{after * 1000:0.0} ms");
        clock.Forget();
        Check("until it is forgotten", !clock.IsKnown);
    }
}
