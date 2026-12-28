using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Shares each player's VR hand movements with the others, through the unmodified Nitrox server.
///
/// Handshake: every HundoBuddy player announces itself (and whether it wants to see hands) with a tagged
/// ItemPosition. Nitrox never sends ItemPosition, and a client without HundoBuddy ignores it.
///
/// Sending: about 30 times a second, while at least one other player has asked for hands, read SubmersedVR's
/// live hand targets, express them relative to the eyes in the body's yaw frame, and send them as a tagged
/// VehicleMovements (see HandCodec), with finger curls if someone asked for those too. A Nitrox client
/// without HundoBuddy ignores those entries, even while it is still loading into the game. A hand whose
/// controller isn't tracked is left out. Two extra flags say when the PDA is open or a tool makes sparks.
///
/// Receiving: take tagged entries out before Nitrox's own processor sees the packet, and hand the pose to
/// the sender's avatar (RemoteVrHands).
///
/// Trust: like Nitrox itself, this trusts the other players. The sender id inside a packet isn't verified.
/// </summary>
internal static class HandSync
{
    private const string VehicleProcessor = "NitroxClient.Communication.Packets.Processors.VehicleMovementsProcessor.Process";
    private const string ItemProcessor = "NitroxClient.Communication.Packets.Processors.ItemPositionProcessor.Process";
    private const float PendingPeerExpiry = 10f;

    private sealed class Peer
    {
        public bool WantsPoses, WantsFingers, ReadsMail;
        public float SeenAt;
        public bool InRoster;
    }

    private static readonly Dictionary<ushort, Peer> Peers = new();
    private static readonly HashSet<ushort> Known = new();
    private static readonly Dictionary<ushort, RemoteVrHands> Hands = new();
    private static readonly Dictionary<ushort, float> LastReplyTo = new();
    private static readonly List<ushort> Roster = new();
    private static readonly List<ushort> Scratch = new();
    private static readonly float[] SendFloats = new float[14];
    private static readonly float[] RecvFloats = new float[14];
    private static readonly float[] SendFingerFloats = new float[FingerCodec.Floats];
    private static readonly float[] RecvFingerFloats = new float[FingerCodec.Floats];
    private static readonly FingerCurls SendFingers = new();
    private static readonly FingerCurls RecvFingers = new();

    private static bool _inSession;
    private static bool _subscribed;
    private static ushort _localId;
    private static byte[] _idLeft, _idRight, _idFingers;
    private static float _nextSend, _nextHello;
    private static bool _helloPending;
    private static byte _lastHelloFlags = 0xFF;
    private static byte _seq;
    private static int _handsOffToSend;
    private static bool _loggedStreaming, _loggedFingers;
    private static int _failures;

    // SubmersedVR's VR rig, found by reflection (its classes are internal).
    private static bool _rigResolved;
    private static FieldInfo _rigInstance, _rigLeft, _rigRight, _rigLeftController, _rigRightController;
    private static readonly ControllerTracking LeftTracking = new(), RightTracking = new();
    private static readonly LastSeen LeftSeen = new(), RightSeen = new();

    public static void Tick()
    {
        if (_failures > 5)
        {
            return;
        }
        try
        {
            TickInner();
        }
        catch (Exception e)
        {
            _failures++;
            Plugin.LogOnce("handsync-tick", $"Hand sharing hit an error and will turn itself off if it keeps happening: {e}");
        }
    }

    /// <summary>Whether another player in this session has HundoBuddy.</summary>
    internal static bool AnyPeer => _inSession && Peers.Count > 0;

    /// <summary>Another player's HundoBuddy answered for the first time since they, or you, joined.</summary>
    internal static event Action PeerFound;

    /// <summary>The players in this session whose HundoBuddy reads mail, see PeerMail.</summary>
    internal static void MailReaders(List<ushort> into)
    {
        into.Clear();
        foreach (KeyValuePair<ushort, Peer> peer in Peers)
        {
            if (_inSession && peer.Value.ReadsMail)
            {
                into.Add(peer.Key);
            }
        }
    }

    /// <summary>The avatars whose hands are shown. Don't change it. An avatar can be gone already.</summary>
    internal static Dictionary<ushort, RemoteVrHands> DrawnHands => Hands;

    private static bool CanTalk => NitroxBridge.Ready && Hooks.IsInstalled(VehicleProcessor) && Hooks.IsInstalled(ItemProcessor);

    // Only ask for hands when this game can show them. Until the first remote body is built that isn't known
    // yet, so ask; a change sends a fresh hello.
    private static byte MyFlags => (byte)(HandFlags | (PeerMail.CanRead ? HandCodec.ControlReadsMail : 0));

    private static byte HandFlags =>
        !Plugin.ShowOtherHands.Value || BodyFix.RemoteArmsUsable == false || _poseFailures > MaxReceiveFailures ? (byte)0
        : !Plugin.ShowOtherFingers.Value ? HandCodec.ControlWantsPoses
        : (byte)(HandCodec.ControlWantsPoses | HandCodec.ControlWantsFingers);

    private static void TickInner()
    {
        if (!NitroxBridge.InSession(out ushort localId))
        {
            if (_inSession)
            {
                Reset();
            }
            return;
        }
        if (!_subscribed)
        {
            _subscribed = true;
            NitroxBridge.SessionEnded += Reset;
        }
        if (!_inSession || localId != _localId)
        {
            _inSession = true;
            _localId = localId;
            _idLeft = HandCodec.PoseId(HandCodec.TypePoseLeft, localId);
            _idRight = HandCodec.PoseId(HandCodec.TypePoseRight, localId);
            _idFingers = HandCodec.PoseId(HandCodec.TypeFingers, localId);
            _helloPending = true;
        }
        if (!CanTalk)
        {
            Plugin.LogOnce("handsync-hooks", "Hand sharing is off: its packet hooks didn't install.");
            return;
        }

        float now = Time.unscaledTime;
        UpdateRoster(now);
        PeerCheck.Tick(now, Roster);

        // Announce ourselves to newcomers, when our wish to see hands changes, and every few seconds while
        // someone in the game hasn't been heard from (they may not have HundoBuddy, which is fine).
        bool someoneUnknown = false;
        foreach (ushort id in Roster)
        {
            if (!Peers.ContainsKey(id)) someoneUnknown = true;
        }
        if (MyFlags != _lastHelloFlags)
        {
            _helloPending = true;
        }
        if ((_helloPending || someoneUnknown) && now >= _nextHello && Roster.Count > 0)
        {
            NitroxBridge.SendControl(HandCodec.EncodeControl(HandCodec.TypeHello, localId, MyFlags, ModVersion.Mine));
            _lastHelloFlags = MyFlags;
            _helloPending = false;
            _nextHello = now + 5f;
        }

        bool anyoneWants = false, anyoneWantsFingers = false;
        foreach (ushort id in Roster)
        {
            if (Peers.TryGetValue(id, out Peer peer) && peer.WantsPoses)
            {
                anyoneWants = true;
                anyoneWantsFingers |= peer.WantsFingers;
            }
        }
        if (!Plugin.ShareMyHands.Value || !anyoneWants || now < _nextSend)
        {
            return;
        }
        _nextSend = now + 1f / Mathf.Clamp(Plugin.HandSendRate.Value, 5, 60);

        if (TryCapture(out HandPose pose))
        {
            byte seq = _seq++;
            double realTime = HandCodec.EncodePose(localId, seq, pose, SendFloats);
            // No finger entry means no fingers to show, so the receiver lets go of them on its own.
            float[] fingers = null;
            bool hands = (pose.Flags & (HandCodec.FlagLeft | HandCodec.FlagRight)) != 0;
            if (anyoneWantsFingers && hands && FingerCapture.Read(SendFingers))
            {
                FingerCodec.Encode(localId, seq, SendFingers, SendFingerFloats);
                fingers = SendFingerFloats;
            }
            NitroxBridge.SendPose(_idLeft, _idRight, SendFloats, realTime, _idFingers, fingers);
            _handsOffToSend = 3;
            if (fingers != null && !_loggedFingers)
            {
                _loggedFingers = true;
                Plugin.Log.LogInfo("Sharing your finger movements.");
            }
            if (hands && !_loggedStreaming)
            {
                _loggedStreaming = true;
                Plugin.Log.LogInfo("Sharing your VR hand movements.");
            }
        }
        else if (_handsOffToSend > 0)
        {
            // Tell the others to let go of our hands now, rather than after a timeout. Sent a few times,
            // because the movement channel is unreliable.
            _handsOffToSend--;
            var off = new HandPose { Lqw = 1f, Rqw = 1f, Flags = 0 };
            NitroxBridge.SendPose(_idLeft, _idRight, SendFloats, HandCodec.EncodePose(localId, _seq++, off, SendFloats), _idFingers, null);
        }
    }

    private static void UpdateRoster(float now)
    {
        NitroxBridge.RemotePlayerIds(Roster);
        foreach (ushort id in Roster)
        {
            if (Known.Add(id))
            {
                _helloPending = true;
            }
            if (Peers.TryGetValue(id, out Peer peer))
            {
                peer.InRoster = true;
            }
        }

        // Forget players who left, and hellos from ids that never joined (a player who dropped mid-join).
        Scratch.Clear();
        foreach (KeyValuePair<ushort, Peer> kv in Peers)
        {
            bool inRoster = Roster.Contains(kv.Key);
            if ((kv.Value.InRoster && !inRoster) || (!inRoster && now - kv.Value.SeenAt > PendingPeerExpiry))
            {
                Scratch.Add(kv.Key);
            }
        }
        foreach (ushort id in Scratch)
        {
            Peers.Remove(id);
            Hands.Remove(id);
            LastReplyTo.Remove(id);
            PeerCheck.Forget(id);
        }
        Scratch.Clear();
        foreach (ushort id in Known)
        {
            if (!Roster.Contains(id)) Scratch.Add(id);
        }
        foreach (ushort id in Scratch)
        {
            Known.Remove(id);
            PeerCheck.Forget(id);
        }
    }

    private static void Reset()
    {
        Peers.Clear();
        Known.Clear();
        Hands.Clear();
        LastReplyTo.Clear();
        PeerCheck.Clear();
        GameMessages.Clear();
        _inSession = false;
        _loggedStreaming = false;
        _loggedFingers = false;
        _handsOffToSend = 0;
        _lastHelloFlags = 0xFF;
    }

    // ---------- Capture ----------

    private static bool ResolveRig()
    {
        if (_rigResolved)
        {
            return _rigInstance != null;
        }
        _rigResolved = true;
        Type rig = Hooks.FindType("SubmersedVR", "SubmersedVR.VRCameraRig");
        if (rig == null)
        {
            Plugin.Log.LogInfo("SubmersedVR isn't loaded, so your hand movements aren't shared.");
            return false;
        }
        const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
        _rigInstance = rig.GetField("instance", Any);
        _rigLeft = rig.GetField("leftHandTarget", Any);
        _rigRight = rig.GetField("rightHandTarget", Any);
        _rigLeftController = rig.GetField("leftController", Any);
        _rigRightController = rig.GetField("rightController", Any);
        if (_rigInstance == null || _rigLeft == null || _rigRight == null)
        {
            Plugin.Log.LogWarning("This SubmersedVR version doesn't expose the VR hand targets HundoBuddy expects, so your hands aren't shared.");
            _rigInstance = null;
            return false;
        }
        return true;
    }

    /// <summary>
    /// Where the player's eyes are, from the origin of the body model Nitrox copies: the camera's place in the
    /// game's own first-person setup, measured without VR.
    /// </summary>
    internal static readonly Vector3 AvatarEyes = new(0f, 0.063f, -0.15f);

    /// <summary>SubmersedVR's hand targets, which your own drawn wrists sit on. False without VR hands.</summary>
    internal static bool LocalHands(out Transform left, out Transform right)
    {
        left = right = null;
        if (!ResolveRig() || !(_rigInstance.GetValue(null) is UnityEngine.Object rig) || !rig)
        {
            return false;
        }
        left = _rigLeft.GetValue(rig) is GameObject l && l ? l.transform : null;
        right = _rigRight.GetValue(rig) is GameObject r && r ? r.transform : null;
        return left && right;
    }

    /// <summary>
    /// Your hands, and what you are doing with them. False when there is nothing to show. Without VR, or with the
    /// controllers off, that is still the PDA or a tool's sparks.
    /// </summary>
    private static bool TryCapture(out HandPose pose)
    {
        pose = new HandPose { Lqw = 1f, Rqw = 1f };
        Player player = Player.main;
        if (player && player.GetMode() == Player.Mode.Piloting)
        {
            return HelmWheel.TryCapture(player, ref pose); // Steering a Cyclops. Measured from the seat instead.
        }
        if (!player || player.cinematicModeActive || player.isPiloting || player.currentMountedVehicle)
        {
            return false; // The avatar's hands follow the game's own handles and animations here.
        }
        CaptureHands(ref pose);
        PDA pda = player.GetPDA();
        if (pda && pda.isInUse) pose.Flags |= HandCodec.FlagPda;
        if (ToolEffects.AreOn()) pose.Flags |= HandCodec.FlagToolEffect;
        return pose.Flags != 0;
    }

    private static void CaptureHands(ref HandPose pose)
    {
        if (!ResolveRig())
        {
            return;
        }
        object rig = _rigInstance.GetValue(null);
        if (!(rig is UnityEngine.Object rigObject) || !rigObject)
        {
            return;
        }
        GameObject left = _rigLeft.GetValue(rig) as GameObject;
        GameObject right = _rigRight.GetValue(rig) as GameObject;
        Transform viewModel = MainCameraControl.main ? MainCameraControl.main.viewModel : null;
        Transform eyes = MainCamera.camera ? MainCamera.camera.transform : null;
        if (!left || !right || !viewModel || !eyes)
        {
            return;
        }
        // Without this, a controller that is switched off leaves a hand hanging in the air. See ControllerTracking.
        float now = Time.unscaledTime;
        bool leftTracked = _rigLeftController == null || LeftTracking.IsTracked(_rigLeftController.GetValue(rig) as GameObject, now);
        bool rightTracked = _rigRightController == null || RightTracking.IsTracked(_rigRightController.GetValue(rig) as GameObject, now);
        if (!leftTracked && !rightTracked)
        {
            return;
        }

        // Measured from your eyes, in the yaw Nitrox sends as the body's rotation, then placed the same way from the
        // avatar's eyes. The avatar's origin won't do: in VR the game moves your own body's origin to your eyes,
        // but Nitrox puts the avatar's 15 cm in front of them, so hands used to end up too far out.
        // At an outside camera of the Cyclops your body stays as it was, but your eyes and hands turn with the camera. The
        // body's yaw always is that of your eyes, so then theirs does. Otherwise your arms would stick out of your back.
        Quaternion frameInv = Quaternion.Euler(0f, -(CameraStand.Open ? eyes : viewModel).rotation.eulerAngles.y, 0f);
        Vector3 lp = left.transform.position, rp = right.transform.position;
        Quaternion lq = left.transform.rotation, rq = right.transform.rotation;
        OwnHands.AsDrawn(ref lp, ref lq, ref rp, ref rq);
        BarHands.AsDrawn(ref lp, ref lq, ref rp, ref rq);
        lp = AvatarEyes + frameInv * (lp - eyes.position);
        rp = AvatarEyes + frameInv * (rp - eyes.position);
        lq = frameInv * lq;
        rq = frameInv * rq;
        if (_rigLeftController != null)
        {
            LeftSeen.Bridge(LeftTracking.Sees(_rigLeftController.GetValue(rig) as GameObject, now), ref lp, ref lq);
        }
        if (_rigRightController != null)
        {
            RightSeen.Bridge(RightTracking.Sees(_rigRightController.GetValue(rig) as GameObject, now), ref rp, ref rq);
        }

        pose.Lx = lp.x; pose.Ly = lp.y; pose.Lz = lp.z;
        pose.Rx = rp.x; pose.Ry = rp.y; pose.Rz = rp.z;
        pose.Lqx = lq.x; pose.Lqy = lq.y; pose.Lqz = lq.z; pose.Lqw = lq.w;
        pose.Rqx = rq.x; pose.Rqy = rq.y; pose.Rqz = rq.z; pose.Rqw = rq.w;
        if (leftTracked && lp.magnitude < 2f) pose.Flags |= HandCodec.FlagLeft;
        if (rightTracked && rp.magnitude < 2f) pose.Flags |= HandCodec.FlagRight;
    }

    // ---------- Receive ----------

    // Prefix on NitroxClient...VehicleMovementsProcessor.Process. Takes out HundoBuddy's entries, and skips
    // Nitrox's processor only if nothing else was in the packet.
    // After this many errors a receive hook steps aside for good and Nitrox handles every packet itself, which
    // is safe: Nitrox ignores HundoBuddy's entries.
    private const int MaxReceiveFailures = 5;
    private static int _poseFailures, _controlFailures;

    public static bool VehicleMovementsProcess_Prefix(object __0)
    {
        if (_poseFailures > MaxReceiveFailures)
        {
            return true;
        }
        try
        {
            bool complete = NitroxBridge.TakePose(__0, RecvFloats, RecvFingerFloats, out ushort sender, out double realTime, out bool gotFingers, out bool onlyOurs);
            if (complete && HandCodec.TryDecodePose(sender, realTime, RecvFloats, out byte seq, out HandPose pose))
            {
                bool fingers = gotFingers && FingerCodec.TryDecode(sender, seq, RecvFingerFloats, RecvFingers);
                OnPose(sender, pose, fingers ? RecvFingers : null);
            }
            return !onlyOurs;
        }
        catch (Exception e)
        {
            if (++_poseFailures > MaxReceiveFailures)
            {
                Plugin.Log.LogWarning("Stopped reading other players' hand movements after repeated errors.");
            }
            Plugin.LogOnce("handsync-recv", $"Couldn't read a hand sharing packet: {e}");
            return true;
        }
    }

    // Prefix on NitroxClient...ItemPositionProcessor.Process. Skips Nitrox only for valid HundoBuddy messages.
    public static bool ItemPositionProcess_Prefix(object __0)
    {
        if (_controlFailures > MaxReceiveFailures)
        {
            return true;
        }
        try
        {
            if (!NitroxBridge.ReadControl(__0, out byte[] id))
            {
                return true;
            }
            if (PeerEvents.Receive(__0, id))
            {
                return false;
            }
            if (HandCodec.TryDecodeControl(id, out byte protocol, out byte type, out ushort sender, out byte flags, out ModVersion mod))
            {
                OnControl(protocol, type, sender, flags, mod);
                return false;
            }
        }
        catch (Exception e)
        {
            if (++_controlFailures > MaxReceiveFailures)
            {
                Plugin.Log.LogWarning("Stopped reading hand sharing handshakes after repeated errors.");
            }
            Plugin.LogOnce("handsync-ctl", $"Couldn't read a hand sharing handshake: {e}");
        }
        return true;
    }

    private static void OnControl(byte protocol, byte type, ushort sender, byte flags, ModVersion mod)
    {
        if (!NitroxBridge.InSession(out ushort localId) || sender == localId || !CanTalk)
        {
            return;
        }
        float now = Time.unscaledTime;
        bool sameProtocol = protocol == HandCodec.Version;
        // With another protocol the hand data and what the flags mean can differ, so ask for and send nothing.
        bool wants = sameProtocol && (flags & HandCodec.ControlWantsPoses) != 0;
        bool isNew = !Peers.TryGetValue(sender, out Peer peer);
        if (isNew)
        {
            peer = new Peer();
            Peers[sender] = peer;
            Plugin.Log.LogInfo($"Player {sender} has HundoBuddy {mod}{(wants ? " and wants to see hand movements" : "")}.");
        }
        peer.WantsPoses = wants;
        peer.WantsFingers = wants && (flags & HandCodec.ControlWantsFingers) != 0;
        peer.ReadsMail = sameProtocol && (flags & HandCodec.ControlReadsMail) != 0;
        peer.SeenAt = now;
        PeerCheck.Heard(sender, mod, sameProtocol);
        if (isNew)
        {
            PeerFound?.Invoke();
        }

        if (type == HandCodec.TypeHello && (!LastReplyTo.TryGetValue(sender, out float last) || now - last > 1f))
        {
            LastReplyTo[sender] = now;
            NitroxBridge.SendControl(HandCodec.EncodeControl(HandCodec.TypeHelloReply, localId, MyFlags, ModVersion.Mine));
        }
    }

    private static void OnPose(ushort sender, HandPose pose, FingerCurls fingers)
    {
        // Poses can still arrive after we declined them, because another player asked for them. Avatars here
        // can't show them, so don't set anything up for them.
        if (!Plugin.ShowOtherHands.Value || BodyFix.RemoteArmsUsable == false || !NitroxBridge.InSession(out ushort localId) || sender == localId)
        {
            return;
        }

        if (!Hands.TryGetValue(sender, out RemoteVrHands hands) || !hands)
        {
            object remote = NitroxBridge.FindRemote(sender);
            GameObject model = remote != null ? NitroxBridge.ModelOf(remote) : null;
            GameObject body = remote != null ? NitroxBridge.BodyOf(remote) : null;
            if (!model || !body)
            {
                return; // Avatar not spawned yet.
            }
            hands = model.GetComponent<RemoteVrHands>();
            if (!hands)
            {
                hands = model.AddComponent<RemoteVrHands>();
                hands.Init(remote, body);
                if (hands.Ready)
                {
                    Plugin.Log.LogInfo($"Showing player {sender}'s VR hand movements.");
                }
                else
                {
                    Plugin.Log.LogInfo($"Player {sender}'s avatar can't show VR hand movements here.");
                }
            }
            Hands[sender] = hands;
        }
        if (hands.Ready)
        {
            hands.Push(pose, fingers);
        }
    }
}
