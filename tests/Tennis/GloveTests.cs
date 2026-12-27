using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HundoBuddy.Art;
using HundoBuddy.Halls;
using HundoBuddy.Tennis;
using UnityEngine;

namespace HundoBuddyTests.Tennis;

/// <summary>
/// The modelled gloves. Each pose stands in for a shape in code, so its zero, its axes and what it holds have to fit to the
/// millimetre, or buttons are pressed by nothing and the bat floats beside the hand.
/// </summary>
internal static class GloveTests
{
    private const float Mm = 0.001f, Cloth = -0.045f;

    private static void Check(string name, bool ok, string detail = "") => Program.Check("glove: " + name, ok, detail);

    public static void Run()
    {
        var gloves = new Parts(HallGlove.Model);
        Poses(gloves);
        Free(gloves);
        Holding(gloves);
        OnTheCue(gloves);
        Mirrored(gloves);
        AsThePlainOnes();
        InTheHand();
        Bats();
    }

    private static List<Vector3> Skin(Parts gloves, GlovePose pose) => gloves.Corners(pose.ToString(), name => !name.EndsWith(HallGlove.CuffPart));

    private static void Poses(Parts gloves)
    {
        string[] poses = Enum.GetNames(typeof(GlovePose));
        Check("every pose has its hand and its cuff", gloves.Has(poses) && gloves.Has(poses.Select(pose => pose + HallGlove.CuffPart).ToArray()));
        bool isAtZero = poses.All(pose => gloves.Of(pose) is { Parent: -1 } hand && hand.Place == Vector3.zero && Quaternion.Dot(hand.Turn, Quaternion.identity) > 0.99999f
            && hand.Size == Vector3.one);
        Check("each is made around the zero of what it holds, and nothing in the file moves it from there", isAtZero);
        int most = poses.Max(pose => gloves.Triangles(pose).Count / 3);
        Check("no hand has more than 2,500 triangles", most is > 1000 and <= 2500, $"{most}");
        Check("one sheet of pictures is enough for all", gloves.File.Looks.All(look => look.Set == "main") && gloves.File.Pictures.All(picture => picture.Name.StartsWith("main.")));
        Check("the ring is a look of its own, so that it can have the player's colour", poses.All(pose =>
            gloves.Of(pose + HallGlove.CuffPart).Looks.Select(look => gloves.File.Looks[look].Name).Contains(HallGlove.RingLook)));
        long size = new[] { HallGlove.Model, HallDrone.Model }.Sum(LengthOf);
        Check("gloves, machine and drone together are small enough", size is > 100 * 1024 and <= 420 * 1024, $"{size / 1024} KB");
    }

    private static long LengthOf(string model)
    {
        using Stream file = typeof(HallGlove).Assembly.GetManifestResourceStream($"HundoBuddy.{model}.hba");
        return file?.Length ?? 0;
    }

    private static void Free(Parts gloves)
    {
        List<Vector3> points = Skin(gloves, GlovePose.Points);
        Vector3 tip = points.OrderByDescending(at => at.z).First();
        Check("the finger that points ends right where a button is pressed", (tip - HallGlove.PointTip).magnitude < 1.5f * Mm && Mathf.Abs(tip.z - HallGlove.PointTip.z) < 0.5f * Mm,
            $"{tip.x * 1000:0.0} {tip.y * 1000:0.0} {tip.z * 1000:0.0}");
        Check("and it is the only one out there", points.Where(at => at.x < 0.012f).Max(at => at.z) < 0.070f);
        var ball = new Vector3(0f, (float)TennisNumbers.PalmToBall, 0f);
        float radius = (float)Ball.R;
        float Gap(GlovePose pose) => gloves.Gap(pose.ToString(), ball) - radius;
        Check("the ball lies in the flat hand", Mathf.Abs(Gap(GlovePose.Palm)) < 2f * Mm, $"{Gap(GlovePose.Palm) * 1000:0.0} mm");
        Check("the closed one holds it", Mathf.Abs(Gap(GlovePose.Closed)) < 2f * Mm, $"{Gap(GlovePose.Closed) * 1000:0.0} mm");
        Check("and the open one is under it", Gap(GlovePose.Open) > 0f, $"{Gap(GlovePose.Open) * 1000:0.0} mm");
        foreach (GlovePose pose in new[] { GlovePose.Open, GlovePose.Palm, GlovePose.Closed, GlovePose.Points })
        {
            ModelFile.Node cuff = gloves.Of(pose + HallGlove.CuffPart);
            Check($"{pose}: the cuff is behind the palm, and the arm comes from there", cuff.Place.z < -0.05f && Mathf.Abs(cuff.Place.x) < 0.01f
                && Vector3.Dot(cuff.Turn * Vector3.forward, Vector3.forward) > 0.98f && Vector3.Dot(cuff.Turn * Vector3.up, Vector3.up) > 0.98f);
        }
    }

    // ---------- What it holds ----------

    /// <summary>How far a place is from the handle of a bat. Inside it is less than 0.</summary>
    private static float ToHandle(Vector3 at)
    {
        const float round = 0.007f;
        float x = Mathf.Abs(at.x) - 0.0144f + round, y = Mathf.Abs(at.y + 0.113f) - 0.051f + round, z = Mathf.Abs(at.z) - 0.0117f + round;
        return new Vector3(Mathf.Max(x, 0f), Mathf.Max(y, 0f), Mathf.Max(z, 0f)).magnitude + Mathf.Min(Mathf.Max(x, Mathf.Max(y, z)), 0f) - round;
    }

    private static bool IsOnBlade(Vector3 at) => at.y > -0.060f && at.x * at.x / (0.075f * 0.075f) + (at.y - 0.006f) * (at.y - 0.006f) / (0.085f * 0.085f) < 1f;

    private static void Holding(Parts gloves)
    {
        foreach (GlovePose pose in new[] { GlovePose.Bat, GlovePose.Pen })
        {
            List<Vector3> skin = Skin(gloves, pose), all = gloves.Corners(pose.ToString());
            Check($"{pose}: nothing goes through the handle", all.Min(ToHandle) > -1.5f * Mm, $"{all.Min(ToHandle) * 1000:0.0} mm");
            Check($"{pose}: and it is held, not just near", skin.Count(at => ToHandle(at) < 2f * Mm) > 10, $"{skin.Count(at => ToHandle(at) < 2f * Mm)}");
            float deep = all.Where(IsOnBlade).Select(at => Mathf.Abs(at.z)).DefaultIfEmpty(1f).Min();
            Check($"{pose}: no finger goes through the blade", deep > 3f * Mm, $"{deep * 1000:0.0} mm");
            Check($"{pose}: the middle of the blade is free for the ball", all.Max(at => at.y) < -0.02f, $"{all.Max(at => at.y) * 1000:0}");
        }
        List<Vector3> bat = Skin(gloves, GlovePose.Bat);
        // The way of the fingers is across the handle, and the first one lies along the lower edge of the black side.
        Check("Bat: the first finger lies along the lower edge of the black side", bat.Any(at => at.x > 0.045f && at.y > -0.06f && at.z < -0.002f));
        Check("Bat: the thumb is on the red one", bat.Any(at => at.y > -0.06f && at.z > 0.004f && Mathf.Abs(at.x) < 0.03f));
        List<Vector3> pen = Skin(gloves, GlovePose.Pen);
        // The handle comes out between thumb and first finger. One of them is on either side of it, and they meet on its red side.
        int right = pen.Count(at => at.x > 0.012f && ToHandle(at) < 3f * Mm), left = pen.Count(at => at.x < -0.012f && ToHandle(at) < 3f * Mm);
        Check("Pen: the hand is on both sides of the handle", right > 5 && left > 5, $"{left} and {right}");
        bool isMet = pen.Any(at => at.x > 0f && IsAtNeck(at)) && pen.Any(at => at.x < -0.004f && IsAtNeck(at));
        Check("Pen: thumb and first finger meet on the red side of its neck", isMet);
        Check("Pen: and three fingers are behind the blade", pen.Any(at => at.y > -0.07f && at.z < -0.004f) && !pen.Any(at => at.y > -0.065f && at.z > 0.004f));
        foreach (GlovePose pose in new[] { GlovePose.Bat, GlovePose.Pen })
        {
            float share = Touched(gloves, pose);
            Check($"{pose}: the hand lies on a good part of the handle", share > 0.15f, $"{share * 100:0} %");
        }
        // The arm of the friend's body ends in the cuff. It has to come from the player, not from the blade.
        foreach (GlovePose pose in new[] { GlovePose.Bat, GlovePose.Pen })
        {
            ModelFile.Node cuff = gloves.Of(pose + HallGlove.CuffPart);
            Check($"{pose}: the arm comes from below", cuff.Place.y < -0.10f && (cuff.Turn * Vector3.forward).y > 0.2f, $"{(cuff.Turn * Vector3.forward).y:0.00}");
        }
    }

    private static bool IsAtNeck(Vector3 at) => at.z > 0.012f && at.y > -0.10f && at.y < -0.06f && ToHandle(at) < 5f * Mm;

    /// <summary>How much of the handle below the blade has skin within 4 mm of it. Asked all around and all along it.</summary>
    private static float Touched(Parts gloves, GlovePose pose)
    {
        List<Vector3> skin = gloves.Triangles(pose.ToString());
        int asked = 0, touched = 0;
        for (float y = -0.070f; y > -0.161f; y -= 0.005f)
        {
            for (int i = 0; i < 24; i++)
            {
                // From far out towards the middle, until it meets the handle.
                float angle = Mathf.PI * 2f * (i + 0.5f) / 24, far = 0.03f;
                Vector3 outward = new(Mathf.Cos(angle), 0f, Mathf.Sin(angle)), at = new(0f, y, 0f);
                for (int k = 0; k < 20; k++)
                {
                    far -= ToHandle(at + outward * far);
                }
                asked++;
                touched += Parts.ToTriangles(skin, at + outward * far) < 4f * Mm ? 1 : 0;
            }
        }
        return (float)touched / asked;
    }

    private static void OnTheCue(Parts gloves)
    {
        List<Vector3> bridge = gloves.Corners(nameof(GlovePose.Bridge)), skin = Skin(gloves, GlovePose.Bridge), fist = gloves.Corners(nameof(GlovePose.Fist));
        float ToCue(Vector3 at) => new Vector2(at.x, at.y).magnitude;
        Check("Bridge: the hand lies on the cloth and not in it", Mathf.Abs(bridge.Min(at => at.y) - Cloth) < 1.5f * Mm, $"{bridge.Min(at => at.y) * 1000:0.0}");
        int down = skin.Count(at => at.y < Cloth + 3f * Mm && at.z > 0.05f);
        Check("Bridge: the ends of the fingers rest on it", down > 20, $"{down}");
        Check("Bridge: no part of it goes through the cue", bridge.Min(ToCue) > 5.5f * Mm, $"{bridge.Min(ToCue) * 1000:0.0} mm");
        // The groove: something of the hand on either side of the cue, as high as its middle.
        bool Side(float sign) => skin.Any(at => at.x * sign > 0f && ToCue(at) < 0.012f && at.y > -0.008f && Mathf.Abs(at.z) < 0.03f);
        Check("Bridge: the cue lies between the thumb and the first finger", Side(1f) && Side(-1f));
        Check("Fist: no part of it goes through the butt", fist.Min(ToCue) > 12f * Mm, $"{fist.Min(ToCue) * 1000:0.0} mm");
        Check("Fist: it is held from all sides", Enumerable.Range(0, 4).All(i => fist.Any(at => ToCue(at) < 0.018f && Vector2.Dot(new Vector2(at.x, at.y).normalized,
            i == 0 ? Vector2.up : i == 1 ? Vector2.right : i == 2 ? Vector2.down : Vector2.left) > 0.7f) || i == 0));
        ModelFile.Node cuff = gloves.Of(nameof(GlovePose.Fist) + HallGlove.CuffPart);
        Check("Fist: the arm comes from above", cuff.Place.y > 0.05f && (cuff.Turn * Vector3.forward).y < -0.7f);
        // The pool's plain shapes: a cue's own tip is at -z, the bridge looks to +z, and the plain fist is a left hand.
        Check("Fist: the thumb is on the side of the cue's tip, and the palm is that of a right hand", fist.Min(at => at.z) < -0.04f && cuff.Place.x < -0.02f
            && (cuff.Turn * Vector3.up).x > 0.5f, $"{cuff.Turn * Vector3.up}");
        ModelFile.Node wrist = gloves.Of(nameof(GlovePose.Bridge) + HallGlove.CuffPart);
        Check("Bridge: the arm comes from behind, beside the cue", Near(wrist.Place, new Vector3(0.044f, -0.018f, -0.088f), 0.02f) && (wrist.Turn * Vector3.forward).z > 0.9f
            && (wrist.Turn * Vector3.up).y < -0.9f, $"{wrist.Place * 1000f}");
    }

    private static Vector3 Swapped(Vector3 at) => new(-at.x, at.y, at.z);

    private static bool Near(Vector3 a, Vector3 b, float most) => (a - b).magnitude < most;

    private static void Mirrored(Parts gloves)
    {
        // A left hand is the right one with x turned round. Its wrist has to be where the mirrored corners are.
        ModelFile.Node cuff = gloves.Of(nameof(GlovePose.Bat) + HallGlove.CuffPart);
        Vector3 on = new(0.01f, 0.02f, -0.03f), right = cuff.Place + cuff.Turn * on;
        Vector3 left = HallGlove.Mirrored(cuff.Place, true) + HallGlove.Mirrored(cuff.Turn, true) * new Vector3(-on.x, on.y, on.z);
        Check("the left hand is the right one in a mirror, with its wrist", Near(left, Swapped(right), 1e-5f) && HallGlove.Mirrored(right, false) == right);
    }

    private static void AsThePlainOnes()
    {
        Check("the plain hand points with the same place", HallGlove.PointTip == TennisShapes.PointTip);
    }

    // ---------- The ball in the hand ----------

    private static void InTheHand()
    {
        Vector3 palm = new(0.3f, 0.2f, -1.6f), up = new Vector3(0.1f, 1f, 0.05f).normalized, ball = palm + up * (float)TennisNumbers.PalmToBall;
        Check("the hand is flat while the ball lies in it", TennisLook.IsInHand(ball, palm, up) && TennisLook.IsInHand(ball + new Vector3(0f, 0f, 0.02f), palm, up));
        Check("but not for a ball in the friend's hand, in the machine, or for none", !TennisLook.IsInHand(new Vector3(0f, 0.25f, 1.6f), palm, up) && !TennisLook.IsInHand(null, palm, up)
            && !TennisLook.IsInHand(ball, palm, -up));
        // The surface of the palm is 15.8 mm higher in the one pose than in the other. It mustn't jump when they change.
        float Palm(GlovePose pose, float flat) => (pose == GlovePose.Palm ? 0.0158f : 0f) + TennisLook.HigherBy(pose, flat);
        Check("and the palm doesn't jump when the pose changes", new[] { 0f, 0.3f, 1f }.All(flat => Mathf.Abs(Palm(GlovePose.Palm, flat) - Palm(GlovePose.Open, flat)) < 1e-6f)
            && TennisLook.HigherBy(GlovePose.Palm, 1f) == 0f && TennisLook.HigherBy(GlovePose.Open, 0f) == 0f && TennisLook.HigherBy(GlovePose.Points, 1f) == 0f);
    }

    private static void Bats()
    {
        var bat = new Parts(HallBat.Model);
        Check("the modelled bat has every rubber that can be chosen", HallBat.Kinds.Length == Enum.GetValues(typeof(BatKind)).Length
            && bat.Has(HallBat.Kinds.SelectMany(kind => new[] { HallBat.RedPart + kind, HallBat.BlackPart + kind }).ToArray()) && bat.Has(HallBat.StripePart));
        Check("in the order of the game's own list", Enum.GetNames(typeof(BatKind)).Zip(HallBat.Kinds, (one, other) => one.EndsWith(other)).All(isSame => isSame),
            string.Join(" ", Enum.GetNames(typeof(BatKind))));
        Check("and a stripe with a look of its own", bat.File.Looks[bat.Of(HallBat.StripePart).Looks.Single()].Name == HallBat.StripeLook);
        // Red is on the side of +z, as in TennisShapes.Bat.
        int[][] sides = HallBat.Sides(bat.File);
        ModelFile.Node stripe = bat.Of(HallBat.StripePart);
        Vector3[] places = bat.File.Shapes[stripe.Shape].Places;
        float Outward(int side, int corner) => bat.Out(Array.IndexOf(bat.File.Nodes, stripe), places[corner], -1).z * (side == 0 ? 1f : -1f);
        float Least(int side) => sides[side].Min(i => Outward(side, i));
        float Most(int side) => sides[side].Max(i => Outward(side, i));
        Check("one half of it is on the red side and one on the black", sides.Length == 2 && sides.All(side => side.Length >= 60 && side.Length % 3 == 0)
            && sides.Sum(side => side.Length) == bat.File.Shapes[stripe.Shape].Parts.Sum(part => part.Length) && Least(0) > 1f * Mm && Least(1) > 1f * Mm && Most(0) > 8f * Mm && Most(1) > 8f * Mm,
            $"{sides[0].Length / 3} and {sides[1].Length / 3} triangles, from {Least(0) * 1000:0.0} and {Least(1) * 1000:0.0} to {Most(0) * 1000:0.0} and {Most(1) * 1000:0.0} mm");
        var two = new Rubbers(BatKind.Spinny, BatKind.Anti);
        Check("and each says what rubber is there", HallBat.StripeOf(two, 0) == TennisShapes.StripeOf(BatKind.Spinny) && HallBat.StripeOf(two, 1) == TennisShapes.StripeOf(BatKind.Anti)
            && HallBat.StripeOf(two, 0) != HallBat.StripeOf(two, 1));
        Check("a lost bat gets dark, and stays a model", TennisLook.Lit(1.0) == 1f && TennisLook.Lit(0.5) is > 0.2f and < 0.5f && TennisLook.Lit(0.75) > TennisLook.Lit(0.6) && TennisLook.Lit(0.0) == TennisLook.Lit(0.5));
    }
}
