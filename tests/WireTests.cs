using System;
using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;
using BepInEx.Logging;
using HundoBuddy;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests;

/// <summary>Sends HundoBuddy's packets through Nitrox's own packet serializer, using the plugin's real send and receive code.</summary>
internal static class WireTests
{
    private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;

    /// <summary>Loads Nitrox the way the plugin sees it in the game, without starting anything.</summary>
    public static void LoadNitrox()
    {
        if (Plugin.Log == null) Plugin.Log = new ManualLogSource("HundoBuddy");
        MethodInfo remember = typeof(Hooks).GetMethod("Remember", Any);
        foreach (string name in new[] { "Nitrox.Model", "Nitrox.Model.Subnautica", "NitroxClient", "NitroxPatcher", "Assembly-CSharp", "SteamVR" })
        {
            remember.Invoke(null, new object[] { Assembly.Load(name) });
        }
    }

    /// <summary>The check that a tool isn't about to be replaced, on the list type Nitrox really uses.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void CheckSpawnQueue()
    {
        Assembly model = Assembly.Load("Nitrox.Model.Subnautica");
        Type entityType = model.GetType("Nitrox.Model.Subnautica.DataStructures.GameLogic.Entity", true);
        Type itemType = model.GetType("Nitrox.Model.Subnautica.DataStructures.GameLogic.Entities.InventoryItemEntity", true);
        Type idType = Assembly.Load("Nitrox.Model").GetType("Nitrox.Model.DataStructures.NitroxId", true);
        var queue = (System.Collections.IList)Activator.CreateInstance(typeof(System.Collections.Generic.List<>).MakeGenericType(entityType));
        Guid wanted = Guid.NewGuid();
        object Entity(Guid id)
        {
            object entity = System.Runtime.Serialization.FormatterServices.GetUninitializedObject(itemType);
            entityType.GetProperty("Id").SetValue(entity, Activator.CreateInstance(idType, id));
            return entity;
        }
        queue.Add(Entity(Guid.NewGuid()));
        bool before = NitroxBridge.HasEntity(queue, wanted);
        queue.Add(Entity(wanted));
        bool during = NitroxBridge.HasEntity(queue, wanted);
        queue.RemoveAt(1);
        Check("held item: waits while a newer copy is lined up to spawn", !before && during && !NitroxBridge.HasEntity(queue, wanted) && !NitroxBridge.HasEntity(null, wanted));
    }

    public static void Run()
    {
        LoadNitrox();
        Check("Nitrox: everything for hand sharing was found", NitroxBridge.Ready && NitroxBridge.RemoteReady);
        string missing = "";
        try { if (!NitroxBridge.ResolveEntityFeatures()) missing = "not resolved"; } catch (Exception e) { missing = e.Message; }
        Check("Nitrox: everything for held tools and typed names was found", missing == "", missing);
        missing = "";
        try { if (!NitroxBridge.ResolveCreatures()) missing = "not resolved"; } catch (Exception e) { missing = e.Message; }
        Check("Nitrox: everything for creatures you kill was found", missing == "", missing);
        CheckSpawnQueue();
        Check("SteamVR: finger values were found", FingerCapture.Resolve());
        Check("SteamVR: whether a controller is tracked was found", ControllerTracking.Resolve());
        Check("game: when tools make sparks was found", ToolEffects.Resolve());

        Type packetType = Hooks.FindType("Nitrox.Model", "Nitrox.Model.Packets.Packet");
        packetType.GetMethod("InitSerializer", Any).Invoke(null, null);
        MethodInfo serialize = packetType.GetMethod("Serialize", Type.EmptyTypes);
        MethodInfo deserialize = packetType.GetMethod("Deserialize", new[] { typeof(byte[]) });
        object Relay(object packet, out int size)
        {
            var bytes = (byte[])serialize.Invoke(packet, null);
            size = bytes.Length;
            return deserialize.Invoke(null, new object[] { bytes });
        }

        const ushort Me = 300;
        byte[] left = HandCodec.PoseId(HandCodec.TypePoseLeft, Me), right = HandCodec.PoseId(HandCodec.TypePoseRight, Me), fingerId = HandCodec.PoseId(HandCodec.TypeFingers, Me);
        float[] sent = new float[14], sentFingers = new float[7], f = new float[14], fingers = new float[7];
        var got = new FingerCurls();
        bool poses = true, curls = true, onlyOurs = true;
        int with = 0;
        for (int n = 0; n < 5000; n++)
        {
            byte seq = (byte)n;
            FingerCurls c = CodecTests.RandomCurls();
            double rt = HandCodec.EncodePose(Me, seq, CodecTests.SomePose(), sent);
            FingerCodec.Encode(Me, seq, c, sentFingers);
            object packet = Relay(NitroxBridge.PosePacket(left, right, sent, rt, fingerId, sentFingers), out with);
            poses &= NitroxBridge.TakePose(packet, f, fingers, out ushort from, out double realTime, out bool gotFingers, out bool ours) && from == Me
                     && HandCodec.TryDecodePose(from, realTime, f, out byte gotSeq, out HandPose pose) && gotSeq == seq && pose.Flags == 3;
            curls &= gotFingers && FingerCodec.TryDecode(from, seq, fingers, got) && got.Flags == c.Flags && Math.Abs(got.Right[2] - c.Right[2]) < 0.002f;
            onlyOurs &= ours;
        }
        Check("wire: 5,000 hand poses arrive intact", poses);
        Check("wire: their fingers arrive intact", curls);
        Check("wire: nothing of ours is left for Nitrox", onlyOurs);

        double time = HandCodec.EncodePose(Me, 1, CodecTests.SomePose(), sent);
        object plain = Relay(NitroxBridge.PosePacket(left, right, sent, time, fingerId, null), out int without);
        Check("wire: hands without fingers still work",
            NitroxBridge.TakePose(plain, f, fingers, out _, out _, out bool noFingers, out _) && !noFingers, $"{without} bytes without fingers, {with} with");

        FingerCodec.Encode(Me, 1, CodecTests.RandomCurls(), sentFingers);
        object foreign = NitroxBridge.PosePacket(left, right, sent, time, HandCodec.PoseId(HandCodec.TypeFingers, 301), sentFingers);
        Check("wire: someone else's fingers aren't used", NitroxBridge.TakePose(foreign, f, fingers, out _, out _, out noFingers, out _) && !noFingers);

        // A packet with a real vehicle in it: ours comes out, the vehicle stays for Nitrox.
        object mixed = NitroxBridge.PosePacket(left, right, sent, time, fingerId, sentFingers);
        object vehicle = NitroxBridge.PosePacket(Guid.NewGuid().ToByteArray(), Guid.NewGuid().ToByteArray(), sent, time, fingerId, null);
        PropertyInfo data = mixed.GetType().GetProperty("Data");
        var list = (IList)data.GetValue(mixed);
        list.Insert(1, ((IList)data.GetValue(vehicle))[0]);
        mixed = Relay(mixed, out _);
        bool took = NitroxBridge.TakePose(mixed, f, fingers, out _, out _, out _, out bool allOurs);
        Check("wire: a real vehicle in the same packet is left for Nitrox", took && !allOurs && ((IList)data.GetValue(mixed)).Count == 1);

        byte[] hello = HandCodec.EncodeControl(HandCodec.TypeHello, Me, 3, ModVersion.Mine);
        object control = Relay(NitroxBridge.ControlPacket(hello), out _);
        Check("wire: the handshake arrives intact",
            NitroxBridge.ReadControl(control, out byte[] id) && HandCodec.TryDecodeControl(id, out _, out _, out ushort who, out byte flags, out ModVersion mod)
            && who == Me && flags == 3 && mod.Equals(ModVersion.Mine));

        // The held-item packet, as another player's game sends it.
        Type held = Hooks.FindType("Nitrox.Model.Subnautica", "Nitrox.Model.Subnautica.Packets.PlayerHeldItemChanged");
        Type change = held.GetNestedType("ChangeType");
        Type nitroxId = Hooks.FindType("Nitrox.Model", "Nitrox.Model.DataStructures.NitroxId");
        var item = Guid.NewGuid();
        object itemId = nitroxId.GetConstructor(new[] { typeof(byte[]) }).Invoke(new object[] { item.ToByteArray() });
        bool heldOk = true;
        string kinds = "";
        foreach (object kind in Enum.GetValues(change))
        {
            object packet = Relay(held.GetConstructors()[0].Invoke(new[] { (ushort)5, itemId, kind, null }), out _);
            heldOk &= NitroxBridge.ReadHeldItem(packet, out ushort player, out Guid gotItem, out bool draw) && player == 5 && gotItem == item && draw == kind.ToString().StartsWith("DRAW");
            kinds += (kinds.Length > 0 ? ", " : "") + kind;
        }
        Check("wire: every kind of held-item message is read correctly", heldOk && Enum.GetValues(change).Length == 4, kinds);
    }
}
