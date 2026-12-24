using System;
using HundoBuddy;
using static HundoBuddyTests.Program;
using Old = HundoBuddy013.HandCodec;

namespace HundoBuddyTests;

/// <summary>This version and 0.1.3 must keep sharing hands, so updating one PC first breaks nothing.</summary>
internal static class CompatTests
{
    public static void Run()
    {
        byte both = HandCodec.ControlWantsPoses | HandCodec.ControlWantsFingers;
        byte[] hello = HandCodec.EncodeControl(HandCodec.TypeHello, 300, both, ModVersion.Mine);
        Check("0.1.3 reads our handshake and sees we want hands",
            Old.TryDecodeControl(hello, out byte type, out ushort sender, out byte flags) && type == Old.TypeHello && sender == 300 && (flags & Old.ControlWantsPoses) != 0);

        byte[] oldHello = Old.EncodeControl(Old.TypeHelloReply, 300, Old.ControlWantsPoses);
        Check("we read 0.1.3's handshake, and know it is 0.1.3",
            HandCodec.TryDecodeControl(oldHello, out byte protocol, out _, out sender, out flags, out ModVersion mod)
            && protocol == HandCodec.Version && sender == 300 && flags == HandCodec.ControlWantsPoses && mod.ToString() == "0.1.3");

        var f = new float[14];
        double rt = HandCodec.EncodePose(300, 42, CodecTests.SomePose(), f);
        Check("0.1.3 reads our hand pose", Old.TryDecodePose(300, rt, (float[])f.Clone(), out byte seq, out HundoBuddy013.HandPose oldPose) && seq == 42 && oldPose.Flags == 3 && oldPose.Lz == 0.44f);
        HandPose busy = CodecTests.SomePose();
        busy.Flags |= HandCodec.FlagPda | HandCodec.FlagToolEffect;
        rt = HandCodec.EncodePose(300, 43, busy, f);
        // 0.2.0 reads poses with the same code as 0.1.3.
        Check("0.1.3 and 0.2.0 still read our hands while we use the PDA or a tool, and see nothing new",
            Old.TryDecodePose(300, rt, (float[])f.Clone(), out seq, out oldPose) && seq == 43 && oldPose.Flags == 3 && oldPose.Lz == 0.44f);
        rt = HandCodec.EncodePose(300, 44, new HandPose { Lqw = 1, Rqw = 1, Flags = HandCodec.FlagPda }, f);
        Check("0.1.3 and 0.2.0 see no hands when we only send the PDA", Old.TryDecodePose(300, rt, (float[])f.Clone(), out _, out oldPose) && oldPose.Flags == 0);
        double oldRt = Old.EncodePose(300, 42, new HundoBuddy013.HandPose { Lx = 0.5f, Lqw = 1, Rqw = 1, Flags = 3 }, f);
        Check("we read 0.1.3's hand pose", HandCodec.TryDecodePose(300, oldRt, f, out seq, out HandPose pose) && seq == 42 && pose.Lx == 0.5f);
        Check("0.1.3 leaves the finger entry for Nitrox, which ignores it", !Old.IsPoseId(HandCodec.PoseId(HandCodec.TypeFingers, 300), out _, out _));

        // A later, incompatible protocol keeps the handshake layout, so we can still say who is outdated.
        var future = (byte[])hello.Clone();
        future[2] = HandCodec.Version + 1;
        future[9] = 9;
        uint h = 2166136261;
        for (int i = 0; i < 14; i++) h = (h ^ future[i]) * 16777619;
        future[14] = (byte)h;
        future[15] = (byte)(h >> 8);
        Check("a newer protocol's handshake is still understood",
            HandCodec.TryDecodeControl(future, out protocol, out _, out _, out _, out mod) && protocol != HandCodec.Version && mod.ToString() == "0.9.0");
    }
}
