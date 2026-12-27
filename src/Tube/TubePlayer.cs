using System;

namespace HundoBuddy.Tube;

internal enum TubeState : byte
{
    /// <summary>There is no window.</summary>
    Closed,
    /// <summary>The window opens, or YouTube's player isn't there yet.</summary>
    Opening,
    /// <summary>Ready, with nothing in it.</summary>
    Idle,
    Loading,
    Playing,
    /// <summary>It should play, but its time stands still: an advert, or nothing comes from the internet.</summary>
    Waiting,
    Paused,
    Ended,
    /// <summary>This video can't be played, see Trouble.</summary>
    Failed,
}

internal enum TubeTrouble : byte
{
    None,
    // The window. Nothing plays until somebody opens it again.
    NoBrowser, InUse, NotStarted, ClosedByHand, Crashed,
    // YouTube as a whole.
    Offline, NotKnown, Blocked,
    // Only this video.
    OnlyOnYouTube, Gone, Unplayable,
}

/// <summary>
/// YouTube's official player in a browser window of our own, for one video at a time: open, load, play, pause, seek, volume,
/// what it does, the title, the second it is at, and its picture. It knows nothing of the radio, of friends and of lists:
/// that is TubeSet.
///
/// Everything is called on the game's thread and returns at once. Call Tick every frame, and read the rest after it.
/// Nothing is fetched, recorded, cut out or skipped here: the browser shows YouTube's own page of the player as it is.
/// </summary>
internal sealed class TubePlayer : IDisposable
{
    private const int Profiles = 4; // One after the other, when somebody else is using the first.
    private const double ReadyIn = 25, HungFor = 45, StandsFor = 2, VolumeEvery = 0.08, UsualLoad = 0.7, LongestLoad = 4, HoldEnds = 0.6;
    private const double SilenceEvery = 0.3;

    private readonly Func<string, ITubeWindow> _openWindow;
    private readonly Func<ITubeLine> _openLine;
    private readonly string _folder;
    private readonly Func<double> _clock;
    private readonly TubeTime _time = new();

    private ITubeLine _line;
    private ITubeWindow _window;
    private TubeReport _report;
    private int _profile, _turn, _saidVolume = -1, _pictureEvery, _error;
    private double _openedAt, _silentSince, _loadedAt, _heldUntil, _movedAt, _volumeAt, _playsSince, _silencedAt;
    private TubeState _silencedAs; // What it did when it was last told to be silent. Closed when it already was.
    private bool _isReady, _hasPlayed, _isOffline;
    private string _wantedList;

    /// <param name="folder">Where the browser's own folder goes. Nothing of the player's browser is in it.</param>
    public TubePlayer(string folder)
        : this(folder, () => new TubePage(TubePage.Own()), null, () => TubeClock.Now)
    {
    }

    /// <summary>For tests, with a page and a window that are made up.</summary>
    internal TubePlayer(string folder, Func<ITubeLine> openLine, Func<string, ITubeWindow> openWindow, Func<double> clock)
    {
        _folder = folder;
        _openLine = openLine;
        _openWindow = openWindow ?? (address => new TubeBrowser(address, TubeRules.Profile(_folder, _profile)));
        _clock = clock;
    }

    // ---------- What it does ----------

    public TubeState State { get; private set; }

    /// <summary>What went wrong, until something is loaded or opened again.</summary>
    public TubeTrouble Trouble { get; private set; }

    public bool IsOpen => _line != null;

    /// <summary>It can be told what to play.</summary>
    public bool IsReady => _isReady && _line != null;

    /// <summary>The video that is in it, or null.</summary>
    public string Video { get; private set; }

    /// <summary>Its title, as plain text for the game's text fields. Null until YouTube has said it.</summary>
    public string Title { get; private set; }

    /// <summary>Seconds, 0 until it is known. Of a live stream it says nothing.</summary>
    public double Length => _report.IsLive ? 0 : _report.Length;

    /// <summary>A live stream. Has no beginning, so there is no second to be at.</summary>
    public bool IsLive => _report.IsLive;

    /// <summary>The second it is at, right now.</summary>
    public double Into => _time.Into(_clock());

    /// <summary>It plays, and its time has really been moving for a second.</summary>
    public bool Runs => State == TubeState.Playing && _time.Runs(_clock());

    /// <summary>When it was opened, or last loaded, sought or paused. In the seconds of TubeClock.</summary>
    public double MovedAt => _movedAt;

    /// <summary>How long a video takes from being asked for to its first sound on this PC, in seconds. Learned.</summary>
    public double LoadTakes { get; private set; } = UsualLoad;

    /// <summary>What is in the playlist that was asked for last. Null as long as that isn't known, empty when it can't be read.</summary>
    public string[] ListVideos { get; private set; }

    // ---------- What to do ----------

    /// <summary>Opens the window, if it isn't open. Only ask for this when the player has agreed to it, see TubeSet.</summary>
    public void Open()
    {
        if (_line != null)
        {
            return;
        }
        _profile = 0;
        Trouble = TubeTrouble.None;
        OpenNow();
    }

    /// <summary>Whoever closed the window, or whatever went wrong with it, doesn't matter any more: somebody has pressed something.</summary>
    public void Forgive()
    {
        if (_line == null)
        {
            Trouble = TubeTrouble.None;
        }
    }

    private void OpenNow()
    {
        try
        {
            _line = _openLine();
            _window = _openWindow(_line.Address);
        }
        catch (Exception)
        {
            Fail(TubeTrouble.NotStarted);
            return;
        }
        _window.PictureEvery = _pictureEvery;
        _openedAt = _movedAt = _clock();
        _silentSince = double.NaN;
        _isReady = _isOffline = false;
        _saidVolume = -1;
        State = TubeState.Opening;
        Forget();
    }

    /// <summary>Closes the window. Doesn't wait for it.</summary>
    public void Close()
    {
        if (_line == null)
        {
            return;
        }
        _line.Say(TubeWords.Bye); // Also for a page that has ended up in somebody else's browser.
        _window?.Dispose();
        _line.Dispose();
        _window = null;
        _line = null;
        _isReady = false;
        State = TubeState.Closed;
        Trouble = TubeTrouble.None; // It was about what was in this window. Why there is none any more, Fail says after this.
        Forget();
    }

    public void Dispose() => Close();

    /// <summary>Loads a video and plays it. False when the player isn't ready for it, or the id isn't one.</summary>
    /// <param name="at">The second to begin at. 0 for a live stream: anything else is hours ago there.</param>
    /// <param name="startsIn">Seconds until it may begin. When it is loaded before that, it waits.</param>
    public bool Load(string video, double at, double startsIn = 0)
    {
        string words = TubeWords.Load(video, at, startsIn, _turn + 1);
        if (!IsReady || words == null || !_line.Say(words))
        {
            return false;
        }
        _turn++;
        Forget();
        Video = video;
        Trouble = TubeTrouble.None;
        State = TubeState.Loading;
        _loadedAt = _movedAt = _clock();
        _heldUntil = startsIn > 0 ? _loadedAt + startsIn + HoldEnds : 0;
        return true;
    }

    /// <summary>Asks what is in a playlist, see ListVideos. Whatever plays stops. False when it isn't ready for that.</summary>
    public bool LoadList(string list)
    {
        string words = TubeWords.List(list, _turn + 1);
        if (!IsReady || words == null || !_line.Say(words))
        {
            return false;
        }
        _turn++;
        Forget();
        ListVideos = null;
        _wantedList = list;
        State = TubeState.Loading;
        _movedAt = _clock();
        return true;
    }

    public void Play() => Move(TubeWords.Play, 0);

    public void Pause() => Move(TubeWords.Pause, 0);

    /// <summary>
    /// Pauses it if it plays or is about to. Call it every frame while nothing may be heard. It is said once, and again only
    /// if that didn't help: while a video loads, it can take more than a second until the page says how it is.
    /// </summary>
    public void Silence()
    {
        double now = _clock();
        TubeState was = _silencedAs;
        _silencedAs = State is TubeState.Playing or TubeState.Waiting or TubeState.Loading ? State : TubeState.Closed;
        if (_silencedAs != TubeState.Closed && (_silencedAs != was || now - _silencedAt >= SilenceEvery))
        {
            _silencedAt = now;
            Pause();
        }
    }

    /// <summary>Stops for so many seconds, and then plays on by itself.</summary>
    public void Hold(double seconds) => Move(TubeWords.Hold(seconds), seconds + HoldEnds);

    public void Seek(double to) => Move(TubeWords.Seek(to), 0);

    private void Move(string words, double held)
    {
        if (IsReady && _line.Say(words))
        {
            _movedAt = _clock();
            _heldUntil = held > 0 ? _movedAt + held : 0;
            _time.Clear();
        }
    }

    /// <summary>0 to 1. Can be set every frame: only changes are said, and not more than some a second.</summary>
    public float Volume
    {
        set
        {
            int percent = TubeRules.Volume(value);
            double now = _clock();
            if (percent != _saidVolume && IsReady && now - _volumeAt >= VolumeEvery && _line.Say(TubeWords.Volume(percent)))
            {
                _saidVolume = percent;
                _volumeAt = now;
            }
        }
    }

    // ---------- The picture ----------

    /// <summary>Milliseconds from one copy of its picture to the next, 0 for none. See TubeRules.PictureEvery.</summary>
    public int PictureEvery
    {
        set
        {
            _pictureEvery = value;
            if (_window != null)
            {
                _window.PictureEvery = value;
            }
        }
    }

    /// <summary>Hands over the newest picture, if there is a new one. TubePicture does that for a texture.</summary>
    public bool TakePicture(TubePictureUse use) => _window != null && _window.TakePicture(use);

    // ---------- Every frame ----------

    public void Tick()
    {
        if (_line == null)
        {
            return;
        }
        if (LookAtWindow())
        {
            return;
        }
        while (_line.Hear(out string words, out double at))
        {
            Heard(words.Split('\t'), at);
        }
        if (_isReady && !_line.IsConnected)
        {
            _isReady = false; // The page was loaded again, or it hangs. It calls when it is back.
            State = TubeState.Opening;
            _openedAt = _clock();
            Forget();
        }
        // Also without the internet our page calls the game. One that doesn't has crashed, although its window is there.
        _silentSince = _line.IsConnected ? double.NaN : double.IsNaN(_silentSince) ? _clock() : _silentSince;
        if (_clock() - _silentSince > HungFor)
        {
            Fail(TubeTrouble.Crashed);
            return;
        }
        if (!_isReady && _clock() - _openedAt > ReadyIn)
        {
            _isOffline = true;
        }
        if (_isOffline && !_isReady)
        {
            Trouble = TubeTrouble.Offline;
        }
    }

    /// <returns>There is no window any more.</returns>
    private bool LookAtWindow()
    {
        switch (_window.Is)
        {
            case TubeWindowIs.Opening:
            case TubeWindowIs.Open:
                return false;
            case TubeWindowIs.InUse when _profile + 1 < Profiles:
                Close(); // Its page, wherever it is, closes itself. The new one has another secret.
                _profile++;
                OpenNow();
                return true;
            case TubeWindowIs.InUse: Fail(TubeTrouble.InUse); return true;
            case TubeWindowIs.NoBrowser: Fail(TubeTrouble.NoBrowser); return true;
            case TubeWindowIs.ClosedByHand: Fail(TubeTrouble.ClosedByHand); return true;
            case TubeWindowIs.Crashed: Fail(TubeTrouble.Crashed); return true;
            default: Fail(TubeTrouble.NotStarted); return true;
        }
    }

    private void Fail(TubeTrouble trouble)
    {
        Close();
        Trouble = trouble;
        State = TubeState.Closed;
    }

    private void Forget()
    {
        _report = default;
        _hasPlayed = false;
        _wantedList = null;
        _playsSince = double.NaN;
        _time.Clear();
        Video = null;
        Title = null;
    }

    private void Heard(string[] words, double at)
    {
        if (words[0] == "ready")
        {
            _isReady = true;
            _isOffline = false;
            _saidVolume = -1;
            Trouble = TubeTrouble.None;
            State = TubeState.Idle;
            Forget();
        }
        else if (words[0] == "offline")
        {
            _isOffline = true;
        }
        else if (words[0] == "title" && words.Length == 3 && words[1] == Video)
        {
            Title = TubeRules.Plain(words[2]) is { Length: > 0 } title ? title : null;
            if (State == TubeState.Failed)
            {
                Trouble = TubeRules.TroubleOf(_error, Title != null);
            }
        }
        else if (words[0] == "blocked" && State != TubeState.Failed)
        {
            Trouble = TubeTrouble.Blocked;
        }
        else if (words[0] == "error" && words.Length == 3 && TubeWords.Whole(words[1], 9999, out int code) && IsNow(words[2]))
        {
            State = TubeState.Failed;
            _error = code;
            Trouble = TubeRules.TroubleOf(code, Title != null);
        }
        else if (words[0] == "ids" && _wantedList != null)
        {
            ListVideos = TubeWords.ReadList(words, _wantedList) ?? ListVideos;
        }
        else if (TubeWords.ReadReport(words, out TubeReport report))
        {
            _window.PageSize(report.Width, report.Height);
            if (_isReady && report.Turn == _turn && (Video == null || report.Video == Video))
            {
                Follow(report, at);
            }
        }
    }

    private bool IsNow(string turn) => TubeWords.Whole(turn, int.MaxValue, out int value) && value == _turn;

    private void Follow(in TubeReport report, double at)
    {
        _report = report;
        if (at >= _movedAt)
        {
            _time.Add(at, report.Into, report.State);
        }
        if (Video == null || State == TubeState.Failed)
        {
            return;
        }
        double now = _clock();
        _playsSince = report.State != TubeReport.Plays ? double.NaN : double.IsNaN(_playsSince) ? at : _playsSince;
        switch (report.State)
        {
            case TubeReport.Plays:
                if (!_hasPlayed)
                {
                    _hasPlayed = true;
                    double took = at - _loadedAt;
                    if (took < LongestLoad)
                    {
                        LoadTakes += (Math.Max(took, 0.1) - LoadTakes) * 0.4;
                    }
                }
                Trouble = TubeTrouble.None;
                State = _time.Runs(now) || now - _playsSince < StandsFor ? TubeState.Playing : TubeState.Waiting;
                break;
            case TubeReport.Paused:
                // Until the moment that was agreed on, or for a wait, it goes on by itself.
                State = now >= _heldUntil ? TubeState.Paused : _movedAt > _loadedAt ? TubeState.Waiting : TubeState.Loading;
                break;
            case TubeReport.Ended:
                State = _hasPlayed ? TubeState.Ended : TubeState.Loading;
                break;
            default:
                State = _hasPlayed ? TubeState.Waiting : TubeState.Loading;
                break;
        }
    }
}
