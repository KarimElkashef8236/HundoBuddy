using System;
using System.Collections.Generic;
using System.IO;
using BepInEx;
using HundoBuddy.Tube;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// YouTube on the ship's radio, the same for everybody aboard. What it does is in TubeSet; this passes on what the radio
/// knows, gives the set its lines and its question, and the screens their picture. What needs more words than there are on
/// the set goes to the game's messages, because nobody has to stand at the set to miss the music.
/// </summary>
internal sealed class TubeSource : RadioSource
{
    internal const string PasteKey = "Paste a link", Idle = "Choose a song, or press Play";

    private const float PictureStays = 1f; // Seconds. Between two songs of a friend's the radio is off for a moment.
    private const float SaysAfter = 3f;

    internal delegate float Look(out bool looks);

    // What it knows of the rest of the game, so that it can be tried out without one.
    internal Func<bool> HasScreens = () => VideoScreens.On, CanBeSeen = () => VideoScreens.CanShow, IsAtSet = () => RadioPanel.IsNear;
    internal Look Nearest = VideoScreens.NearestLook;
    internal Action<Texture> Show = VideoScreens.Show;
    internal Func<string> Friend;
    internal Action<bool> Agree = isYes => Playtime.YouTubeAgreed.Value = isYes;
    internal Action<string, string> Tell = (message, logged) => GameMessages.Show(message, logged);

    private readonly HashSet<TubeTrouble> _told = new();
    private TubeSet _set;
    private TubePicture _picture;
    private RadioRow[] _rows = Array.Empty<RadioRow>();
    private TubeSong[] _songs; // What _rows was made of, and what its first line was for.
    private string _join;
    private bool _wasChosen, _hasToldQuestion;
    private float _playedAt = float.NegativeInfinity, _asksSince, _troubledSince;
    private TubeTrouble _trouble;
    private int _oldPictures;

    public TubeSource()
    {
        Friend = () => ShipRadio.StarterOf(this);
    }

    internal TubeSource(TubeSet set) : this()
    {
        Use(set);
    }

    public override byte Number => 2;
    public override string Name => "YouTube";
    public override bool IsForAll => true;

    /// <summary>YouTube's player has to be seen while it plays, so without the screens there is none.</summary>
    public override bool IsOffered => HasScreens();

    public override bool IsAboutTo => _set.IsAboutTo;
    public override bool Sounds => _set.Sounds;
    public override string Title => _set.Title ?? Name;

    public override string State
    {
        get
        {
            if (!IsOffered)
            {
                return "Your ship's video screens are off";
            }
            string line = _set.Line;
            if (line.Length > 0 || !_set.Plays.IsNone)
            {
                return line.Length > 0 ? line : "One moment.";
            }
            int unread = _set.Songs.Unread;
            return _set.Songs.Trouble != null ? "Your file of songs can't be read" : unread == 0 ? Idle
                : unread == 1 ? "1 line of your file has no link" : unread + " lines of your file have no link";
        }
    }

    public override void Start()
    {
        if (_set == null)
        {
            string own = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HundoBuddy");
            Use(new TubeSet(new TubePlayer(own), new TubeSongs(Paths.ConfigPath), () => Playtime.YouTubeAgreed.Value, tune => ShipRadio.Share(this, tune)));
        }
    }

    private void Use(TubeSet set)
    {
        _set = set;
        _picture = new TubePicture(set);
    }

    // ---------- What is pressed ----------

    /// <summary>Only shows its list. What plays goes on until you choose something there, or press Play.</summary>
    public override void Open() => _set.Songs.Read();

    public override void Play() => _set.Play();

    public override void Next()
    {
        if (IsOffered)
        {
            _set.Next();
        }
    }

    public override void Back()
    {
        if (IsOffered)
        {
            _set.Back();
        }
    }

    public override string[] Question => _set.Asks ? _set.Question(Friend()) : null;

    public override void Answer(bool isYes)
    {
        Agree(isYes); // First, so that the set already finds it there.
        _set.Answer(isYes);
    }

    // ---------- Every frame ----------

    public override void Tick(in RadioHeard heard)
    {
        bool isChosen = heard.IsChosen && IsOffered;
        if (isChosen && !_wasChosen)
        {
            _set.Songs.Read();
        }
        _wasChosen = isChosen;
        // YouTube's player has to be seen while it plays. So it isn't heard near the hull, as the game's music is, nor
        // before the screens are there.
        bool isHeard = isChosen && heard.IsHeard && heard.IsAboard && CanBeSeen();
        _set.Tick(!isChosen ? default : new TubeHeard
        {
            IsChosen = true, IsHeard = isHeard, IsYours = heard.IsYours, Loud = heard.Loud * heard.Knob, Tune = heard.Tune, Into = heard.Into,
        });
        float metres = Nearest(out bool looks);
        _picture.Tick(looks, metres);
        ShowPicture(isHeard && heard.Tune != null && _set.Player.State is TubeState.Loading or TubeState.Playing or TubeState.Waiting
            or TubeState.Paused or TubeState.Ended, heard.Now);
        SayQuestion(heard.Now);
        SayTrouble(isHeard, heard.Now);
    }

    /// <summary>The screens go on showing it between two songs, but never what was on them another time.</summary>
    private void ShowPicture(bool plays, float now)
    {
        _playedAt = plays ? now : _playedAt;
        bool stays = now - _playedAt < PictureStays;
        if (!stays)
        {
            _oldPictures = _picture.Pictures;
        }
        Show(stays && _picture.Pictures != _oldPictures ? _picture.Texture : null);
    }

    /// <summary>A friend plays something, and the radio asks you first. Whoever isn't at the set wouldn't know.</summary>
    private void SayQuestion(float now)
    {
        if (!_set.Asks || _set.IsAboutTo || IsAtSet())
        {
            _asksSince = now;
        }
        else if (!_hasToldQuestion && now - _asksSince > SaysAfter)
        {
            _hasToldQuestion = true;
            const string Rest = " plays YouTube on the ship's radio. To listen too, go to the radio at the helm.";
            Tell((Friend() ?? "A friend") + Rest, "A friend" + Rest);
        }
    }

    /// <summary>It is silent for a reason that has nothing to do with the video. Each one only once.</summary>
    private void SayTrouble(bool isHeard, float now)
    {
        TubeTrouble trouble = isHeard ? _set.Player.Trouble : TubeTrouble.None;
        if (trouble != _trouble)
        {
            _trouble = trouble;
            _troubledSince = now;
        }
        if (trouble != TubeTrouble.None && !TubeRules.IsOnlyThisOne(trouble) && now - _troubledSince > SaysAfter && _told.Add(trouble))
        {
            string message = $"The ship's radio is silent here. {TubeRules.Say(trouble)}." + (_set.MayJoin is string join ? $" Press \"{join}\" on the radio to try again." : "");
            Tell(message, message);
        }
    }

    public override void Reset()
    {
        _set.Reset();
        _told.Clear();
        _hasToldQuestion = _wasChosen = false;
        _playedAt = float.NegativeInfinity;
        Show(null);
    }

    public override void Quit()
    {
        Show(null);
        _set.Dispose();
        _picture.Dispose();
    }

    // ---------- The lines of its list ----------

    public override int Rows
    {
        get
        {
            if (!ReferenceEquals(_songs, _set.Songs.All) || _join != _set.MayJoin)
            {
                Write();
            }
            return IsOffered ? _rows.Length : 0;
        }
    }

    public override RadioRow RowAt(int row)
    {
        if (row < 0 || row >= Rows)
        {
            return null;
        }
        int song = row - (_rows.Length - _songs.Length);
        _rows[row].IsChosen = song >= 0 && Plays(_songs[song].Link);
        return _rows[row];
    }

    /// <summary>Of a playlist it is the whole list, whichever of its videos is on.</summary>
    private bool Plays(TubeLink link)
    {
        TubeLink now = _set.Plays;
        return !now.IsNone && (now.List != null ? link.List == now.List : link.List == null && link.Video == now.Video);
    }

    private void Write()
    {
        _songs = _set.Songs.All;
        _join = _set.MayJoin;
        var rows = new List<RadioRow>(_songs.Length + 2);
        if (_join != null)
        {
            rows.Add(new RadioRow { Text = _join, Hint = "Hear what everybody hears", Pressed = () => _set.Join() });
        }
        rows.Add(new RadioRow { Text = PasteKey, Hint = "Copy the link of a YouTube video first", Pressed = () => _set.Paste(TubeClipboard.Text) });
        foreach (TubeSong song in _songs)
        {
            rows.Add(new RadioRow { Text = song.Text, Hint = "Play " + song.Text, Pressed = () => _set.Choose(song.Link) });
        }
        _rows = rows.ToArray();
    }
}
