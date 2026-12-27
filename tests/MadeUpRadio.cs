using System;
using System.Collections.Generic;
using System.Linq;
using HundoBuddy;
using UnityEngine;

namespace HundoBuddyTests;

/// <summary>
/// The radio of one ship in the games of several players, as ShipRadio does it: with its rules for what counts and what the
/// key means, and with the real messages. Each message takes a time of its own, so they also overtake each other.
/// </summary>
internal sealed class MadeUpRadio
{
    private const long Ship = 0xABCDEF123456;
    private const double Lead = 0.3, MailIsLater = 0.05;

    internal sealed class Game
    {
        public ushort Id;
        public string Name;
        public double ClockOff;
        public bool IsHere = true;
        public ShipRadio.Set Set;
        public RadioKey Key;

        public bool IsOn => Set != null && Set.Note.What != RadioNote.Says.Off;
        public string Tune => IsOn ? Set.Text : null;
    }

    private readonly Func<double> _clock;
    private readonly System.Random _chance;
    private readonly List<(double At, Game To, Game From, Action<Game, Game> Arrives)> _line = new();

    public readonly List<Game> All = new();

    /// <summary>Seconds that a message takes: at least, and at most.</summary>
    public double Fastest = 0.03, Slowest = 0.08;

    public int Shares;

    public MadeUpRadio(Func<double> clock, int seed)
    {
        _clock = clock;
        _chance = new System.Random(seed);
    }

    public Game Add(string name, double clockOff = 0)
    {
        var game = new Game { Id = (ushort)(All.Count + 1), Name = name, ClockOff = clockOff };
        All.Add(game);
        return game;
    }

    private double Shared(Game game) => _clock() + game.ClockOff;

    /// <summary>ShipRadio.Share: Off for an older HundoBuddy, and then a mail with what plays.</summary>
    public void Share(Game from, string tune)
    {
        Shares++;
        Off(from);
        RadioNote note = from.Set.Note;
        note.What = RadioNote.Says.Source;
        note.Which = 2;
        from.Set = new ShipRadio.Set { Note = note, From = from.Id, Mine = true, Text = tune };
        Mail(from, null, MailIsLater);
    }

    /// <summary>ShipRadio.PlayOrStop.</summary>
    /// <returns>It is to play, and what is up to whoever asks.</returns>
    public bool PressKey(Game who)
    {
        if (who.Key.MeansStop(who.IsOn, (float)_clock()))
        {
            Off(who);
            return false;
        }
        return !who.IsOn;
    }

    private void Off(Game from)
    {
        long start = (long)((Shared(from) + Lead) * 1000);
        start = Math.Max(start, (from.Set?.Note.Start ?? 0) + 1);
        from.Set = new ShipRadio.Set { Note = new RadioNote { What = RadioNote.Says.Off, Ship = Ship, Start = start }, From = from.Id, Mine = true };
        RadioNote note = from.Set.Note;
        byte what = (byte)note.What;
        Vector3 ship = note.PackShip();
        Quaternion rest = note.PackRest();
        Send(from, null, 0, (to, sender) =>
        {
            if (RadioNote.Unpack(what, ship, rest, out RadioNote got))
            {
                Take(to, new ShipRadio.Set { Note = got, From = sender.Id });
            }
        });
    }

    private void Mail(Game from, Game onlyTo, double later)
    {
        RadioNote note = from.Set.Note;
        string mail = new RadioTune { Ship = note.Ship, Start = note.Start, Source = (byte)note.Which, Text = from.Set.Text }.Pack();
        Send(from, onlyTo, later, (to, sender) =>
        {
            if (RadioTune.Unpack(mail, out RadioTune tune))
            {
                var got = new RadioNote { What = RadioNote.Says.Source, Ship = tune.Ship, Start = tune.Start, Which = tune.Source };
                Take(to, new ShipRadio.Set { Note = got, From = sender.Id, Text = tune.Text });
            }
        });
    }

    private void Send(Game from, Game onlyTo, double later, Action<Game, Game> arrives)
    {
        foreach (Game to in All.Where(to => to != from && to.IsHere && (onlyTo == null || to == onlyTo)))
        {
            _line.Add((_clock() + later + Fastest + _chance.NextDouble() * (Slowest - Fastest), to, from, arrives));
        }
    }

    private void Take(Game to, ShipRadio.Set set)
    {
        if (to.Set != null && !set.CountsOver(to.Set))
        {
            return;
        }
        bool wasOn = to.IsOn;
        to.Set = set;
        to.Key.FriendTurned(wasOn, to.IsOn, (float)_clock());
    }

    /// <summary>Leaves the session. What was on its way to them is lost, and their own game forgets everything.</summary>
    public void Leave(Game who)
    {
        who.IsHere = false;
        who.Set = null;
        _line.RemoveAll(one => one.To == who);
        foreach (Game other in All.Where(one => one.Set != null && one.Set.From == who.Id && one != who))
        {
            other.Set.Left = true;
        }
    }

    /// <summary>Comes into the session. Whoever is there says what plays, also when it isn't theirs.</summary>
    public void Join(Game who)
    {
        who.IsHere = true;
        foreach (Game other in All.Where(one => one != who && one.IsHere && one.Set?.Note.What == RadioNote.Says.Source))
        {
            Mail(other, who, 0);
        }
    }

    /// <summary>Hands over what has arrived by now.</summary>
    public void Tick()
    {
        double now = _clock();
        foreach (var one in _line.Where(one => one.At <= now).OrderBy(one => one.At).ToArray())
        {
            _line.Remove(one);
            if (one.To.IsHere)
            {
                one.Arrives(one.To, one.From);
            }
        }
    }

    /// <summary>What ShipRadio.Feed tells the source.</summary>
    public HundoBuddy.Tube.TubeHeard Heard(Game game, bool isAboard = true, float loud = 0.4f) => new()
    {
        IsChosen = true, IsHeard = game.Tune != null && isAboard, Loud = loud, Tune = game.Tune,
        Into = game.Tune == null ? 0 : Shared(game) - game.Set.Note.Start * 0.001, IsYours = game.Tune != null && (game.Set.Mine || game.Set.Left),
    };
}
