using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using HundoBuddy.Pool;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests.Pool;

/// <summary>
/// The physics gives the same bits as on the day on which the shots in trace.txt were written down. If one bit differs,
/// two PCs may play two different shots, or somebody has changed the physics: then look at every other test of it first,
/// and write the file anew by running the tests once with the variable HB_POOL_TRACE set to its path.
/// </summary>
internal static class PoolPhysicsTests
{
    private const int Longest = 60000; // Ticks.

    /// <summary>One shot as it is written down: the start, the way of the cue, and all that came out.</summary>
    private sealed class Shot
    {
        public TableBody Body;
        public readonly List<double[]> Balls = new(), Cue = new(), End = new(), Notes = new();
        public int Ticks, Touches;
        /// <summary>The lines of the start, to write them again.</summary>
        public readonly List<string> Lines = new();
    }

    public static void Run()
    {
        List<Shot> shots = Read(PoolTests.Data("trace.txt"));
        string path = Environment.GetEnvironmentVariable("HB_POOL_TRACE");
        if (!string.IsNullOrEmpty(path))
        {
            Write(shots, path);
            return;
        }
        int same = 0, contacts = 0;
        string first = "";
        foreach (Shot shot in shots)
        {
            string difference = Difference(shot, ref contacts);
            same += difference == null ? 1 : 0;
            first = first.Length == 0 && difference != null ? difference : first;
        }
        Check("pool: every shot that is written down comes out the same, bit for bit", same == shots.Count && same > 0, $"{same} of {shots.Count}, {contacts} contacts {first}");
    }

    private static PoolSim Play(Shot shot, out PoolBall[] balls, out CueStick stick)
    {
        balls = new PoolBall[shot.Balls.Count];
        for (int i = 0; i < balls.Length; i++)
        {
            double[] d = shot.Balls[i];
            balls[i] = new PoolBall
            {
                Id = i, Mode = (BallMode)(int)d[0], x = d[1], y = d[2], z = d[3], vx = d[4], vy = d[5], vz = d[6], wx = d[7], wy = d[8], wz = d[9],
            };
        }
        stick = new CueStick(512);
        stick.Clear();
        if (shot.Cue.Count > 0)
        {
            double[] c = shot.Cue[0];
            (stick.M, stick.me, stick.e, stick.rt, stick.mu, stick.cosMax, stick.k, stick.a) = (c[0], c[1], c[2], c[3], c[4], c[5], c[6], c[7]);
            for (int i = 1; i < shot.Cue.Count; i++)
            {
                stick.SampleRaw(shot.Cue[i]);
            }
        }
        var sim = new PoolSim(shot.Body);
        sim.Start(balls, shot.Cue.Count > 0 ? stick : null);
        while (sim.Tick < Longest && sim.Step())
        {
        }
        return sim;
    }

    private static string Difference(Shot shot, ref int contacts)
    {
        PoolSim sim = Play(shot, out PoolBall[] balls, out CueStick stick);
        if (sim.Tick != shot.Ticks || sim.NoteCount != shot.Notes.Count || (shot.Cue.Count > 0 && stick.Touches != shot.Touches))
        {
            return $"{sim.Tick} ticks and {sim.NoteCount} contacts instead of {shot.Ticks} and {shot.Notes.Count}";
        }
        for (int i = 0; i < balls.Length; i++)
        {
            double[] d = shot.End[i];
            PoolBall ball = balls[i];
            if ((int)ball.Mode != (int)d[0] || ball.Pocket != (int)d[1] || !Same(ball.x, d[2]) || !Same(ball.y, d[3]) || !Same(ball.z, d[4]))
            {
                return $"ball {i} ends elsewhere";
            }
        }
        for (int i = 0; i < sim.NoteCount; i++)
        {
            double[] d = shot.Notes[i];
            ShotNote note = sim.Notes[i];
            if ((int)note.Kind != (int)d[0] || note.A != (int)d[1] || note.B != (int)d[2] || !Same(note.Time, d[3]) || !Same(note.Speed, d[4])
                || !Same(note.At.x, d[5]) || !Same(note.At.y, d[6]) || !Same(note.At.z, d[7]) || note.Rail != (int)d[8] || note.IsJaw != d[9] > 0)
            {
                return $"contact {i} is another one";
            }
            contacts++;
        }
        return null;
    }

    /// <summary>The same starts with what comes out today.</summary>
    private static void Write(List<Shot> shots, string path)
    {
        using var file = new StreamWriter(path) { NewLine = "\r\n" };
        foreach (Shot shot in shots)
        {
            PoolSim sim = Play(shot, out PoolBall[] balls, out CueStick stick);
            foreach (string line in shot.Lines)
            {
                file.WriteLine(line);
            }
            file.WriteLine($"ticks {sim.Tick} {stick.Touches}");
            foreach (PoolBall ball in balls)
            {
                file.WriteLine($"end {(int)ball.Mode} {ball.Pocket} {Hex(ball.x)} {Hex(ball.y)} {Hex(ball.z)}");
            }
            for (int i = 0; i < sim.NoteCount; i++)
            {
                ShotNote note = sim.Notes[i];
                file.WriteLine($"note {(int)note.Kind} {note.A} {note.B} {Hex(note.Time)} {Hex(note.Speed)} {Hex(note.At.x)} {Hex(note.At.y)} {Hex(note.At.z)} {Hex(note.Rail)} {Hex(note.IsJaw ? 1 : 0)}");
            }
        }
    }

    private static string Hex(double value) => BitConverter.DoubleToInt64Bits(value).ToString("x16", CultureInfo.InvariantCulture);

    private static bool Same(double a, double b) => BitConverter.DoubleToInt64Bits(a) == BitConverter.DoubleToInt64Bits(b);

    private static List<Shot> Read(TextReader file)
    {
        var shots = new List<Shot>();
        Shot shot = null;
        for (string line = file.ReadLine(); line != null; line = file.ReadLine())
        {
            string[] words = line.Split(' ');
            switch (words[0])
            {
                case "shot":
                    shot = new Shot();
                    for (string next = line; next != "end"; next = file.ReadLine())
                    {
                        shot.Lines.Add(next);
                    }
                    shot.Lines.Add("end");
                    shot.Body = TableBody.Read(new StringReader(string.Join("\n", shot.Lines.GetRange(1, shot.Lines.Count - 1))));
                    shots.Add(shot);
                    break;
                case "ball":
                    shot.Lines.Add(line);
                    shot.Balls.Add(Numbers(words, 1));
                    break;
                case "cue":
                case "at":
                    shot.Lines.Add(line);
                    shot.Cue.Add(Numbers(words, 0));
                    break;
                case "end":
                    shot.End.Add(Numbers(words, 2));
                    break;
                case "note":
                    shot.Notes.Add(Numbers(words, 3));
                    break;
                case "ticks":
                    shot.Ticks = int.Parse(words[1], CultureInfo.InvariantCulture);
                    shot.Touches = int.Parse(words[2], CultureInfo.InvariantCulture);
                    break;
            }
        }
        return shots;
    }

    /// <param name="plain">So many of them are written as whole numbers, the rest as the bits of a double.</param>
    private static double[] Numbers(string[] words, int plain)
    {
        var numbers = new double[words.Length - 1];
        for (int i = 0; i < numbers.Length; i++)
        {
            numbers[i] = i < plain ? int.Parse(words[i + 1], CultureInfo.InvariantCulture) : TableBody.Bits(words[i + 1]);
        }
        return numbers;
    }
}
