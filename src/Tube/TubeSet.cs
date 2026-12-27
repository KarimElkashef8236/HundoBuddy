using System;

namespace HundoBuddy.Tube;

/// <summary>What the ship's radio says to YouTube on it, every frame.</summary>
internal struct TubeHeard
{
    /// <summary>The radio stands at YouTube. If not, YouTube is silent, and soon closed.</summary>
    public bool IsChosen;

    /// <summary>And you can hear and see it: you are aboard, there is power, and a screen for it. If not, it waits.</summary>
    public bool IsHeard;

    /// <summary>You are the one who says what comes next: you started it, or whoever did has left.</summary>
    public bool IsYours;

    /// <summary>How loud it is where you are, 0 to 1, with your own knob in it.</summary>
    public float Loud;

    /// <summary>What plays for everybody aboard, as it was given to Share on this PC or on a friend's. Null: nothing.</summary>
    public string Tune;

    /// <summary>Seconds since it was shared, out of the time that Nitrox shares. A little below 0 at first is fine.</summary>
    public double Into;
}

/// <summary>
/// YouTube on the ship's radio: everything between the radio and YouTube's player. It opens the window, plays what the
/// radio says from the right second on, stays in step with the friend's, goes on with the next one, steps over what can't
/// be played, and asks for consent before anything is opened or loaded.
///
/// Whoever presses something says it to everybody with Share, and hears it back from the radio like everybody else. So
/// there is one way for all, and a friend who comes later is in the middle of the video by himself.
///
/// How to use it: make one; call Choose, Play, Join, Next, Back, Paste and Answer when something is pressed; call Tick
/// every frame with what the radio knows, and read the rest after it. It never waits, and it needs no Unity.
/// </summary>
internal sealed class TubeSet : IDisposable
{
    // Not constants, so they can be tried out while the game runs. Seconds.
    internal static double Lead = 0.3;           // On top of what loading takes and of the radio's own 0.3, so that both PCs have it in time.
    internal static double Patience = 4;         // Until somebody else says what is next, when whoever should doesn't.
    internal static double ReadError = 3;        // How long one can read why a video was stepped over.
    internal static double CloseAfter = 60, CloseUnheardAfter = 300;

    private const double OpenTakes = 1.6, LongestLead = 5, SayAgain = 5, UnaskedPause = 1.5, StuckFor = 20, NoteStays = 6, PlaysWell = 3, NearlyOver = 15;
    private const double OverBy = 1.5, ErrorSettles = 0.3, CrashesCount = 600, WishStays = 0.5, SwitchedOffIn = 5, AdvertsLast = 60;
    private const int MostFailures = 6;

    private readonly Func<bool> _hasAgreed;
    private readonly Action<string> _share;
    private readonly Func<double> _clock;
    private readonly TubeStep _step = new();

    // What was pressed here and isn't said to the others yet.
    private TubeLink _wish;
    private int _wishPlace;       // In its playlist, or below 0 when only the video or nothing is known.
    private bool _hasWish, _asksList;
    private double _askedAt;

    // What plays for everybody.
    private string _text;
    private TubeTune _tune;
    private bool _hasTune, _isLoaded, _isLive, _wentOn, _isPausedByHand, _asked;
    private double _into; // The second that everybody has to be at now. Below 0 it hasn't begun.
    private double _stoppedAt; // The second where somebody pressed Stop. Play goes on from there.
    private double _wentOnAt, _overSince, _failedAt, _pausedAt, _waitsSince, _runsSince, _loadedFrom;

    private string[] _videos;     // What is in the playlist _videosOf.
    private string _videosOf;
    private readonly Random _chance = new(Guid.NewGuid().GetHashCode());
    private int _failures;
    private bool _isOff;          // The window is gone, and only somebody who presses something opens it again.
    private bool _refused, _wasHeard;
    private double _unheardSince = double.NaN, _restsSince = double.NaN, _leftSince = double.NaN, _noteUntil, _crashedAt = double.NegativeInfinity;
    private string _note;

    /// <param name="hasAgreed">The player has said yes to YouTube's terms on this PC. Asked every frame, so no is possible at any time.</param>
    /// <param name="share">Says this text to every radio aboard, see TubeHeard.Tune. Called when something is pressed, or later in Tick.</param>
    public TubeSet(TubePlayer player, TubeSongs songs, Func<bool> hasAgreed, Action<string> share, Func<double> clock = null)
    {
        Player = player;
        Songs = songs;
        _hasAgreed = hasAgreed;
        _share = share;
        _clock = clock ?? (() => TubeClock.Now);
    }

    public TubePlayer Player { get; }

    public TubeSongs Songs { get; }

    // ---------- What is pressed ----------

    /// <summary>Plays this for everybody, from its beginning.</summary>
    public void Choose(TubeLink link)
    {
        if (link.IsNone)
        {
            return;
        }
        Pressed();
        Wish(link, -1);
    }

    /// <summary>
    /// Goes on with what was on last, or begins with the first of the list. For everybody, so not while something plays.
    /// What was pressed a moment ago and is still being read stays what comes next.
    /// </summary>
    public void Play()
    {
        Pressed();
        TubeSong[] all = Songs.All;
        if (_hasWish)
        {
            return;
        }
        if (_tune.Video != null)
        {
            Wish(new TubeLink { Video = _tune.Video, List = _tune.List, From = _hasTune ? 0 : (int)_stoppedAt }, _tune.Place);
        }
        else if (all.Length > 0)
        {
            Wish(all[0].Link, -1);
        }
        else
        {
            Note(TubeLink.WhyNot(TubeLinkIs.Nothing));
        }
    }

    /// <summary>
    /// You want to hear what everybody plays after all: asks once more after a no, opens a window that was closed, and goes
    /// on after a pause. Nothing changes for the others.
    /// </summary>
    public void Join() => Pressed();

    public void Next()
    {
        Pressed();
        GoOn(1);
    }

    public void Back()
    {
        Pressed();
        GoOn(-1);
    }

    /// <summary>Plays the link in this text, and puts it on the list. If there is none, it says why not.</summary>
    /// <param name="text">Whatever is on the clipboard.</param>
    /// <returns>There was one.</returns>
    public bool Paste(string text)
    {
        TubeLinkIs what = TubeLink.Find(text, out TubeLink link);
        if (what != TubeLinkIs.Good)
        {
            Note(TubeLink.WhyNot(what));
            return false;
        }
        TubeLink kept = link;
        kept.From = 0;
        Songs.Paste(kept);
        Choose(link);
        return true;
    }

    /// <summary>The answer to Question. After a yes, store it first, so that hasAgreed says so from now on.</summary>
    public void Answer(bool isYes)
    {
        _refused = !isYes;
        if (!isYes)
        {
            _hasWish = false;
        }
    }

    private void Pressed()
    {
        _isOff = _refused = _isPausedByHand = _asked = false;
        _failures = 0;
        _note = null;
        Player.Forgive();
    }

    // ---------- What there is to read ----------

    /// <summary>What Join would be for now, in a few words for its key. Null when there is nothing to join in.</summary>
    public string MayJoin => !_hasTune || Asks ? null : _refused ? "Listen too" : _isOff ? "Open YouTube again" : _isPausedByHand ? "Play on" : null;

    /// <summary>Something was pressed here that will play in a moment, or once Question is answered.</summary>
    public bool IsAboutTo => _hasWish;

    /// <summary>What plays for everybody. IsNone when nothing does.</summary>
    public TubeLink Plays => _hasTune ? new TubeLink { Video = _tune.Video, List = _tune.List } : default;

    /// <summary>It wants to be asked now: show the lines, and the keys OK and No. Null when there is nothing to ask.</summary>
    /// <param name="friend">Who plays it, for a video that a friend has started. Null when that isn't known.</param>
    public string[] Question(string friend)
    {
        if (!Asks)
        {
            return null;
        }
        return TubeTexts.Question(_hasWish ? null : (TubeRules.Plain(friend) is { Length: > 0 } name ? name : "A friend"));
    }

    /// <summary>There is a Question. Costs nothing, for every frame.</summary>
    public bool Asks { get; private set; }

    /// <summary>What plays, as plain text. Null when nothing does.</summary>
    public string Title => _hasTune ? (Player.Video == _tune.Video ? Player.Title : null) ?? Songs.NameOf(_tune.Video) ?? "A video on YouTube" : null;

    /// <summary>One line on how it is: the time, or why there is nothing to hear.</summary>
    public string Line
    {
        get
        {
            if (_note != null && _clock() < _noteUntil)
            {
                return _note;
            }
            if (Asks)
            {
                return "The radio asks you first. Come closer"; // There, the question lies over it.
            }
            if (_refused)
            {
                return _hasTune ? "You said No to YouTube" : "Press Play to be asked again";
            }
            if (_isOff)
            {
                return TubeRules.Say(Player.Trouble) ?? "YouTube is closed";
            }
            if (_failures >= MostFailures)
            {
                return "None of these plays. Choose another";
            }
            if (Player.Trouble != TubeTrouble.None)
            {
                return TubeRules.Say(Player.Trouble);
            }
            if (_hasWish)
            {
                return Player.IsReady ? "Reading the playlist" : "Opening YouTube";
            }
            if (!_hasTune)
            {
                return "";
            }
            switch (Player.State)
            {
                case TubeState.Closed: return _wasHeard ? "Opening YouTube" : "";
                case TubeState.Opening: return "Opening YouTube";
                case TubeState.Paused: return "Paused";
                case TubeState.Waiting: return _clock() - _waitsSince > StuckFor ? "Nothing comes from YouTube right now" : "Waiting for YouTube";
                case TubeState.Playing:
                    return Player.IsLive ? "Live" : Player.Length > 0 ? TubeRules.Clock(Player.Into) + " of " + TubeRules.Clock(Player.Length) : TubeRules.Clock(Player.Into);
                default: return "Loading";
            }
        }
    }

    /// <summary>Something can be heard, so the game's own music steps back.</summary>
    public bool Sounds { get; private set; }

    /// <summary>Its picture moves, for somebody who is aboard. For TubeRules.PictureEvery.</summary>
    public bool Moves { get; private set; }

    /// <summary>The second that everybody should be at now. For tests and the log.</summary>
    internal double Into => _into;

    /// <summary>How often it had to move to stay there. For tests and the log.</summary>
    internal TubeStep Step => _step;

    // ---------- Every frame ----------

    public void Tick(in TubeHeard heard)
    {
        double now = _clock();
        Player.Tick();
        Hear(heard, now);
        bool mayOpen = _hasAgreed();
        Asks = !mayOpen && !_refused && (_hasWish || (_hasTune && heard.IsChosen && heard.IsHeard));
        if (!heard.IsChosen && !_hasWish)
        {
            Rest(now);
            return;
        }
        if (!mayOpen)
        {
            Player.Close();
            Sounds = Moves = false;
            return;
        }
        LookAtWindow(now);
        if (_hasWish)
        {
            _restsSince = double.NaN;
            Fulfil(now);
        }
        else if (_hasTune)
        {
            _restsSince = double.NaN;
            Follow(heard, now);
        }
        else
        {
            Rest(now);
        }
        Moves = heard.IsHeard && Player.State is TubeState.Playing or TubeState.Waiting or TubeState.Loading;
        // While an advert is heard, the time of the video stands still. That also looks like nothing coming from the internet,
        // but then not for long.
        Sounds = heard.IsHeard && (Player.State == TubeState.Playing || (Player.State == TubeState.Waiting && now - _waitsSince < AdvertsLast));
    }

    /// <summary>Is there something new that everybody plays?</summary>
    private void Hear(in TubeHeard heard, double now)
    {
        if (_hasWish && !heard.IsChosen && now - _askedAt > WishStays)
        {
            _hasWish = false; // You have chosen something else since. That is the later wish.
        }
        // Between two songs of a friend's the radio is off for a moment. Only when it stays off is that as good as pressing
        // something, and then a window that was closed opens again with the next one. A no stays a no.
        _leftSince = heard.IsChosen || _hasWish ? double.NaN : double.IsNaN(_leftSince) ? now : _leftSince;
        if (now - _leftSince > SwitchedOffIn)
        {
            _isOff = false;
            Player.Forgive();
        }
        double was = _into;
        _into = heard.Into + _tune.From * 0.001;
        if (heard.Tune == _text)
        {
            return;
        }
        _text = heard.Tune;
        TubeTune before = _tune;
        bool wasOn = _hasTune;
        _hasTune = TubeTune.Unpack(_text, out TubeTune tune);
        if (!_hasTune)
        {
            // Somebody has pressed Stop. What it was stays in mind for Play. What you pressed right before or after that stays.
            _tune = before;
            _stoppedAt = wasOn ? WhereToGoOn(was) : _stoppedAt;
            _hasWish &= now - _askedAt <= WishStays;
            return;
        }
        _tune = tune;
        _into = heard.Into + tune.From * 0.001;
        _failures = heard.IsYours ? _failures : 0;
        _isLoaded = _isLive = _wentOn = _isPausedByHand = _asked = false;
        _overSince = _failedAt = _pausedAt = _waitsSince = _runsSince = double.NaN;
        if (_hasWish && now - _askedAt > WishStays && !heard.IsYours)
        {
            _hasWish = false; // A friend was faster.
        }
    }

    /// <summary>The second to play from after a Stop. Live there is none, and what was nearly over begins again.</summary>
    private double WhereToGoOn(double into)
    {
        double length = Player.Video == _tune.Video ? Player.Length : 0;
        return _isLive || !(into >= 0) || (length > 0 && into > length - NearlyOver) ? 0 : into;
    }

    /// <summary>Nothing to do for it.</summary>
    private void Rest(double now)
    {
        Sounds = Moves = false;
        if (!Player.IsOpen)
        {
            return;
        }
        Player.Silence();
        _isLoaded = false;
        _restsSince = double.IsNaN(_restsSince) ? now : _restsSince;
        if (now - _restsSince > CloseAfter)
        {
            Player.Close();
        }
    }

    private void LookAtWindow(double now)
    {
        if (Player.IsOpen || _isOff || Player.Trouble == TubeTrouble.None)
        {
            return;
        }
        _isLoaded = false;
        if (Player.Trouble == TubeTrouble.Crashed && now - _crashedAt > CrashesCount)
        {
            _crashedAt = now; // Once in a while it may come back by itself.
            Player.Open();
            return;
        }
        // Closed by hand, or it can't be opened: it stays closed until somebody presses something.
        _isOff = true;
        if (_hasWish)
        {
            _hasWish = false;
            Note(TubeRules.Say(Player.Trouble));
        }
    }

    // ---------- What was pressed here ----------

    private void Wish(TubeLink link, int place)
    {
        _wish = link;
        _wishPlace = place;
        _hasWish = true;
        _asksList = false;
        _askedAt = _clock();
        Songs.Read();
    }

    /// <summary>Says what was pressed to everybody, as soon as it is known which video that is.</summary>
    private void Fulfil(double now)
    {
        if (_wish.List == null)
        {
            Say(new TubeTune { Video = _wish.Video }, _wish.From);
            return;
        }
        if (_videosOf == _wish.List)
        {
            int place = _wish.Video == null ? -1 : _wishPlace >= 0 && _wishPlace < _videos.Length && _videos[_wishPlace] == _wish.Video ? _wishPlace
                : Array.IndexOf(_videos, _wish.Video);
            if (place < 0 && _wish.Video != null && _wishPlace < 0)
            {
                Say(new TubeTune { Video = _wish.Video }, _wish.From); // It isn't in its own list any more.
                return;
            }
            place = place >= 0 ? place : Math.Min(Math.Max(_wishPlace, 0), _videos.Length - 1);
            Say(new TubeTune { Video = _videos[place], List = _wish.List, Place = place }, _wish.From);
            return;
        }
        Player.Open();
        if (!Player.IsReady)
        {
            return;
        }
        if (!_asksList)
        {
            _asksList = Player.LoadList(_wish.List);
            _isLoaded = false;
            return;
        }
        if (Player.ListVideos == null)
        {
            _asksList = now - Player.MovedAt < 10; // The page was loaded again meanwhile. So ask again.
            return;
        }
        if (Player.ListVideos.Length > 0)
        {
            _videos = Player.ListVideos;
            _videosOf = _wish.List;
        }
        else if (_wish.Video != null)
        {
            Say(new TubeTune { Video = _wish.Video }, _wish.From);
        }
        else
        {
            _hasWish = false;
            Note("Can't read that list. Is it public?");
        }
    }

    private void Say(TubeTune tune, double from)
    {
        _hasWish = false;
        tune.Mark = (_tune.Mark + 1 + _chance.Next(0xFFFFF)) & 0xFFFFFF; // Another one than now, whoever started that.
        double lead = Lead + Player.LoadTakes + (Player.IsReady ? 0 : OpenTakes);
        tune.From = TubeTune.Milliseconds(from - Math.Min(lead, LongestLead));
        _share(tune.Pack());
    }

    /// <summary>The next one for everybody: in the playlist, or else in the list of songs. Round and round.</summary>
    private void GoOn(int by)
    {
        TubeSong[] all = Songs.All;
        if (_tune.List != null)
        {
            if (_videosOf == _tune.List)
            {
                int place = _tune.Place < _videos.Length && _videos[_tune.Place] == _tune.Video ? _tune.Place : Array.IndexOf(_videos, _tune.Video);
                place = TubeRules.Further(place < 0 ? _tune.Place - by : place, by, _videos.Length);
                Wish(new TubeLink { Video = _videos[place], List = _tune.List }, place);
            }
            else
            {
                // A friend's playlist: which one comes next is only known when it has been read.
                Wish(new TubeLink { List = _tune.List }, Math.Max(0, _tune.Place + by));
            }
        }
        else if (all.Length > 0)
        {
            Wish(all[TubeRules.Further(_tune.Video != null ? TubeSongs.Find(all, _tune.Video, null) : -1, by, all.Length)].Link, -1);
        }
        else if (_tune.Video != null)
        {
            Wish(new TubeLink { Video = _tune.Video }, -1);
        }
    }

    // ---------- What everybody plays ----------

    private void Follow(in TubeHeard heard, double now)
    {
        bool isOurs = _isLoaded && Player.Video == _tune.Video;
        if (_wentOn && now - _wentOnAt > SayAgain)
        {
            _wentOn = false; // It was said, but nothing came of it.
        }
        // Known also while nobody hears it, so that the music isn't still at the same song when you come back.
        bool isOver = isOurs && !Player.IsLive && Player.Length > 0 && _into > Player.Length + OverBy;
        if (!heard.IsHeard || _isOff)
        {
            Unheard(heard, isOver, now);
            return;
        }
        if (!_wasHeard)
        {
            _wasHeard = true;
            _isLoaded &= !Player.IsLive; // A live stream that was paused is behind. Loaded again, it is live.
            isOurs &= _isLoaded;
            if (isOurs && Player.State == TubeState.Paused && !_isPausedByHand)
            {
                Player.Play();
            }
        }
        Player.Open();
        Player.Volume = heard.Loud;
        if (!Player.IsReady)
        {
            _isLoaded = false;
            return;
        }
        if (!_isLoaded || Player.Video != _tune.Video)
        {
            if (_failures < MostFailures)
            {
                _loadedFrom = _isLive || _into <= 0.5 ? 0 : _into + Player.LoadTakes;
                _isLoaded = Player.Load(_tune.Video, _loadedFrom, Math.Max(0, -_into));
                _step.Begin();
            }
            return;
        }
        _isLive |= Player.IsLive;
        if (_isLive && _loadedFrom > 0)
        {
            // Only now it is known that it is live, and a second there is one of many hours ago. This is where it is now.
            _loadedFrom = 0;
            Player.Load(_tune.Video, 0);
            return;
        }
        if (Player.Title != null)
        {
            Songs.Call(_tune.Video, Player.Title);
        }
        if (Player.State == TubeState.Failed)
        {
            Failed(heard, now);
            return;
        }
        if (Player.State == TubeState.Ended || isOver)
        {
            if (isOver && Player.State is TubeState.Playing)
            {
                Player.Pause(); // Asked for a second after its end, YouTube begins at the start.
            }
            Over(heard, now);
            return;
        }
        _overSince = double.NaN;
        if (PausedUnasked(now))
        {
            return;
        }
        _waitsSince = Player.State == TubeState.Waiting ? (double.IsNaN(_waitsSince) ? now : _waitsSince) : double.NaN;
        bool runs = Player.Runs;
        _runsSince = !runs ? double.NaN : double.IsNaN(_runsSince) ? now : _runsSince;
        if (now - _runsSince > PlaysWell)
        {
            _failures = 0;
        }
        if (Player.IsLive)
        {
            return; // Everybody is where the stream is.
        }
        TubeMove move = _step.Look(now, _into, Player.Into, runs, Player.Length);
        if (move.What == TubeMove.Kind.Seek)
        {
            Player.Seek(move.Seconds);
        }
        else if (move.What == TubeMove.Kind.Hold)
        {
            Player.Hold(move.Seconds);
        }
    }

    private void Unheard(in TubeHeard heard, bool isOver, double now)
    {
        if (_wasHeard || double.IsNaN(_unheardSince))
        {
            _wasHeard = false;
            _unheardSince = now;
        }
        Player.Silence();
        _step.Rest();
        if (isOver && heard.IsYours && !_wentOn && (_tune.List == null || _videosOf == _tune.List))
        {
            WentOn(now);
        }
        if (now - _unheardSince > CloseUnheardAfter)
        {
            Player.Close();
            _isLoaded = false;
        }
    }

    /// <summary>It is at its end. Whoever started it says what is next, and if they don't, somebody else does.</summary>
    private void Over(in TubeHeard heard, double now)
    {
        _overSince = double.IsNaN(_overSince) ? now : _overSince;
        if (!_wentOn && (heard.IsYours || now - _overSince > Patience))
        {
            WentOn(now);
        }
    }

    private void Failed(in TubeHeard heard, double now)
    {
        if (double.IsNaN(_failedAt))
        {
            _failedAt = now;
            return;
        }
        if (now - _failedAt < ErrorSettles || _wentOn || _failures >= MostFailures)
        {
            return;
        }
        if (!TubeRules.IsOnlyThisOne(Player.Trouble))
        {
            return; // Another one wouldn't play either. The line says why.
        }
        // A friend for whom it plays hears it to its end. So only whoever started it steps over it.
        if (heard.IsYours && now - _failedAt > ReadError && _failures < MostFailures)
        {
            _failures++;
            if (_failures < Math.Min(MostFailures, _tune.List != null && _videosOf == _tune.List ? _videos.Length : Math.Max(Songs.All.Length, 1)))
            {
                WentOn(now);
            }
            else
            {
                _failures = MostFailures;
            }
        }
    }

    private void WentOn(double now)
    {
        _wentOn = true;
        _wentOnAt = now;
        GoOn(1);
    }

    /// <summary>
    /// Somebody has pressed pause in the window itself. Tried once more, because it may have been nobody. When it is paused
    /// again, that is respected until the next one begins or something is pressed on the radio.
    /// </summary>
    private bool PausedUnasked(double now)
    {
        if (Player.State != TubeState.Paused)
        {
            _pausedAt = double.NaN;
            _isPausedByHand &= Player.State != TubeState.Playing;
            return false;
        }
        _pausedAt = double.IsNaN(_pausedAt) ? now : _pausedAt;
        if (!_isPausedByHand && now - _pausedAt > UnaskedPause)
        {
            _isPausedByHand = _asked;
            if (!_asked)
            {
                _asked = true;
                Player.Play();
                _pausedAt = double.NaN;
            }
        }
        return true;
    }

    private void Note(string what)
    {
        _note = what;
        _noteUntil = _clock() + NoteStays;
    }

    /// <summary>The session is over. The window closes.</summary>
    public void Reset()
    {
        Player.Close();
        Player.Forgive();
        _hasWish = _hasTune = _isLoaded = _isOff = _refused = _wasHeard = false;
        _text = null;
        _note = null;
        _tune = default;
        _videos = null;
        _videosOf = null;
        _failures = 0;
        _restsSince = _unheardSince = _leftSince = double.NaN;
        Asks = Sounds = Moves = false;
    }

    public void Dispose() => Player.Close();
}

/// <summary>What is asked before YouTube is opened for the first time on a PC.</summary>
internal static class TubeTexts
{
    /// <param name="friend">Who has started something, or null when it was pressed here.</param>
    public static string[] Question(string friend) => new[]
    {
        friend == null ? "Play YouTube on this radio?" : friend + " plays YouTube. Listen too?",
        "It opens YouTube's own player in a small window on this PC.",
        "OK means you agree to YouTube's terms: youtube.com/t/terms",
        "Google's privacy policy applies: policies.google.com/privacy",
        "Your friend gets the link and when it began. This PC keeps links you paste. More in GUIDE.md.",
    };
}
