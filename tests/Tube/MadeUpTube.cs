using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using HundoBuddy.Tube;

namespace HundoBuddyTests;

/// <summary>
/// YouTube's player without YouTube: page and window in one, with the habits that were measured with the real one. It says
/// "plays" while an advert runs and its time stands still, it begins at the start when it is sent past the end, it needs
/// a moment for every jump, and a live stream goes hours back when it is given a second.
/// </summary>
internal sealed class MadeUpTube : ITubeLine, ITubeWindow
{
    internal sealed class Video
    {
        public double Length = 200;
        public int Error;
        public bool IsLive;
        public string Title = "A song";
    }

    internal sealed class World
    {
        public double Now;
        public readonly Dictionary<string, Video> Videos = new();
        public readonly Dictionary<string, string[]> Lists = new();
        public readonly Random Chance = new(5);
    }

    private readonly World _world;
    private readonly Queue<KeyValuePair<double, string>> _said = new();
    private readonly double _bornAt;
    private double _cutUntil = double.NegativeInfinity;
    private double _into, _busyUntil, _nextTell, _heldUntil = double.NaN, _startsAt = double.NaN, _last;
    private bool _isReady, _titled;
    private int _state = 5, _turn;
    private string _id, _list;
    private double _listAt;

    // How this one behaves.
    public double ReadyIn = 1.2, LoadIn = 0.6, JumpIn = 0.25, ListIn = 0.12, StandsUntil = double.NegativeInfinity;
    public bool HasInternet = true, HasHung;

    public string Address => "http://localhost:1/0123456789abcdef0123456789abcdef/";
    public bool IsConnected => _world.Now - _bornAt > 0.3 && !IsClosed && !HasHung && _world.Now >= _cutUntil;
    public bool IsClosed { get; private set; }
    public readonly List<string> Told = new();
    public int Volume = -1;
    public TubeWindowIs Is { get; set; } = TubeWindowIs.Open;
    public int PictureEvery { get; set; }
    public bool Plays => !IsClosed && _state == 1 && _world.Now >= StandsUntil;
    public int State => _state;
    public string Id => _id;
    public double Into => _into;

    public MadeUpTube(World world)
    {
        _world = world;
        _bornAt = _last = world.Now;
    }

    public void PageSize(int width, int height)
    {
    }

    public bool TakePicture(TubePictureUse use) => false;

    public void Dispose() => IsClosed = true;

    /// <summary>The line breaks. As the real page does, it pauses and calls again, and says once more that it is ready.</summary>
    public void Cut(double seconds)
    {
        _cutUntil = _world.Now + seconds;
        _state = _state is 1 or 3 ? 2 : _state;
        _isReady = _titled = false;
        _heldUntil = _startsAt = double.NaN;
        _said.Clear();
    }

    public bool Hear(out string words, out double at)
    {
        bool isNew = _said.Count > 0;
        KeyValuePair<double, string> next = isNew ? _said.Dequeue() : default;
        words = next.Value;
        at = next.Key;
        return isNew;
    }

    private void Tell(params object[] words) =>
        _said.Enqueue(new KeyValuePair<double, string>(_world.Now, string.Join("\t", words.Select(one => Convert.ToString(one, CultureInfo.InvariantCulture)))));

    public bool Say(string words)
    {
        if (!IsConnected)
        {
            return false;
        }
        Told.Add(words);
        string[] w = words.Split('\t');
        double Number(int at) => double.Parse(w[at], CultureInfo.InvariantCulture);
        if (w[0] == "vol")
        {
            Volume = (int)Number(1);
            return true;
        }
        _heldUntil = double.NaN;
        switch (w[0])
        {
            case "load":
                if (_id != null)
                {
                    TellNow(); // What is on its way says how the video before was, also when that is the same one.
                }
                _turn = (int)Number(1);
                _id = w[2];
                _startsAt = Number(4) > 0 ? _world.Now + Number(4) : double.NaN;
                Video video = Now;
                double at = Number(3);
                _into = video.IsLive ? (at > 0 ? at : 50000) : at > video.Length ? 0 : at;
                _state = 3;
                _titled = false;
                _list = null;
                _busyUntil = _world.Now + LoadIn;
                break;
            case "list":
                _turn = (int)Number(1);
                _id = null;
                _state = 5;
                _list = w[2];
                _listAt = _world.Now + ListIn;
                break;
            case "seek":
                _into = Math.Min(Number(1), Now.Length);
                _busyUntil = _world.Now + JumpIn;
                break;
            case "play":
                _state = _id != null ? 1 : _state;
                break;
            case "pause":
                if (_state == 3)
                {
                    _nextTell = Math.Max(_nextTell, _busyUntil - LoadIn + 1.5); // Measured: paused while it loads, it says nothing for that long.
                }
                _state = _state is 1 or 3 ? 2 : _state;
                break;
            case "hold":
                _state = 2;
                _heldUntil = _world.Now + Number(1);
                break;
        }
        return true;
    }

    private Video Now => _id != null && _world.Videos.TryGetValue(_id, out Video video) ? video : new Video { Error = 150, Title = "" };

    public void Tick()
    {
        double passed = _world.Now - _last;
        _last = _world.Now;
        if (IsClosed || !IsConnected)
        {
            return;
        }
        if (!_isReady)
        {
            if (HasInternet && _world.Now - _bornAt > ReadyIn)
            {
                _isReady = true;
                Tell("ready");
            }
            else if (!HasInternet && _world.Now >= _nextTell)
            {
                _nextTell = _world.Now + 5;
                Tell("offline");
            }
            return;
        }
        int before = _state;
        if (_list != null && _world.Now >= _listAt)
        {
            Tell("ids", _list, _world.Lists.TryGetValue(_list, out string[] ids) ? string.Join(",", ids) : "");
            _list = null;
        }
        if (_id != null && _state is 3 && _world.Now >= _busyUntil)
        {
            if (Now.Error != 0)
            {
                _state = -1;
                Tell("error", Now.Error, _turn);
            }
            else
            {
                _state = 1;
                if (_world.Now < _startsAt - 0.04)
                {
                    TellNow();
                    _state = 2;
                    _heldUntil = _startsAt;
                }
                _startsAt = double.NaN;
            }
        }
        else if (_state == 2 && _world.Now >= _heldUntil)
        {
            _state = 1;
            _heldUntil = double.NaN;
        }
        else if (_state == 1 && _world.Now >= _busyUntil && _world.Now >= StandsUntil)
        {
            _into += passed;
            if (!Now.IsLive && _into >= Now.Length)
            {
                _into = Now.Length;
                _state = 0;
            }
        }
        if (_state != before || _world.Now >= _nextTell)
        {
            TellNow();
        }
    }

    private void TellNow()
    {
        _nextTell = _world.Now + (_state == 1 ? 0.25 : 1);
        if (_id != null && !_titled && Now.Title.Length > 0)
        {
            _titled = true;
            Tell("title", _id, Now.Title);
        }
        // Measured: what it says of its place is off by some hundredths.
        double says = Math.Max(0, _into + (_state == 1 ? (_world.Chance.NextDouble() - 0.5) * 0.04 : 0));
        Tell("now", _turn, _state, says.ToString("0.000", CultureInfo.InvariantCulture), _id == null ? 0 : Now.Length, Now.IsLive ? 1 : 0, _id ?? "-", 854, 480, 1);
    }
}

/// <summary>The radio of one ship and the players aboard, as ShipRadio does it: one tune, one second for all, and mail that takes a while.</summary>
internal sealed class MadeUpEvening
{
    internal sealed class Someone
    {
        public string Name;
        public TubeSet Set;
        public MadeUpTube Tube; // The newest window.
        public int Windows;
        public bool IsAboard = true, IsHere = true, HasAgreed = true;
        public double ClockOff, MailTakes = 0.06, LoadIn = 0.6;
        public float Loud = 0.5f;

        /// <summary>Stands at the set, which shows YouTube's list although nothing plays. Until a friend chooses something.</summary>
        public bool HasListOpen = true;

        // What this one's game knows of the radio.
        public string Tune;
        public double Start;
        public Someone From;
        public bool HasInternet = true;
        public TubeWindowIs WindowIs = TubeWindowIs.Open;
    }

    public readonly MadeUpTube.World World = new();
    public readonly List<Someone> All = new();
    private readonly List<(double At, Someone To, string Tune, double Start, Someone From)> _mail = new();
    public int Shares;

    public Someone Add(string name, double clockOff = 0)
    {
        var one = new Someone { Name = name, ClockOff = clockOff };
        var player = new TubePlayer(@"C:\nowhere", () => one.Tube = new MadeUpTube(World) { LoadIn = one.LoadIn, HasInternet = one.HasInternet, Is = one.WindowIs },
            _ =>
            {
                one.Windows++;
                return one.Tube;
            }, () => World.Now);
        var songs = new TubeSongs(null, Array.Empty<TubeSong>());
        one.Set = new TubeSet(player, songs, () => one.HasAgreed, tune => Share(one, tune), () => World.Now);
        All.Add(one);
        return one;
    }

    /// <summary>The time that Nitrox shares, as this one's PC has it.</summary>
    private double Shared(Someone one) => World.Now + one.ClockOff;

    /// <summary>The radio itself lets everything begin 0.3 s after it was pressed.</summary>
    public const double RadiosLead = 0.3;

    /// <summary>For an older HundoBuddy it says Off first, in another message, and what plays comes a moment after that.</summary>
    public const double OffFor = 0.15;

    public void Share(Someone from, string tune)
    {
        Shares++;
        double start = Shared(from) + RadiosLead;
        from.Tune = tune;
        from.Start = start;
        from.From = from;
        from.HasListOpen = true;
        foreach (Someone other in All.Where(other => other != from && other.IsHere))
        {
            _mail.Add((World.Now + from.MailTakes, other, null, start, from));
            _mail.Add((World.Now + from.MailTakes + OffFor, other, tune, start, from));
        }
    }

    /// <summary>Somebody comes into the session, and is told what plays.</summary>
    public void Join(Someone late, Someone by)
    {
        late.IsHere = true;
        _mail.Add((World.Now + 0.1, late, by.Tune, by.Start, by.From));
    }

    public void Run(double seconds, double frame = 1 / 72.0, Action each = null)
    {
        for (double end = World.Now + seconds; World.Now < end;)
        {
            World.Now += frame;
            foreach (var mail in _mail.Where(mail => mail.At <= World.Now).ToArray())
            {
                _mail.Remove(mail);
                mail.To.Tune = mail.Tune;
                mail.To.Start = mail.Start;
                mail.To.From = mail.From;
                mail.To.HasListOpen = false;
            }
            foreach (Someone one in All.Where(one => one.IsHere))
            {
                one.Tube?.Tick();
                one.Set.Tick(new TubeHeard
                {
                    IsChosen = one.Tune != null || one.HasListOpen, IsHeard = one.Tune != null && one.IsAboard, Loud = one.Loud, Tune = one.Tune,
                    Into = one.Tune == null ? 0 : Shared(one) - one.Start,
                    IsYours = one.From == one || (one.From != null && !one.From.IsHere),
                });
            }
            each?.Invoke();
        }
    }

    /// <summary>How far apart two are, in seconds, as one would hear it.</summary>
    public static double Apart(Someone a, Someone b) => a.Tube.Id != b.Tube.Id ? 999 : Math.Abs(a.Tube.Into - b.Tube.Into);
}
