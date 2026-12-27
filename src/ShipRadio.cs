using System;
using System.Collections.Generic;
using FMOD;
using FMOD.Studio;
using FMODUnity;
using HarmonyLib;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Music aboard the Cyclops: a small panel at the helm, and the same piece for both of you at the same moment.
///
/// Nobody sends any music. A message only says what plays and when it began, in the time that Nitrox shares. Every game
/// plays that from its own disk, at the place where it has to be by now. So somebody who comes aboard later is in the
/// middle of the piece like everybody else, and what comes next needs no message either: the list is the same everywhere.
///
/// Your own files work the same way, for a friend who has the same file. If they don't, they hear something of the game's
/// or nothing, as they like. Then there is no list both have, so the game of the player who chose the file also says what
/// comes next.
///
/// The radio is only something to listen to. It never drowns what matters: it steps back for alarms, fires, leaks and
/// voices, and the game's own background music steps back for it.
/// </summary>
internal static class ShipRadio
{
    private const float TellAfter = 3f;   // A newcomer's game has to load first.
    private const double Lead = 0.3;      // Seconds until a new piece begins, so that every game has it ready by then.
    private const double Ahead = 5;       // A message from further in the future than this is nonsense.
    private const float LookEvery = 1f;
    private const float BreakTime = 5f;   // Longer than the silence between two pieces. The game's music waits for the next.
    private const float Patience = 10f;   // After the end of a friend's own file. Then their game doesn't go on with it.
    private const long FileKeys = 1L << 50; // So that a file never has the same key as a piece of the game's.
    private const float LineLasts = 2.5f;   // About as long as the ship's lines for a new speed or a decoy.

    /// <summary>What one ship's radio does.</summary>
    internal sealed class Set
    {
        public RadioNote Note;
        public ushort From;
        public bool Mine; // You chose it. If it is a file of yours, your game goes on with the next one.
        public bool Left; // It is a friend's own file, and they have been away since. Also when they are back: their game forgot it.
    }

    private static readonly HookGuard Guard = new("the ship's voice and its radio");
    private static readonly Dictionary<long, Set> Sets = new();
    private static readonly HashSet<ushort> Told = new(), Heard = new(); // Friends the two notes were about.
    private static AccessTools.FieldRef<VoiceNotificationManager, bool> _voiceReady;

    private static SubRoot _ship; // The one you are in, or hear from outside.
    private static long _shipId;
    private static bool _aboard;
    private static float _nextLook, _heardAt = float.NegativeInfinity, _tellAt = float.PositiveInfinity;
    private static float _talksUntil = float.NegativeInfinity;
    private static RadioFiles.Own _file; // The one of yours that plays, if you have it.
    private static RadioFiles.Own _stopped; // The one that played when you pressed Stop, so that Play begins with it again.
    private static List<RadioFiles.Own> _filesSeen;
    private static long _fileNumber;
    private static bool _looksAgain; // For that one, in your folder.

    public static void Register()
    {
        ShipKeeper.Register();
        RadioPanel.Register();
        Hooks.Add(Hooks.Game, "VoiceNotificationManager", "PlayVoiceNotification", typeof(ShipRadio), prefix: nameof(Speak_Prefix));
        PeerEvents.Listen(PeerEvents.Radio, Received);
        HandSync.PeerFound += () => _tellAt = Time.unscaledTime + TellAfter;
        try
        {
            _voiceReady = AccessTools.FieldRefAccess<VoiceNotificationManager, bool>("ready");
        }
        catch (Exception e)
        {
            Plugin.Log.LogWarning($"The ship's radio can't tell when the Cyclops speaks, so it doesn't turn itself down for that: {e.Message}");
        }
    }

    internal static bool FindsVoice => _voiceReady != null;

    // ---------- What you see on the panel ----------

    /// <summary>What the radio of the ship you are in is set to, or null when it is off.</summary>
    internal static Set Now => _aboard && Sets.TryGetValue(_shipId, out Set set) && set.Note.What != RadioNote.Says.Off ? set : null;

    /// <summary>The piece of the game's you hear, or -1 for a file of yours or nothing.</summary>
    internal static int Piece { get; private set; } = -1;

    /// <summary>The file of yours you hear, or null.</summary>
    internal static RadioFiles.Own File => Piece < 0 && Now?.Note.What == RadioNote.Says.File ? _file : null;

    /// <summary>How far it is, in seconds.</summary>
    internal static double Into { get; private set; }

    // ---------- What you press ----------

    internal static void PlayOrStop()
    {
        bool isSet = Sets.TryGetValue(_shipId, out Set last);
        if (Now != null)
        {
            _stopped = Now.Mine ? File : null;
            Say(RadioNote.Says.Off, 0);
        }
        else if (isSet && last.Mine && _stopped != null && RadioFiles.Yours.Contains(_stopped))
        {
            Choose(_stopped);
        }
        else
        {
            Choose(isSet ? last.Note.Which : 0); // Off says where it was.
        }
    }

    internal static void Choose(long piece) => Say(RadioNote.Says.Piece, piece % RadioRules.Pieces.Length);

    internal static void Choose(RadioFiles.Own file) => Say(RadioNote.Says.File, file.Number);

    internal static void Next()
    {
        Set now = Now;
        if (now?.Note.What != RadioNote.Says.File)
        {
            Choose(now == null ? 0 : Piece + 1);
        }
        else if (now.Mine)
        {
            NextFile(now);
        }
        else if (now.Left || !Ask(RadioNote.Says.NextPlease, now))
        {
            Choose(0); // They have left, and their music with them.
        }
    }

    internal static void Louder(int steps) =>
        Playtime.RadioVolume.Value = Mathf.Clamp01(Mathf.Round(Playtime.RadioVolume.Value * 10f + steps) / 10f);

    /// <summary>Sets the radio of the ship you are in, for everybody.</summary>
    private static void Say(RadioNote.Says what, long which)
    {
        if (!_aboard || _shipId == 0 || !NitroxBridge.SharedTime(out double seconds) || !NitroxBridge.InSession(out ushort me))
        {
            return;
        }
        long start = (long)((seconds + Lead) * 1000);
        if (Sets.TryGetValue(_shipId, out Set before))
        {
            start = Math.Max(start, before.Note.Start + 1); // Yours is the later one, also if the clocks differ a little.
            which = what == RadioNote.Says.Off ? Math.Max(0, Piece) : which;
        }
        Say(new Set { Note = new RadioNote { What = what, Ship = _shipId, Start = start, Which = which }, From = me, Mine = true });
    }

    private static void Say(Set set)
    {
        Sets[set.Note.Ship] = set;
        Send(set.Note);
    }

    private static bool Send(RadioNote note) => PeerEvents.Send(PeerEvents.Radio, (byte)note.What, note.PackShip(), note.PackRest());

    private static bool Ask(RadioNote.Says what, Set about)
    {
        RadioNote note = about.Note;
        note.What = what;
        note.To = about.From;
        return Send(note);
    }

    /// <summary>Goes on with your next file that can be played, or turns the radio off when there is none.</summary>
    private static void NextFile(Set now)
    {
        List<RadioFiles.Own> files = RadioFiles.Yours;
        int at = files.FindIndex(file => file.Number == now.Note.Which);
        RadioFiles.Own next = null;
        for (int i = 1; i <= files.Count && next == null; i++)
        {
            RadioFiles.Own file = files[(at + i + files.Count) % files.Count];
            next = file.IsBroken ? null : file;
        }
        if (!NitroxBridge.SharedTime(out double seconds))
        {
            return;
        }
        RadioNote note = now.Note;
        note.What = next == null ? RadioNote.Says.Off : RadioNote.Says.File;
        note.Which = next?.Number ?? 0;
        note.Start = Math.Max((long)((seconds + Lead) * 1000), note.Start + 1);
        Say(new Set { Note = note, From = now.From, Mine = true });
        if (next == null)
        {
            GameMessages.Show("None of your own music files could be played on the ship's radio.");
        }
    }

    // ---------- What friends press ----------

    private static void Received(ushort sender, byte data, Vector3 position, Quaternion rotation)
    {
        if (!NitroxBridge.InSession(out ushort me) || !RadioNote.Unpack(data, position, rotation, out RadioNote note))
        {
            return;
        }
        bool known = Sets.TryGetValue(note.Ship, out Set set);
        if (note.What is RadioNote.Says.NextPlease or RadioNote.Says.NotHere)
        {
            if (note.To != me || !known || !set.Mine || set.Note.What != RadioNote.Says.File || set.Note.Which != note.Which)
            {
                return; // Not for you, or about a file that is over.
            }
            if (note.What == RadioNote.Says.NextPlease)
            {
                NextFile(set);
            }
            else if (Told.Add(sender))
            {
                GameMessages.Show($"{NitroxBridge.NameOf(NitroxBridge.FindRemote(sender), sender)} doesn't have this file, so they can't hear it.",
                    logged: "A friend doesn't have the file on the ship's radio.");
            }
            return;
        }
        if (NitroxBridge.SharedTime(out double seconds) && note.Start < (seconds + Ahead) * 1000 && (!known || note.IsNewerThan(set.Note)))
        {
            Sets[note.Ship] = new Set { Note = note, From = sender };
        }
    }

    // ---------- Every frame ----------

    public static void Tick()
    {
        RadioSpeaker.CloseOld();
        if (!Playtime.PlayMusic.Value || !ShipHome.InSession || WaitScreen.IsWaiting || !MainCamera.camera
            || !NitroxBridge.SharedTime(out double seconds))
        {
            Quiet();
            return;
        }
        float now = Time.unscaledTime;
        ShipKeeper.Tick(); // The list of ships.
        Vector3 ears = MainCamera.camera.transform.position;
        FindShip(ears, now);
        if (now >= _tellAt)
        {
            _tellAt = float.PositiveInfinity;
            foreach (Set set in Sets.Values)
            {
                if (set.Note.What == RadioNote.Says.Piece || (set.Note.What == RadioNote.Says.File && set.Mine))
                {
                    Send(set.Note);
                }
            }
        }
        foreach (Set set in Sets.Values)
        {
            set.Left |= !set.Mine && set.Note.What == RadioNote.Says.File && NitroxBridge.FindRemote(set.From) == null;
        }
        Play(ears, seconds);
        if (_aboard && RadioSpeaker.Loud > 0.1f && Playtime.RadioVolume.Value > 0f)
        {
            _heardAt = now;
        }
        GameMusic.Follow(_aboard && now - _heardAt < BreakTime, Time.unscaledDeltaTime);
        RadioPanel.Tick(_aboard ? _ship : null, now);
    }

    /// <summary>
    /// The ship you are in, or else the nearest one that plays and isn't too far away to be heard. One that plays files of
    /// yours is never too far away: your game has to notice when a file is over, or whoever is aboard sits in silence.
    /// </summary>
    private static void FindShip(Vector3 ears, float now)
    {
        SubRoot aboard = ShipLife.Aboard();
        _aboard = aboard;
        if (aboard)
        {
            if (aboard != _ship || (_shipId == 0 && now >= _nextLook))
            {
                _nextLook = now + LookEvery;
                _ship = aboard;
                _shipId = ShipId.Of(aboard);
            }
            return;
        }
        if (now < _nextLook)
        {
            return;
        }
        _nextLook = now + LookEvery;
        _ship = null;
        _shipId = 0;
        float nearest = RadioRules.HeardOutside;
        foreach (ShipKeeper.Ship ship in ShipKeeper.Ships)
        {
            if (!ship.Root || !Sets.TryGetValue(ship.Id, out Set set) || set.Note.What == RadioNote.Says.Off)
            {
                continue;
            }
            float distance = RadioRules.FromHull(ship.Root.transform.InverseTransformPoint(ears));
            if (distance < nearest || (!_ship && set.Mine && set.Note.What == RadioNote.Says.File))
            {
                nearest = Mathf.Min(distance, nearest);
                _ship = ship.Root;
                _shipId = ship.Id;
            }
        }
    }

    private static void Play(Vector3 ears, double seconds)
    {
        Piece = -1;
        Into = 0;
        if (!_ship || !Sets.TryGetValue(_shipId, out Set set) || set.Note.What == RadioNote.Says.Off || _ship.subDestroyed
            || !_ship.powerRelay || _ship.powerRelay.GetPowerStatus() == PowerSystem.Status.Offline)
        {
            RadioSpeaker.Silence();
            return;
        }
        double elapsed = seconds - set.Note.Start * 0.001;
        if (!(set.Note.What == RadioNote.Says.File ? LoadFile(set, elapsed) : LoadPiece(set.Note.Which, set.Note.Start, elapsed)))
        {
            RadioSpeaker.Silence();
            return;
        }
        RadioSpeaker.Wake();
        Vector3 place = _ship.transform.InverseTransformPoint(ears), from = SpeakerAt;
        float loud, clear;
        if (_aboard)
        {
            RadioRules.Inside(place, out loud, out clear);
            loud *= Calm();
        }
        else
        {
            RadioRules.Outside(RadioRules.FromHull(place), out loud, out clear);
            from = RadioRules.OnHull(place); // It hums out of the whole hull, so from where that is nearest.
        }
        RadioSpeaker.Tick(elapsed < 0 ? elapsed : Into, _ship.transform.TransformPoint(from), loud, clear, Playtime.RadioVolume.Value);
        if (set.Note.What == RadioNote.Says.File && Piece < 0)
        {
            AfterFile(set, elapsed);
        }
    }

    // In the ship's axes: under the ceiling of the bridge, above the wheel. Not a constant, so it can be tried out.
    private static Vector3 SpeakerAt = new(0f, 1.9f, -23f);

    private static bool LoadPiece(long first, long start, double elapsed)
    {
        RadioRules.Where(first, elapsed, out int piece, out double into);
        Piece = piece;
        Into = into;
        RadioFiles.FindPieces();
        if (!RadioFiles.TryPlace(piece, out RadioFiles.Place place) || place.Index < 0)
        {
            return false;
        }
        RadioSpeaker.Load(piece, start, place);
        return true;
    }

    private static bool LoadFile(Set set, double elapsed)
    {
        long number = set.Note.Which;
        if (number != _fileNumber || !RadioFiles.WasRead)
        {
            RadioFiles.ReadYours(); // You may have put it there a minute ago.
            _looksAgain = true;
        }
        _looksAgain &= RadioFiles.IsReading; // Asked before the list is, or the end of it could be missed.
        if (number != _fileNumber || !ReferenceEquals(_filesSeen, RadioFiles.Yours))
        {
            _fileNumber = number;
            _filesSeen = RadioFiles.Yours;
            _file = _filesSeen.Find(file => file.Number == number);
        }
        if (_file != null && !_file.IsBroken)
        {
            Into = Math.Max(0, elapsed);
            RadioSpeaker.Load(FileKeys | number, set.Note.Start, _file);
            return true;
        }
        if (!RadioFiles.WasRead || (_file == null && _looksAgain))
        {
            return false; // In a moment.
        }
        if (set.Mine)
        {
            NextFile(set); // It can't be played, or you have just deleted it.
            return false;
        }
        if (set.Left)
        {
            set.Note.What = RadioNote.Says.Off; // They have left, and nobody here has their music.
            return false;
        }
        if (_file == null && Heard.Add(set.From))
        {
            Ask(RadioNote.Says.NotHere, set);
            string instead = Playtime.RadioFillsIn.Value ? "the game's music instead" : "nothing";
            GameMessages.Show($"{NitroxBridge.NameOf(NitroxBridge.FindRemote(set.From), set.From)} plays a file of their own on the ship's radio. "
                + $"You don't have it, so you hear {instead}.", logged: "A friend plays a file on the ship's radio that isn't here.");
        }
        return Playtime.RadioFillsIn.Value && LoadPiece(number, set.Note.Start, elapsed);
    }

    /// <summary>One of your files is over, or it can't be played.</summary>
    private static void AfterFile(Set set, double elapsed)
    {
        if (RadioSpeaker.State == RadioSpeaker.Doing.Broken)
        {
            _file.IsBroken = true; // The next frame does what is done without it.
            GameMessages.Show($"The ship's radio can't play \"{_file.Title}\".", logged: "The ship's radio can't play one of your files.");
        }
        else if (RadioSpeaker.State == RadioSpeaker.Doing.Ended && elapsed > RadioSpeaker.Length * 0.001 + RadioRules.Break)
        {
            if (set.Mine)
            {
                NextFile(set);
            }
            else if (set.Left || elapsed > RadioSpeaker.Length * 0.001 + Patience)
            {
                set.Note.What = RadioNote.Says.Off; // Whoever chose the files has left, or doesn't listen any more.
            }
        }
    }

    // Prefix on VoiceNotificationManager.PlayVoiceNotification(VoiceNotification vo, bool addToQueue, bool forcePlay). The
    // lines for a new speed, a decoy and the sprinklers don't wait for the others, so the ship doesn't note that it speaks.
    public static void Speak_Prefix(SubRoot ___subRoot, VoiceNotification __0, bool __2)
    {
        if (!__2 || !__0 || !Guard.On)
        {
            return;
        }
        try
        {
            if (Player.main && Player.main.currentSub == ___subRoot && __0.GetCanPlay())
            {
                _talksUntil = Time.unscaledTime + LineLasts;
            }
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
    }

    /// <summary>How much of it is left while something more important is to be heard.</summary>
    private static float Calm()
    {
        if (_ship.subWarning || _ship.fireSuppressionState || _ship.silentRunning || ShipTrouble.In(_ship))
        {
            return RadioRules.InAlarm;
        }
        VoiceNotificationManager voice = _ship.voiceNotificationManager;
        bool talks = Time.unscaledTime < _talksUntil || (voice && _voiceReady != null && !_voiceReady(voice))
            || !string.IsNullOrEmpty(PDASounds.queue?.current);
        return talks ? RadioRules.InTalk : 1f;
    }

    private static void Quiet()
    {
        RadioPanel.Remove();
        RadioSpeaker.Stop();
        GameMusic.Restore();
        _aboard = false;
        _ship = null;
        _shipId = 0;
        Piece = -1;
    }

    /// <summary>The session ended.</summary>
    public static void Reset()
    {
        Quiet();
        Sets.Clear();
        Told.Clear();
        Heard.Clear();
        _stopped = null;
        _tellAt = float.PositiveInfinity;
    }
}

/// <summary>
/// The game's own background music, which steps back while the radio plays. It goes through one place in the game's mixer
/// that nothing else in the game changes. The slider in the options is another one, so your setting stays as it is.
/// </summary>
internal static class GameMusic
{
    private const string Path = "bus:/master/SFX_for_pause/nofilter/music";

    // Not constants, so they can be tried out while the game runs.
    private static float _left = 0.08f, _time = 1.5f;

    private static Bus _bus;
    private static float _now = 1f;

    /// <summary>Called every frame while the radio may play.</summary>
    public static void Follow(bool stepsBack, float dt)
    {
        float goal = stepsBack ? _left : 1f;
        if (_now != goal)
        {
            Set(Mathf.MoveTowards(_now, goal, dt / _time));
        }
    }

    public static void Restore()
    {
        if (_now != 1f)
        {
            Set(1f);
        }
    }

    private static void Set(float volume)
    {
        _now = volume;
        if (!_bus.isValid() && RuntimeManager.StudioSystem.getBus(Path, out _bus) != RESULT.OK)
        {
            Plugin.LogOnce("radio-bus", "The game's background music wasn't found in its mixer, so it plays on next to the ship's radio.");
            return;
        }
        _bus.setVolume(volume);
    }
}
