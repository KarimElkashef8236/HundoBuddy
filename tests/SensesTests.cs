using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HundoBuddy;
using UnityEngine;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests;

internal static class SensesTests
{
    private const int Piece = VoiceCodec.Samples;

    public static void Run()
    {
        WireTests.LoadNitrox();
        Codec();
        Packets();
        Wire();
        Resampling();
        Microphone();
        Talking();
        Lines();
        Hearing();
        Button();
        Eyes();
        Screen();
    }

    // ---------- Made-up sounds ----------

    /// <summary>Something like a voice: a buzz with overtones that swells and fades four times a second.</summary>
    internal static float Speech(double t, float loud)
    {
        double pitch = 130 + 20 * Math.Sin(t * 5);
        double sum = 0;
        for (int n = 1; n <= 20; n++)
        {
            double at = pitch * n;
            double strength = Math.Exp(-Math.Pow((at - 600) / 500, 2)) + 0.4 * Math.Exp(-Math.Pow((at - 1700) / 600, 2)) + 0.03;
            sum += strength * Math.Sin(2 * Math.PI * at * t);
        }
        double swell = 0.25 + 0.75 * Math.Pow(Math.Sin(Math.PI * 4 * t), 2);
        return (float)(sum * 0.14 * swell * loud);
    }

    private static float[] Room(System.Random random, float loud)
    {
        var sound = new float[Piece];
        for (int i = 0; i < Piece; i++) sound[i] = ((float)random.NextDouble() * 2f - 1f) * loud;
        return sound;
    }

    private static float[] Voice(ref double t, float loud, System.Random random = null, float room = 0f)
    {
        float[] sound = random == null ? new float[Piece] : Room(random, room);
        for (int i = 0; i < Piece; i++, t += 1.0 / VoiceCodec.Rate) sound[i] += Speech(t, loud);
        return sound;
    }

    private static double Decibels(IEnumerable<double> x) => 10 * Math.Log10(x.Average(v => v * v) + 1e-12);

    // ---------- The coder ----------

    private static void Codec()
    {
        var memory = new VoiceCodec.Memory();
        var bytes = new byte[VoiceCodec.Bytes];
        var back = new short[Piece];
        double t = 0, signal = 0, error = 0;
        bool alone = true;
        for (int n = 0; n < 100; n++)
        {
            short[] sound = Voice(ref t, 0.8f).Select(x => (short)(x * 32767)).ToArray();
            VoiceCodec.Encode(sound, bytes, ref memory);
            alone &= VoiceCodec.Decode(bytes, back); // Each one by itself: nothing is kept from the one before.
            for (int i = 0; i < Piece; i++)
            {
                signal += (double)sound[i] * sound[i];
                error += Math.Pow(sound[i] - back[i], 2);
            }
        }
        double clean = 10 * Math.Log10(signal / error);
        Check("voice: it sounds like it did before", alone && clean > 20, $"{clean:0.0} dB above the noise it adds");

        memory = default;
        var hard = new short[Piece];
        for (int i = 0; i < Piece; i++) hard[i] = i / 8 % 2 == 0 ? short.MaxValue : short.MinValue;
        VoiceCodec.Encode(hard, bytes, ref memory);
        VoiceCodec.Encode(hard, bytes, ref memory);
        Check("voice: the loudest sound there is doesn't flip over", VoiceCodec.Decode(bytes, back) && back[7] > 20000 && back[15] < -20000, $"{back[7]}, {back[15]}");
        bytes[2] = 89;
        Check("voice: nonsense isn't played", !VoiceCodec.Decode(bytes, back));
    }

    // ---------- Packets ----------

    private static void Packets()
    {
        var random = new System.Random(4);
        byte[] sound = new byte[VoiceCodec.Bytes], got = new byte[VoiceCodec.Bytes];
        var floats = new float[VoicePacket.Floats];
        var small = new sbyte[VoicePacket.Small];
        bool same = true, ordinary = true, caught = true, others = true;
        for (int n = 0; n < 20000; n++)
        {
            random.NextBytes(sound);
            if (n < 3) for (int i = 0; i < sound.Length; i++) sound[i] = (byte)(n * 127 + n / 2);
            ushort sender = (ushort)random.Next(65536), number = (ushort)random.Next(65536);
            byte flags = (byte)random.Next(256);
            double time = VoicePacket.Pack(sender, number, flags, sound, floats, small);
            ordinary &= floats.All(f => Math.Abs(f) >= 1f && Math.Abs(f) < 2f) && time >= 0 && time == Math.Floor(time) && !double.IsInfinity(time);
            same &= VoicePacket.Unpack(sender, time, floats, small, got, out ushort n2, out byte f2) && n2 == number && f2 == flags && got.SequenceEqual(sound);
            others &= !VoicePacket.Unpack((ushort)(sender + 1), time, floats, small, got, out _, out _);
            floats[random.Next(floats.Length)] *= -1f;
            caught &= !VoicePacket.Unpack(sender, time, floats, small, got, out _, out _);
        }
        Check("voice packet: 20,000 of them arrive as they were", same);
        Check("voice packet: only ordinary numbers travel", ordinary);
        Check("voice packet: a damaged one is noticed", caught);
        Check("voice packet: one under somebody else's number too", others);
        bool odd = false;
        foreach (double time in new[] { double.NaN, double.PositiveInfinity, -1.0, 0.5, 1e300 }) odd |= VoicePacket.Unpack(1, time, floats, small, got, out _, out _);
        floats[3] = float.NaN;
        Check("voice packet: nonsense is refused", !odd && !VoicePacket.Unpack(1, 5, floats, small, got, out _, out _));

        byte[] id = VoicePacket.Id(513);
        Check("voice packet: the sender is in the id", VoicePacket.IsId(id, out ushort who) && who == 513);
        Check("voice packet: older versions leave it alone", !HandCodec.IsPoseId(id, out _, out _) && !HandCodec.TryDecodeEvent(id, out _, out _, out _));
        Check("voice packet: hands and strangers aren't voices", !VoicePacket.IsId(HandCodec.PoseId(HandCodec.TypePoseLeft, 1), out _)
            && !VoicePacket.IsId(Guid.NewGuid().ToByteArray(), out _) && !VoicePacket.IsId(null, out _));
    }

    /// <summary>Through Nitrox's own packets and back, as they go over the network.</summary>
    private static void Wire()
    {
        const BindingFlags any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
        string missing = "";
        try { if (!NitroxBridge.ResolveVoice()) missing = "not resolved"; } catch (Exception e) { missing = e.Message; }
        Check("voice: everything for it was found in Nitrox", missing == "", missing);
        if (missing != "") return;
        Type packetType = Hooks.FindType("Nitrox.Model", "Nitrox.Model.Packets.Packet");
        packetType.GetMethod("InitSerializer", any).Invoke(null, null);
        MethodInfo serialize = packetType.GetMethod("Serialize", Type.EmptyTypes), deserialize = packetType.GetMethod("Deserialize", new[] { typeof(byte[]) });
        int size = 0;
        object Relay(object packet)
        {
            var bytes = (byte[])serialize.Invoke(packet, null);
            size = bytes.Length;
            return deserialize.Invoke(null, new object[] { bytes });
        }

        const ushort me = 700;
        var random = new System.Random(5);
        byte[] sound = new byte[VoiceCodec.Bytes], got = new byte[VoiceCodec.Bytes];
        float[] floats = new float[VoicePacket.Floats], theirs = new float[VoicePacket.Floats];
        sbyte[] small = new sbyte[VoicePacket.Small], theirSmall = new sbyte[VoicePacket.Small];
        object id = NitroxBridge.VoiceId(me);
        bool same = true;
        for (int n = 0; n < 3000; n++)
        {
            random.NextBytes(sound);
            object packet = Relay(NitroxBridge.VoiceMessage(id, floats, small, VoicePacket.Pack(me, (ushort)n, 5, sound, floats, small)));
            same &= NitroxBridge.MayBeVoice(packet, out Guid from) && VoicePacket.IsId(from.ToByteArray(), out ushort sender) && sender == me
                    && VoicePacket.Unpack(sender, NitroxBridge.ReadVoice(packet, theirs, theirSmall), theirs, theirSmall, got, out ushort number, out byte flags)
                    && number == (ushort)n && flags == 5 && got.SequenceEqual(sound);
        }
        Check("voice: 3,000 pieces go through Nitrox's packets unharmed", same);
        Check("voice: one piece fits into one datagram", size < 1000, $"{size} bytes, {size * 50 * 8 / 1000} kbit a second");

        // What is not a voice stays for the hands, and for Nitrox.
        float[] pose = new float[14], fingers = new float[7];
        double time = HandCodec.EncodePose(me, 1, CodecTests.SomePose(), pose);
        object hands = NitroxBridge.PosePacket(HandCodec.PoseId(HandCodec.TypePoseLeft, me), HandCodec.PoseId(HandCodec.TypePoseRight, me), pose, time, null, null);
        Check("voice: hands aren't taken for one", !NitroxBridge.MayBeVoice(hands, out _) && !NitroxBridge.MayBeVoice(null, out _));
        object voice = NitroxBridge.VoiceMessage(id, floats, small, 5);
        var list = (IList)voice.GetType().GetProperty("Data").GetValue(voice);
        bool pose1 = NitroxBridge.TakePose(voice, pose, fingers, out _, out _, out _, out bool ours);
        Check("voice: 0.6.0 finds no hands in one", !pose1 && !ours && list.Count == VoicePacket.Entries);
        list.RemoveAt(3);
        Check("voice: three Prawn Suits aren't one", !NitroxBridge.MayBeVoice(voice, out _));
    }

    // ---------- The microphone ----------

    private static void Resampling()
    {
        foreach (int rate in new[] { 8000, 16000, 44100, 48000, 96000 })
        {
            double low = Through(rate, 1000, out int count), off = Math.Abs(count - 2 * VoiceCodec.Rate);
            Check($"microphone at {rate}: a tone stays as it is", Math.Abs(low) < 0.4 && off < 30, $"{low:0.00} dB, {count} samples from two seconds");
        }
        double high = Through(48000, 11000, out _);
        Check("microphone: a hiss doesn't become a whistle", high < -40, $"{high:0} dB");
    }

    /// <summary>How many decibels of a tone are left, in chunks of odd sizes.</summary>
    private static double Through(int rate, double pitch, out int count)
    {
        var resampler = new VoiceResampler(rate);
        var got = new List<double>();
        var random = new System.Random(6);
        float[] tone = Enumerable.Range(0, rate * 2).Select(i => (float)(0.5 * Math.Sin(2 * Math.PI * pitch * i / rate))).ToArray();
        for (int at = 0; at < tone.Length;)
        {
            int part = Math.Min(tone.Length - at, 1 + random.Next(resampler.Room));
            resampler.Take(tone, at, part, x => got.Add(x));
            at += part;
        }
        count = got.Count;
        return Decibels(got.Skip(1000).Take(got.Count - 2000)) - 20 * Math.Log10(0.5 / Math.Sqrt(2));
    }

    private static void Microphone()
    {
        var into = new float[2];
        bool sound = VoiceMic.Mix(new short[] { 16384, 0, -32768, -32768 }, 2, 2, into);
        Check("microphone: both sides are mixed", sound && into[0] == 0.25f && into[1] == -1f);
        Check("microphone: nothing but zeros is noticed", !VoiceMic.Mix(new short[4], 2, 2, into));
        Check("microphone: what the loudspeakers play is never one",
            !VoiceMic.CanUse("Speakers (Headset) [loopback]", true, true, "") && !VoiceMic.CanUse("Speakers (Headset) [loopback]", true, true, "Headset"));
        Check("microphone: the one Windows uses", VoiceMic.CanUse("Headset", true, true, "") && !VoiceMic.CanUse("Webcam", true, false, "")
            && !VoiceMic.CanUse("Headset", false, true, ""));
        Check("microphone: or the one that was named", VoiceMic.CanUse("My Webcam", true, false, "webcam") && !VoiceMic.CanUse("Headset", true, true, "webcam"));
        Check("voice: the game's volume was found", VoiceChat.GameVolume()() == 1f);
    }

    // ---------- Who is talking ----------

    private sealed class Listener
    {
        public readonly List<byte> Flags = new();
        public readonly List<short[]> Sound = new();
        public void Take(short[] sound, byte flags)
        {
            Flags.Add(flags);
            Sound.Add((short[])sound.Clone());
        }
        public double Loud => Decibels(Sound.Skip(Sound.Count / 2).SelectMany(s => s).Select(x => x / 32768.0));
    }

    private static void Talking()
    {
        var random = new System.Random(7);
        const float hush = 0.003f; // About 55 dB below the loudest.
        double t = 0;
        var talker = new VoiceTalker();
        var heard = new Listener();
        for (int n = 0; n < 500; n++) talker.Take(Room(random, hush), true, false, false, heard.Take);
        Check("talking: ten seconds of a quiet room send nothing", heard.Flags.Count == 0 && !talker.Talking, $"room at {talker.Room:0} dB");

        int before = 0;
        for (int n = 0; n < 100; n++)
        {
            talker.Take(Voice(ref t, 0.15f, random, hush), true, false, false, heard.Take);
            if (heard.Flags.Count == 0) before++;
        }
        Check("talking: it starts at once, with what was just before", before <= 2 && heard.Flags.Count == 102 - before
            && heard.Flags[0] == VoicePacket.Start && heard.Flags.Skip(1).All(f => f == 0), $"after {before} pieces");
        for (int n = 0; n < 12; n++) talker.Take(Room(random, hush), true, false, false, heard.Take);
        Check("talking: a pause between words is no end", talker.Talking && heard.Flags.All(f => (f & VoicePacket.End) == 0));
        for (int n = 0; n < 100; n++) talker.Take(Room(random, hush), true, false, false, heard.Take);
        int all = heard.Flags.Count;
        Check("talking: then it ends, once, and is silent", !talker.Talking && heard.Flags.Last() == VoicePacket.End && heard.Flags.Count(f => f == VoicePacket.End) == 1
            && all < 102 + 12 + 25, $"{all} pieces");
        talker.Take(Voice(ref t, 0.15f), true, false, true, heard.Take);
        bool fromFriend = false;
        for (int n = 0; n < 50; n++)
        {
            talker.Take(Voice(ref t, 0.008f, random, hush), true, false, true, heard.Take);
            fromFriend |= n > 30 && talker.Talking;
        }
        Check("talking: a friend's voice out of the loudspeakers isn't yours", !fromFriend);

        talker = new VoiceTalker();
        heard = new Listener();
        for (int n = 0; n < 100; n++) talker.Take(Room(random, hush), true, false, false, heard.Take);
        int stopped = -1;
        for (int n = 0; n < 2000 && stopped < 0; n++)
        {
            talker.Take(Room(random, 0.03f), true, false, false, heard.Take);
            if (n > 5 && !talker.Talking) stopped = n;
        }
        Check("talking: a fan that starts is only sent for a while", stopped > 0 && stopped < 1500, $"{stopped * 0.02:0.0} s");

        talker = new VoiceTalker();
        heard = new Listener();
        for (int n = 0; n < 50; n++) talker.Take(Voice(ref t, 0.2f), false, true, false, heard.Take);
        Check("push to talk: nothing is sent while nobody holds it", heard.Flags.Count == 0);
        for (int n = 0; n < 50; n++) talker.Take(Voice(ref t, 0.2f), true, true, false, heard.Take);
        int held = heard.Flags.Count;
        for (int n = 0; n < 50; n++) talker.Take(Voice(ref t, 0.2f), false, true, false, heard.Take);
        Check("push to talk: letting go ends it a moment later", held >= 50 && heard.Flags.Count == held + 8 && heard.Flags.Last() == VoicePacket.End, $"{held} pieces, {heard.Flags.Count - held} more");
        talker = new VoiceTalker();
        heard = new Listener();
        for (int n = 0; n < 20; n++) talker.Take(Voice(ref t, 0.2f), true, true, false, heard.Take);
        Check("push to talk: the first word right after it was opened", heard.Flags.Count >= 18, $"{heard.Flags.Count} of 20 pieces");
        talker = new VoiceTalker();
        heard = new Listener();
        for (int n = 0; n < 200; n++) talker.Take(Room(random, 0.0004f), true, true, false, heard.Take);
        Check("push to talk: holding it without a word sends nothing", heard.Flags.Count == 0);

        double Loud(float voice)
        {
            var one = new VoiceTalker();
            var ear = new Listener();
            for (int n = 0; n < 50; n++) one.Take(Room(random, 0.001f), true, false, false, ear.Take);
            for (int n = 0; n < 400; n++) one.Take(Voice(ref t, voice, random, 0.001f), true, false, false, ear.Take);
            return ear.Loud;
        }
        double soft = Loud(0.04f), loud = Loud(1.2f);
        Check("talking: soft and loud friends are about equally loud", Math.Abs(soft - loud) < 5 && soft > -27, $"{soft:0.0} and {loud:0.0} dB");
        Check("talking: too loud is bent, not cut", VoiceTalker.Soften(0.5f) == 0.5f && VoiceTalker.Soften(3f) <= 1f && VoiceTalker.Soften(-3f) >= -1f && VoiceTalker.Soften(0.9f) < 0.9f);
    }

    // ---------- The line ----------

    /// <summary>A sound engine that plays a VoiceLine, and says which piece was heard when.</summary>
    private sealed class Ear
    {
        public readonly VoiceLine Line = new();
        private readonly short[][] _ring = Enumerable.Range(0, VoiceLine.Slots).Select(_ => new short[Piece]).ToArray();
        private readonly System.Random _random = new(8);
        private long _at;
        private double _left;
        public readonly List<short> Heard = new();
        public int MostDelay;

        /// <summary>One frame of the game.</summary>
        public void Frame(double seconds)
        {
            _left += seconds * VoiceCodec.Rate;
            int block = (int)(_left / 341) * 341; // It moves on in blocks of 21 ms, like the real one.
            _left -= block;
            // It has already read up to a block further than it says.
            for (int i = 0; i < block; i++, _at++) Heard.Add(_ring[_at / Piece % VoiceLine.Slots][_at % Piece]);
            Line.Played(block);
            for (int slot = Line.NextChanged(out short[] sound); slot >= 0; slot = Line.NextChanged(out sound)) Array.Copy(sound, _ring[slot], Piece);
            if (Line.Talking) MostDelay = Math.Max(MostDelay, Line.Delay);
        }
    }

    /// <summary>A piece that can be recognised: loud enough not to be left out, with its number in every sample.</summary>
    private static short[] Marked(int n) => Enumerable.Repeat((short)(1000 + n), Piece).ToArray();

    private static void Send(Ear ear, int from, int count, Func<int, double> arrives, Func<int, bool> lost, ushort first, double until, double frame = 0.0137)
    {
        var due = Enumerable.Range(0, count).Where(n => !lost(n)).Select(n => (n, at: arrives(n))).OrderBy(p => p.at).ToList();
        int newest = -1;
        for (double now = 0; now < until; now += frame)
        {
            while (due.Count > 0 && due[0].at <= now)
            {
                int n = due[0].n;
                due.RemoveAt(0);
                if (n < newest) continue; // Nitrox's channel drops what was overtaken.
                newest = n;
                ear.Line.Take((ushort)(first + n), (byte)((n == 0 ? VoicePacket.Start : 0) | (n == count - 1 ? VoicePacket.End : 0)), Marked(from + n));
            }
            ear.Frame(frame);
        }
    }

    /// <summary>The numbers that were heard, without the short crossings between pieces.</summary>
    private static List<int> Numbers(Ear ear)
    {
        var numbers = new List<int>();
        for (int i = 0, run = 0; i < ear.Heard.Count; i++)
        {
            run = i > 0 && ear.Heard[i] == ear.Heard[i - 1] ? run + 1 : 0;
            if (run == 150 && ear.Heard[i] != 0) numbers.Add(ear.Heard[i] - 1000);
        }
        return numbers;
    }

    private static void Lines()
    {
        var random = new System.Random(9);
        var ear = new Ear();
        Send(ear, 0, 200, n => n * 0.02, _ => false, 0, 5);
        List<int> got = Numbers(ear);
        Check("line: a steady voice is heard whole and in order", got.SequenceEqual(Enumerable.Range(0, 200)), $"{got.Count} pieces, waits {ear.MostDelay} at most");
        Check("line: then it is silent and at rest", !ear.Line.Busy && ear.Heard.Skip(ear.Heard.Count - 5000).All(x => x == 0));

        // As it really comes: the first two are old ones, and every one is up to 30 ms late.
        ear = new Ear();
        double latest = 0;
        double[] times = Enumerable.Range(0, 500).Select(n => latest = Math.Max(latest, Math.Max(2, n) * 0.02 + random.NextDouble() * 0.03)).ToArray();
        Send(ear, 0, 500, n => times[n], _ => false, 65400, 12);
        got = Numbers(ear);
        Check("line: small delays aren't heard, also when the numbers start again", got.Count > 490 && ear.Line.FilledIn < 8 && got.SequenceEqual(got.OrderBy(n => n)),
            $"{got.Count} of 500, {ear.Line.Late} late, {ear.Line.FilledIn} filled in");
        Check("line: the delay stays under 150 ms", ear.MostDelay <= 7, $"{ear.MostDelay * 20} ms");

        ear = new Ear();
        var gone = new HashSet<int>(Enumerable.Range(3, 390).Where(_ => random.NextDouble() < 0.05));
        Send(ear, 0, 400, n => Math.Max(2, n) * 0.02, gone.Contains, 10, 10);
        got = Numbers(ear);
        int first = ear.Heard.IndexOf(1000), last = ear.Heard.LastIndexOf(1399);
        Check("line: lost pieces are filled in and nothing moves", gone.Count > 10 && got.Distinct().Count() >= 400 - gone.Count - 2 && ear.Line.FilledIn >= gone.Count - 3
            && Math.Abs(last - first - 399 * Piece) <= 2 * Piece, $"{gone.Count} lost, {ear.Line.FilledIn} filled in");

        ear = new Ear();
        Send(ear, 0, 300, n => n > 100 && n < 115 ? 2.3 : Math.Max(2, n) * 0.02, _ => false, 0, 8);
        got = Numbers(ear);
        Check("line: after their game stood still it goes on", got.Count > 280 && got.Contains(299) && got.SequenceEqual(got.OrderBy(n => n)) && ear.MostDelay <= 25,
            $"{got.Count} of 300");

        ear = new Ear();
        Send(ear, 0, 300, n => (n < 100 ? 0 : 0.2) + Math.Max(2, n) * 0.02, _ => false, 0, 8);
        got = Numbers(ear);
        Check("line: when the way gets longer for good, it follows", got.Count > 285 && got.Contains(299), $"{got.Count} of 300");

        ear = new Ear();
        Send(ear, 0, 50, n => n * 0.02, n => n >= 40, 0, 3);
        Check("line: when the end gets lost, it still ends", !ear.Line.Busy && !ear.Line.Talking);
        Send(ear, 100, 50, n => n * 0.02, n => n == 0, 900, 3);
        got = Numbers(ear);
        Check("line: when the start gets lost, it still starts", got.Count(n => n >= 100) >= 48, $"{got.Count(n => n >= 100)} of 49");

        // A second sentence right behind the first one doesn't cut into it.
        ear = new Ear();
        Send(ear, 0, 30, n => n * 0.02, _ => false, 0, 0.62);
        Send(ear, 30, 30, n => n * 0.02, _ => false, 30, 3);
        got = Numbers(ear);
        Check("line: two sentences without a pause", got.SequenceEqual(Enumerable.Range(0, 60)), string.Join(" ", got.Skip(26).Take(8)));

        ear = new Ear();
        Send(ear, 0, 60, n => n * 0.02, _ => false, 0, 1.25);
        ear.Line.Click();
        for (int i = 0; i < 100; i++) ear.Frame(0.011);
        int loud = ear.Heard.Skip(ear.Heard.LastIndexOf(1059)).Count(x => Math.Abs(x) > 300);
        Check("line: the radio clicks at the end, and is over then", loud > 300 && !ear.Line.Busy, $"{loud} samples");

        uint noise = 1;
        double t = 0;
        short[] radio = Voice(ref t, 1f).Select(x => (short)(x * 20000)).ToArray();
        VoiceSound.Radio(radio, ref noise);
        Check("radio: loud but never cut off", radio.Max(x => Math.Abs((int)x)) is > 6000 and < 30000, radio.Max(x => Math.Abs((int)x)).ToString());
    }

    // ---------- From where you are ----------

    private static VoiceBetween At(float distance) => new() { Distance = distance, Direction = Vector3.forward };

    private static void Hearing()
    {
        const float reach = 35f;
        VoiceHeard Hear(VoiceBetween b, bool was = false) => VoiceRules.Hear(b, reach, was);
        VoiceHeard near = Hear(At(1f)), far = Hear(At(20f));
        Check("hearing: clear when near, softer with distance", near.Loud == 1f && !near.Radio && near.Highest >= 8000f && far.Loud < 0.4f && far.Loud > 0.05f && !far.Radio,
            $"{far.Loud:0.00} at 20 m");
        bool falls = true;
        for (float d = 0.5f; d < 39f; d += 0.5f) falls &= VoiceRules.Fades(d + 0.5f, reach) <= VoiceRules.Fades(d, reach);
        Check("hearing: it never gets louder further away", falls && VoiceRules.Fades(40f, reach) == 0f);
        Check("hearing: far away it is the radio", Hear(At(60f)).Radio && Hear(At(60f)).Loud > 0.4f);
        Check("hearing: it doesn't flicker at the border", !Hear(At(36f)).Radio && Hear(At(36f), true).Radio && !Hear(At(30f), true).Radio);

        VoiceBetween b = At(5f);
        b.FriendUnderWater = true;
        float one = Hear(b).Highest;
        b.YouUnderWater = true;
        float both = Hear(b).Highest;
        Check("hearing: water makes it dull, and the surface more so", one < both && both < 3000f, $"{one} and {both} Hz");
        b = At(5f);
        b.Doors = 1;
        VoiceHeard door = Hear(b);
        b.Doors = 2;
        VoiceHeard doors = Hear(b);
        VoiceHeard open = Hear(At(5f));
        Check("hearing: a closed door, and two", door.Loud < open.Loud && doors.Loud < door.Loud && door.Highest < open.Highest && !doors.Radio);
        b = At(5f);
        b.Hull = b.FriendUnderWater = true;
        VoiceHeard hull = Hear(b);
        b.Distance = 15f;
        Check("hearing: through the hull when close, else by radio", !hull.Radio && hull.Highest < 1000f && Hear(b).Radio);
        b = At(3f);
        b.Vehicle = true;
        VoiceBetween asked = At(3f);
        asked.AskedForRadio = true;
        Check("hearing: from a vehicle, and with a hand on the ear, by radio", Hear(b).Radio && Hear(asked).Radio);

        b = At(5f);
        b.Direction = Vector3.right;
        float right = Hear(b).Side;
        b.Direction = Vector3.left;
        float left = Hear(b).Side;
        b.Distance = 0.1f;
        Check("hearing: from the side it comes from", right > 0.5f && right < 1f && left == -right && Math.Abs(Hear(b).Side) < 0.3f && Hear(At(60f)).Side == 0f);
        b = At(5f);
        b.Direction = Vector3.back;
        Check("hearing: a little duller behind you", Hear(b).Highest < Hear(At(5f)).Highest);

        // The first bulkhead door of the Cyclops, closed: its middle, and the way through it, which is along the ship.
        var middle = new Vector3(0.1f, 0.45f, -15.7f);
        bool Closed(float x1, float z1, float x2, float z2) =>
            VoiceRules.IsBetween(middle, Vector3.back, new Vector3(x1, 1.2f, z1), new Vector3(x2, 1.2f, z2), 2f);
        Check("hearing: a door between you", Closed(0f, -14f, 0f, -17.5f) && Closed(0f, -17.5f, 0f, -14f) && Closed(1f, -10f, -1f, -20f)
            && Closed(-1.2f, -15f, -1.2f, -16.5f) && Closed(1.4f, -15f, 1.4f, -16.5f));
        Check("hearing: not when both stand on the same side, right in front of it", !Closed(-0.8f, -16.2f, 1.2f, -16.4f) && !Closed(1f, -15.2f, 0f, -12f));
        Check("hearing: nor a door somewhere else", !Closed(4f, -14f, 4f, -17.5f) && !Closed(0f, -10f, 0f, -12f));
        Check("hearing: the way through a door is where it is thinnest", VoiceRules.Thinnest(new Vector3(0.36f, 2.27f, 1.99f)) == Vector3.right
            && VoiceRules.Thinnest(new Vector3(1.11f, 0.26f, 1.71f)) == Vector3.up && VoiceRules.Thinnest(new Vector3(1.56f, 1.75f, 0.26f)) == Vector3.forward);
    }

    private static void Button()
    {
        // From the eyes: right, up and ahead. A palm on the ear is 10 cm to the side and a little back.
        Check("hand on the ear: right there", VoiceButton.FromEar(1, new Vector3(0.12f, -0.03f, -0.07f)) < 0.1f && VoiceButton.FromEar(0, new Vector3(-0.12f, -0.03f, -0.07f)) < 0.1f);
        Check("hand on the ear: not at the mask, the mouth, the shoulder or the other ear",
            new[] { new Vector3(0.05f, 0f, 0.12f), new Vector3(0.02f, -0.1f, 0.1f), new Vector3(0.18f, -0.25f, -0.08f), new Vector3(-0.12f, -0.03f, -0.07f) }
                .All(place => VoiceButton.FromEar(1, place) > 0.15f));
        Check("push to talk: keys by their name", VoiceButton.KeyName("v") == "V" && VoiceButton.KeyName(" capslock ") == "CapsLock" && VoiceButton.KeyName("5") == "Digit5"
            && VoiceButton.KeyName("") == null && VoiceButton.KeyName("banana") == null && VoiceButton.KeyName("12") == null && VoiceButton.KeyName("none") == null);
    }

    // ---------- What a friend sees ----------

    private static Quaternion Turn(float yaw, float down, float lean)
    {
        // As Unity's Quaternion.Euler, which only works in the game.
        Quaternion About(Vector3 axis, float degrees)
        {
            float half = degrees * Mathf.Deg2Rad / 2f, s = Mathf.Sin(half);
            return new Quaternion(axis.x * s, axis.y * s, axis.z * s, Mathf.Cos(half));
        }
        return About(Vector3.up, yaw) * About(Vector3.right, down) * About(Vector3.forward, lean);
    }

    private static void Eyes()
    {
        byte says = EyesRules.Pack(true, true, true), refuses = EyesRules.Pack(false, true, true);
        Check("friend's eyes: what an answer says", EyesRules.IsAnswer(says) && EyesRules.HasLight(says) && EyesRules.InMenu(says) && !EyesRules.IsRefused(says)
            && !EyesRules.IsAnswer(EyesRules.Ask) && !EyesRules.HasLight(EyesRules.Pack(true, false, false)));
        Check("friend's eyes: a refusal says nothing else", EyesRules.IsAnswer(refuses) && EyesRules.IsRefused(refuses) && !EyesRules.HasLight(refuses) && !EyesRules.InMenu(refuses));

        int sent = 0;
        float at = -10f, turn = 0f, was = 0f;
        for (float now = 0f; now < 10f; now += 1f / 90f)
        {
            turn += 3f;
            if (EyesRules.IsDue(says, says, turn - was, now - at)) { sent++; at = now; was = turn; }
        }
        Check("friend's eyes: at most ten messages a second while the head turns", sent is > 80 and <= 101, sent.ToString());
        Check("friend's eyes: one a second when it is still, and at once for the lamp", !EyesRules.IsDue(says, says, 0.1f, 0.9f) && EyesRules.IsDue(says, says, 0f, 1f)
            && EyesRules.IsDue(says, EyesRules.Pack(true, false, true), 0f, 0.01f));

        bool right = true;
        foreach (float yaw in new[] { 0f, 90f, -135f, 179f })
        {
            foreach (float down in new[] { -60f, 0f, 45f })
            {
                float found = 0f;
                EyesRules.Level(Turn(yaw, down, 35f), ref found, out float lower);
                right &= Mathf.Abs(Mathf.DeltaAngle(found, yaw)) < 0.1f && Mathf.Abs(lower - down) < 0.1f;
            }
        }
        Check("friend's eyes: turns and tilts with the head, and never leans", right);
        float kept = 40f;
        EyesRules.Level(Turn(200f, 88f, 0f), ref kept, out float steep);
        Check("friend's eyes: looking straight down doesn't spin the picture", kept == 40f && steep == 80f, $"{kept} {steep}");

        float one = 1f, two = 1f;
        for (int i = 0; i < 90; i++) one *= 1f - EyesRules.Share(1f / 90f, 0.16f);
        for (int i = 0; i < 45; i++) two *= 1f - EyesRules.Share(1f / 45f, 0.16f);
        Check("friend's eyes: as soft at any frame rate", Mathf.Abs(one - two) < 0.0001f && one < 0.01f);
        Check("friend's eyes: too far, and not back and forth at the edge", !EyesRules.IsFar(false, 100f) && EyesRules.IsFar(false, 111f) && EyesRules.IsFar(true, 100f) && !EyesRules.IsFar(true, 90f));
        Check("friend's eyes: a head and what is on it, but no hands", new[] { "diveSuit_head_geo", "radiationSuit_head_geo", "scuba_mask", "Rebreather_geo" }.All(FriendCamera.IsFace)
            && !new[] { "diveSuit_hands_geo", "diveSuit_body_geo", "flippers_basic_geo" }.Any(FriendCamera.IsFace));
    }

    private static void Screen()
    {
        var ids = new List<ushort> { 4, 7 };
        Check("friend's screen: a press goes on to the next, and then closes", EyesRules.Next(ids, null) == 4 && EyesRules.Next(ids, 4) == 7 && EyesRules.Next(ids, 7) == null);
        Check("friend's screen: a press closes a friend who came in", EyesRules.Next(ids, 9) == null && EyesRules.Next(new List<ushort>(), null) == null);

        bool hit = EyesRules.Hits(new Vector3(100f, -200f, -1000f), new Vector3(0f, 0.3f, 1f), out Vector2 at);
        Check("friend's screen: where the laser meets it", hit && Mathf.Abs(at.x - 100f) < 0.01f && Mathf.Abs(at.y - 100f) < 0.01f, at.ToString());
        Check("friend's screen: not from behind, nor away from it", !EyesRules.Hits(new Vector3(0f, 0f, 10f), Vector3.back, out _) && !EyesRules.Hits(new Vector3(0f, 0f, -10f), Vector3.back, out _));
        Check("friend's screen: the bar and the picture above it", EyesRules.PartAt(Vector2.zero, false) == EyesRules.Part.Title && EyesRules.PartAt(new Vector2(0f, 100f), false) == EyesRules.Part.Nothing
            && EyesRules.PartAt(new Vector2(0f, 100f), true) == EyesRules.Part.Picture && EyesRules.PartAt(new Vector2(0f, 300f), true) == EyesRules.Part.Nothing
            && EyesRules.PartAt(new Vector2(241f, 0f), true) == EyesRules.Part.Nothing && EyesRules.PartAt(new Vector2(0f, -24f), true) == EyesRules.Part.Nothing);
        Vector2 low = EyesRules.InPicture(new Vector2(-240f, 23f)), high = EyesRules.InPicture(new Vector2(240f, 293f));
        Check("friend's screen: the same place in the picture", low.magnitude < 0.001f && (high - Vector2.one).magnitude < 0.001f);
        Check("friend's screen: the picture isn't stretched", Mathf.Abs(EyesRules.Width / EyesRules.Picture - (float)FriendCamera.Width / FriendCamera.Height) < 0.01f);
        Check("friend's screen: depth and air", EyesRules.Numbers(42, 35) == "42 m   air 35 s" && EyesRules.Numbers(42, 0) == "42 m" && EyesRules.Numbers(0, 45) == "");
        Check("friend's screen: metres that don't flicker", EyesRules.Metres(42, 42.7f) == 42 && EyesRules.Metres(42, 42.9f) == 43 && EyesRules.Metres(-1, 0f) == 0);
        Check("friend's screen: every reason has words", Enum.GetValues(typeof(FriendSignal)).Cast<FriendSignal>().All(signal => signal == FriendSignal.Good || EyesRules.Reason(signal) != ""));

        var budget = new PictureBudget(12f, 6f);
        int drawn = 0;
        for (float now = 0f; now < 10f; now += 1f / 120f)
        {
            if (budget.Frame(1f / 120f, 1f / 120f)) { drawn++; budget.Drew(0.002f, 1f / 120f); }
        }
        Check("friend's screen: ten to fifteen pictures a second", drawn is >= 100 and <= 150 && budget.Stopped == null, drawn.ToString());
    }
}
