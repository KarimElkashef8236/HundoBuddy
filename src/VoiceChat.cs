using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace HundoBuddy;

/// <summary>When your microphone is heard.</summary>
internal enum VoiceMode { Off, OpenMic, PushToTalk }

/// <summary>
/// Hearing each other in the game, from where each of you is.
///
/// Friends talked over Discord, where a friend at the other end of the ship sounds just like one beside you. Here the
/// voice comes from the friend's mouth: clear when near, dull through water, quiet behind a closed door, and over the
/// radio when far away or in a vehicle.
///
/// The sound goes the way everything else in the session goes, through the Nitrox server (see VoicePacket). Steam could
/// carry it too, but only between two Steam accounts that find each other, while this works for everyone who is in the
/// session, and nobody has to know anybody's address.
///
/// It is off until you turn it on. The server passes a packet on to everybody, so nothing is sent, and the microphone
/// isn't even opened, unless all others in the session have turned it on as well. Nothing is stored and nothing that
/// was said gets into the log. A lamp is lit as long as the microphone is open (see VoiceLamp).
/// </summary>
internal static class VoiceChat
{
    private const float TellEvery = 8f;      // While it is on, so that everybody knows it still is.
    private const float BelieveFor = 25f;    // Without hearing that again, somebody counts as off.
    private const float LookEvery = 1f;
    private const float TimeToAnswer = 25f;  // A newcomer's game has to load first.
    private const float HintAfter = 20f;
    private const byte On = 1;
    private const int Codec = 1;             // Goes up when an older version couldn't understand the sound any more.
    private const string Processor = "NitroxClient.Communication.Packets.Processors.VehicleMovementsProcessor";
    private const string Where = "Options, HundoBuddy, Talking";

    private sealed class Other
    {
        public float Since, OnUntil;
        public bool Newer, ToldOff, ToldOn;
        public string Name;
    }

    private static readonly HookGuard Guard = new("hearing your friends");
    private static readonly Dictionary<ushort, Other> Others = new();
    private static readonly Dictionary<ushort, VoiceFriend> Friends = new();
    private static readonly Dictionary<Guid, ushort> Senders = new();
    private static readonly List<ushort> Ids = new(), Gone = new();
    private static readonly VoiceTalker Talker = new();

    private static ConfigEntry<VoiceMode> _mode;
    private static ConfigEntry<float> _volume;
    private static ConfigEntry<int> _distance;
    private static ConfigEntry<string> _microphone, _key, _hint;
    private static Func<float> _gameVolume;

    // Your own sound on its way out, and a friend's on its way in.
    private static readonly float[] Raw = new float[24000], Piece = new float[VoiceCodec.Samples];
    private static readonly byte[] Bytes = new byte[VoiceCodec.Bytes];
    private static readonly float[] Floats = new float[VoicePacket.Floats], TheirFloats = new float[VoicePacket.Floats];
    private static readonly sbyte[] Small = new sbyte[VoicePacket.Small], TheirSmall = new sbyte[VoicePacket.Small];
    private static readonly Action<float> Collect = Add;
    private static readonly VoiceTalker.Sender Send = SendPiece;
    private static VoiceResampler _resampler;
    private static VoiceCodec.Memory _memory;
    private static object _myId;
    private static ushort _me, _number;
    private static int _inPiece, _rate;
    private static float _madeUp;

    private static VoiceMode _was;
    private static bool _allOn, _held, _wanted, _echo, _open, _told, _toldOn, _toldDead, _toldMissing;
    private static float _tellAt = float.PositiveInfinity, _nextLook, _since;

    // ---------- For tests ----------

    /// <summary>Fills a piece with a made-up sound. While this is set, the real microphone is never opened.</summary>
    internal static Action<float[]> MadeUp;

    /// <summary>What was made up also comes back to you, through packets and all, as if a friend had said it.</summary>
    internal static bool Loopback;

    /// <summary>Where a friend is, instead of where the avatar is.</summary>
    internal static Func<ushort, VoiceBetween> Pretend;

    internal static int Sent, Received, Broken;

    internal static VoiceTalker Detector => Talker;

    internal static bool EverybodyOn => _allOn;

    internal static VoiceFriend FriendOf(ushort id) => Friends.TryGetValue(id, out VoiceFriend friend) ? friend : null;

    /// <summary>How far a voice goes in air, in metres.</summary>
    internal static float Reach => _distance.Value;

    // ---------- Setting up ----------

    public static void Bind(ConfigFile config)
    {
        _mode = config.Bind("Voice", "VoiceChat", VoiceMode.Off,
            "Talk with your friends in the game. OpenMic: they hear you whenever you speak. PushToTalk: only while you hold a hand to your ear, or V on "
            + "the keyboard. All of you have to turn it on. A small lamp is red while your microphone is open and green while you are heard.");
        _volume = config.Bind("Voice", "VoiceVolume", 1f, new ConfigDescription(
            "How loud your friends' voices are.", new AcceptableValueRange<float>(0f, 2f)));
        _distance = config.Bind("Voice", "VoiceDistance", 35, new ConfigDescription(
            "How many metres a voice carries. Under water and through a hull it is less. Further away your friend comes over the radio.",
            new AcceptableValueRange<int>(10, 100)));
        _microphone = config.Bind("Voice", "Microphone", "",
            "Which microphone to use: a part of its name, such as Headset. Empty means the one Windows uses.");
        _key = config.Bind("Voice", "PushToTalkKey", "V",
            "The key you hold to talk with PushToTalk, such as V, B or CapsLock. In a headset a hand on your ear does the same.");
        _hint = config.Bind("Voice", "HintShown", "no",
            "HundoBuddy writes yes here once it has told you that you can talk in the game.");
    }

    public static void Register()
    {
        PeerEvents.Listen(PeerEvents.Voice, SomebodyTold);
        HandSync.PeerFound += () => _tellAt = Mathf.Min(_tellAt, Time.unscaledTime + 2f);
        // Before the hands are taken out (see HandSync), because this is a packet of its own.
        Hooks.Add(Hooks.Client, Processor, "Process", typeof(VoiceChat), prefix: nameof(Process_Prefix), priority: Priority.First + 1);
        _gameVolume = GameVolume();
    }

    /// <summary>The game's own volume setting. Voices don't go through its mixer, so it is taken into account here.</summary>
    internal static Func<float> GameVolume()
    {
        try
        {
            Type mixer = typeof(Player).Assembly.GetType("SoundSystem", true);
            return AccessTools.MethodDelegate<Func<float>>(AccessTools.Method(mixer, "GetMasterVolume"));
        }
        catch (Exception e)
        {
            Plugin.Log.LogWarning($"The game's volume can't be read, so voices don't follow it: {e.Message}");
            return () => 1f;
        }
    }

    public static void Reset()
    {
        Close();
        Silence();
        Others.Clear();
        Senders.Clear();
        VoiceLamp.Remove();
        _myId = null;
        _allOn = _echo = _told = _toldOn = _toldDead = _toldMissing = false;
        _tellAt = float.PositiveInfinity;
        _nextLook = 0f;
    }

    // ---------- Every frame ----------

    public static void Tick()
    {
        if (WaitScreen.IsWaiting)
        {
            NitroxBridge.ResolveVoice(); // Takes a moment the first time. Nobody notices it now, but would when a friend comes.
        }
        if (!NitroxBridge.InSession(out ushort me) || WaitScreen.IsWaiting || !Player.main)
        {
            Close();
            Silence();
            VoiceLamp.Show(VoiceLamp.Light.Off, null);
            return;
        }
        float now = Time.unscaledTime;
        if (_myId == null || me != _me)
        {
            _me = me;
            _myId = NitroxBridge.VoiceId(me);
            _since = now;
        }
        TellOthers(now);
        if (now >= _nextLook || _mode.Value != _was)
        {
            _nextLook = now + LookEvery;
            LookAround(now);
        }
        Speak();
        string who = Listen();
        VoiceLamp.Show(!_open ? VoiceLamp.Light.Off : Talker.Talking ? VoiceLamp.Light.Sending : VoiceLamp.Light.Open, who);
    }

    private static void TellOthers(float now)
    {
        bool on = _mode.Value != VoiceMode.Off;
        if ((on == _told && now < _tellAt) || !HandSync.AnyPeer)
        {
            return;
        }
        PeerEvents.Send(PeerEvents.Voice, on ? On : (byte)0, new Vector3(Codec, 0f, 0f), Quaternion.identity);
        _told = on;
        _tellAt = on ? now + TellEvery : float.PositiveInfinity;
    }

    private static void SomebodyTold(ushort sender, byte data, Vector3 position, Quaternion rotation)
    {
        Other other = OtherOf(sender);
        bool on = (data & On) != 0;
        other.Newer = on && Mathf.RoundToInt(position.x) != Codec;
        bool talks = on && !other.Newer;
        other.OnUntil = talks ? Time.unscaledTime + BelieveFor : 0f;
        _allOn &= talks; // At once, not only at the next look around.
    }

    private static Other OtherOf(ushort id)
    {
        if (!Others.TryGetValue(id, out Other other))
        {
            Others[id] = other = new Other { Since = Time.unscaledTime };
        }
        return other;
    }

    /// <summary>Who is here, and whether they all have it on.</summary>
    private static void LookAround(float now)
    {
        NitroxBridge.RemotePlayerIds(Ids);
        Gone.Clear();
        foreach (ushort id in Others.Keys)
        {
            if (!Ids.Contains(id))
            {
                Gone.Add(id);
            }
        }
        foreach (ushort id in Gone)
        {
            Others.Remove(id);
            if (Friends.TryGetValue(id, out VoiceFriend friend))
            {
                friend.Remove();
                Friends.Remove(id);
            }
        }
        if (_mode.Value != _was)
        {
            _was = _mode.Value;
            _toldOn = false;
        }
        bool all = Ids.Count > 0;
        foreach (ushort id in Ids)
        {
            all &= OtherOf(id).OnUntil > now;
        }
        _allOn = all && _was != VoiceMode.Off;
        if (_was == VoiceMode.Off)
        {
            SayThatYouCould(now);
        }
        else
        {
            SayWhoCan(now);
        }
    }

    // The hint once and for all, the rest once in a session.
    private static void SayThatYouCould(float now)
    {
        if (_hint.Value != "yes")
        {
            if (HandSync.AnyPeer && now - _since > HintAfter)
            {
                _hint.Value = "yes";
                GameMessages.Show($"You and your friend can talk in the game. It is off until you turn on VoiceChat: {Where}.");
            }
            return;
        }
        foreach (ushort id in Ids)
        {
            Other other = OtherOf(id);
            if (!other.ToldOff && other.OnUntil > now)
            {
                other.ToldOff = true;
                GameMessages.Show($"{NameOf(id)} would like to talk in the game. To join in, turn on VoiceChat: {Where}.",
                    "Another player has voices on, and you don't.");
            }
        }
    }

    private static void SayWhoCan(float now)
    {
        if (_allOn)
        {
            if (!_toldOn)
            {
                _toldOn = true;
                GameMessages.Show(_was == VoiceMode.OpenMic
                    ? "Voices are on: your friends hear you when you speak."
                      + (Hooks.SubmersedVr ? " A hand on your ear sends it over the radio." : "")
                    : Hooks.SubmersedVr ? "Voices are on: hold a hand to your ear to talk."
                    : $"Voices are on: hold {_key.Value} to talk.");
            }
            return;
        }
        foreach (ushort id in Ids)
        {
            Other other = OtherOf(id);
            if (other.ToldOn || other.OnUntil > now || (!other.Newer && now - Math.Max(other.Since, _since) < TimeToAnswer))
            {
                continue;
            }
            other.ToldOn = true;
            if (other.Newer)
            {
                GameMessages.Show($"{NameOf(id)}'s HundoBuddy sends voices in another way than yours. Update both to talk in the game.",
                    "Another player's HundoBuddy sends voices in another way.");
            }
            else
            {
                GameMessages.Show($"Your microphone stays closed until {NameOf(id)} turns on VoiceChat too: {Where}. It needs HundoBuddy 0.7.0.",
                    "Voices wait for another player to turn them on.");
            }
        }
    }

    private static string NameOf(ushort id) => OtherOf(id).Name ??= NitroxBridge.NameOf(NitroxBridge.FindRemote(id), id);

    // ---------- Talking ----------

    private static void Close()
    {
        VoiceMic.Want(false, "");
        VoiceButton.Reset();
        Opened(false);
    }

    private static void Opened(bool open)
    {
        if (open != _open)
        {
            _open = open;
            _inPiece = _rate = 0;
            _madeUp = 0f;
            Talker.Restart();
        }
    }

    private static void Speak()
    {
        VoiceMode mode = _mode.Value;
        // Without its lamp the microphone never opens, and nobody sees that when the headset is off.
        if (mode == VoiceMode.Off || (mode == VoiceMode.OpenMic && HeadsetOff.IsAway) || !(_allOn || (Loopback && MadeUp != null)) || !VoiceLamp.Ready())
        {
            Close();
            return;
        }
        // With an open microphone a hand on the ear is for the radio, and the key isn't needed.
        VoiceButton.Tick(mode == VoiceMode.PushToTalk ? _key.Value : null);
        _held = VoiceButton.Held;
        _wanted = mode == VoiceMode.OpenMic || _held;
        bool open = mode == VoiceMode.OpenMic || VoiceButton.Near;
        VoiceMic.Want(open && MadeUp == null, _microphone.Value);
        // Also while it is being closed: the lamp tells the truth.
        Opened(open || VoiceMic.Open);
        if (!open)
        {
            return;
        }
        if (MadeUp != null)
        {
            for (_madeUp = Mathf.Min(_madeUp + Time.unscaledDeltaTime, 0.5f); _madeUp >= VoiceCodec.Seconds; _madeUp -= VoiceCodec.Seconds)
            {
                MadeUp(Piece);
                Talker.Take(Piece, _wanted, mode == VoiceMode.PushToTalk, _echo, Send);
            }
            return;
        }
        SayWhatIsWrong();
        int count = VoiceMic.Read(Raw);
        if (count > 0 && _rate != VoiceMic.Rate)
        {
            _rate = VoiceMic.Rate;
            _resampler = new VoiceResampler(_rate);
        }
        for (int from = 0; from < count; from += _resampler.Room)
        {
            _resampler.Take(Raw, from, Math.Min(_resampler.Room, count - from), Collect);
        }
    }

    private static void Add(float sample)
    {
        Piece[_inPiece++] = sample;
        if (_inPiece == Piece.Length)
        {
            _inPiece = 0;
            Talker.Take(Piece, _wanted, _mode.Value == VoiceMode.PushToTalk, _echo, Send);
        }
    }

    private static void SendPiece(short[] sound, byte flags)
    {
        if ((flags & VoicePacket.Start) != 0)
        {
            _memory = default;
        }
        if (_held && _mode.Value == VoiceMode.OpenMic)
        {
            flags |= VoicePacket.Radio;
        }
        VoiceCodec.Encode(sound, Bytes, ref _memory);
        double time = VoicePacket.Pack(_me, _number++, flags, Bytes, Floats, Small);
        if (_allOn && NitroxBridge.SendVoice(_myId, Floats, Small, time))
        {
            Sent++;
        }
        if (Loopback && MadeUp != null && NitroxBridge.ResolveVoice())
        {
            TakePacket(NitroxBridge.VoiceMessage(_myId, Floats, Small, time));
        }
    }

    private static void SayWhatIsWrong()
    {
        if (VoiceMic.Missing && !_toldMissing)
        {
            _toldMissing = true;
            GameMessages.Show("HundoBuddy can't open a microphone, so nobody hears you. Is one plugged in and chosen in Windows?");
        }
        if (VoiceMic.Dead && !_toldDead)
        {
            _toldDead = true;
            GameMessages.Show($"Your microphone ({VoiceMic.Name}) gives no sound at all. In Windows: Settings, Privacy, Microphone, let desktop apps use it.",
                "The microphone gives no sound at all. Windows may not let desktop apps use it.");
        }
    }

    // ---------- Hearing ----------

    // Prefix on NitroxClient...VehicleMovementsProcessor.Process. Skips the rest only for somebody's voice.
    public static bool Process_Prefix(object __0)
    {
        if (!Guard.On)
        {
            return true;
        }
        try
        {
            return !TakePacket(__0);
        }
        catch (Exception e)
        {
            Guard.Failed(e);
            return true;
        }
    }

    /// <summary>False when it isn't a piece of anybody's voice.</summary>
    private static bool TakePacket(object packet)
    {
        if (!NitroxBridge.MayBeVoice(packet, out Guid id))
        {
            return false;
        }
        if (!Senders.TryGetValue(id, out ushort sender))
        {
            if (!VoicePacket.IsId(id.ToByteArray(), out sender))
            {
                return false;
            }
            Senders[id] = sender;
        }
        Received++;
        // Who has it off hears nothing either, nor does anybody whose game is still loading.
        if (_mode.Value == VoiceMode.Off || WaitScreen.IsWaiting || !Player.main
            || (sender == _me ? !Loopback : !Others.ContainsKey(sender)))
        {
            return true;
        }
        if (!Friends.TryGetValue(sender, out VoiceFriend friend))
        {
            Friends[sender] = friend = new VoiceFriend(sender);
        }
        if (!friend.Take(NitroxBridge.ReadVoice(packet, TheirFloats, TheirSmall), TheirFloats, TheirSmall))
        {
            Broken++;
        }
        return true;
    }

    // A voice that nobody looks after any more would play its last moment again every second.
    private static void Silence()
    {
        foreach (VoiceFriend friend in Friends.Values)
        {
            friend.Remove();
        }
        Friends.Clear();
    }

    /// <summary>Plays what has arrived. Gives the name of somebody who talks over the radio, or null.</summary>
    private static string Listen()
    {
        string who = null;
        _echo = false;
        float loud = _mode.Value == VoiceMode.Off ? 0f : _volume.Value * _gameVolume();
        foreach (VoiceFriend friend in Friends.Values)
        {
            friend.Tick(loud, Time.unscaledDeltaTime);
            if (friend.Line.Talking)
            {
                _echo |= friend.Heard.Loud > 0.02f;
                if (friend.Heard.Radio)
                {
                    who = NameOf(friend.Id);
                }
            }
        }
        return who;
    }
}
