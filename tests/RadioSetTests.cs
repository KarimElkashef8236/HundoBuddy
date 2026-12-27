using System;
using System.Linq;
using HundoBuddy;
using HundoBuddy.Art;
using UnityEngine;

namespace HundoBuddyTests;

/// <summary>The ship's radio as a thing: its front is where the model has it, and a hand can turn its knobs.</summary>
internal static class RadioSetTests
{
    public static void Run()
    {
        Model();
        Layout();
        Page();
        Knobs();
        Tuning();
        Lines();
    }

    private static void Check(string what, bool ok, string more = "") => Program.Check("radio set: " + what, ok, more);

    private static void Model()
    {
        ModelFile file = ModelFile.Read(ModelStock.Load(RadioSet.Model));
        ModelFile.Node Node(string name) => file.Nodes.Single(node => node.Name == name);
        ModelFile.Shape Shape(string name) => file.Shapes[Node(name).Shape];
        // Everything on the front hangs from Set, and that and the yoke turn around the origin.
        string[] fixedParts = { "Yoke", "Set", "StandFloor", "StandRail", "Lamp", "Front" };
        Check("the model has every part the code moves", fixedParts.All(name => file.Nodes.Count(node => node.Name == name) == 1)
            && Node("Yoke").Place.magnitude < 1e-5f && Node("Set").Place.magnitude < 1e-5f);
        Check("the words are on the front of it", Mathf.Abs(Node("Front").Place.z + RadioFace.Front) < 1e-4f, Node("Front").Place.z.ToString("0.0000"));

        string off = "";
        void Expect(string key, float x, float y)
        {
            Vector3 at = Node("Key" + key).Place;
            ModelFile.Shape cap = Shape("Key" + key);
            // How far it stands out of the plane that a fingertip has to go through. A reader is at negative z.
            float stands = -RadioFace.Front - (at.z + cap.Low.z);
            if (Mathf.Abs(at.x * 1000f - x) > 0.1f || Mathf.Abs(at.y * 1000f - y) > 0.1f || Mathf.Abs(stands - RadioFace.KeyStandsOut) > 0.0003f
                || file.Nodes.Count(node => node.Name == "Ring" + key) != 1)
            {
                off += $"{key} at {at.x * 1000f:0.0} {at.y * 1000f:0.0}, stands out {stands * 1000f:0.0}; ";
            }
        }
        for (int i = 0; i < RadioFace.Rows; i++)
        {
            Expect("Row" + i, RadioFace.RowKeyX, RadioFace.RowY[i]);
        }
        Expect("Play", -RadioFace.KeysApart, RadioFace.KeysY);
        Expect("Next", 0f, RadioFace.KeysY);
        Expect("More", RadioFace.KeysApart, RadioFace.KeysY);
        Check("a finger finds every key where it is drawn", off == "", off);

        for (int which = 0; which < 2; which++)
        {
            string name = which == 0 ? "KnobVolume" : "KnobTune";
            ModelFile.Shape knob = Shape(name);
            Vector3 end = Node(name).Place + new Vector3(0f, 0f, knob.Low.z), wanted = RadioFace.Knob(which);
            Check($"{name}: a hand closes where it is", (end - wanted).magnitude < 0.0005f, $"{end.ToString("0.0000")} not {wanted.ToString("0.0000")}");
            // The rubber foot is a little wider than the part between the fingers.
            Check($"{name}: as thick as the fingers were fitted to", knob.Size.x > 0.044f && knob.Size.x < 0.054f, knob.Size.x.ToString("0.0000"));
        }
        foreach (bool isOnRail in new[] { false, true })
        {
            string[] hidden = file.Nodes.Where(node => RadioSet.StartsHidden(node.Name, isOnRail)).Select(node => node.Name).ToArray();
            string[] wanted = file.Nodes.Select(node => node.Name).Where(name => file.Nodes.Any(node => "Ring" + node.Name.Substring(3) == name && node.Name.StartsWith("Key")))
                .Concat(new[] { "Lamp", isOnRail ? "StandFloor" : "StandRail" }).ToArray();
            Check("before anybody comes near, no key is lit, nor the lamp, and it has one stand", wanted.Length == 9 && hidden.OrderBy(name => name).SequenceEqual(wanted.OrderBy(name => name)),
                string.Join(" ", hidden));
            Check("and all of that is something drawn, or it couldn't be hidden", hidden.All(name => Node(name).Shape >= 0));
        }
        Check("while it plays, its window can be read from afar, and only then", RadioFace.WindowOf(isNear: false, plays: true) == RadioWindow.Reads
            && RadioFace.WindowOf(isNear: false, plays: false) == RadioWindow.Dark && RadioFace.WindowOf(isNear: true, plays: false) == RadioWindow.Works
            && RadioFace.WindowOf(isNear: true, plays: true) == RadioWindow.Works);
        Vector3 low = Shape("StandFloor").Low;
        Check("its post reaches down to the beam beside the walkway", low.y < -1.56f && low.y > -1.68f, low.y.ToString("0.000"));
    }

    private static void Layout()
    {
        HelmPadLayout.Spot[] spots = Enumerable.Range(0, RadioFace.Rows).Select(RadioFace.Row)
            .Concat(new[] { -1f, 0f, 1f }.Select(k => RadioFace.Spot(k * RadioFace.KeysApart, RadioFace.KeysY, 54f, 42f)))
            .Concat(new[] { -1f, 1f }.Select(k => RadioFace.Spot(k * RadioFace.KnobsX, RadioFace.KnobsY, 54f, 50f))).ToArray();
        HelmPadLayout.Spot all = RadioFace.Spot(0f, 0f, RadioFace.Width, RadioFace.Height);
        bool isApart = true, isInside = true;
        for (int i = 0; i < spots.Length; i++)
        {
            HelmPadLayout.Spot a = spots[i];
            isInside &= Mathf.Abs(a.X) + a.Width * 0.5f <= all.Width * 0.5f && Mathf.Abs(a.Y) + a.Height * 0.5f <= all.Height * 0.5f;
            for (int j = 0; j < i; j++)
            {
                HelmPadLayout.Spot b = spots[j];
                isApart &= Mathf.Abs(a.X - b.X) >= (a.Width + b.Width) * 0.5f - 0.01f || Mathf.Abs(a.Y - b.Y) >= (a.Height + b.Height) * 0.5f - 0.01f;
            }
        }
        Check("no two things to press overlap", isApart);
        Check("nothing to press hangs beside it", isInside);
        Check("a row is pressed on its key and on its words", Enumerable.Range(0, RadioFace.Rows).All(row =>
        {
            HelmPadLayout.Spot key = RadioFace.Spot(RadioFace.RowKeyX, RadioFace.RowY[row], 0f, 0f), words = RadioFace.Spot(RadioFace.WindowRight - 5f, RadioFace.RowY[row], 0f, 0f);
            return RadioFace.Row(row).Contains(key.X, key.Y) && RadioFace.Row(row).Contains(words.X, words.Y);
        }));

        Check("a key gives way as soon as a finger touches it, and is in when it presses", RadioFace.KeyIn(-0.0041f) == 0f && RadioFace.KeyIn(-0.002f) > 0.0015f
            && RadioFace.KeyIn(0f) >= RadioFace.KeyStandsOut - 1e-6f && RadioFace.KeyIn(0.01f) == RadioFace.KeyTravel);
        Check("a hand far behind it holds no key down", RadioFace.KeyIn(0.2f) == 0f);

        // The seat, somebody standing behind it, and somebody right in front.
        Vector3 at = new(0.71f, 0.74f, -23.78f);
        float worst = 0f;
        foreach (Vector3 eyes in new[] { new Vector3(-0.05f, 1.09f, -23.66f), new Vector3(-0.1f, 1.45f, -22.9f), new Vector3(0.1f, 0.5f, -24.2f) })
        {
            Check("it can turn to who is there", RadioFace.Aim(at - eyes, out float turn, out float lean));
            float a = turn * Mathf.Deg2Rad, b = lean * Mathf.Deg2Rad;
            // The way its back points when it turns by this much and then leans by that much.
            var back = new Vector3(Mathf.Sin(a) * Mathf.Cos(b), -Mathf.Sin(b), Mathf.Cos(a) * Mathf.Cos(b));
            worst = Mathf.Max(worst, (back - (at - eyes) / (at - eyes).magnitude).magnitude);
        }
        Check("then it looks right at them", worst < 0.001f, worst.ToString("0.0000"));
        Check("right above it there is no telling where to", !RadioFace.Aim(new Vector3(0f, -1f, 0.01f), out _, out _));
    }

    /// <summary>The question that lies over the list.</summary>
    private static void Page()
    {
        const float Mm = 0.001f / HelmPadLayout.UnitSize;
        HelmPadLayout.Spot page = RadioFace.Page, heading = RadioFace.Heading, details = RadioFace.Details;
        HelmPadLayout.Spot[] answers = RadioFace.Answers;
        float Left(HelmPadLayout.Spot spot) => spot.X - spot.Width * 0.5f;
        float Right(HelmPadLayout.Spot spot) => spot.X + spot.Width * 0.5f;
        float Low(HelmPadLayout.Spot spot) => spot.Y - spot.Height * 0.5f;
        float High(HelmPadLayout.Spot spot) => spot.Y + spot.Height * 0.5f;
        bool IsIn(HelmPadLayout.Spot spot, HelmPadLayout.Spot all) => Left(spot) >= Left(all) - 0.1f && Right(spot) <= Right(all) + 0.1f && Low(spot) >= Low(all) - 0.1f && High(spot) <= High(all) + 0.1f;
        bool Touches(HelmPadLayout.Spot a, HelmPadLayout.Spot b) => Left(a) < Right(b) - 0.1f && Left(b) < Right(a) - 0.1f && Low(a) < High(b) - 0.1f && Low(b) < High(a) - 0.1f;

        Check("the question covers the whole list and is on the set", Enumerable.Range(0, RadioFace.Rows).All(row => IsIn(RadioFace.Row(row), page))
            && IsIn(page, RadioFace.Spot(0f, 0f, RadioFace.Width, RadioFace.Height)));
        Check("the keys and the knobs below stay free", new[] { -1f, 0f, 1f }.All(k => !Touches(page, RadioFace.Spot(k * RadioFace.KeysApart, RadioFace.KeysY, 54f, 42f)))
            && new[] { -1f, 1f }.All(k => !Touches(page, RadioFace.Spot(k * RadioFace.KnobsX, RadioFace.KnobsY, 54f, 50f))));
        Check("OK and No are big, apart, and on it", answers.Length == 2 && answers.All(one => IsIn(one, page) && one.Width >= 150f * Mm && one.Height >= 60f * Mm)
            && Left(answers[1]) - Right(answers[0]) >= 7.9f * Mm);
        Check("the words are on it, and not under them", IsIn(heading, page) && IsIn(details, page) && !Touches(heading, details) && answers.All(one => !Touches(one, details) && !Touches(one, heading)));

        ModelFile file = ModelFile.Read(ModelStock.Load(RadioSet.Model));
        float most = float.NegativeInfinity;
        foreach (ModelFile.Node node in file.Nodes.Where(node => node.Shape >= 0))
        {
            foreach (Vector3 corner in file.Shapes[node.Shape].Places)
            {
                Vector3 at = corner;
                for (ModelFile.Node on = node; on != null; on = on.Parent >= 0 ? file.Nodes[on.Parent] : null)
                {
                    at = on.Place + on.Turn * new Vector3(at.x * on.Size.x, at.y * on.Size.y, at.z * on.Size.z);
                }
                most = page.Contains(at.x * 1000f * Mm, at.y * 1000f * Mm) ? Mathf.Max(most, -RadioFace.Front - at.z) : most;
            }
        }
        Check("nothing of the set sticks through it", most > 0.003f && most < RadioFace.PageStandsOut - 0.001f, most.ToString("0.0000"));

        // The game's own letters can't be measured here. These are wider than most.
        using var picture = new System.Drawing.Bitmap(8, 8);
        using System.Drawing.Graphics graphics = System.Drawing.Graphics.FromImage(picture);
        using var wide = new System.Drawing.Font("Verdana", 26f, System.Drawing.GraphicsUnit.Pixel);
        string[] question = HundoBuddy.Tube.TubeTexts.Question("A friend with a long name");
        float high = question.Skip(1).Sum(line => graphics.MeasureString(line, wide, (int)details.Width).Height);
        Check("the question fits", question.Length == 5 && high <= details.Height, $"{high:0} of {details.Height:0}");
    }

    private static void Knobs()
    {
        var random = new System.Random(4);
        float Any(float size) => (float)(random.NextDouble() - 0.5) * 2f * size;
        Quaternion About(Vector3 axis, float degrees)
        {
            float half = degrees * Mathf.Deg2Rad * 0.5f, size = axis.magnitude;
            return new Quaternion(axis.x / size * Mathf.Sin(half), axis.y / size * Mathf.Sin(half), axis.z / size * Mathf.Sin(half), Mathf.Cos(half));
        }
        Vector3 into = new(0f, 0f, 1f);
        Quaternion start = new(0.1f, 0.7f, 0.1f, 0.7f);

        // In Unity a turn about the way you look goes counterclockwise.
        Check("clockwise is louder", Mathf.Abs(RadioFace.Turned(start, About(into, -10f) * start) - 10f) < 0.01f
            && Mathf.Abs(RadioFace.Turned(start, About(into, 10f) * start) + 10f) < 0.01f);
        Check("a hand that only tips over turns nothing", Mathf.Abs(RadioFace.Turned(start, About(new Vector3(1f, 0f, 0f), 25f) * start)) < 0.01f
            && Mathf.Abs(RadioFace.Turned(start, About(new Vector3(0f, 1f, 0f), -25f) * start)) < 0.01f);
        Check("a hand that jumps turns nothing", RadioFace.Turned(start, About(into, 170f) * start) == 0f);
        float all = 0f;
        Quaternion last = start;
        for (int i = 1; i <= 400; i++)
        {
            // Twice round, while the hand sways by up to six degrees.
            Quaternion next = About(new Vector3(Any(1f), Any(1f), 0f) + new Vector3(0.01f, 0f, 0f), Any(6f)) * About(into, -i * 1.8f) * start;
            all += RadioFace.Turned(last, next);
            last = next;
        }
        Check("a restless hand still turns it as far as it went", Mathf.Abs(all - 720f) < 12f, all.ToString("0.0"));

        int notch = 5, clicks = 0;
        for (int i = 0; i < 200; i++)
        {
            int now = RadioFace.Notch(5.5f * RadioFace.VolumeNotch + Any(2.5f), RadioFace.VolumeNotch, notch);
            clicks += now != notch ? 1 : 0;
            notch = now;
        }
        bool follows = true;
        for (float angle = -60f; angle < 60f; angle += 1f)
        {
            float shown = RadioFace.Drawn(angle, RadioFace.TuneNotch, 0), next = RadioFace.Drawn(angle + 1f, RadioFace.TuneNotch, 0);
            follows &= next > shown && Mathf.Abs(shown) <= Mathf.Abs(angle) + 0.001f;
        }
        Check("the knob is drawn turning the way the hand turns, and never ahead of it", follows);
        Check("a twitch of the hand doesn't tune, and half a turn of the wrist passes several pieces",
            RadioFace.Notch(10f, RadioFace.TuneNotch, 0) == 0 && RadioFace.Notch(90f, RadioFace.TuneNotch, 0) is >= 3 and <= 6);
        Check("a hand that trembles between two notches doesn't rattle", clicks <= 1, clicks.ToString());
        Check("each notch can be reached, up and down", Enumerable.Range(0, 11).All(n => RadioFace.Notch(n * RadioFace.VolumeNotch, RadioFace.VolumeNotch, 0) == n
            && RadioFace.Notch(n * RadioFace.VolumeNotch, RadioFace.VolumeNotch, 10) == n));
        Check("full is full", Mathf.Abs(RadioFace.VolumeNotch * 10f - RadioFace.VolumeTurn) < 0.001f);

        float worstPlace = 0f, worstWay = 0f, worstTurn = 0f, worstMiss = 0f, worstRoll = 0f;
        for (int i = 0; i < 1000; i++)
        {
            bool isLeft = i % 2 == 0;
            Vector3 knob = RadioFace.Knob(i / 2 % 2);
            HandBar bar = HandBar.Knob(knob, into);
            Quaternion real = About(new Vector3(Any(1f), Any(1f), Any(1f)) + new Vector3(0.001f, 0f, 0f), Any(180f));
            bar.Fit(isLeft, knob + new Vector3(Any(0.1f), Any(0.1f), Any(0.1f)), real, out Vector3 wrist, out Quaternion turn);
            float side = isLeft ? -1f : 1f;
            worstPlace = Mathf.Max(worstPlace, (wrist + turn * (HandBar.KnobInHand * side) - knob).magnitude);
            worstWay = Mathf.Max(worstWay, 1f - (turn * new Vector3(0.10f, 0.986f, -0.13f) * side / 0.99955f).z);
            worstMiss = Mathf.Max(worstMiss, RadioFace.Miss(isLeft, wrist, turn, knob, isHeld: false));
            worstTurn = Mathf.Max(worstTurn, Mathf.Abs(turn.x * turn.x + turn.y * turn.y + turn.z * turn.z + turn.w * turn.w - 1f));
            // A hand that already holds it turns with the real one, no more and no less.
            float by = Any(40f);
            bar.Fit(isLeft, wrist, About(into, by) * turn, out _, out Quaternion further);
            worstRoll = Mathf.Max(worstRoll, Mathf.Abs(RadioFace.Turned(turn, further) + by));
        }
        Check("a hand on a knob has it between its fingers", worstPlace < 1e-4f, worstPlace.ToString("0.000000"));
        Check("and its palm lies over it", worstWay < 1e-4f, worstWay.ToString("0.000000"));
        Check("a real turn comes out", worstTurn < 1e-4f);
        Check("such a hand can take it", worstMiss < 0.001f, worstMiss.ToString("0.0000"));
        Check("it turns with the hand that it follows", worstRoll < 0.1f, worstRoll.ToString("0.000"));

        // The right hand's fingers along the way in and its palm down: how one reaches for a light switch.
        Vector3 right = RadioFace.Knob(1);
        Quaternion reaching = Axes(into, new Vector3(0f, -1f, 0f));
        Vector3 tips = right - reaching * new Vector3(0.17f, 0.04f, -0.02f);
        Check("fingers that reach for it can take it too", RadioFace.Miss(false, tips, reaching, right, isHeld: false) < 0.001f);
        Quaternion away = Axes(-into, new Vector3(0f, -1f, 0f));
        Check("a hand that comes from behind can't", RadioFace.Miss(false, right - away * new Vector3(0.17f, 0.04f, -0.02f), away, right, isHeld: false) == float.MaxValue);
        Check("one hand can't reach both knobs, or a knob from Play", (RadioFace.Knob(0) - RadioFace.Knob(1)).magnitude > 0.25f
            && RadioFace.KnobsX - RadioFace.KeysApart > 70f);
    }

    /// <summary>The turn of a right hand whose fingers and palm point these ways, which are square to each other.</summary>
    private static Quaternion Axes(Vector3 fingers, Vector3 palm)
    {
        Quaternion first = HandBar.FromTo(new Vector3(1f, 0f, 0f), fingers);
        return HandBar.FromTo(first * new Vector3(0f, 1f, 0f), palm) * first;
    }

    private static void Tuning()
    {
        int count = RadioRules.Pieces.Length;
        Check("tuning goes round and round", RadioFace.Further(count - 1, 1, count) == 0 && RadioFace.Further(0, -1, count) == count - 1
            && RadioFace.Further(3, 2, count) == 5 && RadioFace.Further(2, -5 * count - 1, count) == 1);
        Check("from nothing it goes to the first or the last", RadioFace.Further(-1, 1, count) == 0 && RadioFace.Further(-1, -1, count) == count - 1);
        Check("without any pieces it goes nowhere", RadioFace.Further(-1, 1, 0) == -1);
        bool isInside = true;
        for (int i = 0; i < count; i++)
        {
            float x = RadioFace.NeedleX(i, count);
            isInside &= x > RadioFace.WindowLeft + 5f && x < RadioFace.WindowRight - 5f && (i == 0 || x > RadioFace.NeedleX(i - 1, count));
        }
        Check("the needle stays on its scale", isInside);
    }

    /// <summary>Whoever has a headset on finds everything without a guide: what is on the set has to say so, and has to fit.</summary>
    private static void Lines()
    {
        string wrong = "";
        for (int lines = 1; lines <= 40; lines++)
        {
            int[] all = Enumerable.Range(0, RadioFace.Pages(lines) * RadioFace.Rows).Select(at => RadioFace.LineAt(at / RadioFace.Rows, at % RadioFace.Rows, lines)).ToArray();
            int back = Array.IndexOf(all, RadioFace.WayBack);
            wrong += all.Where(line => line >= 0 && line < lines).SequenceEqual(Enumerable.Range(0, lines)) && all.Count(line => line == RadioFace.WayBack) == 1
                && back == Math.Min(lines, RadioFace.Rows - 1) && all.Length - lines - 1 < RadioFace.Rows ? "" : lines + " ";
        }
        Check("a list of its own has every line once, and the way back at the end of its first page", wrong == "", wrong);
        Check("without a list there is nothing to come back from", RadioFace.Pages(0) == 0);

        RadioSource[] dial = RadioSources.All;
        Check("the first page of the dial names Spotify, YouTube and the game's own music", dial.Length == 2 && dial[0].OnDial.Contains("Spotify") && dial[1].OnDial == "YouTube"
            && RadioFace.Rows - dial.Length >= 2);

        // The game's own letters can't be measured here. These are wider than most.
        using var picture = new System.Drawing.Bitmap(8, 8);
        using System.Drawing.Graphics graphics = System.Drawing.Graphics.FromImage(picture);
        string Long(System.Collections.Generic.IEnumerable<string> texts, float letters, float most)
        {
            using var wide = new System.Drawing.Font("Verdana", letters, System.Drawing.GraphicsUnit.Pixel);
            return string.Join(", ", texts.Select(text => (Text: text, Width: graphics.MeasureString(text, wide, 9999, System.Drawing.StringFormat.GenericTypographic).Width))
                .Where(one => one.Width > most).Select(one => $"\"{one.Text}\" {one.Width:0} of {most:0}"));
        }
        string tooLong = Long(dial.Select(one => one.OnDial).Concat(RadioRules.Pieces.Select(piece => piece.Title)).Concat(HundoBuddy.Tube.TubeSongs.Ours.Select(song => song.Text))
            .Concat(new[] { RadioPanel.WayBack, TubeSource.PasteKey, "Listen too", "Open YouTube again", "Play on", "Song before", "Open Spotify", "From Spotify" }),
            RadioPanel.LeastLetters, RadioPanel.RowWidth);
        Check("every line fits into its row", tooLong == "", tooLong);
    }
}
