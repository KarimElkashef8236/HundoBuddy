using System;
using System.Collections.Generic;
using System.IO;
using HundoBuddy;
using UnityEngine;

namespace HundoBuddyTests;

internal static class PlaytimeTests
{
    public static void Run()
    {
        Shove();
        Foam();
        Pda();
        Radio();
    }

    private static void Shove()
    {
        Program.Check("shove: full next to you, weaker far away, nothing beyond",
            ShoveRules.Strength(2f) == 1f && ShoveRules.Strength(5f) == 1f && ShoveRules.Strength(17f) is > 0.5f and < 0.8f
            && ShoveRules.Strength(29.9f) >= 0.3f && ShoveRules.Strength(31f) == 0f);

        Vector3 ahead = new(0f, 0f, 1f), aside = new(1f, 0f, 0f);
        Program.Check("shove: goes where the blast throws things",
            (ShoveRules.Way(new Vector3(0f, 0f, 40f), aside, aside) - ahead).magnitude < 0.001f);
        Program.Check("shove: goes away from you when the blast has no direction",
            (ShoveRules.Way(Vector3.zero, new Vector3(3f, 0f, 0f), ahead) - aside).magnitude < 0.001f
            && ShoveRules.Way(Vector3.zero, Vector3.zero, ahead) == ahead);
        Program.Check("shove: nonsense from another game is ignored",
            ShoveRules.IsSound(1f, ahead) && !ShoveRules.IsSound(1f, Vector3.zero) && !ShoveRules.IsSound(1f, ahead * 50f)
            && !ShoveRules.IsSound(0f, ahead));

        const float Dt = 0.02f, Drag = 2.5f;
        Vector3 speed = Vector3.zero, moved = Vector3.zero;
        float fastest = 0f, first = 0f, hardest = 0f;
        for (int step = 0; step < 200; step++)
        {
            Vector3 before = speed;
            speed = ShoveRules.Pushed(speed, ahead, 1f, step * Dt, Dt);
            hardest = Mathf.Max(hardest, (speed - before).magnitude / Dt);
            first = step == 0 ? speed.magnitude : first;
            speed *= 1f - Drag * Dt; // As the water does.
            moved += speed * Dt;
            fastest = Mathf.Max(fastest, speed.magnitude);
        }
        Program.Check("shove: starts softly, has a top speed, and is over after a few metres",
            first < 0.1f && fastest <= ShoveRules.TopSpeed && fastest > 4f && hardest <= ShoveRules.Gain + 0.01f
            && moved.z is > 2f and < 5f && speed.magnitude < 0.05f, $"{first} {fastest} {hardest} {moved.z} {speed.magnitude}");

        Vector3 fast = new(2f, 0f, 9f);
        Program.Check("shove: whoever is already faster isn't slowed or sped up", ShoveRules.Pushed(fast, ahead, 1f, 0.2f, Dt) == fast);
        Vector3 against = ShoveRules.Pushed(new Vector3(0f, 0f, -11f), ahead, 1f, 0.3f, Dt);
        Program.Check("shove: against your way it slows you down first", against.z is > -11f and < -10f, against.z.ToString());
        Program.Check("shove: does nothing once it is over", ShoveRules.Pushed(Vector3.zero, ahead, 1f, 1f, Dt) == Vector3.zero);
    }

    private static void Foam()
    {
        Vector3 nozzle = new(0f, 1f, 0f), ahead = new(0f, 0f, 1f);
        Program.Check("foam: the jet hits who is in front of it, not who is beside, behind or too far away",
            FoamRules.Hits(nozzle, ahead, new Vector3(0.2f, 1.1f, 2f)) && !FoamRules.Hits(nozzle, ahead, new Vector3(0.8f, 1f, 2f))
            && !FoamRules.Hits(nozzle, ahead, new Vector3(0f, 1f, -1f)) && !FoamRules.Hits(nozzle, ahead, new Vector3(0f, 1f, 5f)));
        Program.Check("foam: nobody is foamed in danger",
            FoamRules.MayBeFoamed(45f, 45f, 1f, false) && !FoamRules.MayBeFoamed(9f, 45f, 1f, false)
            && !FoamRules.MayBeFoamed(45f, 45f, 0.2f, false) && !FoamRules.MayBeFoamed(45f, 45f, 1f, true));

        // Every place a splash can land, on a headset and on two kinds of monitor, for as long as it can last.
        float nearest = 180f, slowest = 0f, latest = 0f;
        bool never = true;
        foreach (var edge in new[] { new Vector2(FoamRules.VrEdge, FoamRules.VrEdge), new Vector2(1.03f, 0.577f), new Vector2(1.38f, 0.577f) })
        {
            for (int i = 0; i <= 72; i++)
            {
                float angle = FoamRules.Angle(0f, i / 72f), far = FoamRules.Nearest, before = far, gone = -1f;
                for (float age = 0f; age < FoamRules.Longest; age += 0.02f)
                {
                    FoamRules.Slide(ref angle, ref far, age, 0.02f);
                    never &= far >= before;
                    before = far;
                    Vector3 way = FoamRules.Way(angle, far, edge.x, edge.y);
                    float x = Mathf.Abs(way.x) / edge.x, y = Mathf.Abs(way.y) / edge.y, size = FoamRules.Biggest / FoamRules.Distance;
                    if (edge.x == edge.y)
                    {
                        float off = Mathf.Atan(Mathf.Sqrt(way.x * way.x + way.y * way.y)) * Mathf.Rad2Deg;
                        nearest = Mathf.Min(nearest, off - Mathf.Atan(size) * Mathf.Rad2Deg);
                    }
                    if (gone < 0f && (x > 1f + size / edge.x || y > 1f + size / edge.y))
                    {
                        gone = age;
                    }
                }
                latest = Mathf.Max(latest, gone);
                slowest = gone < 0f ? 99f : slowest;
            }
        }
        Program.Check("foam: never comes nearer to the middle than where it landed", never);
        Program.Check("foam: in a headset the middle 55 degrees stay clear", nearest > 27.5f, nearest.ToString());
        Program.Check("foam: has slid out of the picture before it ends", slowest == 0f && latest < FoamRules.Longest, $"{latest}");

        bool sides = true;
        for (int i = 0; i <= 20; i++)
        {
            sides &= Mathf.Cos(FoamRules.Angle(1f, i / 20f)) > 0.3f && Mathf.Cos(FoamRules.Angle(-1f, i / 20f)) < -0.3f;
        }
        Program.Check("foam: comes from the side the friend stands on", sides);
        Program.Check("foam: bursts open, stays, and fades at the end",
            FoamRules.Size(0f) < 0.4f && FoamRules.Size(0.2f) == 1f && FoamRules.Shown(3f, 6f, 1f) == 1f
            && FoamRules.Shown(5.5f, 6f, 1f) is > 0.4f and < 0.6f && FoamRules.Shown(6f, 6f, 1f) == 0f);

        Vector3 palm = new(0.12f, 0.02f, 0.3f), right = FoamRules.Way(0f, 0.8f, 0.95f, 0.95f), left = FoamRules.Way(3.1416f, 0.8f, 0.95f, 0.95f);
        Program.Check("foam: a quick hand in front of the face wipes, a slow one or one beside it doesn't",
            FoamRules.Waves(palm, 1.2f) && !FoamRules.Waves(palm, 0.3f) && !FoamRules.Waves(new Vector3(0.5f, -0.3f, 0.1f), 2f)
            && !FoamRules.Waves(new Vector3(0f, 0f, 0.9f), 2f) && !FoamRules.Waves(new Vector3(0f, 0f, -0.2f), 2f));
        Program.Check("foam: a controller that is found again is faster than any wave",
            FoamRules.FastestHand > FoamRules.WaveSpeed * 5f && FoamRules.FastestHand < 0.3f / 0.014f);
        Program.Check("foam: it takes off what is on its side", FoamRules.Wipes(palm, right) && !FoamRules.Wipes(palm, left));
        Program.Check("foam: is darker at night and in the deep",
            FoamRules.LightInWater(1f, 0f) > 0.85f && FoamRules.LightInWater(1f, 200f) < 0.25f && FoamRules.LightInWater(0f, 0f) < 0.15f);
    }

    private static void Pda()
    {
        Program.Check("pda card: the game's own parts were found", PdaCard.Resolve());
        Program.Check("pda card: Nitrox's news about a scan was found", NitroxBridge.ResolveScans());

        var note = new PdaNote { What = PdaNote.Shows.Recipe, Tab = 2, Thing = 0xFEDCBA98 };
        int[] has = { 3, 0, 31, 7, 1, 99, 12, 2, 31, 31, 31, 31, 5, 0, 0, 31 };
        for (int i = 0; i < has.Length; i++)
        {
            note.SetCount(i, has[i]);
        }
        note.SetCount(PdaNote.MostParts, 4); // No room for this one, and no harm done.
        bool same = PdaNote.Unpack((byte)note.What, note.Pack(), note.Counts, out PdaNote back) && back.Equals(note);
        for (int i = 0; i < has.Length; i++)
        {
            same &= back.Count(i) == Mathf.Min(has[i], 31);
        }
        Program.Check("pda card: arrives as it was sent", same && back.Thing == 0xFEDCBA98 && back.Count(PdaNote.MostParts) == 0);
        note.Counts = default;
        Program.Check("pda card: one more piece in the bag is a change", !back.Equals(note));
        Program.Check("pda card: a closed PDA is nothing", PdaNote.Unpack(0, default(PdaNote).Pack(), default, out PdaNote closed) && closed.Equals(default));
        Program.Check("pda card: nonsense from another game is ignored",
            !PdaNote.Unpack(9, Vector3.zero, default, out _) && !PdaNote.Unpack(2, new Vector3(1f, -5f, 0f), default, out _)
            && !PdaNote.Unpack(2, new Vector3(1f, 0f, 256f), default, out _) && new PdaNote { Counts = new Quaternion(-9f, 1e20f, 0f, 0f) }.Count(5) == 31);

        Program.Check("pda card: big and small letters are the same entry",
            PdaCardRules.NumberOf("ReaperLeviathan") == PdaCardRules.NumberOf("reaperleviathan")
            && PdaCardRules.NumberOf("Peeper") != PdaCardRules.NumberOf("Peepet"));
        Program.Check("pda card: says what is missing",
            PdaCardRules.Part("Titanium", 1, 4) == "<color=#FF9A5A>Titanium 1/4</color>" && PdaCardRules.Part("Titanium", 9, 4) == "<color=#94DE00>Titanium 4/4</color>");
        Program.Check("pda card: larger from further away, within limits",
            PdaCardRules.Size(0.3f) == 0.8f && PdaCardRules.Size(1.1f) == 1f && PdaCardRules.Size(4f) == 1.7f);
        Program.Check("scans: one line that says how many are left",
            PdaCardRules.Scanned("Seamoth Fragment", 2, 3, false) == "scanned Seamoth Fragment: 2 of 3."
            && PdaCardRules.Scanned("Seamoth Fragment", 0, 3, true) == "scanned Seamoth Fragment: 3 of 3, that was the last one."
            && PdaCardRules.Scanned("Peeper", 0, 1, true) == "scanned Peeper.");
        string pages = string.Join(" ", new string[400]).Replace(" ", "word ");
        Program.Check("pda card: only the start of a long text", PdaCardRules.Start("Short.") == "Short." && PdaCardRules.Start(pages).Length < 330
            && PdaCardRules.Start(pages).EndsWith("word...") && PdaCardRules.Start(new string('x', 500)).Length == 323);
    }

    private static void Radio()
    {
        // The game's own files: every piece has to be where the list says, or the radio is silent.
        RadioFiles.Place[] places = RadioFiles.Find(Path.Combine(Program.GameDir, @"Subnautica_Data\StreamingAssets"));
        string lost = "";
        for (int i = 0; i < places.Length; i++)
        {
            lost += places[i].Index < 0 ? RadioRules.Pieces[i].Title + " " : "";
        }
        Program.Check("radio: every piece was found in the game's files", lost == "", lost);
        Program.Check("radio: the game's main volume and the ship's voice were found", RadioSpeaker.ResolveMaster());
        Program.Check("radio: a file that isn't one of the game's is no trouble",
            RadioRules.NamesIn(new MemoryStream(new byte[5000]), out _) == null && RadioRules.NamesIn(new MemoryStream(), out _) == null
            && RadioRules.NamesIn(new MemoryStream(Broken()), out _) == null);

        var note = new RadioNote { What = RadioNote.Says.File, Ship = 0xABCDEF123456, Start = 123456789012, Which = 0xFEDCBA987654, To = 65535 };
        Program.Check("radio: arrives as it was sent",
            RadioNote.Unpack((byte)note.What, note.PackShip(), note.PackRest(), out RadioNote back) && back.Equals(note));
        Program.Check("radio: nonsense from another game is ignored",
            !RadioNote.Unpack(1, Vector3.zero, note.PackRest(), out _) && !RadioNote.Unpack(9, note.PackShip(), note.PackRest(), out _)
            && !RadioNote.Unpack(1, note.PackShip(), new Quaternion(0f, 0.5f, 0f, 0f), out _)
            && !RadioNote.Unpack(1, note.PackShip(), new Quaternion(0f, 0f, -1f, 0f), out _));

        RadioNote later = note, same = note;
        later.Start++;
        same.Which--;
        Program.Check("radio: when you both press at once, both games keep the same one",
            later.IsNewerThan(note) && !note.IsNewerThan(later) && note.IsNewerThan(same) && !same.IsNewerThan(note) && !note.IsNewerThan(note));

        RadioRules.Where(0, 0, out int piece, out double into);
        bool first = piece == 0 && into == 0;
        RadioRules.Where(0, 128.064 + RadioRules.Break + 10, out piece, out into);
        bool second = piece == 1 && Math.Abs(into - 10) < 0.001;
        RadioRules.Where(0, 128.064 + 0.5, out piece, out into);
        bool pause = piece == 0 && into > 128.064;
        Program.Check("radio: goes on by itself, with a break in between", first && second && pause);
        double round = 0;
        foreach (RadioPiece one in RadioRules.Pieces)
        {
            round += one.Length * 0.001 + RadioRules.Break;
        }
        RadioRules.Where(5, 7 * round + 42, out piece, out into);
        Program.Check("radio: still knows where it is after hours", piece == 5 && Math.Abs(into - 42) < 0.01, $"{piece} {into}");
        RadioRules.Where(long.MaxValue, -3, out piece, out into);
        Program.Check("radio: any number is a piece", piece >= 0 && piece < RadioRules.Pieces.Length && into == 0);

        // A disk that needs this long to get to a place in a file, looked at once a second.
        string restless = "";
        foreach (double slow in new[] { 0.02, 0.3, 0.9, 1.4 })
        {
            double ahead = 0, late = slow;
            int moves = 0;
            for (int looks = 0; looks < 30 && RadioRules.IsOff(0, -late); looks++)
            {
                ahead = RadioRules.Ahead(ahead, late);
                late = slow - ahead;
                moves++;
            }
            restless += moves > 1 || RadioRules.IsOff(0, -late) ? slow + " " : "";
        }
        Program.Check("radio: a slow disk doesn't make it jump for ever", restless == "", restless);
        Program.Check("radio: and a wrong guess about the disk stays small",
            RadioRules.Ahead(0.4, -0.3) is > 0.09 and < 0.11 && RadioRules.Ahead(0.2, -5) == 0 && RadioRules.Ahead(1, 60) == 1.5);

        RadioRules.Inside(new Vector3(0f, 0.9f, -23.6f), out float bridge, out float bridgeClear);
        RadioRules.Inside(new Vector3(0f, 0.9f, 8f), out float engine, out float engineClear);
        RadioRules.Inside(new Vector3(0f, -2f, -10f), out float below, out float belowClear);
        RadioRules.Outside(1f, out float outside, out float outsideClear);
        RadioRules.Outside(RadioRules.HeardOutside, out float far, out _);
        Program.Check("radio: loud on the bridge, quiet in the engine room, dull from outside, and then gone",
            bridge > 0.95f && bridgeClear > 20000f && engine < 0.25f && engineClear < 1600f && below < 0.5f && belowClear <= 2500f
            && outside < engine + 0.1f && outsideClear < 500f && far == 0f, $"{bridge} {engine} {below} {outside}");
        bool smooth = true;
        RadioRules.Inside(new Vector3(0f, 0.9f, -30f), out float before, out _);
        for (float z = -30f; z < 20f; z += 0.1f)
        {
            RadioRules.Inside(new Vector3(0f, 0.9f, z), out float here, out _);
            smooth &= here <= before + 0.0001f && before - here < 0.03f;
            before = here;
        }
        Program.Check("radio: gets quieter without a jump on the way to the stern", smooth);
        Program.Check("radio: how far you are from the hull",
            RadioRules.FromHull(new Vector3(0f, 0f, 0f)) == 0f && Math.Abs(RadioRules.FromHull(new Vector3(10f, 0f, 0f)) - 6f) < 0.001f);

        Program.Check("radio: the same file has the same number, another one doesn't",
            RadioRules.NumberOf("Song.mp3", 1234567) == RadioRules.NumberOf("song.MP3", 1234567)
            && RadioRules.NumberOf("Song.mp3", 1234567) != RadioRules.NumberOf("Song.mp3", 1234568)
            && RadioRules.NumberOf("Song.mp3", 1) is > 0 and <= 0xFFFFFFFFFFFF);
        Program.Check("radio: ogg, mp3 and wav are music", RadioRules.IsMusic("a.OGG") && RadioRules.IsMusic("b.c.mp3") && RadioRules.IsMusic("d.wav")
            && !RadioRules.IsMusic("e.txt") && !RadioRules.IsMusic("mp3"));
        Program.Check("radio: shows the time", RadioRules.Clock(65.9) == "1:05" && RadioRules.Clock(0) == "0:00");
        YourFiles();
    }

    private static void YourFiles()
    {
        string folder = Path.Combine(Path.GetTempPath(), "HundoBuddyMusic-" + Guid.NewGuid().ToString("N"));
        try
        {
            bool empty = RadioFiles.List(folder, new List<RadioFiles.Own>()).Count == 0 && Directory.Exists(folder);
            File.WriteAllText(Path.Combine(folder, "b song.mp3"), "12345");
            File.WriteAllText(Path.Combine(folder, "A song.ogg"), "123");
            File.WriteAllText(Path.Combine(folder, "nothing.wav"), "");
            File.WriteAllText(Path.Combine(folder, "notes.txt"), "123");
            List<RadioFiles.Own> found = RadioFiles.List(folder, new List<RadioFiles.Own>());
            Program.Check("radio: makes the folder and finds your files in it, by name",
                empty && found.Count == 2 && found[0].Title == "A song" && found[1].Title == "b song");
            found[0].IsBroken = true;
            List<RadioFiles.Own> again = RadioFiles.List(folder, found);
            Program.Check("radio: remembers which file can't be played", ReferenceEquals(again[0], found[0]) && !again[1].IsBroken);
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    // Says it has a million sounds.
    private static byte[] Broken()
    {
        var bytes = new byte[500];
        bytes[8] = (byte)'F';
        bytes[9] = (byte)'S';
        bytes[10] = (byte)'B';
        bytes[11] = (byte)'5';
        BitConverter.GetBytes(1).CopyTo(bytes, 12);
        BitConverter.GetBytes(1000000).CopyTo(bytes, 16);
        BitConverter.GetBytes(4000000).CopyTo(bytes, 24);
        return bytes;
    }
}
