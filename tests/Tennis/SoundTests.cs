using System;
using System.Linq;
using HundoBuddy.Art;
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

    private static double[] Of(int sound)
    {
        byte[] packed = TennisNotes.Make(sound);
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

    /// <summary>Strength of all that lies between two pitches, in steps that suit sounds of a tenth of a second.</summary>
    private static double Between(double[] samples, double from, double to)
    {
        double sum = 0;
        for (double hertz = from; hertz < to; hertz += 12.5)
        {
            double strength = Strength(samples, hertz);
            sum += strength * strength;
        }
        return sum;
    }

    /// <summary>The middle of all tones, each counted by its strength.</summary>
    private static double Centre(double[] samples)
    {
        double all = 0, sum = 0;
        for (double hertz = 60; hertz < 8000; hertz += 20)
        {
            double strength = Strength(samples, hertz);
            all += strength * strength;
            sum += strength * strength * hertz;
        }
        return sum / all;
    }

    /// <summary>Of the whole sound, the share that is still to come after so many seconds.</summary>
    private static double Left(double[] samples, double seconds) =>
        samples.Skip((int)(seconds * TennisNotes.Rate)).Sum(x => x * x) / samples.Sum(x => x * x);

    private static int Bat(double strength, double ring = 0, double brush = 0, bool isRim = false, BatKind bat = BatKind.AllRound, double chance = 0.2) =>
        TennisNotes.OfBat(strength, ring, brush, isRim, bat, chance, out _, out _);

    private static void Samples()
    {
        double[][] all = Enumerable.Range(0, TennisNotes.Count).Select(Of).ToArray();
        TennisNote[] notes = all.Select((_, i) => TennisNotes.Of(i, out int _, out int _)).ToArray();
        string wrong = "";
        double least = double.MaxValue, loudest = 0;
        for (int i = 0; i < all.Length; i++)
        {
            double loud = SoundMaking.Loudness(all[i], out double tip), last = Math.Abs(all[i][all[i].Length - 1]);
            wrong += ((Math.Abs(all[i][0]) < 0.001 && last < 0.001) || notes[i] == TennisNote.Roll) && tip is > 0.4 and < 0.9 ? "" : $" {notes[i]} {i}: {all[i][0]:0.000} {last:0.000} {tip:0.00}";
            if (notes[i] is not (TennisNote.Net or TennisNote.Tone))
            {
                least = Math.Min(least, loud);
                loudest = Math.Max(loudest, loud);
            }
        }
        Check("none begins or ends with a click, none is cut off", wrong == "", wrong);
        Check("all hits are equally loud, so that the speed alone decides", loudest < 1.1 * least, $"{least:0.0000} to {loudest:0.0000}");

        // The one that goes on without an end: from its last sample to its first is a step like any other.
        double[] roll = Of(TennisNotes.Pick(TennisNote.Roll, 0, 0));
        double step = Enumerable.Range(1, roll.Length - 1).Max(i => Math.Abs(roll[i] - roll[i - 1])), again = Math.Abs(roll[0] - roll[roll.Length - 1]);
        double[] parts = Enumerable.Range(0, 6).Select(k => Math.Sqrt(roll.Skip(k * roll.Length / 6).Take(roll.Length / 6).Average(x => x * x))).ToArray();
        Check("the rolling ball goes round without a click or a swell", again <= step && parts.Max() < 1.5 * parts.Min() && Centre(roll) is > 250 and < 1200,
            $"{again:0.000} of {step:0.000}, {parts.Min():0.000} to {parts.Max():0.000}, {Centre(roll):0} Hz");
        double wood = Centre(Of(TennisNotes.Pick(TennisNote.Knock, 0, 0))), board = Centre(Of(TennisNotes.OfTable(4, 0)));
        Check("the blade on the table is lower than the ball there", wood < 0.75 * board, $"{wood:0} and {board:0} Hz");

        // Shares of the energy in dB, as measured on a recorded game: 13 hits of the bat and 18 of the table.
        double[] edges = { 400, 630, 1000, 1600, 2500, 4000 };
        double Off(TennisNote note, double[] recorded, out string made)
        {
            double[][] these = all.Where((_, i) => notes[i] == note).ToArray();
            double[] shares = Enumerable.Range(0, 5).Select(k => 10 * Math.Log10(these.Average(one => Between(one, edges[k], edges[k + 1]) / Between(one, 60, 8000)))).ToArray();
            made = string.Join(" ", shares.Select(x => x.ToString("0")));
            return shares.Zip(recorded, (a, b) => Math.Abs(a - b)).Average();
        }
        double bat = Off(TennisNote.Bat, new double[] { -8, -5, -6, -12, -21 }, out string batMade), table = Off(TennisNote.Table, new double[] { -19, -7, -4, -7, -16 }, out string tableMade);
        Check("bat and table have the tones of recorded ones", bat < 2.5 && table < 3.0, $"bat {batMade}, {bat:0.0} dB off; table {tableMade}, {table:0.0} dB off");
        double[] middle = Of(Bat(6));
        double first = 0, second = 0;
        for (double hertz = 300; hertz < 4000; hertz += 10)
        {
            double strength = Strength(middle, hertz);
            bool isTop = strength > Strength(middle, hertz - 10) && strength > Strength(middle, hertz + 10);
            second = !isTop ? second : strength > first ? first : Math.Max(second, strength);
            first = isTop ? Math.Max(first, strength) : first;
        }
        Check("no single tone stands out, or it would be a toy", first < 1.7 * second, $"{20 * Math.Log10(first / second):0.0} dB");
        double tick = 10 * Math.Log10(Between(Of(TennisNotes.OfTable(6, 0)), 9000, 13000) / Between(Of(TennisNotes.OfTable(6, 0)), 60, 8000));
        Check("the ball itself ticks above 9 kHz", tick is > -28 and < -12, $"{tick:0} dB");
        double tail = 10 * Math.Log10(Left(middle, 0.05)), later = 10 * Math.Log10(Left(middle, 0.15));
        Check("the hall answers, and not for long", tail is > -22 and < -12 && later < -30, $"{tail:0} dB after 50 ms, {later:0} after 150");

        double[] net = Of(TennisNotes.Pick(TennisNote.Net, 0, 0));
        double low = Between(net, 50, 500), high = Between(net, 500, 6000);
        Check("the net is dull", low > 6 * high, $"{100 * low / (low + high):0} % below 500 Hz");
    }

    private static double Mean(Func<double, int> pick) => new[] { 0.0, 0.99 }.Average(chance => Centre(Of(pick(chance))));

    private static void Choice()
    {
        double soft = Mean(c => Bat(1.5, chance: c)), held = Mean(c => Bat(6, chance: c)), hard = Mean(c => Bat(15, chance: c));
        Check("a hard stroke is brighter than a soft one", hard > 1.15 * soft && held > soft && held < hard, $"{soft:0}, {held:0}, {hard:0} Hz");
        double sweet = Mean(c => Bat(6, 0.2, chance: c)), edge = Mean(c => Bat(6, 1.0, chance: c));
        double sweetLeft = Left(Of(Bat(6, 0.2)), 0.008), edgeLeft = Left(Of(Bat(6, 1.0)), 0.008);
        Check("the edge of the blade is brighter than the sweet spot, and rings longer", edge > 1.12 * sweet && edgeLeft > 1.3 * sweetLeft,
            $"{sweet:0} and {edge:0} Hz, {100 * sweetLeft:0} and {100 * edgeLeft:0} % left after 8 ms");
        bool ok = true;
        for (double speed = 0.5; speed < 25; speed *= 1.1)
        {
            ok &= Bat(speed) == Bat(speed, 0.6) && Bat(speed, 0.21) != Bat(speed) && Bat(speed, 0.99) != Bat(speed);
        }
        Check("when nobody says where it hit, it is the middle of the blade", ok);
        TennisNote Note(int sound) => TennisNotes.Of(sound, out _, out _);
        Check("a brushed ball hisses", Note(Bat(5, 0.6, 0.8)) == TennisNote.Brush && Note(Bat(5, 0.6, 0.3)) == TennisNote.Bat && Note(Bat(5, 1, 1, isRim: true)) == TennisNote.Bat
            && Between(Of(Bat(6.5, 0.6, 0.8)), 2500, 8000) > 3 * Between(Of(Bat(6.5, 0.6)), 2500, 8000));
        // The friend's strokes come without place and share.
        double Brush(double strength, double turns, double ring = 0, double brush = 0) => TennisNotes.BrushOf(strength, turns, ring, brush);
        Check("for the friend, much spin from little impact is brushed", Brush(5, 60) > 0.5 && Brush(5, 10) == 0 && Brush(9, 60) == 0);
        Check("but where the share is known, it counts alone", Brush(5, 60, 0.6) == 0 && Brush(9, 0, 0.2, 0.7) == 0.7 && Brush(9, 0, 0, 0.7) == 0.7 && Brush(9, 0, 0.2, 7) == 1);
        TennisNotes.OfBat(9, 0, 0, false, BatKind.AllRound, 0, out float usual, out float usualLoud);
        int slow = TennisNotes.OfBat(9, 0, 0, false, BatKind.Slow, 0, out float slowPitch, out _);
        Check("the slow bat is duller and lower", slowPitch < 0.95f && usual == 1f && usualLoud == 1f && slow < Bat(9), $"{slowPitch}");
        Smooth();
        TennisNotes.OfBat(9, 0, 0.8, false, BatKind.AllRound, 0, out _, out float brushedLoud);
        TennisNotes.OfBat(9, 0, 0, true, BatKind.AllRound, 0, out float rim, out float rimLoud);
        Check("a brushed one is quieter, the rim is quieter and higher", brushedLoud < 0.75f && rimLoud < 0.9f && rim > 1.1f);
        ok = true;
        var random = new Random(8);
        var used = new bool[TennisNotes.Count];
        for (int i = 0; i < 40000; i++)
        {
            double strength = i % 100 == 0 ? double.NaN : 20 * random.NextDouble(), chance = i % 50 == 0 ? 1.0 : random.NextDouble();
            int[] picked =
            {
                TennisNotes.OfBat(strength, random.NextDouble(), random.NextDouble(), false, (BatKind)random.Next(5), chance, out _, out _),
                TennisNotes.OfTable(strength, chance), TennisNotes.OfFloor(strength, chance), TennisNotes.Pick(TennisNote.Net, 0, chance),
                TennisNotes.Pick(TennisNote.Cord, 0, chance), TennisNotes.Pick(TennisNote.Tone, 0, chance),
                TennisNotes.Pick(TennisNote.Knock, 0, chance), TennisNotes.Pick(TennisNote.Roll, 0, chance),
            };
            ok &= Note(picked[0]) is TennisNote.Bat or TennisNote.Brush && Note(picked[1]) == TennisNote.Table && Note(picked[2]) == TennisNote.Floor
                && Note(picked[3]) == TennisNote.Net && Note(picked[4]) == TennisNote.Cord && Note(picked[5]) == TennisNote.Tone
                && Note(picked[6]) == TennisNote.Knock && Note(picked[7]) == TennisNote.Roll;
            foreach (int one in picked)
            {
                used[one] = true;
            }
        }
        Check("each choice is one of its own kind, and every sound is used", ok && used.All(one => one), $"{used.Count(one => one)} of {used.Length}");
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

    /// <summary>Long pimples and anti: quieter and duller than the usual rubber, and they never hiss. The rim is wood on every bat.</summary>
    private static void Smooth()
    {
        string wrong = "", told = "";
        foreach (BatKind bat in new[] { BatKind.LongPimples, BatKind.Anti })
        {
            foreach (double speed in new[] { 3.0, 6.0, 10.0, 14.0 })
            {
                foreach (double brush in new[] { 0.0, 0.8 })
                {
                    double High(BatKind one, out float loud, out TennisNote note)
                    {
                        int sound = TennisNotes.OfBat(speed, 0.6, brush, false, one, 0.2, out float pitch, out loud);
                        note = TennisNotes.Of(sound, out _, out _);
                        return Centre(Of(sound)) * pitch;
                    }
                    double usual = High(BatKind.AllRound, out float usualLoud, out _), smooth = High(bat, out float loud, out TennisNote note);
                    wrong += loud < 0.85f * usualLoud && note == TennisNote.Bat && (brush > 0.0 || smooth < 0.97 * usual) ? "" : $"{bat} at {speed}, brushed {brush}: {loud:0.00} for {usualLoud:0.00}, {smooth:0} for {usual:0} Hz, {note}; ";
                    told += brush == 0.0 && speed == 6.0 ? $"{bat} {smooth:0} for {usual:0} Hz, {loud:0.00} for {usualLoud:0.00}; " : "";
                }
            }
            int rim = TennisNotes.OfBat(9, 1, 0, true, bat, 0.2, out float pitched, out float rimmed), other = TennisNotes.OfBat(9, 1, 0, true, BatKind.AllRound, 0.2, out float asUsual, out float usualRim);
            wrong += rim == other && pitched == asUsual && rimmed == usualRim ? "" : $"the rim of {bat}; ";
        }
        Check("long pimples and anti are quieter and duller, and never hiss", wrong == "", wrong == "" ? told : wrong);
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
