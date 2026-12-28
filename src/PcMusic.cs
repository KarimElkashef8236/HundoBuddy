using System;
using System.Collections.Generic;
using System.Threading;
using BepInEx;

namespace HundoBuddy;

/// <summary>
/// "Music on this PC" on the ship's radio: your own Spotify, a browser, or whatever else plays, with the keys of the set.
/// Everybody has their own. Friends only read that you listen to something, not what.
///
/// The radio plays nothing itself and gets no sound: it presses the program's own keys through Windows, reads the title,
/// and turns that program louder and quieter (see MediaSessions and PlayerLoudness). Nothing of it runs before somebody
/// chooses this place, and it lets go of the program as soon as the radio stops. PcDeck decides, this does.
/// </summary>
internal sealed class PcMusic : RadioSource
{
    private const float RefusedFor = 3f, AgainAfter = 10f, OpensWithin = 25f; // Seconds.
    private const int MostRows = 7, SilentWithin = 400, BackWithin = 300; // Milliseconds.

    internal const string StartFirst = "Start your music in Spotify or a browser, then press Play.";

    private readonly PlayerLoudness _loudness;
    private readonly List<RadioRow> _rows = new();
    private PcDeck _deck = new();
    private MediaSessions _sessions; // Null while nobody stands here.
    private PcLook _look = PcLook.Nothing, _listed;
    private PcPlayer _listedFor;
    private float _loud = 1f, _refusedAt = float.PositiveInfinity, _againAt;
    private bool _isSilent, _hasSaidRefused, _hasSaidStart, _hasSaidStop, _hasSaidBoth, _hasSaidTrouble;
    private float _now, _opensUntil = float.NegativeInfinity;

    public PcMusic() : this(new PlayerLoudness(Mixer.Find, () => LoudnessNotes.OfThisGame(Paths.ConfigPath)))
    {
    }

    internal PcMusic(PlayerLoudness loudness)
    {
        _loudness = loudness;
    }

    public override byte Number => 1;

    public override string Name => "Music on this PC";

    public override string OnDial => "Music on this PC (Spotify)";

    public override bool IsOn => _deck.IsOn;

    public override bool Sounds => _deck.Sounds;

    public override string Title => TitleOf(_look, _deck);

    public override string State => StateOf(_look, _deck, _now < _opensUntil, _isSilent, DateTime.UtcNow);

    public override void Start() => _loudness.Mend(Paths.ConfigPath);

    public override void Play()
    {
        _deck.Play();
        _hasSaidBoth = false;
    }

    public override void Stop() => _deck.Stop();

    public override void Next() => _deck.Skip(PcKey.Next);

    public override void Back() => _deck.Skip(PcKey.Back);

    public override void Tick(in RadioHeard heard)
    {
        if (heard.IsChosen && (_sessions == null || (_sessions.HasEnded && heard.Now >= _againAt)))
        {
            _sessions = new MediaSessions();
            _againAt = heard.Now + AgainAfter;
        }
        if (_sessions == null)
        {
            _loudness.Hold(null, 1f);
            return;
        }
        _look = _sessions.Now;
        _isSilent = heard.Knob <= 0f;
        _now = heard.Now;
        PcKey key = _deck.Step(_look, heard.IsChosen, heard.IsHeard && heard.Knob > 0f, heard.Now);
        _sessions.Read(_deck.Player?.App);
        if (key != PcKey.None)
        {
            _sessions.Press(key, _deck.Player);
        }
        if (heard.IsHeard && heard.Knob > 0f)
        {
            _loud = PcPrograms.Loudness(heard.Loud, heard.Knob);
        }
        else if (heard.IsChosen)
        {
            _loud = PlayerLoudness.Least; // You are on your way out. It gets quiet, and then it is paused.
        }
        _loudness.Hold(Playtime.RadioTurnsPrograms.Value ? _deck.Holds : null, _loud);
        Tell(heard);
        if (!heard.IsChosen && _deck.IsDone)
        {
            _sessions.Close();
            _sessions = null;
            _look = PcLook.Nothing;
            _deck = new PcDeck();
            _refusedAt = float.PositiveInfinity;
            _opensUntil = float.NegativeInfinity;
        }
    }

    /// <summary>The program stops with the radio, and has its loudness back before the game is gone.</summary>
    public override void Quit()
    {
        if (_sessions != null && _deck.Holds != null && _deck.Player is { Plays: true } player)
        {
            _sessions.Press(PcKey.Pause, player);
            for (int waited = 0; waited < SilentWithin && !_sessions.HasEnded && PcPrograms.Find(_sessions.Now.All, player.App) is { Plays: true }; waited += 10)
            {
                Thread.Sleep(10); // Or it would be loud for a moment.
            }
        }
        _sessions?.Close();
        _loudness.Close(BackWithin);
    }

    // ---------- What it says ----------

    /// <summary>What needs more words than there are on the set. Each only once, but for the first, which answers a key.</summary>
    private void Tell(in RadioHeard heard)
    {
        if (_deck.TakeNothing() && !_look.IsRefused)
        {
            GameMessages.Show(StartFirst);
        }
        if (_look.IsDone && !_look.CanOpenSpotify)
        {
            _opensUntil = float.NegativeInfinity; // It is there.
        }
        _refusedAt = !_look.IsRefused ? float.PositiveInfinity : Math.Min(_refusedAt, heard.Now);
        if (heard.Now - _refusedAt > RefusedFor && !_hasSaidRefused)
        {
            _hasSaidRefused = true;
            GameMessages.Show("Windows doesn't let the ship's radio see what plays on this PC. The rest of the radio works.");
        }
        if (!_hasSaidTrouble && _loudness.Trouble is string trouble)
        {
            _hasSaidTrouble = true;
            Plugin.LogOnce("radio-loudness", $"The ship's radio can't turn the music on this PC louder or quieter right now ({trouble}).");
        }
        if (_deck.Trouble == PcTrouble.CantStart && !_hasSaidStart && _deck.Player != null)
        {
            _hasSaidStart = true;
            string name = PcPrograms.NameOf(_deck.Player.App);
            GameMessages.Show($"{name} doesn't start by itself. Press Play in {name} once. After that the radio can do it.");
        }
        if (_deck.Trouble == PcTrouble.CantStop && !_hasSaidStop && _deck.Player != null)
        {
            _hasSaidStop = true;
            GameMessages.Show($"The ship's radio can't stop {PcPrograms.NameOf(_deck.Player.App)}. You have to do it there.");
        }
        if (_deck.Sounds && !_hasSaidBoth && PcPrograms.Beside(_look.All, _deck.Player.App) is PcPlayer other)
        {
            _hasSaidBoth = true;
            GameMessages.Show($"{PcPrograms.NameOf(other.App)} plays as well. Choose the one you want in the radio's list.");
        }
    }

    internal static string TitleOf(PcLook look, PcDeck deck) =>
        deck.Player == null ? look.IsDone && !look.IsRefused ? "Nothing plays yet" : "Music on this PC"
        : deck.Player.Title.Length > 0 ? Tidy(deck.Player.Title) : PcPrograms.NameOf(deck.Player.App);

    internal static string StateOf(PcLook look, PcDeck deck, bool opens, bool isSilent, DateTime now)
    {
        PcPlayer player = deck.Player;
        if (opens && !deck.Sounds)
        {
            return "Spotify opens. One moment.";
        }
        if (player == null)
        {
            return look.IsRefused ? "Windows doesn't let the radio in." : !look.IsDone ? "One moment." : "Start Spotify or a browser first.";
        }
        if (deck.Trouble == PcTrouble.CantStart)
        {
            return $"Press Play in {PcPrograms.NameOf(player.App)} once.";
        }
        if (deck.Trouble == PcTrouble.CantStop)
        {
            return $"Stop it in {PcPrograms.NameOf(player.App)}.";
        }
        if (!deck.IsOn)
        {
            return "Press Play to hear it.";
        }
        if (!player.Plays)
        {
            return isSilent ? "Turn the left knob up." : "One moment.";
        }
        string who = Tidy(player.Artist.Length > 0 || player.Title.Length == 0 ? player.Artist : PcPrograms.NameOf(player.App));
        return player.Length > 0 ? $"{RadioRules.Clock(player.Into(now))} of {RadioRules.Clock(player.Length)}  {who}" : who.Length > 0 ? who : "Plays.";
    }

    /// <summary>Titles come from web pages, so they can have anything in them.</summary>
    internal static string Tidy(string text)
    {
        int bad = 0;
        while (bad < text.Length && !char.IsControl(text[bad]))
        {
            bad++;
        }
        return bad == text.Length ? text : new string(Array.ConvertAll(text.ToCharArray(), one => char.IsControl(one) ? ' ' : one));
    }

    // ---------- Its list ----------

    public override int Rows
    {
        get
        {
            if (!ReferenceEquals(_listed, _look) || !ReferenceEquals(_listedFor, _deck.Player))
            {
                _listed = _look;
                _listedFor = _deck.Player;
                List();
            }
            return _rows.Count;
        }
    }

    public override RadioRow RowAt(int row) => row < Rows ? _rows[row] : null;

    private void List()
    {
        // Always in the same order, so that no line moves away under a finger.
        _rows.Clear();
        if (_deck.Player is { IsMute: false })
        {
            _rows.Add(new RadioRow { Text = "Song before", Hint = "The song before", Pressed = () => _deck.Skip(PcKey.Back) });
        }
        var programs = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (PcPlayer one in _look.All)
        {
            // Two windows of a browser can have the same name. They have the same keys.
            programs[PcPrograms.IsSpotify(one.App) ? "" : PcPrograms.NameOf(one.App)] = one.App;
        }
        foreach (string app in programs.Values)
        {
            string name = PcPrograms.NameOf(app);
            _rows.Add(new RadioRow
            {
                Text = "From " + name, Hint = "Play the music of " + name, IsChosen = PcPrograms.IsSame(app, _deck.Player?.App),
                Pressed = () => _deck.Choose(app),
            });
            if (_rows.Count == MostRows)
            {
                break;
            }
        }
        if (_look.CanOpenSpotify)
        {
            _rows.Add(new RadioRow { Text = "Open Spotify", Hint = "Open Spotify on this PC", Pressed = OpenSpotify });
        }
    }

    private void OpenSpotify()
    {
        if (_now >= _opensUntil)
        {
            _opensUntil = _now + OpensWithin;
            _deck.Prefer(PcPrograms.Spotify);
            SpotifyProgram.Open();
        }
    }
}

internal enum PcTrouble : byte { None, CantStart, CantStop }

/// <summary>
/// What the radio does with another program, and when: pure code, so that every order of keys, answers and silences can be
/// tried. It is told what the last look found and presses at most one key at a time.
///
/// Somebody can also press Play or Pause in the program itself, or on a keyboard. That is never fought: the radio follows.
/// So it has to tell that apart from the short silence between two songs, and from its own key that takes a moment.
/// </summary>
internal sealed class PcDeck
{
    // Seconds. A program that never played anything needs longer to start.
    private const float Settles = 1.5f, SkipsWithin = 4f, Patience = 3f, FirstPatience = 8f, Fades = 1f, QuietFor = 0.3f, GoneFor = 4f;

    private string _chosen, _has, _switchTo;  // Names of programs.
    private bool _wants;                      // It is to play, as far as you are concerned.
    private bool _hasPlayed;                  // It did, since that was so. If it is silent now, it wasn't the radio.
    private bool _wasSilent;                  // It was, since it was to be. If it plays now, it wasn't the radio either.
    private bool _isTheirs, _gaveUp, _tellsNothing, _isGone, _isChosen = true;
    private bool _plays;
    private float _since, _askedAt, _patience, _goneAt, _stopsAt = float.NaN;
    // Until then a key of the radio may still start or stop it.
    private float _startsUntil = float.NegativeInfinity, _stopsUntil = float.NegativeInfinity;
    private PcKey _asked, _skip;

    /// <summary>The program the radio stands at, or null.</summary>
    public PcPlayer Player { get; private set; }

    /// <summary>The program whose loudness the radio turns now, or null.</summary>
    public string Holds { get; private set; }

    public PcTrouble Trouble { get; private set; }

    /// <summary>The key of the set says Stop.</summary>
    public bool IsOn => _wants || _switchTo != null;

    public bool Sounds { get; private set; }

    /// <summary>It has let go of the program, so nothing more has to be done.</summary>
    public bool IsDone => Holds == null && _asked == PcKey.None;

    // ---------- What you press ----------

    public void Play()
    {
        _wants = _tellsNothing = true;
        _hasPlayed = false;
        Again();
    }

    public void Stop()
    {
        _wants = _tellsNothing = false;
        _switchTo = null;
        Again();
    }

    /// <summary>Next, or the song before. While it is stopped, that also starts it.</summary>
    public void Skip(PcKey key)
    {
        if (Player == null || Player.IsMute || _switchTo != null)
        {
            Play();
            return;
        }
        _skip = key;
        _hasPlayed &= _wants;
        _wants = true;
        Again();
    }

    /// <summary>One of the programs on the list.</summary>
    public void Choose(string app)
    {
        if (Player != null && !PcPrograms.IsSame(app, Player.App) && (Player.Plays || Holds != null))
        {
            _switchTo = app; // First this one has to stop, or there are two.
            Again();
            return;
        }
        _chosen = app;
        _switchTo = null;
        Play();
    }

    /// <summary>The one for the next time that you press Play.</summary>
    public void Prefer(string app)
    {
        if (!IsOn && Holds == null)
        {
            _chosen = app;
            _has = null;
        }
    }

    private void Again()
    {
        Trouble = PcTrouble.None;
        _gaveUp = false;
        _asked = PcKey.None;
        _stopsAt = float.NaN;
    }

    /// <summary>You pressed Play, and there is no program that could play anything. Only true once for each time.</summary>
    public bool TakeNothing()
    {
        bool isSo = _tellsNothing && _isGone;
        _tellsNothing &= !isSo && Player == null;
        return isSo;
    }

    // ---------- Every frame ----------

    /// <param name="isHeard">You are aboard, the ship has power, and the knob isn't at silent.</param>
    /// <returns>A key to press in Player now.</returns>
    public PcKey Step(PcLook look, bool isChosen, bool isHeard, float now)
    {
        Sounds = false;
        if (_isChosen && !isChosen)
        {
            Stop(); // You chose something else on the dial.
        }
        _isChosen = isChosen;
        if (!look.IsDone)
        {
            return PcKey.None;
        }
        Find(look, now);
        if (Player == null)
        {
            _asked = PcKey.None;
            return PcKey.None;
        }
        if (Player.Plays != _plays)
        {
            _plays = Player.Plays;
            _since = now;
        }
        return _wants && isHeard && _switchTo == null ? Sound(now) : Silence(isHeard && isChosen, now);
    }

    private void Find(PcLook look, float now)
    {
        PcPlayer had = PcPrograms.Find(look.All, _has);
        if (_switchTo != null && (had == null || _gaveUp || (Holds == null && !had.Plays)))
        {
            _chosen = _switchTo;
            _switchTo = _has = Holds = null;
            Play();
            _wants = PcPrograms.Find(look.All, _chosen) != null; // Or it was closed this very moment. Then nothing else starts instead.
        }
        else if (had == null && _has != null && (_wants || Holds != null))
        {
            // A browser is gone for a moment between two videos.
            _goneAt = Player != null ? now : _goneAt;
            Player = null;
            if (now - _goneAt < GoneFor)
            {
                return;
            }
            _wants = false; // It was closed. No other program starts by itself because of that.
            _has = Holds = null;
        }
        PcPlayer player = PcPrograms.Pick(look.All, _chosen, _has);
        _isGone = player == null;
        if (_isGone)
        {
            _has = null;
            _wants = false; // The next one that begins to play is taken all the same, see Silence.
            _wasSilent = true;
        }
        else if (!PcPrograms.IsSame(_has, player.App))
        {
            _has = player.App;
            _plays = player.Plays;
            _since = now;
            _startsUntil = _stopsUntil = float.NegativeInfinity;
            _hasPlayed = _isTheirs = false;
        }
        Player = player;
    }

    /// <summary>It is to be heard.</summary>
    private PcKey Sound(float now)
    {
        _stopsAt = float.NaN;
        _wasSilent = _isTheirs = false;
        Holds = Player.App;
        if (_skip != PcKey.None)
        {
            PcKey key = _skip;
            _skip = PcKey.None;
            _startsUntil = now + SkipsWithin;
            return key;
        }
        if (_plays)
        {
            _hasPlayed |= now > _stopsUntil; // Until then it may be about to stop, because you pressed Stop and then Play.
            _asked = PcKey.None;
            Trouble = PcTrouble.None;
            Sounds = true;
            return PcKey.None;
        }
        if (_hasPlayed)
        {
            if (now - _since > Settles && now > _startsUntil)
            {
                _wants = false; // Somebody pressed Pause in the program itself, or the last song is over.
            }
            return PcKey.None;
        }
        if (_asked != PcKey.Play)
        {
            return now < _startsUntil ? PcKey.None : Ask(PcKey.Play, now); // With most of them, Next also starts it.
        }
        if (now - _askedAt > _patience)
        {
            _asked = PcKey.None;
            _wants = false;
            Trouble = PcTrouble.CantStart;
        }
        return PcKey.None;
    }

    /// <summary>It is to be silent: stopped, or you can't hear the radio where you are.</summary>
    /// <param name="isHeard">You could hear it.</param>
    private PcKey Silence(bool isHeard, float now)
    {
        _skip = PcKey.None;
        _hasPlayed = false;
        if (!_plays)
        {
            _wants &= !_isTheirs; // They started it while you were outside, and stopped it. So it stays silent when you are back.
            _isTheirs = false;
            _stopsAt = float.NaN;
            if (now >= _startsUntil && now - _since > QuietFor)
            {
                _wasSilent = true;
                _asked = PcKey.None;
                Holds = null; // Not any sooner, or the last of it would be loud.
            }
            return PcKey.None;
        }
        if (_wasSilent && _switchTo == null)
        {
            // Somebody pressed Play in the program itself.
            if (isHeard)
            {
                _wants = true;
                Trouble = PcTrouble.None;
            }
            _isTheirs = !isHeard;
            return PcKey.None;
        }
        if (_gaveUp)
        {
            return PcKey.None;
        }
        _stopsAt = float.IsNaN(_stopsAt) ? now + (_wants && _switchTo == null ? Fades : 0f) : _stopsAt;
        if (_asked != PcKey.Pause)
        {
            return now < _stopsAt ? PcKey.None : Ask(PcKey.Pause, now);
        }
        if (now - _askedAt > _patience)
        {
            _asked = PcKey.None;
            _gaveUp = true;
            Holds = null;
            Trouble = PcTrouble.CantStop;
        }
        return PcKey.None;
    }

    private PcKey Ask(PcKey key, float now)
    {
        _asked = key;
        _askedAt = now;
        _patience = Player.IsMute ? FirstPatience : Patience;
        if (key == PcKey.Play)
        {
            _startsUntil = now + _patience;
        }
        else
        {
            _stopsUntil = now + _patience;
        }
        return key;
    }
}
