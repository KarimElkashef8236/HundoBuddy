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
/// Something else can play as well: your own Spotify, for you alone, or a source that is the same for everybody. See
/// RadioSource for how those are added, and for what they get and give.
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
    private const float OwnAfter = 1.5f;
    private static readonly ModVersion SourcesSince = new(0, 9, 0); // An older HundoBuddy knows no sources.
    private const float LineLasts = 2.5f;   // About as long as the ship's lines for a new speed or a decoy.

    /// <summary>What one ship's radio does.</summary>
    internal sealed class Set
    {
        public RadioNote Note;
        public ushort From;
        public bool Mine; // You chose it. If it is a file of yours, your game goes on with the next one.
        public bool Left; // It is a friend's own file or source, and they have been away since. Also when they are back: their game forgot it.
        public string Text;  // Of a source: what it plays.
        public bool HasToSend; // That is yours to tell, and it isn't on its way yet.

        /// <summary>
        /// Whether this one counts and not the other, see RadioNote. Two songs of the same source can also be chosen in the same
        /// thousandth of a second. Their notes don't say which is which, so then the text decides.
        /// </summary>
        public bool CountsOver(Set other) =>
            Note.IsNewerThan(other.Note) || (!other.Note.IsNewerThan(Note) && string.CompareOrdinal(Text, other.Text) > 0);
    }

    private static readonly HookGuard Guard = new("the ship's voice and its radio");
    private static readonly Dictionary<long, Set> Sets = new();
    private static readonly HashSet<ushort> Told = new(), Heard = new(), Listened = new(), Older = new(); // Friends the notes were about.
    private static readonly List<ushort> Friends = new();
    private static readonly Dictionary<ushort, RadioNote> Others = new(); // Friends who listen to something of their own.
    private static AccessTools.FieldRef<VoiceNotificationManager, bool> _voiceReady;

    private static SubRoot _ship; // The one you are in, or hear from outside.
    private static long _shipId;
    private static bool _aboard;
    private static float _nextLook, _nextLeft, _heardAt = float.NegativeInfinity, _tellAt = float.PositiveInfinity;
    private static float _talksUntil = float.NegativeInfinity;
    private static RadioFiles.Own _file; // The one of yours that plays, if you have it.
    private static RadioFiles.Own _stopped; // The one that played when you pressed Stop, so that Play begins with it again.
    private static List<RadioFiles.Own> _filesSeen;
    private static long _fileNumber;
    private static bool _looksAgain; // For that one, in your folder.

    private static RadioKey _key;
    private static RadioSource _own; // Your own music, or null. Also while it is stopped, until you choose something else.
    private static long _ownShip, _ownSince;
    private static bool _ownWasOn, _hasSaidOwn;
    private static float _tellOwnAt = float.PositiveInfinity;
    private static bool _sounds;
    private static long _sourceShip; // The last one whose radio you heard.
    private static RadioSource _open; // One for everybody that you have in front of you while it doesn't play: you choose from its list.
    private static long _openShip;

    public static void Register()
    {
        ShipKeeper.Register();
        RadioPanel.Register();
        Hooks.Add(Hooks.Game, "VoiceNotificationManager", "PlayVoiceNotification", typeof(ShipRadio), prefix: nameof(Speak_Prefix));
        PeerEvents.Listen(PeerEvents.Radio, Received);
        PeerMail.Listen(PeerMail.Radio, Received);
        RadioSources.Start();
        Application.quitting += RadioSources.Quit;
        HandSync.PeerFound += () =>
        {
            _tellAt = Time.unscaledTime + TellAfter;
            Others.Clear(); // It may be one of them, back again and silent. Whoever still listens says so to the newcomer, and to you.
        };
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

    /// <summary>What the radio of the ship you are in is set to for everybody, or null when it is off.</summary>
    internal static Set Now => _aboard && Sets.TryGetValue(_shipId, out Set set) && set.Note.What != RadioNote.Says.Off ? set : null;

    /// <summary>The piece of the game's you hear, or -1 for a file of yours or nothing.</summary>
    internal static int Piece { get; private set; } = -1;

    /// <summary>The file of yours you hear, or null.</summary>
    internal static RadioFiles.Own File => Piece < 0 && Now?.Note.What == RadioNote.Says.File ? _file : null;

    /// <summary>How far it is, in seconds.</summary>
    internal static double Into { get; private set; }

    private static bool IsOwn => _own != null && _aboard && _shipId == _ownShip;

    /// <summary>The source you hear at the set in front of you, yours or everybody's, or null. Your own can be stopped, too.</summary>
    private static RadioSource Playing => IsOwn ? _own : Now?.Note.What == RadioNote.Says.Source ? RadioSources.Of(Now.Note.Which) : null;

    /// <summary>The one that this set shows you, or null.</summary>
    internal static RadioSource Source => IsOwn ? _own : (_aboard && _shipId == _openShip ? _open : null) ?? Playing;

    /// <summary>You walk away from the set. It shows what plays again, unless something you pressed there is still to come.</summary>
    internal static void Close() => _open = Now == null || (_open != null && RadioSources.Ask(_open, one => one.IsAboutTo, false)) ? _open : null;

    /// <summary>It plays for you: the key says Stop.</summary>
    internal static bool IsOn => IsOwn ? _own.IsOn : Now != null;

    /// <summary>A friend who listens to something of their own at this ship's radio, or null.</summary>
    internal static string Listener()
    {
        foreach (KeyValuePair<ushort, RadioNote> one in Others)
        {
            if (one.Value.Which != 0 && one.Value.Ship == _shipId && NitroxBridge.FindRemote(one.Key) is object friend)
            {
                return NitroxBridge.NameOf(friend, one.Key);
            }
        }
        return null;
    }

    /// <summary>The friend who has started what this source plays for everybody, or null when it was you or somebody who has left.</summary>
    internal static string StarterOf(RadioSource source) =>
        Sets.TryGetValue(_sourceShip, out Set set) && !set.Mine && Plays(set, source) && NitroxBridge.FindRemote(set.From) is object friend
            ? NitroxBridge.NameOf(friend, set.From) : null;

    private static bool Plays(Set set, RadioSource source) => set.Note.What == RadioNote.Says.Source && set.Note.Which == source.Number;

    // ---------- What you press ----------

    internal static void PlayOrStop()
    {
        if (IsOwn)
        {
            RadioSources.Do(_own, IsOn ? one => one.Stop() : one => one.Play());
            return;
        }
        bool isSet = Sets.TryGetValue(_shipId, out Set last);
        if (_key.MeansStop(Now != null, Time.unscaledTime))
        {
            _stopped = Now is { Mine: true } ? File : null;
            Open(Source, _shipId);
            Say(RadioNote.Says.Off, 0); // Also when a friend has just done so: their next song may be on its way.
        }
        else if (Now != null)
        {
            return; // A friend was a moment faster. It plays, as you wanted.
        }
        else if (Source is RadioSource source)
        {
            Choose(source, plays: true);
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

    internal static void Choose(long piece)
    {
        piece %= RadioRules.Pieces.Length;
        if (LeaveOwn() && Now?.Note.What == RadioNote.Says.Piece && NitroxBridge.SharedTime(out double seconds))
        {
            RadioRules.Where(Now.Note.Which, seconds - Now.Note.Start * 0.001, out int plays, out _);
            if (plays == piece)
            {
                return; // The others hear it already. You are back with them, and they hear no difference.
            }
        }
        Say(RadioNote.Says.Piece, piece);
    }

    internal static void Choose(RadioFiles.Own file)
    {
        if (!LeaveOwn() || Now?.Note.What != RadioNote.Says.File || Now.Note.Which != file.Number)
        {
            Say(RadioNote.Says.File, file.Number);
        }
    }

    /// <param name="plays">With the key for Play, so it isn't enough to show what there is to choose from.</param>
    internal static void Choose(RadioSource source, bool plays = false)
    {
        if (LeaveOwn() && Playing == source)
        {
            return; // The others hear it already.
        }
        if (source.IsForAll)
        {
            Open(source, _shipId); // What everybody hears goes on until it shares something.
        }
        else if (_shipId != 0)
        {
            _own = source;
            _ownShip = _shipId;
        }
        RadioSources.Do(source, plays ? one => one.Play() : one => one.Open());
    }

    private static void Open(RadioSource source, long ship)
    {
        _open = RadioSources.Offers(source) ? source : null;
        _openShip = ship;
    }

    /// <summary>You chose something for everybody. Your own music stops by itself, because it isn't chosen any more.</summary>
    /// <returns>Whether you had your own.</returns>
    private static bool LeaveOwn()
    {
        bool had = IsOwn;
        _own = _open = null;
        return had;
    }

    /// <summary>
    /// For a source that is for everybody: from now on every radio aboard plays this. Everybody's source gets the text and
    /// how far it has to be, also in the game of somebody who comes later.
    /// </summary>
    /// <param name="text">Any text, up to RadioTune.LongestText. The source's own, so it can say whatever that needs.</param>
    /// <returns>
    /// False when there is no ship or no session, and then nothing has changed. Outside the ship you can still say what comes
    /// next there, or your friend would sit in silence at the end of each song while you swim.
    /// </returns>
    internal static bool Share(RadioSource source, string text)
    {
        if (string.IsNullOrEmpty(text) || text.Length > RadioTune.LongestText)
        {
            return false;
        }
        long ship = _aboard ? _shipId : Sets.TryGetValue(_sourceShip, out Set now) && Plays(now, source) ? _sourceShip : 0;
        // The radio of a friend with an older HundoBuddy knows no sources. It goes silent, instead of playing what was on before.
        if (!Say(ship, RadioNote.Says.Off, 0))
        {
            return false;
        }
        if (_aboard)
        {
            LeaveOwn();
        }
        Set off = Sets[ship];
        RadioNote note = off.Note;
        note.What = RadioNote.Says.Source;
        note.Which = source.Number;
        Sets[ship] = new Set { Note = note, From = off.From, Mine = true, Text = text, HasToSend = true };
        TellOfOlder(source);
        return true;
    }

    /// <summary>Why the radio of a friend stays silent. Once for each.</summary>
    private static void TellOfOlder(RadioSource source)
    {
        NitroxBridge.RemotePlayerIds(Friends);
        foreach (ushort id in Friends)
        {
            if (PeerCheck.Lacks(id, SourcesSince) && Older.Add(id))
            {
                string Text(string name) => $"{name} can't hear {source.Name} on the ship's radio. That needs HundoBuddy {SourcesSince} or newer.";
                GameMessages.Show(Text(NitroxBridge.NameOf(NitroxBridge.FindRemote(id), id)), logged: Text("A friend"));
            }
        }
    }

    internal static void Next()
    {
        if (Steps is RadioSource source)
        {
            RadioSources.Do(source, one => one.Next());
            return;
        }
        Set now = Now;
        if (now?.Note.What != RadioNote.Says.File)
        {
            Choose(now == null ? 0 : Piece + 1);
        }
        else if (now.Mine)
        {
            NextFile(now, 1);
        }
        else if (now.Left || !Ask(RadioNote.Says.NextPlease, now))
        {
            Choose(0); // They have left, and their music with them.
        }
    }

    /// <summary>To the one before.</summary>
    /// <returns>False when only the friend whose files these are could do that: his game knows what was before, and has no word for it.</returns>
    internal static bool Back()
    {
        if (Steps is RadioSource source)
        {
            RadioSources.Do(source, one => one.Back());
            return true;
        }
        Set now = Now;
        if (now?.Note.What != RadioNote.Says.File)
        {
            Choose(RadioFace.Further(now == null ? -1 : Piece, -1, RadioRules.Pieces.Length));
        }
        else if (now.Mine)
        {
            NextFile(now, -1);
        }
        else if (now.Left)
        {
            Choose(0);
        }
        else
        {
            return false;
        }
        return true;
    }

    /// <summary>The source that the keys for next and back are for, or null.</summary>
    private static RadioSource Steps => Playing ?? (Now == null ? Source : null);

    internal static void Louder(int steps) =>
        Playtime.RadioVolume.Value = Mathf.Clamp01(Mathf.Round(Playtime.RadioVolume.Value * 10f + steps) / 10f);

    /// <summary>Sets the radio of the ship you are in, for everybody.</summary>
    private static bool Say(RadioNote.Says what, long which) => _aboard && Say(_shipId, what, which);

    private static bool Say(long ship, RadioNote.Says what, long which)
    {
        if (ship == 0 || !NitroxBridge.SharedTime(out double seconds) || !NitroxBridge.InSession(out ushort me))
        {
            return false;
        }
        long start = (long)((seconds + Lead) * 1000);
        if (Sets.TryGetValue(ship, out Set before))
        {
            start = Math.Max(start, before.Note.Start + 1); // Yours is the later one, also if the clocks differ a little.
            which = what != RadioNote.Says.Off ? which : before.Note.What == RadioNote.Says.Off ? before.Note.Which : Math.Max(0, Piece);
        }
        Say(new Set { Note = new RadioNote { What = what, Ship = ship, Start = start, Which = which }, From = me, Mine = true });
        return true;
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
    /// <param name="by">1, or -1 for the one before.</param>
    private static void NextFile(Set now, int by)
    {
        List<RadioFiles.Own> files = RadioFiles.Yours;
        int at = files.FindIndex(file => file.Number == now.Note.Which);
        RadioFiles.Own next = null;
        for (int i = 1; i <= files.Count && next == null; i++)
        {
            RadioFiles.Own file = files[RadioFace.Further(at, by * i, files.Count)];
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
        if (note.What == RadioNote.Says.Own)
        {
            ReceivedOwn(sender, note);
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
                NextFile(set, 1);
            }
            else if (Told.Add(sender))
            {
                GameMessages.Show($"{NitroxBridge.NameOf(NitroxBridge.FindRemote(sender), sender)} doesn't have this file, so they can't hear it.",
                    logged: "A friend doesn't have the file on the ship's radio.");
            }
            return;
        }
        Take(new Set { Note = note, From = sender });
    }

    /// <summary>A source plays something for everybody.</summary>
    private static void Received(ushort sender, string text)
    {
        if (NitroxBridge.InSession(out _) && RadioTune.Unpack(text, out RadioTune tune) && RadioSources.Of(tune.Source) is { IsForAll: true })
        {
            var note = new RadioNote { What = RadioNote.Says.Source, Ship = tune.Ship, Start = tune.Start, Which = tune.Source };
            Take(new Set { Note = note, From = sender, Text = tune.Text });
        }
    }

    private static void Take(Set set)
    {
        if (!NitroxBridge.SharedTime(out double seconds) || set.Note.Start >= (seconds + Ahead) * 1000
            || (Sets.TryGetValue(set.Note.Ship, out Set before) && !set.CountsOver(before)))
        {
            return;
        }
        bool wasOn = Now != null;
        Sets[set.Note.Ship] = set;
        _key.FriendTurned(wasOn, Now != null, Time.unscaledTime);
        _open = set.Note.What == RadioNote.Says.Source && set.Note.Ship == _openShip ? null : _open;
        if (_open == null && set.Note.What == RadioNote.Says.Off && before?.Note.What == RadioNote.Says.Source)
        {
            Open(RadioSources.Of(before.Note.Which), set.Note.Ship); // Your friend pressed Stop. Its list stays, and Play goes on with it.
        }
        if (_own == null || _ownShip != set.Note.Ship || set.Note.What == RadioNote.Says.Off)
        {
            return;
        }
        if (!_own.IsOn)
        {
            _own = null; // Yours is stopped, so you hear what your friend chose.
        }
        else if (!_hasSaidOwn)
        {
            _hasSaidOwn = true;
            GameMessages.Show($"{NitroxBridge.NameOf(NitroxBridge.FindRemote(set.From), set.From)} chose something for everybody on the ship's radio. "
                + "You still hear your own music.", logged: "A friend chose something on the ship's radio while you listen to your own music.");
        }
    }

    /// <summary>A friend listens to something of their own, or not any more. Your radio goes on as it was.</summary>
    private static void ReceivedOwn(ushort sender, RadioNote note)
    {
        if (Others.TryGetValue(sender, out RadioNote before) && note.Start < before.Start)
        {
            return;
        }
        Others[sender] = note;
        if (note.Which != 0 && Listened.Add(sender))
        {
            GameMessages.Show($"{NitroxBridge.NameOf(NitroxBridge.FindRemote(sender), sender)} listens to their own music on the ship's radio.",
                logged: "A friend listens to their own music on the ship's radio.");
        }
    }

    /// <summary>Tells friends when you begin and end listening to something of your own. Never what it is.</summary>
    private static void TellOwn(float now, double seconds)
    {
        bool isOn = _own is { IsOn: true };
        if (isOn != _ownWasOn)
        {
            _ownWasOn = isOn;
            _tellOwnAt = now + OwnAfter; // You may just be looking for the right one.
        }
        if (now < _tellOwnAt)
        {
            return;
        }
        _tellOwnAt = float.PositiveInfinity;
        long ship = _ownShip;
        if (ship != 0)
        {
            _ownSince = Math.Max((long)(seconds * 1000), _ownSince + 1);
            Send(new RadioNote { What = RadioNote.Says.Own, Ship = ship, Start = _ownSince, Which = isOn ? _own.Number : 0 });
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
                set.HasToSend |= set.Note.What == RadioNote.Says.Source;
            }
            _tellOwnAt = _ownWasOn ? now : _tellOwnAt;
        }
        bool looks = now >= _nextLeft; // Asking Nitrox costs too much for every frame.
        _nextLeft = looks ? now + LookEvery : _nextLeft;
        foreach (Set set in Sets.Values)
        {
            set.Left |= looks && !set.Mine && set.Note.What is RadioNote.Says.File or RadioNote.Says.Source && NitroxBridge.FindRemote(set.From) == null;
            if (set.HasToSend && PeerMail.CanSend)
            {
                var tune = new RadioTune { Ship = set.Note.Ship, Start = set.Note.Start, Source = (byte)set.Note.Which, Text = set.Text };
                set.HasToSend = !PeerMail.Send(PeerMail.Radio, tune.Pack());
            }
        }
        TellOwn(now, seconds);
        FollowHall(ears);
        Play(ears, seconds);
        if (_aboard && (_sounds || RadioSpeaker.Loud > 0.1f) && Playtime.RadioVolume.Value > 0f)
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
        bool hasPower = _ship && !_ship.subDestroyed && _ship.powerRelay && _ship.powerRelay.GetPowerStatus() != PowerSystem.Status.Offline;
        Sets.TryGetValue(_shipId, out Set set);
        bool isSource = Feed(hasPower, ears, seconds), isMyFile = set is { Mine: true } && set.Note.What == RadioNote.Says.File;
        if (!hasPower || set == null || set.Note.What == RadioNote.Says.Off || (isSource && !isMyFile))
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
        Vector3 place = _ship.transform.InverseTransformPoint(ears), from;
        float loud, clear;
        if (_aboard)
        {
            Aboard(place, out loud, out clear, out from);
        }
        else
        {
            RadioRules.Outside(RadioRules.FromHull(place), out loud, out clear);
            from = RadioRules.OnHull(place); // It hums out of the whole hull, so from where that is nearest.
        }
        loud = isSource ? 0f : loud; // You hear something else, but the others wait for your game to say what comes next.
        RadioSpeaker.Tick(elapsed < 0 ? elapsed : Into, _ship.transform.TransformPoint(from), loud, clear, Playtime.RadioVolume.Value);
        if (set.Note.What == RadioNote.Says.File && Piece < 0)
        {
            AfterFile(set, elapsed);
        }
    }

    /// <summary>Tells every source what there is for it to know.</summary>
    /// <param name="hasPower">The radio you hear, if there is one.</param>
    /// <returns>Whether that one stands at a source, so the set itself is silent.</returns>
    private static bool Feed(bool hasPower, Vector3 ears, double seconds)
    {
        _open = RadioSources.Offers(_open) ? _open : null;
        if (!RadioSources.Has(_own) || (_aboard && _shipId != 0 && _shipId != _ownShip))
        {
            _own = null; // It stays with its ship, and you have gone aboard another one.
        }
        // One for everybody goes on without a sound while you are too far away, so that it is there again at once.
        _sourceShip = _shipId != 0 ? _shipId : _sourceShip;
        Sets.TryGetValue(_sourceShip, out Set set);
        bool isForAll = set?.Note.What == RadioNote.Says.Source;
        var heard = new RadioHeard { Now = Time.unscaledTime, IsAboard = _aboard, Knob = Playtime.RadioVolume.Value };
        RadioSource source = _own;
        if (source == null && isForAll)
        {
            source = RadioSources.Of(set.Note.Which);
            heard.Tune = set.Text;
            heard.Into = seconds - set.Note.Start * 0.001;
            heard.IsYours = set.Mine || set.Left || (Others.TryGetValue(set.From, out RadioNote other) && other.Which != 0);
        }
        source ??= hasPower ? Source : null; // You only have its list in front of you.
        heard.IsChosen = source != null;
        if (hasPower && (_own != null ? IsOwn : heard.Tune != null && _shipId != 0))
        {
            Vector3 place = _ship.transform.InverseTransformPoint(ears);
            if (_aboard)
            {
                Aboard(place, out heard.Loud, out _, out _);
            }
            else
            {
                RadioRules.Outside(RadioRules.FromHull(place), out heard.Loud, out _);
            }
            heard.IsHeard = heard.Loud > 0f;
        }
        _sounds = RadioSources.Tick(source, heard) && heard.IsHeard;
        return IsOwn || (isForAll && _shipId == _sourceShip);
    }

    // In the ship's axes: under the ceiling of the bridge, above the wheel. Not a constant, so it can be tried out.
    private static Vector3 SpeakerAt = new(0f, 1.9f, -23f);

    private static float _inHall; // 0 to 1: how much of it comes out of the sets in the hall around you, and not from the bridge.

    /// <summary>
    /// How it sounds where you are in the ship. While you play there is a set in the same room, so it doesn't come from the
    /// far end of the ship any more. It goes over from the one to the other in a moment, as the room does.
    /// </summary>
    private static void Aboard(Vector3 ears, out float loud, out float clear, out Vector3 from)
    {
        RadioRules.Inside(ears, out loud, out clear);
        from = SpeakerAt;
        if (_inHall > 0f && RadioStands.TryHear(ears, out Vector3 set))
        {
            loud = Mathf.Lerp(loud, RadioPlaces.Loud((set - ears).magnitude), _inHall);
            clear = Mathf.Lerp(clear, RadioRules.Clear, _inHall);
            from = Vector3.Lerp(from, set, _inHall);
        }
        loud *= Calm();
    }

    private static void FollowHall(Vector3 ears)
    {
        bool isInHall = _aboard && RadioStands.TryHear(_ship.transform.InverseTransformPoint(ears), out _);
        _inHall = isInHall ? Mathf.MoveTowards(_inHall, 1f, Time.unscaledDeltaTime / RadioPlaces.SwitchTime) : 0f;
    }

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
            NextFile(set, 1); // It can't be played, or you have just deleted it.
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
                NextFile(set, 1);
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
        _own = Playtime.PlayMusic.Value ? _own : null;
        var heard = new RadioHeard { Now = Time.unscaledTime, IsChosen = _own != null };
        RadioSources.Tick(_own, heard);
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
        _own = _open = null;
        _ownShip = _ownSince = _sourceShip = 0;
        _ownWasOn = _hasSaidOwn = _sounds = false;
        _tellOwnAt = float.PositiveInfinity;
        Others.Clear();
        Listened.Clear();
        Quiet();
        Sets.Clear();
        Told.Clear();
        Heard.Clear();
        Older.Clear();
        _stopped = null;
        _key = default;
        RadioSources.Reset();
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
