using System;
using System.Collections.Generic;
using System.Linq;
using HundoBuddy.Art;
using HundoBuddy.Tennis;
using UnityEngine;

namespace HundoBuddyTests.Tennis;

/// <summary>The ball machine that one sees. It shows what the machine does, and must never change it.</summary>
internal static class MachineLookTests
{
    private const float FloorUnderTop = 0.76f, MostTurned = 27f; // Metres, and degrees.

    private static readonly MachineProgram[] Programs = { MachineProgram.Easy, MachineProgram.Topspin, MachineProgram.Backspin, MachineProgram.Mixed };

    private static void Check(string name, bool ok, string detail = "") => Program.Check("ball machine: " + name, ok, detail);

    public static void Run()
    {
        SameBalls();
        Announced();
        Lamp();
        Moves();
        Model();
    }

    private static FrameInput Frame(double shown, Side me, bool isReady = true) => new()
    {
        Now = shown, Shown = shown, Rate = 90, IsReady = isReady,
        Bat = new RawBat { Place = new V3(Sides.Sign(me) * 1.5, 3.0, 0.25), Way = Rot.None, IsValid = true }, // Far beside every ball.
    };

    /// <summary>
    /// The numbers are from the machine before it had a look: a whole series with a pause, and pictures that come when they
    /// like. Every place and every spin of the ball in every picture is in them. No bat is in the way, because how a bat
    /// strikes isn't the machine's business.
    /// </summary>
    private static void SameBalls()
    {
        double[] before = { -3352.55597023612, 2263.79654552471, -5330.59061193955, 3293.07317852990, 2501.48903032241, -3041.55260053022, -1447.66656924864, 189.800512984634 };
        int i = 0;
        string wrong = "";
        foreach (MachineProgram program in Programs)
        {
            foreach (Side me in new[] { Side.A, Side.B })
            {
                var machine = new Machine(program, me, HelpLevel.ALittle, BatKind.AllRound, 77);
                var chance = new System.Random(5);
                double sum = 0;
                for (double shown = 10; shown < 75 && !machine.IsOver; shown += chance.NextDouble() * 0.02 + 0.001)
                {
                    machine.Frame(Frame(shown, me, isReady: !(shown > 20 && shown < 23.3)));
                    while (machine.TryNews(out _))
                    {
                        // Only the ball counts here.
                    }
                    Picture seen = machine.Picture;
                    sum += seen.Ball.y + seen.Ball.z + seen.BallSpin.y * 0.01;
                }
                wrong += Math.Abs(sum - before[i++]) < 1e-4 ? "" : $"{program} {me}: {sum:R} ";
            }
        }
        Check("every ball flies as it did before one could see the machine", wrong == "", wrong);
    }

    /// <summary>What it says of the next ball has to be true, because the head turns to it and the lamp waits for it.</summary>
    private static void Announced()
    {
        int thrown = 0, wrong = 0;
        float steep = 0f, aside = 0f, off = 0f;
        foreach (MachineProgram program in Programs)
        {
            foreach (Side me in new[] { Side.A, Side.B })
            {
                var machine = new Machine(program, me, HelpLevel.Off, BatKind.AllRound, 3);
                Quaternion stands = MachineSums.Stands(me);
                bool wasNext = machine.HasNext;
                for (double shown = 10; shown < 70; shown += 1 / 90.0)
                {
                    Launch next = machine.NextBall;
                    double at = machine.NextAt;
                    int fed = machine.Fed;
                    machine.Frame(Frame(shown, me));
                    if (machine.Fed == fed)
                    {
                        continue;
                    }
                    thrown++;
                    if (fed > 0)
                    {
                        wrong += machine.ThrownAt == at && at <= shown && at > shown - 0.02 ? 0 : 1;
                    }
                    Picture seen = machine.Picture;
                    wrong += (seen.BallSpeed - next.V).Len < 0.5 && (seen.Ball - machine.Mouth).Len < 0.3 && (next.P - machine.Mouth).Len < 1e-9 ? 0 : 1;
                    Vector2 aim = MachineSums.AimOf(next.V, me);
                    Vector3 head = stands * MachineSums.ToSide(aim.x) * MachineSums.Up(aim.y) * Vector3.forward;
                    off = Math.Max(off, (head - TennisAxes.ToTable(next.V).normalized).magnitude);
                    aside = Math.Max(aside, Math.Abs(aim.x) * Mathf.Rad2Deg);
                    steep = Math.Max(steep, Math.Abs(aim.y) * Mathf.Rad2Deg);
                }
                wrong += wasNext && !machine.HasNext && machine.Fed == Machine.Series ? 0 : 1;
            }
        }
        Check("it knows its next ball and when that comes", thrown == Programs.Length * 2 * Machine.Series && wrong == 0, $"{thrown} balls, {wrong} wrong");
        Check("the head points along the way of the ball", off < 1e-4f, $"{off:0.0e0}");
        Check("and never has to turn farther than its fork allows", aside < MostTurned && steep < MostTurned, $"{aside:0} degrees aside, {steep:0} up");
    }

    private static void Lamp()
    {
        Color off = MachineSums.Lamp(2.0, 0.5), soon = MachineSums.Lamp(0.3, 2.2), thrown = MachineSums.Lamp(2.45, 0.05), over = MachineSums.Lamp(double.PositiveInfinity, double.PositiveInfinity);
        Check("the lamp is dark while nothing happens", off.a == 0f && over.a == 0f && Math.Max(off.r, off.g) < 0.2f);
        Check("amber from half a second before the throw", MachineSums.LampBefore == 0.5f && MachineSums.Lamp(0.51, 2).a == 0f && soon.a == 1f && soon.r > 0.9f && soon.g > 0.4f && soon.g < 0.75f && soon.b < 0.3f);
        Check("green at the throw", thrown.a > 0.8f && thrown.g > 0.8f && thrown.r < 0.4f && MachineSums.Lamp(2.5, 0.0).a == 1f);
        Check("and out well before the next one", MachineSums.FlashFor < TennisNumbers.MachineEvery - MachineSums.LampBefore);
        Check("the head stands still before the lamp says now", MachineSums.TurnsAfter + MachineSums.TurnsFor < TennisNumbers.MachineEvery - MachineSums.LampBefore
            && MachineSums.Turned(0.0) == 0f && MachineSums.Turned(TennisNumbers.MachineEvery - MachineSums.LampBefore) == 1f && MachineSums.Turned(double.PositiveInfinity) == 1f);
    }

    private static void Moves()
    {
        // The side of a wheel that touches the ball goes the way of the ball.
        Vector3 top = MachineSums.Wheel(true, 0.02f) * Vector3.down, low = MachineSums.Wheel(false, 0.02f) * Vector3.up;
        Check("both wheels push the ball out", top.z > 0.1f && low.z > 0.1f, $"{top.z:0.00} {low.z:0.00}");
        Check("the hopper empties with the series", new[] { 20, 17, 16, 5, 4, 1, 0 }.Select(MachineSums.Layers).SequenceEqual(new[] { 5, 5, 4, 2, 1, 1, 0 })
            && MachineSums.Layers(Machine.Series) == MachineLook.Layers);
        Vector3 a = MachineSums.Stands(Side.A) * Vector3.forward, b = MachineSums.Stands(Side.B) * Vector3.forward;
        Check("it looks at the one who practises", a.z * Sides.Sign(Side.A) > 0.99 && b.z * Sides.Sign(Side.B) > 0.99);
    }

    private static void Model()
    {
        var parts = new Parts(MachineLook.Model);
        string[] layers = Enumerable.Range(1, MachineLook.Layers).Select(i => MachineLook.Layer + i).ToArray();
        Check("the model has every part", parts.Has(MachineLook.Part, MachineLook.Fork, MachineLook.Head, MachineLook.Lamp, MachineLook.Halo, MachineLook.Glass, MachineLook.Stand, MachineLook.Shade) && parts.Has(MachineLook.Wheels)
            && parts.Has(layers));
        // Their turns are set anew in every picture, so in the file they mustn't have one.
        Check("what turns is straight in the file", new[] { MachineLook.Part, MachineLook.Fork, MachineLook.Head }.Concat(MachineLook.Wheels).All(name =>
            Quaternion.Dot(parts.Of(name).Turn, Quaternion.identity) > 0.99999f));
        Check("and it turns about the place where the ball starts", new[] { MachineLook.Part, MachineLook.Fork, MachineLook.Head }.All(name => parts.Of(name).Place == Vector3.zero));
        List<Vector3> all = parts.Corners(MachineLook.Part, name => name != MachineLook.Shade), head = parts.Corners(MachineLook.Head, name => name != MachineLook.Halo);
        float mouth = (float)new Machine(MachineProgram.Easy, Side.A, HelpLevel.Off, BatKind.AllRound, 1).Mouth.z;
        Check("it stands on the floor", Math.Abs(all.Min(at => at.y) + mouth + FloorUnderTop) < 0.002f, $"{all.Min(at => at.y) + mouth:0.000}");
        Check("and clear of the table", 1.60f - all.Max(at => at.z) > (float)Ball.HalfLength, $"{all.Max(at => at.z):0.000}");
        OnTheFloor(parts);
        // The ball leaves along the head's z. The fork doesn't turn up with it, so nothing of that may be in the way either.
        float radius = (float)Ball.R;
        List<Vector3> arms = parts.Corners("MachineArms");
        Check("the ball fits into its muzzle, and its way out is free", head.All(at => new Vector2(at.x, at.y).magnitude > radius - 0.0005f || at.z < -radius)
            && head.Max(at => at.z) < 0.03f && arms.All(at => Math.Abs(at.x) > 0.07f || at.y < -0.12f), $"{head.Max(at => at.z):0.000}");
        // Its axle goes from the one arm to the other, so there they touch.
        float room = 9f;
        List<Vector3> body = parts.Triangles("MachineBody"), fork = parts.Triangles("MachineArms"), post = parts.Triangles(MachineLook.Stand), corners = parts.Corners("MachineBody").Where(IsOffAxle).ToList();
        foreach (float up in new[] { 0f, 9f, 18f, 21f, 24f, MostTurned })
        {
            Quaternion turn = MachineSums.Up(up * Mathf.Deg2Rad), back = BatGrip.Back(turn);
            room = Parts.ToTriangles(body, arms.Where(IsOffAxle).Select(at => back * at), room);
            room = Parts.ToTriangles(fork, corners.Select(at => turn * at), room);
            room = Parts.ToTriangles(post, corners.Select(at => turn * at - parts.Of(MachineLook.Stand).Place), room);
        }
        Check("the head turns without going through its fork", room > 0.001f, $"{room * 1000:0.0} mm");
        Check("the muzzle is around the ball", head.Count(at => new Vector2(at.x, at.y).magnitude is > 0.018f and < 0.036f && Math.Abs(at.z) < 0.03f) > 20);
        List<Vector3> glass = parts.Corners(MachineLook.Glass);
        bool isInside = layers.All(layer => parts.Under(MachineLook.Head).Any(i => parts.File.Nodes[i].Name == layer) && parts.Corners(MachineLook.Head, name => name == layer).All(at =>
            at.y > glass.Min(g => g.y) - 0.025f && at.y < glass.Max(g => g.y) && at.x > glass.Min(g => g.x) && at.x < glass.Max(g => g.x) && at.z > glass.Min(g => g.z) && at.z < glass.Max(g => g.z)));
        Check("the balls lie in the glass", isInside);
        Check("it is light enough", parts.Triangles(MachineLook.Part).Count / 3 < 9000, $"{parts.Triangles(MachineLook.Part).Count / 3}");
    }

    /// <summary>The stand is raised onto a carpet by itself, so its shade hangs on it. And nothing of it may float beside it.</summary>
    private static void OnTheFloor(Parts parts)
    {
        ModelFile.Node stand = parts.Of(MachineLook.Stand), shade = parts.Of(MachineLook.Shade);
        ModelFile.Shape shape = parts.File.Shapes[shade.Shape];
        List<Vector3> dim = parts.Corners(MachineLook.Shade), foot = parts.Corners(MachineLook.Stand, name => name == MachineLook.Stand).Where(at => at.y < 0.03f).ToList();
        float wide = foot.Max(at => new Vector2(at.x, at.z).magnitude);
        Check("its shade lies right on the floor under the stand", ReferenceEquals(parts.File.Nodes[shade.Parent], stand) && dim.All(at => at.y is > 0.002f and < 0.004f)
            && Math.Abs(foot.Min(at => at.y)) < 1e-4f);
        bool isSoft = true;
        for (int i = 0; i < dim.Count; i++)
        {
            float far = new Vector2(dim[i].x, dim[i].z).magnitude;
            Color32 tint = shape.Tints[i];
            isSoft &= tint.r + tint.g + tint.b == 0 && (far < wide ? tint.a > 120 : far > 0.40f ? tint.a == 0 : tint.a < 120);
        }
        Check("dark where the foot begins, and gone before one could see its edge", isSoft && dim.Max(at => new Vector2(at.x, at.z).magnitude) > wide + 0.15f, $"the foot is {wide * 100:0} cm wide");
        int[] corners = shape.Parts.SelectMany(part => part).ToArray();
        bool isUp = Enumerable.Range(0, corners.Length / 3).All(i => Vector3.Cross(dim[corners[i * 3 + 1]] - dim[corners[i * 3]], dim[corners[i * 3 + 2]] - dim[corners[i * 3]]).y > 0f);
        Check("and it is seen from above", isUp);
        // Raised by the carpet it still ends below the fork, and it is in the hub either way.
        float top = parts.Corners(MachineLook.Stand).Max(at => at.y) + stand.Place.y, carpet = CourtSums.OnFloor(Vector3.zero, isInRoom: true).y;
        List<Vector3> arms = parts.Corners("MachineArms");
        float bow = arms.Where(at => Math.Abs(at.x) > 0.045f).Min(at => at.y);
        Check("on the carpet of the games room its post goes a little farther into the fork", carpet > 0.005f && top > arms.Min(at => at.y) && top + carpet < bow, $"{top:0.000} + {carpet:0.0000}, {bow:0.000}");
        List<List<Vector3>> pieces = Pieces(parts, MachineLook.Stand);
        int loose = pieces.Count(piece => !pieces.Any(other => !ReferenceEquals(other, piece) && (IsAt(piece, other) || IsAt(other, piece))));
        Check("no piece of the stand floats in the air", pieces.Count >= 6 && loose == 0, $"{loose} of {pieces.Count} pieces");
    }

    /// <summary>The triangles of one part, by what hangs together.</summary>
    private static List<List<Vector3>> Pieces(Parts parts, string name)
    {
        ModelFile.Shape shape = parts.File.Shapes[parts.Of(name).Shape];
        var first = new Dictionary<(int, int, int), int>(); // Two corners in one place are one.
        int[] same = shape.Places.Select((at, i) =>
        {
            var key = ((int)Math.Round(at.x * 2e4), (int)Math.Round(at.y * 2e4), (int)Math.Round(at.z * 2e4));
            return first.TryGetValue(key, out int known) ? known : first[key] = i;
        }).ToArray(), of = Enumerable.Range(0, same.Length).ToArray();
        int Top(int i)
        {
            while (of[i] != i)
            {
                i = of[i] = of[of[i]];
            }
            return i;
        }
        int[] corners = shape.Parts.SelectMany(part => part).ToArray();
        for (int i = 0; i < corners.Length; i += 3)
        {
            int a = Top(same[corners[i]]);
            of[Top(same[corners[i + 1]])] = a;
            of[Top(same[corners[i + 2]])] = Top(a);
        }
        return Enumerable.Range(0, corners.Length / 3).GroupBy(i => Top(same[corners[i * 3]]))
            .Select(piece => piece.SelectMany(i => new[] { shape.Places[corners[i * 3]], shape.Places[corners[i * 3 + 1]], shape.Places[corners[i * 3 + 2]] }).ToList()).ToList();
    }

    /// <summary>An edge of one piece comes to the triangles of another, or as near as makes no difference.</summary>
    private static bool IsAt(List<Vector3> one, List<Vector3> other)
    {
        const float near = 0.002f;
        Vector3 low = other.Aggregate(Vector3.Min) - Vector3.one * near, high = other.Aggregate(Vector3.Max) + Vector3.one * near;
        return Along(one).Any(at => Vector3.Max(at, low) == at && Vector3.Min(at, high) == at && Parts.ToTriangles(other, at, near) < near);
    }

    /// <summary>Places on the edges of triangles, a few millimetres from each other.</summary>
    private static IEnumerable<Vector3> Along(List<Vector3> all)
    {
        for (int i = 0; i < all.Count; i++)
        {
            Vector3 from = all[i], to = all[i % 3 == 2 ? i - 2 : i + 1];
            int steps = 1 + (int)((to - from).magnitude / 0.006f);
            for (int k = 0; k < steps; k++)
            {
                yield return from + (to - from) * ((float)k / steps);
            }
        }
    }

    private static bool IsOffAxle(Vector3 at) => new Vector2(at.y, at.z).magnitude > 0.03f;
}
