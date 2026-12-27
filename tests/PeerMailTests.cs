using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Text;
using HundoBuddy;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests;

/// <summary>Longer messages: what is on a piece, the lines they wait in, and a bad connection.</summary>
internal static class PeerMailTests
{
    private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
    private const ushort Me = 300, Friend = 7, Third = 65000;

    public static void Run()
    {
        WireTests.LoadNitrox();
        Tags();
        Packets();
        Lines();
        Limits();
        Arriving();
        Connection();
        SmallPictures();
    }

    private static MailTag Tag(byte kind, int mail, int piece, int pieces, ushort turn, ushort sender = Friend) =>
        new() { Sender = sender, Kind = kind, Mail = mail, Piece = piece, Pieces = pieces, Turn = turn };

    private static string Letters(int length, int seed = 1)
    {
        var random = new Random(seed);
        var text = new StringBuilder(length);
        for (int i = 0; i < length; i++) text.Append((char)random.Next(33, 126));
        return text.ToString();
    }

    private static void Tags()
    {
        var random = new Random(4);
        bool same = true, others = true;
        for (int n = 0; n < 5000; n++)
        {
            int pieces = random.Next(1, MailCodec.MostPieces + 1);
            MailTag tag = Tag((byte)random.Next(1, 256), random.Next(4096), random.Next(pieces), pieces, (ushort)random.Next(65536), (ushort)random.Next(65536));
            string text = Letters(random.Next(0, 40), n);
            byte[] id = MailCodec.Encode(tag);
            same &= MailCodec.TryDecode(id, MailCodec.Seal(id, text), text, out MailTag got) && got.Equals(tag);
            others &= !HandCodec.TryDecodeEvent(id, out _, out _, out _) && !HandCodec.IsPoseId(id, out _, out _)
                      && !HandCodec.TryDecodeControl(id, out _, out _, out _, out _, out _);
        }
        Check("mail: 5,000 tags are read as they were written", same);
        Check("mail: and none is taken for a hand, an event or a handshake", others);

        byte[] note = MailCodec.Encode(new MailTag { Sender = Me, Kind = MailCodec.Read, To = Third, Turn = 65535 });
        Check("mail: the note about how far somebody has read", MailCodec.TryDecode(note, MailCodec.Seal(note, ""), "", out MailTag read)
            && read.To == Third && read.Turn == 65535 && read.Sender == Me);

        byte[] whole = MailCodec.Encode(Tag(3, 9, 2, 5, 77));
        int seal = MailCodec.Seal(whole, "a piece");
        bool refused = !MailCodec.TryDecode(whole, seal, "a Piece", out _) && !MailCodec.TryDecode(whole, seal + 1, "a piece", out _)
                       && !MailCodec.TryDecode(whole, seal, null, out _) && !MailCodec.TryDecode(null, seal, "a piece", out _);
        for (int i = 0; i < 16; i++)
        {
            var damaged = (byte[])whole.Clone();
            damaged[i] ^= 0x15;
            refused &= !MailCodec.TryDecode(damaged, MailCodec.Seal(damaged, "a piece"), "a piece", out _);
        }
        byte[] odd = MailCodec.Encode(Tag(3, 9, 5, 5, 77)), many = MailCodec.Encode(Tag(3, 9, 5, MailCodec.MostPieces + 1, 77)), none = MailCodec.Encode(Tag(3, 9, 0, 0, 77));
        refused &= !MailCodec.TryDecode(odd, MailCodec.Seal(odd, ""), "", out _) && !MailCodec.TryDecode(many, MailCodec.Seal(many, ""), "", out _)
                   && !MailCodec.TryDecode(none, MailCodec.Seal(none, ""), "", out _);
        string big = Letters(MailCodec.PieceLength + 1);
        refused &= !MailCodec.TryDecode(whole, MailCodec.Seal(whole, big), big, out _);
        for (int n = 0; n < 20000; n++)
        {
            byte[] any = Guid.NewGuid().ToByteArray();
            refused &= !MailCodec.TryDecode(any, MailCodec.Seal(any, ""), "", out _);
        }
        Check("mail: anything damaged, impossible or not ours is turned down", refused);

        string name = "Ann|a\n<size=99> \u00e9\ud83d\ude00";
        Check("mail: any text can be packed in plain letters", MailCodec.IsPlain(MailCodec.Pack(name)) && !MailCodec.Pack(name).Contains("|")
            && MailCodec.Unpack(MailCodec.Pack(name)) == name && MailCodec.Unpack("not base64!") == null && MailCodec.Unpack("") == "");
    }

    private static void Packets()
    {
        string missing = "";
        try { if (!NitroxBridge.ResolveMail()) missing = "not resolved"; } catch (Exception e) { missing = e.Message; }
        Check("mail: everything needed from Nitrox was found", missing == "", missing);

        Type packetType = Hooks.FindType("Nitrox.Model", "Nitrox.Model.Packets.Packet");
        packetType.GetMethod("InitSerializer", Any).Invoke(null, null);
        byte[] Bytes(object packet) => (byte[])packetType.GetMethod("Serialize", Type.EmptyTypes).Invoke(packet, null);
        object Again(byte[] bytes) => packetType.GetMethod("Deserialize", new[] { typeof(byte[]) }).Invoke(null, new object[] { bytes });

        MailTag tag = Tag(3, 4095, 499, 500, 65535, Me);
        string piece = Letters(MailCodec.PieceLength);
        byte[] sent = Bytes(NitroxBridge.MailPacket(Me, MailCodec.Encode(tag), piece));
        bool arrived = NitroxBridge.ReadMail(Again(sent), out byte[] id, out int seal, out string text) && text == piece
                       && MailCodec.TryDecode(id, seal, text, out MailTag got) && got.Equals(tag);
        Check("mail: a piece goes through Nitrox's own packet and back", arrived, $"{sent.Length} bytes");
        // LiteNetLib starts at 1024 bytes for a packet and takes a few of them for itself. Nitrox adds none.
        Check("mail: the largest piece fits into one network packet", sent.Length <= 1000, $"{sent.Length} bytes");

        MailTag note = new() { Sender = Me, Kind = MailCodec.Read, To = Friend, Turn = 5 };
        byte[] small = Bytes(NitroxBridge.MailPacket(Me, MailCodec.Encode(note), ""));
        Check("mail: the note without a text too", NitroxBridge.ReadMail(Again(small), out id, out seal, out text)
            && MailCodec.TryDecode(id, seal, text, out got) && got.Equals(note), $"{small.Length} bytes");

        object ladder = Again(Bytes(NitroxBridge.MailPacket(Me, Guid.NewGuid().ToByteArray(), "cyclops_ladder")));
        Check("mail: a friend on a ladder is left to Nitrox", !NitroxBridge.ReadMail(ladder, out _, out _, out _) && !NitroxBridge.ReadMail(null, out _, out _, out _));
        PropertyInfo starts = ladder.GetType().GetProperty("StartPlaying");
        Check("mail: a piece never says that somebody starts to climb", !(bool)starts.GetValue(Again(sent)));
    }

    private static bool Go(MailOutbox box, float now, out MailTag tag, out string piece)
    {
        if (!box.Next(Me, now, out tag, out piece)) return false;
        box.Sent(now);
        return true;
    }

    private static void Lines()
    {
        var box = new MailOutbox(0);
        box.SetReaders(new List<ushort> { Friend }, 0f);
        string large = Letters(60 * MailCodec.PieceLength);
        box.Post(PeerMail.Picture, large);
        bool busy = box.HasLong && !box.IsEmpty;
        Go(box, 0f, out MailTag a, out _);
        box.Post(PeerMail.Wall, "one");
        box.Post(PeerMail.Want, "two");
        Go(box, 0f, out MailTag b, out string one);
        Go(box, 0f, out MailTag c, out string two);
        Go(box, 0f, out MailTag d, out string more);
        Check("mail: a short one goes before the rest of a long one", busy && a.Kind == PeerMail.Picture && b.Kind == PeerMail.Wall && one == "one"
            && c.Kind == PeerMail.Want && two == "two" && d.Kind == PeerMail.Picture && d.Piece == 1 && more == large.Substring(900, 900) && d.Mail == a.Mail);

        int extra = 0;
        while (Go(box, 1f, out _, out _)) extra++;
        Check("mail: after a few pieces it waits for the reader", extra == MailOutbox.Window - 4, $"{extra + 4} on their way");
        box.Heard(Friend, 4, 1f);
        extra = 0;
        while (Go(box, 1f, out _, out _)) extra++;
        Check("mail: and goes on as far as they have read", extra == 4);
        box.Heard(Friend, 3, 2f);
        box.Heard(Friend, 1000, 2f);
        box.Heard(Third, 16, 2f);
        Check("mail: an old note, an impossible one and one from a stranger change nothing", !box.Next(Me, 2f, out _, out _));
        bool early = box.Next(Me, 1f + MailOutbox.Patience - 0.1f, out _, out _);
        bool late = box.Next(Me, 1f + MailOutbox.Patience + 0.1f, out _, out _);
        Check("mail: a reader who never answers slows it down, but doesn't stop it", !early && late);

        box.SetReaders(new List<ushort> { Friend, Third }, 20f);
        MailTag last = default;
        for (int i = 0; i < 5; i++) Go(box, 20f, out last, out _);
        box.Heard(Friend, last.Turn, 20f);
        extra = 0;
        while (Go(box, 20f, out _, out _)) extra++;
        Check("mail: the slowest reader sets the pace", extra == MailOutbox.Window - 5, $"{extra}");
        bool stuck = !box.Next(Me, 20f, out _, out _);
        box.SetReaders(new List<ushort> { Friend }, 20f);
        Check("mail: until they leave", stuck && box.Next(Me, 20f, out _, out _));

        box.Post(PeerMail.Want, "x");
        box.Drop(PeerMail.Picture);
        Check("mail: a picture on its way can be stopped, the rest stays", !box.HasLong && !box.IsEmpty && Go(box, 20f, out MailTag left, out _) && left.Kind == PeerMail.Want && box.IsEmpty);

        // After a long silence the reader must get their time to answer from the first new piece on.
        var quiet = new MailOutbox(5);
        quiet.SetReaders(new List<ushort> { Friend }, 0f);
        quiet.Post(PeerMail.Picture, large);
        int first = 0;
        while (Go(quiet, 500f, out _, out _)) first++;
        Check("mail: the first mail after a long silence waits as well", first == MailOutbox.Window, $"{first}");
        bool wraps = true;
        var many = new MailOutbox(4090);
        many.SetReaders(new List<ushort> { Friend }, 0f);
        for (int i = 0; i < 70000; i++)
        {
            wraps &= many.Post(PeerMail.Want, "x") && Go(many, 0f, out MailTag t, out _) && t.Mail < 4096;
            many.Heard(Friend, (ushort)(i + 1), 0f);
        }
        Check("mail: counting starts again after 65,536 pieces without a stop", wraps);
    }

    private static void Limits()
    {
        var box = new MailOutbox(0);
        Check("mail: too long, or with letters that aren't plain, is refused", !box.Post(1, new string('a', PeerMail.LongestText + 1))
            && box.Post(1, new string('a', PeerMail.LongestText)) && !box.Post(1, "\u00e9") && !box.Post(1, "tab\t") && box.Post(1, "line\nline") && box.Post(1, ""));
        int more = 0;
        while (more < 100 && box.Post(1, "x")) more++;
        Check("mail: only so many can wait", more == MailOutbox.MostWaiting - 3, $"{more + 3}");

        bool slower = true;
        for (int hands = 5; hands <= 60; hands++) slower &= 1f / PeerMail.Gap(hands) < hands && 1f / PeerMail.Gap(hands) <= 15.001f;
        Check("mail: always slower than the hands", slower, $"{1 / PeerMail.Gap(30):F0} pieces a second for 30 hands");
        Check("mail: a picture of the largest size can be sent", (PhotoPrints.MostBytes + 2) / 3 * 4 <= PeerMail.LongestText);
        Check("mail: HundoBuddy's own numbers for it differ", new[] { PeerMail.Wall, PeerMail.Want, PeerMail.Picture, PeerMail.Smile, PeerMail.Tennis, PeerMail.Pool, PeerMail.PoolSeen, MailCodec.Read }.Distinct().Count() == 8);
    }

    private static void Arriving()
    {
        string text = Letters(7 * MailCodec.PieceLength + 13);
        int pieces = MailCodec.PiecesOf(text);
        var inbox = new MailInbox();
        string got = null;
        bool early = false;
        foreach (int i in new[] { 3, 0, 3, 7, 1, 6, 2, 2, 4, 5 })
        {
            early |= got != null;
            got = inbox.Take(Tag(3, 1, i, pieces, 0), MailCodec.Piece(text, i), 0f) ?? got;
        }
        Check("mail: put together in any order, with pieces that come twice", pieces == 8 && got == text && !early && inbox.Open == 0);
        Check("mail: an empty one arrives too", MailCodec.PiecesOf("") == 1 && inbox.Take(Tag(6, 2, 0, 1, 0), MailCodec.Piece("", 0), 0f) == "");

        for (int mail = 0; mail < 50; mail++) inbox.Take(Tag(3, mail, 0, 2, 0), "a", 0f);
        inbox.Take(Tag(3, 1, 0, 2, 0, Third), "a", 0f);
        bool newest = inbox.Take(Tag(3, 49, 1, 2, 0), "b", 0f) == "ab", oldest = inbox.Take(Tag(3, 0, 1, 2, 0), "b", 0f) == null;
        Check("mail: each player can only have a few unfinished", inbox.Open == MailInbox.MostOpen + 1 && newest && oldest, $"{inbox.Open}");
        inbox.Take(Tag(3, 700, 0, 2, 0), "a", MailInbox.KeepFor + 1f);
        Check("mail: what never gets finished is thrown away", inbox.Open == 1);
        var crowded = new MailInbox();
        for (int i = 0; i < 1000; i++)
        {
            crowded.Take(new MailTag { Sender = (ushort)i, Kind = 1, Mail = 1, Piece = 0, Pieces = 2 }, "a", 0f);
        }
        Check("mail: and all players together too, whoever they say they are", crowded.Open == MailInbox.MostInAll, $"{crowded.Open}");
        Check("mail: another mail with the same number starts afresh", inbox.Take(Tag(3, 700, 1, 3, 0), "b", 130f) == null && inbox.Take(Tag(3, 700, 0, 3, 0), "a", 130f) == null
            && inbox.Take(Tag(3, 700, 2, 3, 0), "c", 130f) == "abc");
    }

    /// <summary>One direction of a connection as LiteNetLib keeps it: everything arrives, in order, and a lost packet is sent again.</summary>
    private sealed class Hop
    {
        private readonly Random _random;
        private readonly float _least, _most, _loss, _bytesPerSecond;
        private readonly Queue<(float At, object What)> _coming = new();
        private float _lineFree, _last;

        public Hop(int seed, float least, float most, float loss, float bytesPerSecond)
        {
            _random = new Random(seed);
            _least = least;
            _most = most;
            _loss = loss;
            _bytesPerSecond = bytesPerSecond;
        }

        public int Count => _coming.Count;

        public void Send(object what, int bytes, float now)
        {
            _lineFree = Math.Max(_lineFree, now) + bytes / _bytesPerSecond;
            float at = _lineFree;
            while (_random.NextDouble() < _loss) at += 0.025f + 2.1f * (_least + _most);
            at += _least + (float)_random.NextDouble() * (_most - _least);
            _last = Math.Max(_last, at);
            _coming.Enqueue((_last, what));
        }

        public bool Arrives(float now, out object what)
        {
            what = null;
            if (_coming.Count == 0 || _coming.Peek().At > now) return false;
            what = _coming.Dequeue().What;
            return true;
        }
    }

    // A picture from me to a friend, with the friend's notes coming back. In between I open a door every half second.
    private static void Play(string name, float least, float most, float loss, float bytesPerSecond, float mostSeconds, float mostDoor)
    {
        const float Frame = 1f / 90;
        string text = Letters(133_000);
        var outbox = new MailOutbox(1);
        var inbox = new MailInbox();
        var there = new Hop(11, least, most, loss, bytesPerSecond);
        var back = new Hop(12, least, most, loss, bytesPerSecond);
        outbox.SetReaders(new List<ushort> { Friend }, 0f);
        outbox.Post(PeerMail.Picture, text);
        float next = 0f, door = 0f, worstDoor = 0f, now = 0f;
        int longest = 0;
        string got = null;
        for (; now < 400f && got == null; now += Frame)
        {
            if (now >= next && Go(outbox, now, out MailTag tag, out string piece))
            {
                there.Send((tag, piece), 1000, now);
                next = now + PeerMail.Gap(30);
            }
            if (now >= door)
            {
                there.Send(now, 60, now);
                door = now + 0.5f;
            }
            longest = Math.Max(longest, there.Count);
            while (there.Arrives(now, out object what))
            {
                if (what is float opened)
                {
                    worstDoor = Math.Max(worstDoor, now - opened);
                    continue;
                }
                var (t, p) = ((MailTag, string))what;
                if (t.Turn % 4 == 0 || t.Piece == t.Pieces - 1) back.Send(t.Turn, 80, now);
                got = inbox.Take(t, p, now) ?? got;
            }
            while (back.Arrives(now, out object read)) outbox.Heard(Friend, (ushort)read, now);
        }
        Check($"mail: 100 KB over {name}", got == text && now <= mostSeconds && worstDoor <= mostDoor,
            $"{now:F1} s, a door in between shows after {worstDoor * 1000:F0} ms at most, {longest} packets on their way at most");
    }

    private static void Connection()
    {
        Play("a good connection", 0.005f, 0.015f, 0f, 1_000_000f, 11f, 0.05f);
        Play("40 to 80 ms with 2 percent loss", 0.04f, 0.08f, 0.02f, 1_000_000f, 16f, 0.75f);
        Play("150 ms with 5 percent loss", 0.12f, 0.15f, 0.05f, 1_000_000f, 60f, 2.5f);
        // 64 kbit a second is less than the mail would take. It has to slow down instead of filling the line.
        Play("a line that is too slow for it", 0.04f, 0.08f, 0.02f, 8_000f, 40f, 2.5f);
    }

    /// <summary>
    /// Pictures of every small size, from the question to the last piece. The lines they wait in are the real ones, and so
    /// is PhotoWall's look once a second at whether the last one is done. Once it took a small one for done after a second.
    /// </summary>
    private static void SmallPictures()
    {
        const float Frame = 1f / 90, AskAgain = 60f, LookEvery = 1f;
        const string Name = "00112233445566aa";
        void Set(object on, string field, object value) => (on as Type ?? on.GetType()).GetField(field, Any).SetValue(on is Type ? null : on, value);

        // The picture hangs in a frame of this world. Unity isn't running, so the frame is only told that it is there.
        var frame = (PictureFrame)FormatterServices.GetUninitializedObject(typeof(PictureFrame));
        typeof(UnityEngine.Object).GetField("m_CachedPtr", Any).SetValue(frame, new IntPtr(1));
        object hung = Activator.CreateInstance(typeof(PhotoWall).GetNestedType("Hung", Any), true);
        Guid id = Guid.NewGuid();
        Set(hung, "Frame", frame);
        Set(hung, "Id", id);
        Set(hung, "IsNamed", true);
        var frames = (System.Collections.IList)typeof(PhotoWall).GetField("Frames", Any).GetValue(null);
        frames.Add(hung);
        var wall = new WallBook();
        wall.Change(id, Name, "Anna", 1, 100);
        Set(typeof(PhotoWall), "_book", wall);
        var outbox = (MailOutbox)typeof(PeerMail).GetField("Outbox", Any).GetValue(null);
        var stopGiving = (Action<bool>)Delegate.CreateDelegate(typeof(Action<bool>), typeof(PhotoWall).GetMethod("StopGiving", Any));

        string large = Letters(60 * MailCodec.PieceLength), lost = "", late = "", times = "";
        foreach (int hands in new[] { 10, 20, 30, 60 })
        {
            for (int pieces = 1; pieces <= 60; pieces++)
            {
                string picture = large.Substring(0, pieces * MailCodec.PieceLength - 7), got = null;
                var inbox = new MailInbox();
                Hop there = new(1, 0.03f, 0.03f, 0f, 1_000_000f), back = new(2, 0.03f, 0.03f, 0f, 1_000_000f);
                PeerMail.Reset();
                PeerMail.Readers.Add(Friend);
                outbox.SetReaders(PeerMail.Readers, 0f);
                Set(typeof(PhotoWall), "_giving", null);
                bool wanted = false;
                float ask = 0f, look = 0.4f, next = 0f, now = 0f;
                for (; now < 2.5f * AskAgain && got == null; now += Frame)
                {
                    if (now >= ask)
                    {
                        wanted = true;
                        ask += AskAgain;
                    }
                    if (now >= look)
                    {
                        look += LookEvery;
                        stopGiving(true);
                        if (wanted && !PeerMail.IsBusy && PeerMail.Send(PeerMail.Picture, picture))
                        {
                            wanted = false;
                            Set(typeof(PhotoWall), "_giving", Name);
                        }
                    }
                    if (now >= next && Go(outbox, now, out MailTag tag, out string piece))
                    {
                        there.Send((tag, piece), 1000, now);
                        next = now + PeerMail.Gap(hands);
                    }
                    while (there.Arrives(now, out object what))
                    {
                        var (t, p) = ((MailTag, string))what;
                        if (t.Turn % 4 == 0 || t.Piece == t.Pieces - 1) back.Send(t.Turn, 80, now);
                        got = inbox.Take(t, p, now) ?? got;
                    }
                    while (back.Arrives(now, out object read)) outbox.Heard(Friend, (ushort)read, now);
                }
                if (got != picture) lost += $"{pieces}@{hands} ";
                else if (now > 1f + pieces * (PeerMail.Gap(hands) + Frame)) late += $"{pieces}@{hands} ";
                if (pieces is 1 or 17 or 40 or 60) times += $"{pieces}@{hands} {now:F1} s, ";
            }
        }
        Check("mail: a small picture arrives whole, at the first try", lost == "", lost);
        Check("mail: and as fast as its pieces may go", late == "", late.Length > 0 ? late : times.TrimEnd(' ', ','));

        PeerMail.Send(PeerMail.Picture, large.Substring(0, 20 * MailCodec.PieceLength));
        PeerMail.Send(PeerMail.Want, "x");
        Set(typeof(PhotoWall), "_giving", Name);
        Go(outbox, 0f, out _, out _);
        frames.Clear();
        stopGiving(true);
        Check("mail: one that was taken down meanwhile is stopped", !PeerMail.IsBusy
            && (outbox.IsEmpty || (Go(outbox, 0f, out MailTag left, out _) && left.Kind == PeerMail.Want && outbox.IsEmpty)));
        PeerMail.Reset();
        Set(typeof(PhotoWall), "_book", null);
    }
}
