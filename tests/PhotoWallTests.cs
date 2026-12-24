using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using HundoBuddy;
using UnityEngine;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests;

/// <summary>The shared pictures: who has the last word, what is accepted from outside, and unpacking a JPEG.</summary>
internal static class PhotoWallTests
{
    private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
    private const string PictureA = "00112233445566aa", PictureB = "00112233445566bb";

    public static void Run()
    {
        Reading();
        OddOnes();
        Broken();
        Sizes();
        Making();
        LastWord();
        Together();
        AsText();
        Asking();
        Folder();
        Words();
        CountToThree();
        Members();
    }

    // ---------- JPEG ----------

    // Something like a picture: soft colours, hard edges and a little noise.
    private static Bitmap Scene(int width, int height, int seed)
    {
        var random = new System.Random(seed);
        var bitmap = new Bitmap(width, height, PixelFormat.Format24bppRgb);
        using System.Drawing.Graphics g = System.Drawing.Graphics.FromImage(bitmap);
        using var sea = new System.Drawing.Drawing2D.LinearGradientBrush(new Rectangle(0, 0, width, height), System.Drawing.Color.FromArgb(20, 90, 160), System.Drawing.Color.FromArgb(2, 10, 40), 80f);
        g.FillRectangle(sea, 0, 0, width, height);
        for (int i = 0; i < 40; i++)
        {
            using var brush = new SolidBrush(System.Drawing.Color.FromArgb(random.Next(60, 255), random.Next(256), random.Next(256), random.Next(256)));
            g.FillEllipse(brush, random.Next(width), random.Next(height), random.Next(4, width / 3 + 5), random.Next(4, height / 3 + 5));
        }
        return bitmap;
    }

    private static byte[] Jpeg(Bitmap bitmap, long quality)
    {
        using var stream = new MemoryStream();
        using var options = new EncoderParameters(1);
        options.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, quality);
        bitmap.Save(stream, ImageCodecInfo.GetImageEncoders().First(c => c.MimeType == "image/jpeg"), options);
        return stream.ToArray();
    }

    /// <summary>
    /// How far the plugin's reader is from Windows' own, on average, out of 255: in brightness, and in all colours. Most
    /// JPEGs store the colours at half the size. Windows blends them when it enlarges them, the plugin repeats them, which
    /// is a step of one pixel, or one millimetre in a frame. So only the brightness has to be the same in every picture.
    /// </summary>
    private static double Apart(JpegReader reader, byte[] jpeg, out double colours)
    {
        using var stream = new MemoryStream(jpeg);
        using var bitmap = new Bitmap(stream);
        double light = 0, all = 0;
        for (int y = 0; y < bitmap.Height; y++)
        {
            for (int x = 0; x < bitmap.Width; x++)
            {
                System.Drawing.Color c = bitmap.GetPixel(x, y);
                int at = ((bitmap.Height - 1 - y) * bitmap.Width + x) * 4; // The bottom row comes first.
                int r = c.R - reader.Pixels[at], g = c.G - reader.Pixels[at + 1], b = c.B - reader.Pixels[at + 2];
                light += Math.Abs(0.299 * r + 0.587 * g + 0.114 * b);
                all += Math.Abs(r) + Math.Abs(g) + Math.Abs(b);
            }
        }
        colours = all / bitmap.Width / bitmap.Height / 3;
        return light / bitmap.Width / bitmap.Height;
    }

    private static void Reading()
    {
        var reader = new JpegReader();
        double worst = 0, worstLarge = 0;
        int count = 0;
        bool ok = true;
        foreach ((int w, int h) in new[] { (1024, 576), (640, 360), (333, 217), (17, 9), (8, 8), (1, 1), (16, 400), (1000, 12) })
        {
            foreach (long quality in new long[] { 30, 75, 95 })
            {
                using Bitmap scene = Scene(w, h, w + h);
                byte[] jpeg = Jpeg(scene, quality);
                ok &= reader.Read(jpeg, 1024) && reader.Width == w && reader.Height == h;
                worst = Math.Max(worst, Apart(reader, jpeg, out double colours));
                if (w * h > 50000) worstLarge = Math.Max(worstLarge, colours);
                count++;
            }
        }
        Check("photos: pictures come out as Windows shows them", ok && worst < 0.5 && worstLarge < 2,
            $"{count} pictures, at most {worst:F2} of 255 apart in brightness, and {worstLarge:F2} in the colours of the larger ones");

        using Bitmap full = Scene(1024, 576, 3);
        byte[] typical = Jpeg(full, 75);
        reader.Read(typical, 1024);
        byte[] before = reader.Pixels;
        Stopwatch watch = Stopwatch.StartNew();
        for (int i = 0; i < 5; i++) reader.Read(typical, 1024);
        Check("photos: the memory is used again", ReferenceEquals(before, reader.Pixels), $"{watch.ElapsedMilliseconds / 5} ms for {typical.Length / 1024} KB, away from the game's thread");
    }

    private static void OddOnes()
    {
        var reader = new JpegReader();
        string wrong = "";
        foreach ((string name, string text) in new[] { (nameof(Restarts), Restarts), (nameof(HalfWide), HalfWide), (nameof(Full), Full), (nameof(Grey), Grey), (nameof(Optimised), Optimised) })
        {
            byte[] jpeg = Convert.FromBase64String(text);
            double light = 99, colours = 99;
            bool allColours = name == nameof(Full) || name == nameof(Grey); // These have nothing to enlarge.
            if (!reader.Read(jpeg, 1024) || (light = Apart(reader, jpeg, out colours)) > 0.5 || (allColours && colours > 0.5)) wrong += $"{name} {light:F1} {colours:F1} ";
        }
        byte[] restarts = Convert.FromBase64String(Restarts);
        bool really = Enumerable.Range(0, restarts.Length - 1).Any(i => restarts[i] == 0xFF && restarts[i + 1] == 0xD0);
        Check("photos: other simple kinds of JPEG can be read too", wrong == "" && really, wrong);
        Check("photos: kinds that Unity never writes are turned down", !reader.Read(Convert.FromBase64String(Progressive), 1024) && !reader.Read(Convert.FromBase64String(FourInks), 1024));
    }

    private static void Broken()
    {
        var reader = new JpegReader();
        using Bitmap scene = Scene(120, 90, 5);
        byte[] whole = Jpeg(scene, 75);
        int short1 = 0, tried = 0;
        for (int length = 0; length < whole.Length - 8; length += 7)
        {
            tried++;
            if (reader.Read(whole.Take(length).ToArray(), 1024)) short1++;
        }
        Check("photos: half a picture is turned down", short1 == 0, $"{short1} of {tried} got through");

        var random = new System.Random(9);
        Stopwatch watch = Stopwatch.StartNew();
        string thrown = "";
        int accepted = 0;
        for (int n = 0; n < 6000; n++)
        {
            byte[] jpeg = (byte[])(n % 2 == 0 ? whole : Convert.FromBase64String(n % 4 == 1 ? Restarts : HalfWide)).Clone();
            for (int hits = random.Next(1, 6); hits > 0; hits--) jpeg[random.Next(n % 3 == 0 ? Math.Min(700, jpeg.Length) : jpeg.Length)] = (byte)random.Next(256);
            try { if (reader.Read(jpeg, 1024)) accepted++; } catch (Exception e) { thrown = e.ToString(); }
        }
        for (int n = 0; n < 2000; n++)
        {
            var junk = new byte[random.Next(0, 400)];
            random.NextBytes(junk);
            if (junk.Length > 2) { junk[0] = 0xFF; junk[1] = 0xD8; }
            try { if (reader.Read(junk, 1024)) thrown = "junk was a picture"; } catch (Exception e) { thrown = e.ToString(); }
        }
        Check("photos: 8,000 damaged ones do no harm", thrown == "" && watch.ElapsedMilliseconds < 20000, thrown != "" ? thrown : $"{accepted} still gave some picture, {watch.ElapsedMilliseconds} ms");

        // The size is written in the header. Nobody should get memory for a picture of 65535 x 65535.
        byte[] huge = (byte[])whole.Clone();
        int size = Enumerable.Range(0, huge.Length).First(i => huge[i] == 0xFF && huge[i + 1] == 0xC0) + 5;
        huge[size] = huge[size + 1] = huge[size + 2] = huge[size + 3] = 255;
        using Bitmap wide = Scene(1025, 20, 1);
        Check("photos: too large ones are turned down", !reader.Read(huge, 1024) && !reader.Read(Jpeg(wide, 75), 1024) && !reader.Read(null, 1024) && !reader.Read(new byte[0], 1024));
        using var png = new MemoryStream();
        scene.Save(png, ImageFormat.Png);
        Check("photos: other files are turned down, and the next picture works", !reader.Read(png.ToArray(), 1024) && reader.Read(whole, 1024) && Apart(reader, whole, out _) < 0.5);
    }

    private static void Sizes()
    {
        // What Unity expects for a texture with all its smaller sizes.
        static int Expected(int w, int h)
        {
            int levels = (int)Math.Floor(Math.Log(Math.Max(w, h), 2) + 1e-9) + 1, all = 0;
            for (int i = 0; i < levels; i++) all += Math.Max(1, w >> i) * Math.Max(1, h >> i) * 4;
            return all;
        }
        bool same = true;
        foreach ((int w, int h) in new[] { (1024, 576), (1024, 1024), (4, 1024), (1000, 12), (333, 217), (1, 1), (1, 7), (3, 2) }) same &= JpegReader.LengthOf(w, h) == Expected(w, h);
        Check("photos: all smaller sizes take the room Unity expects", same);

        var reader = new JpegReader();
        using var bitmap = new Bitmap(64, 32, PixelFormat.Format24bppRgb);
        using (System.Drawing.Graphics g = System.Drawing.Graphics.FromImage(bitmap))
        {
            g.Clear(System.Drawing.Color.FromArgb(200, 40, 40)); // The upper half. Below it is blue.
            g.FillRectangle(Brushes.Blue, 0, 16, 64, 16);
        }
        reader.Read(Jpeg(bitmap, 95), 1024);
        int second = 64 * 32 * 4, last = reader.Pixels.Length - 4;
        bool belowIsFirst = reader.Pixels[2] > 200 && reader.Pixels[0] < 60 && reader.Pixels[second + 2] > 200 && reader.Pixels[second + 32 * 15 * 4] > 150;
        Check("photos: the bottom row comes first, in the smaller sizes too", belowIsFirst);
        Check("photos: the smallest size is the mean of the picture", Math.Abs(reader.Pixels[last] - 100) < 8 && Math.Abs(reader.Pixels[last + 2] - 147) < 8 && reader.Pixels[last + 3] == 255,
            $"{reader.Pixels[last]}, {reader.Pixels[last + 1]}, {reader.Pixels[last + 2]}");
    }

    private static void Making()
    {
        bool fits = true;
        string bad = "";
        foreach ((int w, int h) in new[] { (1920, 1080), (2560, 1440), (3440, 1440), (1024, 768), (800, 600), (1280, 1400), (5000, 3), (101, 77), (1, 1) })
        {
            PhotoPrints.Fit(w, h, out int cw, out int ch);
            bool ok = cw % 4 == 0 && ch % 4 == 0 && cw >= 4 && ch >= 4 && cw <= 1024 && ch <= 1024 && (w < 700 || h < 500 || Math.Abs((float)cw / ch - (float)w / h) < 0.02f);
            if (!ok) bad += $"{w}x{h} -> {cw}x{ch} ";
            fits &= ok;
        }
        PhotoPrints.Fit(1920, 1080, out int width, out int height);
        Check("photos: a copy keeps its shape and is at most 1024 wide", fits && width == 1024 && height == 576, bad);

        var pixels = new byte[] { 1, 2, 3, 255, 4, 5, 6, 255, 9, 9, 9, 9 };
        Check("photos: red comes first, whatever the graphics card uses", PhotoPrints.Pack(pixels, 2, 1, false).SequenceEqual(new byte[] { 1, 2, 3, 4, 5, 6 })
            && PhotoPrints.Pack(pixels, 2, 1, true).SequenceEqual(new byte[] { 3, 2, 1, 6, 5, 4 }));

        byte[] jpeg = Convert.FromBase64String(Full);
        string name = PhotoPrints.NameOf(jpeg);
        Check("photos: the name comes from what is in it", WallBook.IsPicture(name) && name == PhotoPrints.NameOf((byte[])jpeg.Clone()) && name != PhotoPrints.NameOf(Convert.FromBase64String(Grey)), name);
        Check("photos: a mail with a picture is read back", PhotoPrints.FromMail(Convert.ToBase64String(jpeg)).SequenceEqual(jpeg));
        Check("photos: one that is too large, empty or no picture text isn't", PhotoPrints.FromMail(Convert.ToBase64String(new byte[PhotoPrints.MostBytes + 1])) == null
            && PhotoPrints.FromMail("") == null && PhotoPrints.FromMail("abc") == null && PhotoPrints.FromMail(new string('A', 4_000_000)) == null
            && PhotoPrints.FromMail(Convert.ToBase64String(new byte[PhotoPrints.MostBytes])).Length == PhotoPrints.MostBytes);
    }

    // ---------- The book ----------

    private static WallBook.Record Copy(WallBook.Record record)
    {
        Check1(WallBook.TryRead(WallBook.Line(record), out WallBook.Record copy));
        return copy;
    }

    private static void Check1(bool ok)
    {
        if (!ok) throw new InvalidOperationException("A line that was just written can't be read.");
    }

    private static void LastWord()
    {
        Guid frame = Guid.NewGuid();
        var mine = new WallBook();
        mine.Change(frame, PictureA, "Anna", 41, 1000);
        bool first = mine.What(frame) == PictureA && mine.Get(frame).Own && mine.Get(frame).Since == 1000 && mine.Get(frame).Day == 41;
        mine.Change(frame, PictureB, "Anna", 41, 900);
        Check("wall: your latest change counts, even when the world's clock went back", first && mine.What(frame) == PictureB && mine.Get(frame).Since == 1001);

        var theirs = new WallBook();
        Check("wall: a friend hears about it, and it isn't theirs", theirs.Hear(Copy(mine.Get(frame))) && theirs.What(frame) == PictureB && theirs.Get(frame).By == "Anna" && !theirs.Get(frame).Own);
        Check("wall: hearing the same again is no news", !theirs.Hear(Copy(mine.Get(frame))));
        theirs.Change(frame, "", "Ben", 42, 1500);
        Check("wall: they can take it down", mine.Hear(Copy(theirs.Get(frame))) && mine.What(frame) == "" && !mine.Get(frame).Own);
        Check("wall: what is older changes nothing", !mine.Hear(new WallBook.Record { Frame = frame, What = PictureA, Since = 1499 }) && mine.What(frame) == "");
        Check("wall: a question changes nothing", !new WallBook().Hear(new WallBook.Record { Frame = frame }) && new WallBook().Get(frame) == null);

        var full = new WallBook();
        var frames = Enumerable.Range(0, WallBook.Most + 10).Select(_ => Guid.NewGuid()).ToArray();
        for (int i = 0; i < WallBook.Most; i++) full.Change(frames[i], PictureA, "Anna", 1, 10 + i);
        full.Touch(frames[0]);
        for (int i = WallBook.Most; i < frames.Length; i++) full.Change(frames[i], PictureB, "Anna", 1, 10 + i);
        Check("wall: frames of worlds you don't visit drop out first", full.Count == WallBook.Most && full.What(frames[0]) == PictureA && full.What(frames[1]) == ""
            && full.What(frames[frames.Length - 1]) == PictureB && full.Pictures().SetEquals(new[] { PictureA, PictureB }));
    }

    // Three players hang things at random. Everyone tells the others, but in any order, and some of it arrives late.
    private static void Together()
    {
        bool same = true;
        for (int seed = 0; seed < 200; seed++)
        {
            var random = new System.Random(seed);
            Guid[] frames = { Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid() };
            WallBook[] books = { new(), new(), new() };
            var waiting = new List<(int To, WallBook.Record What)>();
            for (int step = 0; step < 60; step++)
            {
                int who = random.Next(3);
                Guid frame = frames[random.Next(3)];
                books[who].Change(frame, random.Next(4) == 0 ? "" : random.Next(2) == 0 ? PictureA : PictureB, "P" + who, 1, 100 + step / 6);
                for (int to = 0; to < 3; to++)
                {
                    if (to != who) waiting.Add((to, Copy(books[who].Get(frame))));
                }
                while (waiting.Count > 0 && random.Next(3) > 0)
                {
                    int next = random.Next(waiting.Count);
                    books[waiting[next].To].Hear(waiting[next].What);
                    waiting.RemoveAt(next);
                }
            }
            foreach ((int to, WallBook.Record what) in waiting) books[to].Hear(what);
            foreach (Guid frame in frames) same &= books[0].What(frame) == books[1].What(frame) && books[1].What(frame) == books[2].What(frame);
        }
        Check("wall: everyone ends up with the same pictures, whatever the order", same);
    }

    private static void AsText()
    {
        Guid frame = Guid.NewGuid();
        var book = new WallBook();
        string nasty = "An|na\"\\\r\n<size=500>\u00e9 and a very long rest of a name";
        book.Change(frame, PictureA, nasty, 41, 1000);
        Guid other = Guid.NewGuid();
        book.Hear(new WallBook.Record { Frame = other, What = PictureB, By = "Ben", Day = 7, Since = 55 });
        WallBook again = WallBook.FromText(book.ToText());
        Check("wall: the file is read as it was written", again.Count == 2 && again.What(frame) == PictureA && again.Get(frame).Own && again.Get(frame).By == book.Get(frame).By
            && !again.Get(other).Own && again.Get(other).By == "Ben" && again.Get(other).Since == 55 && again.ToText() == book.ToText());
        Check("wall: a name is short and on one line", book.Get(frame).By.Length <= WallBook.LongestPlayerName && !book.Get(frame).By.Any(char.IsControl), book.Get(frame).By);
        Check("wall: never half an emoji", !char.IsHighSurrogate(WallBook.PlayerName(new string('a', 23) + "\ud83d\ude00").Last()));

        string text = book.ToText();
        Check("wall: of a broken file, the rest still counts", WallBook.FromText(text.Substring(0, text.Length - 30)).Count == 1 && WallBook.FromText("").Count == 0
            && WallBook.FromText("{ nonsense").Count == 0 && WallBook.FromText(text.Replace(PictureA, "../../../secret1")).Count == 1);

        string good = WallBook.Line(book.Get(other));
        string id = other.ToString("N"), ben = MailCodec.Pack("Ben");
        string[] bad =
        {
            "", "|", good + "|own", good.Replace(PictureB, "..\\..\\evil.exe.."), good.Replace(PictureB, PictureB.ToUpperInvariant()), $"{id}|{PictureB}|-1|1|{ben}",
            $"{id}|{PictureB}|99999999999|1|{ben}", $"{id}|{PictureB}|1|1|not base64", $"x{id.Substring(1)}|{PictureB}|1|1|{ben}", $"{id}|{PictureB}| 1|1|{ben}", $"{id}|{PictureB}|1|1000000|{ben}",
        };
        Check("wall: only lines as HundoBuddy writes them are read", WallBook.TryRead(good, out _) && bad.All(line => !WallBook.TryRead(line, out _)),
            string.Join(" / ", bad.Where(line => WallBook.TryRead(line, out _))));
        Check("wall: a line fits into a mail", MailCodec.IsPlain(WallBook.Line(book.Get(frame))) && good.Length < 130, $"{good.Length} letters");
        // All the lines of a full book have to fit among the short mails.
        Check("wall: so does a full wall", MailCodec.PiecesOf(new string('x', WallBook.Most * 180)) < 40);
        Check("wall: nothing else can become a file's name", new[] { null, "", "con", "..", "0011223344556 aa", "00112233445566A0", "00112233445566aa.", "/0112233445566aa" }.All(n => !WallBook.IsPicture(n)) && WallBook.IsPicture(PictureA));
    }

    private static void Asking()
    {
        var pairs = new HashSet<(int, int)>();
        for (int i = 0; i < 3 * 2; i++)
        {
            PhotoWall.Choose(i, 3, 2, out int which, out int whom);
            pairs.Add((which, whom));
        }
        PhotoWall.Choose(0, 3, 2, out int first, out int teller);
        Check("wall: everyone is asked for every missing picture in turn", pairs.Count == 6 && first == 0 && teller == 0);
        Check("wall: only the one who was asked answers", PhotoWall.ReadWant("300|" + PictureA, 300, out string name) && name == PictureA && !PhotoWall.ReadWant("300|" + PictureA, 30, out _));
        Check("wall: a strange question is ignored", new[] { "", "|", "300", "300|", "300|../../save.dat", "|" + PictureA, "300|" + PictureA + "|" }.All(t => !PhotoWall.ReadWant(t, 300, out _)));
    }

    private static void Folder()
    {
        string folder = Path.Combine(Path.GetTempPath(), "HundoBuddyTests-" + Guid.NewGuid().ToString("N"));
        try
        {
            Check("photos: no folder, no pictures", PhotoPrints.Tidy(folder, new HashSet<string>()).Count == 0 && !Directory.Exists(folder));
            byte[] a = Convert.FromBase64String(Full), b = Convert.FromBase64String(Grey);
            string nameA = PhotoPrints.NameOf(a), nameB = PhotoPrints.NameOf(b);
            Check("photos: stored and read again", PhotoPrints.Save(folder, nameA, a) && PhotoPrints.Save(folder, nameA, a) && PhotoPrints.Save(folder, nameB, b)
                && PhotoPrints.Open(folder, nameA).SequenceEqual(a) && PhotoPrints.Open(folder, PictureA) == null && Directory.GetFiles(folder).Length == 2);

            File.WriteAllBytes(Path.Combine(folder, nameA + ".jpg"), a.Take(300).ToArray());
            bool damaged = PhotoPrints.Open(folder, nameA) == null;
            Check("photos: a damaged file is noticed and replaced", damaged && PhotoPrints.Save(folder, nameA, a) && PhotoPrints.Open(folder, nameA).SequenceEqual(a));

            string own = Path.Combine(folder, "my cat.jpg"), half = Path.Combine(folder, nameB + ".jpg.new"), near = Path.Combine(folder, nameB + ".jpg.bak");
            foreach (string path in new[] { own, half, near }) File.WriteAllText(path, "x");
            HashSet<string> left = PhotoPrints.Tidy(folder, new HashSet<string> { nameA, PictureB });
            Check("photos: what hangs nowhere is deleted, other files are left alone", left.SetEquals(new[] { nameA }) && !File.Exists(Path.Combine(folder, nameB + ".jpg"))
                && !File.Exists(half) && File.Exists(own) && File.Exists(near) && File.Exists(Path.Combine(folder, nameA + ".jpg")));

            bool refused = false;
            try { PhotoPrints.Open(folder, "..\\..\\x"); } catch (ArgumentException) { refused = true; }
            try { PhotoPrints.Save(folder, "../evil", a); refused = false; } catch (ArgumentException) { }
            Check("photos: a path from outside never reaches the disk", refused);

            int stored = Directory.GetFiles(folder).Length;
            for (int i = 0; stored < WallBook.Most + 5 && i < 200; i++)
            {
                byte[] next = { 1, 2, 3, (byte)i };
                if (!PhotoPrints.Save(folder, PhotoPrints.NameOf(next), next)) break;
                stored++;
            }
            Check("photos: only so many are stored", stored == WallBook.Most && Directory.GetFiles(folder).Length == WallBook.Most, $"{stored}");
            foreach (string path in Directory.GetFiles(folder)) File.Delete(path);
            File.WriteAllBytes(own, new byte[PhotoPrints.MostFolderBytes - 100]);
            Check("photos: and only up to a total size", !PhotoPrints.Save(folder, nameA, a));
        }
        finally
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }
    }

    private static void Words()
    {
        var anna = new WallBook.Record { What = PictureA, By = "<b>Anna", Day = 41 };
        string friends = PhotoWall.Words(PhotoWall.Look.Friends, anna);
        Check("wall: who hung it", friends == $"Hung by {ChatText.Literal("<b>Anna")}, day 41" && PhotoWall.Words(PhotoWall.Look.Friends, new WallBook.Record { Day = 1 }) == "Hung by Your friend, day 1", friends);
        Check("wall: your own", PhotoWall.Words(PhotoWall.Look.Yours, new WallBook.Record { By = "Ben", Day = 3, Own = true }) == "Hung by you, day 3"
            && PhotoWall.Words(PhotoWall.Look.Friends, new WallBook.Record { By = "Ben", Day = 3, Own = true }) == "Hung by you, day 3");
        Check("wall: a picture from before the update says that only you see it", PhotoWall.Words(PhotoWall.Look.OnlyYours, null).StartsWith("Only you") && PhotoWall.Words(PhotoWall.Look.Nothing, null) == null);
    }

    private static void CountToThree()
    {
        var count = new TakePicture.Countdown();
        string Play(Func<float, bool> pda, float seconds)
        {
            string steps = "";
            count.Start(100f);
            for (float t = 0f; t < seconds; t += 1f / 90)
            {
                TakePicture.Countdown.Step step = count.Next(100f + t, pda(t));
                if (step != TakePicture.Countdown.Step.Wait) steps += $"{step}@{t:F1} ";
            }
            return steps.Trim();
        }
        string usual = Play(t => t < 0.4f, 8f);
        Check("picture: three ticks after the PDA is away, the last one is the picture", usual == "Begin@0.4 Tick@1.4 Tick@2.4 Shoot@3.4" && !count.IsRunning, usual);
        Check("picture: taking the PDA out again calls it off", Play(t => t < 0.4f || t > 2f, 8f) == "Begin@0.4 Tick@1.4" && !count.IsRunning);
        Check("picture: a PDA that stays open calls it off", Play(t => true, 8f) == "" && !count.IsRunning);
        count.Start(5f);
        count.Stop();
        Check("picture: nothing happens after it was stopped", count.Next(20f, false) == TakePicture.Countdown.Step.Wait);
    }

    /// <summary>The private parts of the game that are used by name.</summary>
    private static void Members()
    {
        MethodInfo show = Hooks.FindType("Assembly-CSharp", "PictureFrame")?.GetMethod("SetTexture", Any);
        Check("wall: the game still has its own way to fill a frame", show?.GetParameters().Length == 1 && show.GetParameters()[0].ParameterType == typeof(Texture2D) && show.ReturnType == typeof(void));

        // A frame that is given a friend's picture calls off its own one, also while that is still being loaded.
        var frame = (PictureFrame)FormatterServices.GetUninitializedObject(typeof(PictureFrame));
        var other = (PictureFrame)FormatterServices.GetUninitializedObject(typeof(PictureFrame));
        ScreenshotManager.AddRequest("test.jpg", frame);
        ScreenshotManager.AddRequest("test.jpg", other);
        bool loads = ScreenshotManager.HasPendingRequests(frame);
        ScreenshotManager.RemoveRequest("test.jpg", frame);
        ScreenshotManager.RemoveRequest("test.jpg", frame);
        ScreenshotManager.RemoveRequest("another.jpg", frame);
        Check("wall: a picture that is still being loaded can be called off, for this frame only", loads && !ScreenshotManager.HasPendingRequests(frame)
            && ScreenshotManager.HasPendingRequests(other));
        ScreenshotManager.RemoveAllRequests(other);

        var shelf = new HomeMemory.Shelf(5);
        Guid a = Guid.NewGuid(), b = Guid.NewGuid();
        shelf.Put(a, "x");
        shelf.Put(b, "y");
        Check("home: something can be forgotten again", shelf.Remove(a) && !shelf.Remove(a) && shelf.Get(a) == null && shelf.Get(b) == "y" && shelf.Count == 1);
    }

    // ---------- Small pictures that Windows can't write itself, 37 x 29 ----------

    private const string Restarts =
            "/9j/4AAQSkZJRgABAQAAAQABAAD/2wBDAAoHBwgHBgoICAgLCgoLDhgQDg0NDh0VFhEYIx8lJCIfIiEmKzcvJik0KSEiMEExNDk7Pj4+JS5ESU"
            + "M8SDc9Pjv/2wBDAQoLCw4NDhwQEBw7KCIoOzs7Ozs7Ozs7Ozs7Ozs7Ozs7Ozs7Ozs7Ozs7Ozs7Ozs7Ozs7Ozs7Ozs7Ozs7Ozs7Ozv/wAARCAAd"
            + "ACUDASIAAhEBAxEB/8QAHwAAAQUBAQEBAQEAAAAAAAAAAAECAwQFBgcICQoL/8QAtRAAAgEDAwIEAwUFBAQAAAF9AQIDAAQRBRIhMUEGE1FhBy"
            + "JxFDKBkaEII0KxwRVS0fAkM2JyggkKFhcYGRolJicoKSo0NTY3ODk6Q0RFRkdISUpTVFVWV1hZWmNkZWZnaGlqc3R1dnd4eXqDhIWGh4iJipKT"
            + "lJWWl5iZmqKjpKWmp6ipqrKztLW2t7i5usLDxMXGx8jJytLT1NXW19jZ2uHi4+Tl5ufo6erx8vP09fb3+Pn6/8QAHwEAAwEBAQEBAQEBAQAAAA"
            + "AAAAECAwQFBgcICQoL/8QAtREAAgECBAQDBAcFBAQAAQJ3AAECAxEEBSExBhJBUQdhcRMiMoEIFEKRobHBCSMzUvAVYnLRChYkNOEl8RcYGRom"
            + "JygpKjU2Nzg5OkNERUZHSElKU1RVVldYWVpjZGVmZ2hpanN0dXZ3eHl6goOEhYaHiImKkpOUlZaXmJmaoqOkpaanqKmqsrO0tba3uLm6wsPExc"
            + "bHyMnK0tPU1dbX2Nna4uPk5ebn6Onq8vP09fb3+Pn6/90ABAAC/9oADAMBAAIRAxEAPwDgobAIOlTGD0Faht+wFPisi7dK9zOM+UF7CgcuAxOz"
            + "bMuKyLt0rWs9L6ErWpZ6X0ytbENiEHSvLy7CuT9vXPrsPmHRM//QrxWAVcYorb8j2or1p5/h6cnBdD9BhiW4rUwYrIu3Staz0vpla0LOzjOK2Y"
            + "LWNV4r5rLML7R+2qu5+C4fHNWSP//R6OGxCL0qQ2/bFaZiWnR26s3NeLneeOC9jS0OPAYh7szEsiwziiungsoylFfMxw1Woudvc+mjjrI//9k=";

    private const string HalfWide =
            "/9j/4AAQSkZJRgABAQAAAQABAAD/2wBDAAoHBwgHBgoICAgLCgoLDhgQDg0NDh0VFhEYIx8lJCIfIiEmKzcvJik0KSEiMEExNDk7Pj4+JS5ESU"
            + "M8SDc9Pjv/2wBDAQoLCw4NDhwQEBw7KCIoOzs7Ozs7Ozs7Ozs7Ozs7Ozs7Ozs7Ozs7Ozs7Ozs7Ozs7Ozs7Ozs7Ozs7Ozs7Ozs7Ozv/wAARCAAd"
            + "ACUDASEAAhEBAxEB/8QAHwAAAQUBAQEBAQEAAAAAAAAAAAECAwQFBgcICQoL/8QAtRAAAgEDAwIEAwUFBAQAAAF9AQIDAAQRBRIhMUEGE1FhBy"
            + "JxFDKBkaEII0KxwRVS0fAkM2JyggkKFhcYGRolJicoKSo0NTY3ODk6Q0RFRkdISUpTVFVWV1hZWmNkZWZnaGlqc3R1dnd4eXqDhIWGh4iJipKT"
            + "lJWWl5iZmqKjpKWmp6ipqrKztLW2t7i5usLDxMXGx8jJytLT1NXW19jZ2uHi4+Tl5ufo6erx8vP09fb3+Pn6/8QAHwEAAwEBAQEBAQEBAQAAAA"
            + "AAAAECAwQFBgcICQoL/8QAtREAAgECBAQDBAcFBAQAAQJ3AAECAxEEBSExBhJBUQdhcRMiMoEIFEKRobHBCSMzUvAVYnLRChYkNOEl8RcYGRom"
            + "JygpKjU2Nzg5OkNERUZHSElKU1RVVldYWVpjZGVmZ2hpanN0dXZ3eHl6goOEhYaHiImKkpOUlZaXmJmaoqOkpaanqKmqsrO0tba3uLm6wsPExc"
            + "bHyMnK0tPU1dbX2Nna4uPk5ebn6Onq8vP09fb3+Pn6/9oADAMBAAIRAxEAPwDgobAIOlTGD0FfdZrjI4XD8qFgKvM0Pisi7dK1rPS+hK18HgIP"
            + "E4jnZ9phsRyo1orAKuMUV9upwguU9eNbQxDb9gKfFZF26V8RnePdetyRPyLL6tlc1rPS+mVrYhsQg6V6uW01h6POz6fD4i7SJfI9qK8OvnFqst"
            + "T6WE/dRgxWRdula1npfTK152AhLE4jnZ+N4bEWSNiGxCL0qQ2/bFe5nGNWGociPpsBVuxyWRYZxRX5nKrObcj62Nb3UUbOzjOK2YLWNV4r9Fym"
            + "moUeZH4hQqybJjEtOjt1Zua+Oz3FTqVuVn2eXzaRqQWUZSiijhoOmj31WlY//9k=";

    private const string Full =
            "/9j/4AAQSkZJRgABAQAAAQABAAD/2wBDAAoHBwgHBgoICAgLCgoLDhgQDg0NDh0VFhEYIx8lJCIfIiEmKzcvJik0KSEiMEExNDk7Pj4+JS5ESU"
            + "M8SDc9Pjv/2wBDAQoLCw4NDhwQEBw7KCIoOzs7Ozs7Ozs7Ozs7Ozs7Ozs7Ozs7Ozs7Ozs7Ozs7Ozs7Ozs7Ozs7Ozs7Ozs7Ozs7Ozv/wAARCAAd"
            + "ACUDAREAAhEBAxEB/8QAHwAAAQUBAQEBAQEAAAAAAAAAAAECAwQFBgcICQoL/8QAtRAAAgEDAwIEAwUFBAQAAAF9AQIDAAQRBRIhMUEGE1FhBy"
            + "JxFDKBkaEII0KxwRVS0fAkM2JyggkKFhcYGRolJicoKSo0NTY3ODk6Q0RFRkdISUpTVFVWV1hZWmNkZWZnaGlqc3R1dnd4eXqDhIWGh4iJipKT"
            + "lJWWl5iZmqKjpKWmp6ipqrKztLW2t7i5usLDxMXGx8jJytLT1NXW19jZ2uHi4+Tl5ufo6erx8vP09fb3+Pn6/8QAHwEAAwEBAQEBAQEBAQAAAA"
            + "AAAAECAwQFBgcICQoL/8QAtREAAgECBAQDBAcFBAQAAQJ3AAECAxEEBSExBhJBUQdhcRMiMoEIFEKRobHBCSMzUvAVYnLRChYkNOEl8RcYGRom"
            + "JygpKjU2Nzg5OkNERUZHSElKU1RVVldYWVpjZGVmZ2hpanN0dXZ3eHl6goOEhYaHiImKkpOUlZaXmJmaoqOkpaanqKmqsrO0tba3uLm6wsPExc"
            + "bHyMnK0tPU1dbX2Nna4uPk5ebn6Onq8vP09fb3+Pn6/9oADAMBAAIRAxEAPwDgobAIOlfp6lChA8+lXuTGD0FfK5pm9rpM93DTHxWRdulfE1K8"
            + "68z3qNaxrWel9CVr3svwV9WejDEmtFYBVxivp4uFNWO2Fe6MQ2/YCvEzTN7XSZ+KYaY+KyLt0r4mpXnXme9RrWNaz0vpla97L8FfVnoQxJsQ2I"
            + "QdK+ldSFCB6FGtcl8j2r5bGZxapZM9qlP3TBisi7dK+aqV515n4tRrWNaz0vpla93L8FfVnoQxJsQ2IRelfSupChA9CjXuSG37Yr4/NM33SZ7u"
            + "GmOSyLDOK+MqYidSVz3KdayKNnZxnFfXZfh4t3Z+FwrSNmC1jVeK+tjanDQ7qVRsmMS18pmuOqJNI9zDSY6O3Vm5r4WrWlUnqe/Rm0akFlGUr2"
            + "MLh4uFz0I1pWP/2Q==";

    private const string Grey =
            "/9j/4AAQSkZJRgABAQAAAQABAAD/2wBDAAoHBwgHBgoICAgLCgoLDhgQDg0NDh0VFhEYIx8lJCIfIiEmKzcvJik0KSEiMEExNDk7Pj4+JS5ESU"
            + "M8SDc9Pjv/wAALCAAdACUBAREA/8QAHwAAAQUBAQEBAQEAAAAAAAAAAAECAwQFBgcICQoL/8QAtRAAAgEDAwIEAwUFBAQAAAF9AQIDAAQRBRIh"
            + "MUEGE1FhByJxFDKBkaEII0KxwRVS0fAkM2JyggkKFhcYGRolJicoKSo0NTY3ODk6Q0RFRkdISUpTVFVWV1hZWmNkZWZnaGlqc3R1dnd4eXqDhI"
            + "WGh4iJipKTlJWWl5iZmqKjpKWmp6ipqrKztLW2t7i5usLDxMXGx8jJytLT1NXW19jZ2uHi4+Tl5ufo6erx8vP09fb3+Pn6/9oACAEBAAA/AOCh"
            + "sAg6VMYPQU+KyLt0rWs9L6ErWtFYBVxisQ2/YCnxWRdula1npfTK1sQ2IQdKl8j2rBisi7dK1rPS+mVrYhsQi9KkNv2xTksiwziqNnZxnFbMFr"
            + "Gq8VMYlp0durNzWpBZRlK//9k=";

    private const string Progressive =
            "/9j/4AAQSkZJRgABAQAAAQABAAD/2wBDAAoHBwgHBgoICAgLCgoLDhgQDg0NDh0VFhEYIx8lJCIfIiEmKzcvJik0KSEiMEExNDk7Pj4+JS5ESU"
            + "M8SDc9Pjv/2wBDAQoLCw4NDhwQEBw7KCIoOzs7Ozs7Ozs7Ozs7Ozs7Ozs7Ozs7Ozs7Ozs7Ozs7Ozs7Ozs7Ozs7Ozs7Ozs7Ozs7Ozv/wgARCAAd"
            + "ACUDASIAAhEBAxEB/8QAGAABAQEBAQAAAAAAAAAAAAAABAACBQH/xAAXAQEBAQEAAAAAAAAAAAAAAAAFAwQG/9oADAMBAAIQAxAAAAHgbVrdIq"
            + "1Myrkm19wFoaZwRtK9kuW6kYn/AP/EABkQAAMAAwAAAAAAAAAAAAAAAAABAgMREv/aAAgBAQABBQJQaFBGIUHIoIxCg0KCMQoOTgiEKUaFIoR/"
            + "/8QAGBEBAQEBAQAAAAAAAAAAAAAAAwABBCH/2gAIAQMBAT8BBI+ixPI3gSx7/8QAHBEAAQUBAQEAAAAAAAAAAAAAAgADBBEiARIh/9oACAECAQ"
            + "E/AZk+sAo7V7Ndntj2lGa9bJTZ1YFcbIvq/8QAFBABAAAAAAAAAAAAAAAAAAAAQP/aAAgBAQAGPwIn/8QAGBAAAwEBAAAAAAAAAAAAAAAAAAER"
            + "EGH/2gAIAQEAAT8hnmjOBFYozgTzRnAmsKsCyIENkh//2gAMAwEAAgADAAAAEOADe8MP/8QAGREBAQADAQAAAAAAAAAAAAAAAQARITFB/9oACA"
            + "EDAQE/EOat4DOjchgJutgL/8QAGBEBAQEBAQAAAAAAAAAAAAAAAQARMUH/2gAIAQIBAT8QA2ytwfLZrsx4w23t/8QAGxAAAwEAAwEAAAAAAAAA"
            + "AAAAAAExESFBUXH/2gAIAQEAAT8QSsH5Q+RBsLwwfRIfIhoQsPkfIhoRIfTB6bgxhxAZcgHj/9k=";

    private const string FourInks =
            "/9j/7gAOQWRvYmUAZAAAAAAA/9sAQwAKBwcIBwYKCAgICwoKCw4YEA4NDQ4dFRYRGCMfJSQiHyIhJis3LyYpNCkhIjBBMTQ5Oz4+PiUuRElDPE"
            + "g3PT47/8AAFAgAHQAlBEMRAE0RAFkRAEsRAP/EAB8AAAEFAQEBAQEBAAAAAAAAAAABAgMEBQYHCAkKC//EALUQAAIBAwMCBAMFBQQEAAABfQEC"
            + "AwAEEQUSITFBBhNRYQcicRQygZGhCCNCscEVUtHwJDNicoIJChYXGBkaJSYnKCkqNDU2Nzg5OkNERUZHSElKU1RVVldYWVpjZGVmZ2hpanN0dX"
            + "Z3eHl6g4SFhoeIiYqSk5SVlpeYmZqio6Slpqeoqaqys7S1tre4ubrCw8TFxsfIycrS09TV1tfY2drh4uPk5ebn6Onq8fLz9PX29/j5+v/aAA4E"
            + "QwBNAFkASwAAPwDyzTe1eZf2R/s16hbW1rotkCQAQK9mrrdM7Uf2R/s15z438biNXiik9uDRXXab2o/sj/ZryKaa61q9wNzAmiut03tR/ZH+zX"
            + "pfgfwOWKSyx+/IorqbT/VUf2R/s165a2drp8CxEKOKK+TtN7V3X9j/AOzXmvjfxuI1eKKT24NFdbpnaj+x/wDZryKaa61q9wNzAmiuu03tR/Y/"
            + "+zXpfgfwOWKSyx+/IorrdN7Uf2P/ALNesolroll/CpAorqbT/VUf2P8A7NeeeIvHax3+xJOBnvRXydpvau6/sf8A2a8emmutavcDcwJorrdM7U"
            + "f2P/s16X4H8DlikssfvyKK67Te1H9j/wCzXrKJa6JZfwqQKK63Te1H9j/7NeX+OPHGN8UUntwaK6m0/wBVR/Y/+zXk1xcXWoTNMCx5or5O03tX"
            + "a/YIv8ivQ/Avh60ldHfk/Siut0ztR9gi/wAivabO1h0+xBiQcCiuu03tR9gi/wAivOfHfiK7jV0TgfWiut03tR9gi/yK8ZuLiXUL7Eznk0V1Np"
            + "/qqPsEX+RXf+HPDlnJp+5uScdqK//Z";

    private const string Optimised =
            "/9j/4AAQSkZJRgABAQAAAQABAAD/2wBDABsSFBcUERsXFhceHBsgKEIrKCUlKFE6PTBCYFVlZF9VXVtqeJmBanGQc1tdhbWGkJ6jq62rZ4C8yb"
            + "qmx5moq6T/2wBDARweHigjKE4rK06kbl1upKSkpKSkpKSkpKSkpKSkpKSkpKSkpKSkpKSkpKSkpKSkpKSkpKSkpKSkpKSkpKSkpKT/wAARCAAd"
            + "ACUDASIAAhEBAxEB/8QAGQAAAwEBAQAAAAAAAAAAAAAAAAMEAQIF/8QAGxAAAgMBAQEAAAAAAAAAAAAAAAECAxESYTH/xAAXAQEBAQEAAAAAAA"
            + "AAAAAAAAAEAwUG/8QAHBEAAgIDAQEAAAAAAAAAAAAAAAIBAwQRIiES/9oADAMBAAIRAxEAPwDyIVYvh1wUcGxq1isnL1ypOlxEatZRVR4Pqo8K"
            + "Y1YiFNe+3NFLieNWICrgCs5aROhUP4SRq1lFVHg6qtFMIJIFRX9dMcolomNWI3gfyjYwTZPKypjlTQpcQqtAuhWsADCNPo2LT//Z";
}
