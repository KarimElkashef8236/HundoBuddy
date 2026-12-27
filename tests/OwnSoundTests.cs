using System;
using System.IO;
using System.Linq;
using System.Reflection;
using HundoBuddy.Art;
using HundoBuddy.Pool;

namespace HundoBuddyTests;

/// <summary>The recorded sounds that come with the plugin, and those of the pool table. Nobody listens here: it is all numbers.</summary>
internal static class OwnSoundTests
{
    public static void Run()
    {
        ReadOnce();
        SoundFile file = Recorded();
        Damaged();
        Twice();
        Choice();
        Pool(file);
        PoolChoice();
    }

    private static void Check(string name, bool ok, string detail = "") => Program.Check("own sounds: " + name, ok, detail);

    // ---------- Recorded ----------

    /// <summary>
    /// The game's thread and the one that makes the sounds of the pool may ask for the file at the same moment. It was
    /// unpacked twice then.
    /// </summary>
    private static void ReadOnce()
    {
        var tasks = new System.Threading.Tasks.Task[8];
        using (var gate = new System.Threading.Barrier(tasks.Length))
        {
            var threads = Enumerable.Range(0, tasks.Length).Select(i => new System.Threading.Thread(() =>
            {
                gate.SignalAndWait();
                tasks[i] = SoundStock.Reading();
            })).ToArray();
            Array.ForEach(threads, one => one.Start());
            Array.ForEach(threads, one => one.Join());
        }
        // Eight threads don't always meet. So nothing but the one that may be asked from anywhere holds the reading.
        FieldInfo[] held = typeof(SoundStock).GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
            .Where(field => field.FieldType.ToString().Contains(nameof(SoundFile)) && !field.Name.Contains("<")).ToArray();
        bool isLazy = held.Length == 1 && held[0].IsInitOnly && held[0].FieldType == typeof(Lazy<System.Threading.Tasks.Task<SoundFile>>);
        Check("whoever asks for the recorded sounds first, they are read only once", tasks.All(one => one != null && one == tasks[0]) && isLazy,
            $"{tasks.Distinct().Count()} times, held by {string.Join(" ", held.Select(field => field.Name))}");
    }

    private static SoundFile Recorded()
    {
        SoundFile file = SoundFile.Load(); // Fails when one sample is another than the one that was packed.
        string[] wanted = typeof(SoundStock).GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
            .Where(field => field.IsLiteral && field.FieldType == typeof(string)).Select(field => (string)field.GetRawConstantValue()).ToArray();
        string[] there = file.Kinds.Select(kind => kind.Name).ToArray();
        Check("what the code asks for is in the file, and nothing else", wanted.OrderBy(n => n).SequenceEqual(there.OrderBy(n => n)), string.Join(", ", there));
        string wrong = "";
        foreach (SoundFile.Kind kind in file.Kinds)
        {
            foreach (float[] one in kind.Versions)
            {
                float most = one.Max(Math.Abs), end = one.Skip(one.Length - 24).Max(Math.Abs);
                double mean = Math.Abs(one.Average()), seconds = one.Length / (double)SoundFile.Rate;
                bool isRight = one[0] == 0f && end < 0.0005f && most is > 0.02f and < 0.95f && mean < 0.0005 && seconds is > 0.05 and < 2.5;
                wrong += isRight ? "" : $" {kind.Name}: {one[0]} to {end}, {most:0.00}, {mean:0.0000}, {seconds:0.00} s";
            }
        }
        Check("they begin and end in silence, and none is cut off", wrong == "", wrong);
        Check("what is heard often has at least three versions", file.Kinds.All(kind => kind.Versions.Length >= 3 || kind.Name == SoundStock.Leather));
        double Loud(string name) => SoundMaking.Loudness(Array.ConvertAll(file.Find(name).Versions[0], x => (double)x), out _);
        Check("a stop is heavier than a notch, a notch than a knob", Loud(SoundStock.Stop) > 1.3 * Loud(SoundStock.Detent) && Loud(SoundStock.Detent) > 1.3 * Loud(SoundStock.Knob),
            $"{Loud(SoundStock.Stop):0.000} {Loud(SoundStock.Detent):0.000} {Loud(SoundStock.Knob):0.000}");
        return file;
    }

    private static void Damaged()
    {
        byte[] good;
        using (Stream stream = typeof(SoundFile).Assembly.GetManifestResourceStream("HundoBuddy.sounds.hbs"))
        using (var copy = new MemoryStream())
        {
            stream.CopyTo(copy);
            good = copy.ToArray();
        }
        Check("the file is small", good.Length < 900 * 1024, $"{good.Length / 1024} KB");
        bool Fails(byte[] data)
        {
            try
            {
                SoundFile.Read(new MemoryStream(data));
                return false;
            }
            catch (Exception e) when (e is InvalidDataException or EndOfStreamException)
            {
                return true;
            }
        }
        var other = (byte[])good.Clone();
        other[0] = (byte)'X';
        Check("another file isn't read", Fails(other) && !Fails(good));
        Check("nor one that ends too early", Fails(good.Take(good.Length / 2).ToArray()));
        int noticed = 0;
        for (int i = 1; i <= 8; i++)
        {
            other = (byte[])good.Clone();
            other[good.Length * i / 9] ^= 0x10;
            noticed += Fails(other) ? 1 : 0;
        }
        Check("a wrong bit is noticed", noticed == 8, $"{noticed} of 8");
    }

    /// <summary>From 24000 samples a second to 48000.</summary>
    private static void Twice()
    {
        double worst = 0;
        foreach (double hertz in new[] { 200.0, 2000.0, 8000.0 })
        {
            float[] made = SoundFile.Doubled(Enumerable.Range(0, 2400).Select(i => (float)Math.Sin(2 * Math.PI * hertz * i / 24000)).ToArray());
            for (int i = 200; i < made.Length - 200; i++)
            {
                worst = Math.Max(worst, Math.Abs(made[i] - Math.Sin(2 * Math.PI * hertz * i / 48000)));
            }
        }
        Check("twice as many samples a second are the same sound", worst < 0.01, $"{worst:0.0000}");
    }

    private static void Choice()
    {
        var random = new Random(5);
        bool ok = true;
        foreach (int count in new[] { 1, 2, 3, 5 })
        {
            var seen = new int[count];
            int last = -1;
            for (int i = 0; i < 3000; i++)
            {
                int next = SoundStock.Another(last, count, random.NextDouble());
                ok &= next >= 0 && next < count && (count == 1 || next != last);
                seen[next]++;
                last = next;
            }
            ok &= seen.Min() > 3000 / count * 0.85;
        }
        Check("never the same one twice in a row, and all equally often", ok && SoundStock.Another(4, 5, 1.0) == 3 && SoundStock.Another(-1, 5, 1.0) == 4);
        Check("the game's two volumes can still be asked for", EffectsGroup.Resolve());
        // Played before they are ready, or without a game: nothing happens.
        SoundStock.Play(SoundStock.Bell, default);
        Check("nothing is played before they are ready", !SoundStock.IsReady);
    }

    // ---------- Pool ----------

    private static double[] Of(byte[] packed) => Enumerable.Range(0, packed.Length / 2).Select(i => BitConverter.ToInt16(packed, 2 * i) / 32767.0).ToArray();

    /// <summary>The middle of all tones, each counted by its strength.</summary>
    private static double Centre(double[] samples)
    {
        double all = 0, sum = 0;
        for (double hertz = 60; hertz < 12000; hertz *= 1.02)
        {
            double along = 0, across = 0, turn = 2 * Math.PI * hertz / PoolBank.Rate;
            for (int i = 0; i < Math.Min(samples.Length, 4800); i++)
            {
                along += samples[i] * Math.Cos(turn * i);
                across += samples[i] * Math.Sin(turn * i);
            }
            double strength = (along * along + across * across) * hertz; // The steps get wider as it gets higher.
            all += strength;
            sum += strength * hertz;
        }
        return sum / all;
    }

    private static void Pool(SoundFile file)
    {
        byte[][] made = PoolBank.MakeAll(file);
        string wrong = "";
        double least = double.MaxValue, most = 0;
        for (int i = 0; i < made.Length; i++)
        {
            double[] one = Of(made[i]);
            double loud = SoundMaking.Loudness(one, out double tip);
            least = Math.Min(least, loud);
            most = Math.Max(most, loud);
            bool isRight = tip is > 0.2 and < 0.9 && (PoolBank.Loops(i) || (one[0] == 0 && Math.Abs(one[one.Length - 1]) < 0.0005));
            wrong += isRight ? "" : $" {i}: {one[0]:0.0000} {one[one.Length - 1]:0.0000} {tip:0.00}";
        }
        Check("pool: none begins or ends with a click, none is cut off", wrong == "" && made.Length == PoolBank.Count, wrong);
        Check("pool: all are equally loud, so that the speed alone decides", most < 1.12 * least, $"{least:0.0000} to {most:0.0000}");
        Check("pool: it goes without the recorded parts, too", PoolBank.MakeAll(null).All(one => one.Length > 1000));

        int loop = Enumerable.Range(0, made.Length).Single(PoolBank.Loops);
        double[] rolls = Of(made[loop]);
        double step = 0;
        for (int i = 1; i < rolls.Length; i++)
        {
            step = Math.Max(step, Math.Abs(rolls[i] - rolls[i - 1]));
        }
        Check("pool: a rolling ball goes round without a seam", Math.Abs(rolls[0] - rolls[rolls.Length - 1]) <= step && Centre(rolls) < 420, $"{Centre(rolls):0} Hz");

        double Middle(float[] samples) => Centre(Array.ConvertAll(samples, x => (double)x));
        double soft = Middle(PoolNotes.BallHit(0.25)), hard = Middle(PoolNotes.BallHit(8)), small = Middle(PoolNotes.BallHit(8, 1, 0.02625));
        double tipped = Middle(PoolNotes.TipHit(1.5, false)), slipped = Middle(PoolNotes.TipHit(1.5, true)), rail = Middle(PoolNotes.Cushion(2));
        Check("pool: hard clicks are a little brighter, smaller balls higher", soft is > 1700 and < 2200 && hard > 1.1 * soft && hard < 1.5 * soft && small > 1.04 * hard,
            $"{soft:0}, {hard:0}, {small:0} Hz");
        Check("pool: ball, tip and cushion can be told apart, and a tip that slips", rail < 450 && tipped > 1.6 * rail && tipped < 0.75 * hard && slipped > 1.8 * tipped,
            $"{rail:0}, {tipped:0}, {hard:0}, {slipped:0} Hz");
    }

    private static void PoolChoice()
    {
        bool ok = true;
        var taken = new bool[PoolBank.Count];
        foreach (PoolNote note in Enum.GetValues(typeof(PoolNote)))
        {
            double before = 0;
            for (double speed = 0.02; speed < 30; speed *= 1.01)
            {
                PoolSound one = PoolBank.Pick(note, speed), next = PoolBank.Pick(note, speed);
                ok &= one.Number >= 0 && one.Number < PoolBank.Count && one.Loud >= before && one.Loud is > 0f and <= 1.3f && one.Pitch is > 0.95f and < 1.05f;
                ok &= note == PoolNote.Roll || one.Number != next.Number;
                before = one.Loud;
                taken[one.Number] = taken[next.Number] = true;
            }
        }
        Check("pool: every sound is used, never one twice in a row, and faster is louder", ok && taken.All(one => one), $"{taken.Count(one => one)} of {taken.Length}");
        double squeezed = 20 * Math.Log10(PoolBank.Pick(PoolNote.Ball, 8).Loud / PoolBank.Pick(PoolNote.Ball, 0.25).Loud);
        Check("pool: from the softest click to a break it is 20 dB", Math.Abs(squeezed - 20) < 0.5, $"{squeezed:0.0} dB");
        float small = PoolBank.Pick(PoolNote.Ball, 2, 0.02625).Pitch;
        Check("pool: snooker balls sound higher", small is > 1.06f and < 1.12f, $"{small:0.000}");
        PoolSound still = PoolBank.Rolling(0), slow = PoolBank.Rolling(0.3), fast = PoolBank.Rolling(3);
        Check("pool: a ball that lies still is silent, a fast one is louder and higher", still.Loud == 0f && slow.Loud > 0f && fast.Loud > 3 * slow.Loud && fast.Pitch > slow.Pitch);
        Check("pool: what isn't a number is silent", PoolBank.Pick(PoolNote.Ball, double.NaN).Loud == 0f && PoolBank.Rolling(double.NaN).Loud == 0f);
        int collected = GC.CollectionCount(0);
        float sum = 0;
        for (int i = 0; i < 1000000; i++)
        {
            sum += PoolBank.Pick(PoolNote.Ball, i % 9).Loud;
        }
        Check("pool: choosing makes no garbage", GC.CollectionCount(0) == collected && sum > 0);
    }
}
