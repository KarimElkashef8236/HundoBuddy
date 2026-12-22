using System;
using System.Linq;
using HundoBuddy;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests;

internal static class CodecTests
{
    private static readonly Random Rnd = new(20260200);

    public static FingerCurls RandomCurls()
    {
        var c = new FingerCurls { Flags = (byte)Rnd.Next(0, 4) };
        for (int i = 0; i < FingerCurls.PerHand; i++)
        {
            c.Left[i] = (float)Rnd.NextDouble();
            c.Right[i] = (float)Rnd.NextDouble();
        }
        return c;
    }

    public static HandPose SomePose() => new()
    {
        Lx = -0.31f, Ly = 0.12f, Lz = 0.44f, Lqw = 1f, Rx = 0.3f, Ry = -0.2f, Rz = 0.4f, Rqy = 0.6f, Rqw = 0.8f, Flags = 3,
    };

    public static void Run()
    {
        FingersRoundTrip();
        FingersRejectDamage();
        FingersOddInput();
        Control();
        BoneTable();
    }

    private static void FingersRoundTrip()
    {
        double worst = 0;
        bool all = true, whole = true;
        var f = new float[FingerCodec.Floats];
        var got = new FingerCurls();
        for (int n = 0; n < 50000; n++)
        {
            FingerCurls c = RandomCurls();
            ushort sender = (ushort)Rnd.Next(0, 65536);
            byte seq = (byte)Rnd.Next(0, 256);
            FingerCodec.Encode(sender, seq, c, f);
            whole &= f.All(x => x >= 0 && x < 16777216f && Math.Floor(x) == x);
            all &= FingerCodec.TryDecode(sender, seq, f, got) && got.Flags == c.Flags;
            for (int i = 0; i < FingerCurls.PerHand; i++)
            {
                worst = Math.Max(worst, Math.Max(Math.Abs(got.Left[i] - c.Left[i]), Math.Abs(got.Right[i] - c.Right[i])));
            }
        }
        Check("fingers: 50,000 random hands survive packing", all);
        Check("fingers: within 0.2% of the real curl", worst <= 0.5 / 255 + 1e-6, $"worst {worst:P3}");
        Check("fingers: every value is a whole number a float holds exactly", whole);
    }

    private static void FingersRejectDamage()
    {
        var f = new float[FingerCodec.Floats];
        var got = new FingerCurls();
        int accepted = 0, tries = 0;
        for (int n = 0; n < 2000; n++)
        {
            FingerCodec.Encode(7, 9, RandomCurls(), f);
            for (int i = 0; i < 6; i++) // The seventh is unused.
            {
                for (int bit = 0; bit < 24; bit++)
                {
                    var damaged = (float[])f.Clone();
                    damaged[i] = (uint)damaged[i] ^ (1u << bit);
                    tries++;
                    if (FingerCodec.TryDecode(7, 9, damaged, got)) accepted++;
                }
            }
        }
        Check("fingers: any single flipped bit is rejected", accepted == 0, $"{accepted} of {tries} accepted");

        FingerCodec.Encode(7, 9, RandomCurls(), f);
        Check("fingers: another sender's entry is rejected", !FingerCodec.TryDecode(8, 9, f, got));
        Check("fingers: an entry for another hand pose is rejected", !FingerCodec.TryDecode(7, 10, f, got));
        foreach (float bad in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity, -1f, 0.5f, 16777216f, float.MaxValue })
        {
            bool any = false;
            for (int i = 0; i < 6; i++)
            {
                var damaged = (float[])f.Clone();
                damaged[i] = bad;
                any |= FingerCodec.TryDecode(7, 9, damaged, got);
            }
            Check($"fingers: {bad} is rejected", !any);
        }
        Check("fingers: null and wrong length are rejected", !FingerCodec.TryDecode(7, 9, null, got) && !FingerCodec.TryDecode(7, 9, new float[14], got));
        f[6] = 12345f;
        Check("fingers: the unused value may be anything", FingerCodec.TryDecode(7, 9, f, got));
        Check("fingers: all zeros isn't mistaken for an entry", !FingerCodec.TryDecode(0, 0, new float[FingerCodec.Floats], got));
    }

    private static void FingersOddInput()
    {
        var c = new FingerCurls { Flags = 3 };
        c.Left[0] = float.NaN;
        c.Left[1] = -5f;
        c.Left[2] = 7f;
        c.Left[3] = float.PositiveInfinity;
        c.Left[4] = float.NegativeInfinity;
        c.Right[4] = 1f;
        var f = new float[FingerCodec.Floats];
        FingerCodec.Encode(1, 1, c, f);
        var got = new FingerCurls();
        Check("fingers: odd readings are clamped, not sent on",
            FingerCodec.TryDecode(1, 1, f, got) && got.Left.SequenceEqual(new[] { 0f, 0f, 1f, 1f, 0f }) && got.Right[4] == 1f);
    }

    private static void Control()
    {
        var mod = new ModVersion(0, 2, 0);
        byte[] id = HandCodec.EncodeControl(HandCodec.TypeHello, 513, 3, mod);
        bool ok = HandCodec.TryDecodeControl(id, out byte protocol, out byte type, out ushort sender, out byte flags, out ModVersion got);
        Check("handshake: carries sender, wishes and version", ok && protocol == HandCodec.Version && type == HandCodec.TypeHello && sender == 513 && flags == 3 && got.Equals(mod));
        Check("handshake: isn't mistaken for hand data", !HandCodec.IsPoseId(id, out _, out _));

        int accepted = 0;
        for (int i = 0; i < 16; i++)
        {
            for (int bit = 0; bit < 8; bit++)
            {
                var damaged = (byte[])id.Clone();
                damaged[i] ^= (byte)(1 << bit);
                if (HandCodec.TryDecodeControl(damaged, out _, out _, out _, out _, out _)) accepted++;
            }
        }
        Check("handshake: any single flipped bit is rejected", accepted == 0, $"{accepted} of 128 accepted");

        int guids = 0;
        for (int i = 0; i < 200000; i++)
        {
            if (HandCodec.HasMagic(Guid.NewGuid().ToByteArray())) guids++;
        }
        Check("ids: a random Nitrox id never looks like one of ours", guids == 0, $"{guids} of 200,000");
        Check("ids: the finger id is constant and recognised",
            HandCodec.IsPoseId(HandCodec.PoseId(HandCodec.TypeFingers, 77), out byte t, out ushort s) && t == HandCodec.TypeFingers && s == 77);
        Check("version: this build's number is valid", ModVersion.Mine.ToString() == Plugin.Version && ModVersion.Mine.CompareTo(ModVersion.Unstated) > 0, Plugin.Version);
        string dll = typeof(Plugin).Assembly.GetName().Version.ToString(3);
        Check("version: plugin and project file agree", dll == Plugin.Version, $"{dll} and {Plugin.Version}");
    }

    private static void BoneTable()
    {
        RemoteFingers.Bend[] b = RemoteFingers.Bends;
        Check("bones: 15 joints per hand, 3 per finger", b.Length == 15 && Enumerable.Range(0, 5).All(i => b.Count(x => x.Finger == i) == 3));
        Check("bones: no joint is listed twice", b.Select(x => x.LeftPath).Distinct().Count() == 15 && b.Select(x => x.RightPath).Distinct().Count() == 15);
        Check("bones: right fingertips use the _rig names",
            b[2].RightPath == "hand_R_thumb_base/hand_R_thumb_mid/hand_R_thumb_tip_rig" && b[2].LeftPath == "hand_L_thumb_base/hand_L_thumb_mid/hand_L_thumb_tip"
            && b.Count(x => x.RightPath.EndsWith("_tip_rig")) == 5);
    }
}
