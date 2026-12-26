using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using BepInEx.Configuration;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// What happened on board, written down for everyone: how deep and how far you went, what came close, who put out the
/// fires and who fell asleep where. LogBook keeps it, LogWords says it, LogPage shows it.
///
/// Everyone who is aboard writes, because nobody can know who else does. LogBook sorts out what is there twice. A friend
/// who joins gets the whole log of each ship in this world, and new entries at once.
///
/// An entry is written when something is over, never while it happens, so the log doesn't warn of anything.
/// </summary>
internal static class ShipsLog
{
    private const float LookEvery = 1f, StartAfter = 10f;
    private const float NewsFor = 50f; // Less than NewsWatch.Pause: a friend's clock can be a little ahead of yours.
    private const float TotalsEvery = 60f, SaveAfter = 10f, MarkEvery = 300f;
    private const float HullRadius = 5f, HalfKeel = 26f; // Of a Cyclops, in metres.
    private const float FastestShip = 15f, SmallestStep = 0.5f, InSight = 100f;
    private const int MostBooks = 8, SureAfter = 30, MaxFailures = 5;
    private const long Break = 30 * 60; // After so many seconds away it is another evening.

    private static readonly DepthWatch Dive = new();
    private static readonly PlaceWatch Whereabouts = new();
    private static readonly CreatureWatch Creatures = new();
    private static readonly HullWatch Hull = new();
    private static readonly RowWatch Fires = new();
    private static readonly NewsWatch Said = new();
    private static readonly List<ushort> Friends = new();
    private static readonly HashSet<ushort> Writers = new(); // Who sent something for the log in this session, so keeps one.

    private static ConfigEntry<bool> _keepLog;
    private static List<LogBook> _books;
    private static LogBook _book;       // Of the ship you are in, or were in last.
    private static SubRoot _ship;       // Gone when it isn't in this world any more.
    private static bool _aboard, _isAlive, _isLost, _joined, _someoneNew, _totalsGrew;
    private static float _boardedAt, _markAt, _nextLook, _sailedAt, _metres;
    private static float _saveAt = float.PositiveInfinity, _tellTotalsAt = float.PositiveInfinity;
    private static Vector3? _sailedFrom;
    private static int _looksAlive; // How often the ship was seen in one piece. An old wreck can look like that at first.
    private static int _seconds, _day, _failures;
    private static volatile string _saveProblem;

    private static string FilePath => Path.Combine(BepInEx.Paths.ConfigPath, "HundoBuddy-log.json");

    private static List<LogBook> Books => _books ??= Load();

    public static bool IsOn => _keepLog.Value && _failures <= MaxFailures;

    public static void Bind(ConfigFile config)
    {
        _keepLog = config.Bind("Cyclops", "ShipsLog", true,
            "Keeps a log of what you did together in the Cyclops, to read in the PDA's Photo Manager or in a picture frame. "
            + "It is stored on your PCs only.");
        WelcomeBack.Bind(config);
    }

    public static void Register()
    {
        PeerMail.Listen(PeerMail.Log, Heard);
        HandSync.PeerFound += SomeoneCame;
        Application.quitting += SaveNow;
    }

    public static void Tick()
    {
        float now = Time.unscaledTime;
        if (now < _nextLook)
        {
            return;
        }
        _nextLook = now + LookEvery;
        if (_saveProblem != null)
        {
            Plugin.LogOnce("log-save", $"Couldn't save the ship's log, so what is new in it is lost when you quit: {_saveProblem}");
            _saveProblem = null;
        }
        if (IsOn && ShipHome.InSession && Player.main && !WaitScreen.IsWaiting)
        {
            LookRound(now);
        }
    }

    public static void Reset()
    {
        FinishFires();
        if (HasToSave)
        {
            Save();
        }
        foreach (LogBook book in _books ?? new List<LogBook>())
        {
            book.IsHere = book.TellAll = book.Ask = false;
            book.News.Clear();
        }
        ForgetWhatIsGoingOn();
        Hull.Reset();
        Fires.Reset();
        _book = null;
        _ship = null;
        _aboard = _isAlive = _isLost = _joined = _someoneNew = _totalsGrew = false;
        _sailedFrom = null;
        _metres = 0f;
        _tellTotalsAt = float.PositiveInfinity;
        Said.Reset();
        Writers.Clear();
        WelcomeBack.Reset();
        LogPage.Reset();
    }

    // ---------- Once a second ----------

    private static void LookRound(float now)
    {
        Player player = Player.main;
        _seconds = PhotoWall.WorldSeconds();
        _day = PhotoWall.Day();
        Join();
        foreach (LogBook book in Books)
        {
            if (book.IsHere)
            {
                SetWorld(book);
            }
        }
        FindBook(now, player);
        if (_book != null)
        {
            SetWorld(_book);
            WatchShip(now);
            WatchYou(now, player);
            WelcomeBack.Tick(now, _book, _aboard, _seconds);
            if (now >= _markAt)
            {
                _markAt = now + MarkEvery;
                SaveSoon(); // Also when nothing happened, because it says how long you played.
            }
        }
        TellOthers(now);
        if (now >= _saveAt)
        {
            Save();
        }
    }

    private static void SetWorld(LogBook book)
    {
        GameObject thing = NitroxBridge.FindObject(book.Ship);
        book.SetWorld(_seconds, thing && ShipHome.IsLivingShip(thing.GetComponent<SubRoot>()));
    }

    // Once in a session: which of the logs belong to ships in this world.
    private static void Join()
    {
        if (_joined)
        {
            return;
        }
        _joined = true;
        _markAt = Time.unscaledTime + MarkEvery;
        foreach (LogBook book in Books)
        {
            if (IsShipHere(book.Ship))
            {
                book.IsHere = book.TellAll = book.Ask = true;
            }
        }
    }

    private static void FindBook(float now, Player player)
    {
        SubRoot ship = player.currentSub;
        bool aboard = ShipHome.IsLivingShip(ship);
        if (aboard && ship != _ship && NitroxBridge.TryGetId(ship.gameObject, out Guid id))
        {
            FinishWhatIsGoingOn(); // With the ship you were in before, or outside.
            Take(BookOf(id), ship, now);
        }
        else if (_book == null)
        {
            // Not aboard yet. The log of the ship with the latest entry is the one to read until then.
            LogBook latest = null;
            foreach (LogBook book in Books)
            {
                if (book.IsHere && !book.IsEmpty && (latest == null || LastOf(book) > LastOf(latest)))
                {
                    latest = book;
                }
            }
            if (latest != null)
            {
                GameObject thing = NitroxBridge.FindObject(latest.Ship);
                Take(latest, thing ? thing.GetComponent<SubRoot>() : null, now);
            }
        }
        if (aboard != _aboard)
        {
            FinishWhatIsGoingOn();
            ForgetWhatIsGoingOn();
            _aboard = aboard;
            _boardedAt = now;
        }
    }

    private static int LastOf(LogBook book) => book.Shown[book.Shown.Count - 1].Since;

    private static void Take(LogBook book, SubRoot ship, float now)
    {
        if (_book != null)
        {
            MarkAsPlayed();
        }
        ForgetWhatIsGoingOn();
        Hull.Reset();
        Fires.Reset();
        _sailedFrom = null;
        _book = book;
        _ship = ship;
        _isLost = ship && ship.subDestroyed;
        _looksAlive = 0;
        _boardedAt = now;
        long clock = Clock();
        if (clock - book.PlayedAt > Break)
        {
            if (book.PlayedAt > 0)
            {
                WelcomeBack.Prepare(book.PlayedFrom, book.PlayedTo);
            }
            book.PlayedFrom = _seconds;
        }
    }

    private static LogBook BookOf(Guid ship)
    {
        LogBook book = Books.Find(one => one.Ship == ship);
        if (book == null)
        {
            if (Books.Count >= MostBooks)
            {
                LogBook oldest = null;
                foreach (LogBook one in Books)
                {
                    if (!one.IsHere && (oldest == null || one.PlayedAt < oldest.PlayedAt))
                    {
                        oldest = one;
                    }
                }
                Books.Remove(oldest ?? Books.Find(one => one != _book));
            }
            book = new LogBook(ship);
            Books.Add(book);
        }
        if (!book.IsHere)
        {
            book.IsHere = book.TellAll = book.Ask = true; // Perhaps somebody knows more about this ship.
        }
        return book;
    }

    private static bool IsShipHere(Guid id)
    {
        GameObject thing = NitroxBridge.FindObject(id);
        return thing && thing.TryGetComponent(out SubRoot ship) && ship.isCyclops;
    }

    private static void ForgetWhatIsGoingOn()
    {
        Dive.Reset();
        Whereabouts.Reset();
        Creatures.Reset();
    }

    // ---------- The ship ----------

    private static void WatchShip(float now)
    {
        // Not when its hull gives in: the game takes a while from there, in which you are asked to leave.
        bool isLost = _ship && _ship.subDestroyed;
        if (isLost && !_isLost && _looksAlive >= SureAfter)
        {
            Write(_book, Deed.Lost, (int)Ocean.GetDepthOf(_ship.transform.position), place: PlaceOfShip());
        }
        _isLost = isLost;
        if (!ShipHome.IsLivingShip(_ship))
        {
            Hull.Reset();
            _sailedFrom = null;
            return;
        }
        _looksAlive++;
        Sail(now);
        // Also while you are outside, where a hull is welded. Then you and whoever is aboard write it down at the same moment,
        // and it is there once. Told only when you are back, it would be there twice.
        if (!_book.IsEmpty && _ship.TryGetComponent(out LiveMixin hull) && Hull.Next(hull.GetHealthFraction(), out int percent))
        {
            Write(_book, Deed.CloseCall, percent, place: PlaceOfShip());
        }
        float depth = Ocean.GetDepthOf(_ship.gameObject);
        if (!_aboard)
        {
            return;
        }
        if (_book.WasAt(depth))
        {
            _totalsGrew = true;
        }
        if (_book.IsEmpty)
        {
            if (now - _boardedAt >= StartAfter) // A friend may be about to send a log that began long ago.
            {
                Write(_book, Deed.Start, (int)depth, place: Place(), names: NitroxBridge.MyName());
            }
            return;
        }
        if (Fires.Next(now, out RowWatch.Row fires))
        {
            WriteFires(fires);
        }
    }

    private static void WriteFires(RowWatch.Row fires) =>
        Write(_book, Deed.Fires, fires.Count, place: fires.Place, names: fires.Names.ToArray());

    private static void FinishFires()
    {
        if (Fires.End(out RowWatch.Row fires) && _book != null && !_book.IsEmpty)
        {
            WriteFires(fires);
        }
    }

    // Whoever's game moves the ship counts the way. If nobody else keeps a log, you count for the friend who steers.
    private static void Sail(float now)
    {
        bool isOurs = !NitroxBridge.FriendMovesShip(_ship) && NitroxBridge.Systems.IsOurs(_ship.gameObject);
        if (!isOurs && (!_aboard || SomeoneElseWrites(_ => true)))
        {
            _sailedFrom = null;
            return;
        }
        Vector3 here = _ship.transform.position;
        float step = _sailedFrom.HasValue ? Vector3.Distance(_sailedFrom.Value, here) : 0f;
        float seconds = now - _sailedAt;
        _sailedAt = now;
        if (_sailedFrom.HasValue && step < SmallestStep)
        {
            return; // Measured again from the same place, or a slow ship would never get anywhere.
        }
        if (IsSailed(step, seconds))
        {
            _metres += step;
            int whole = (int)_metres;
            _metres -= whole;
            _book.AddMetres(isOurs ? NitroxBridge.MyName() : "", whole);
            _totalsGrew = true;
            int kilometres = _book.IsEmpty ? 0 : _book.NewKilometres();
            if (kilometres > 0)
            {
                Write(_book, Deed.Distance, kilometres);
            }
        }
        _sailedFrom = here;
    }

    /// <summary>Not when it was put somewhere else, by a command or when the world was loaded.</summary>
    internal static bool IsSailed(float metres, float seconds) => metres >= SmallestStep && metres <= FastestShip * seconds;

    // ---------- You ----------

    private static void WatchYou(float now, Player player)
    {
        bool isAlive = player.IsAlive();
        if (_isAlive && !isAlive && !_book.IsEmpty)
        {
            Write(_book, Deed.Died, (int)Ocean.GetDepthOf(player.gameObject), place: Place(), names: NitroxBridge.MyName());
        }
        _isAlive = isAlive;
        if (!isAlive)
        {
            ForgetWhatIsGoingOn();
            return;
        }
        if (_book.IsEmpty)
        {
            return;
        }
        string place = Place();
        float depth = Ocean.GetDepthOf(_aboard ? _ship.gameObject : player.gameObject);
        if (Dive.Next(now, depth, place, out int metres, out string at))
        {
            WriteDepth(metres, at);
        }
        string reached = Whereabouts.Next(now, place);
        Deed kind = _aboard ? Deed.ShipPlace : Deed.DivePlace;
        if (reached != null && !_book.HasPlace(kind, reached))
        {
            Write(_book, kind, 0, reached, names: _aboard ? Crew(_ship) : new[] { NitroxBridge.MyName() });
        }
        if (_aboard)
        {
            LookForCreatures(now, place);
        }
    }

    // You leave the ship, or come back to it. What you did there is written down now, because you may not return.
    private static void FinishWhatIsGoingOn()
    {
        FinishFires();
        if (_book != null && !_book.IsEmpty && _isAlive && Dive.End(out int metres, out string at))
        {
            WriteDepth(metres, at);
        }
    }

    private static void WriteDepth(int metres, string at)
    {
        if (_aboard ? _book.IsNewShipDepth(metres) : metres > _book.Deepest && _book.IsNewDiveDepth(metres))
        {
            Write(_book, _aboard ? Deed.ShipDepth : Deed.DiveDepth, metres, place: at,
                names: _aboard ? Crew(_ship) : new[] { NitroxBridge.MyName() });
        }
    }

    private static void LookForCreatures(float now, string place)
    {
        Transform ship = _ship.transform;
        foreach (GameObject creature in AttackCyclops.attackCyclopsCreatureHashSet)
        {
            if (!creature)
            {
                continue;
            }
            float metres = FromHull(ship.InverseTransformPoint(creature.transform.position));
            if (metres < CreatureWatch.Far && LogWords.CreatureOf(CraftData.GetTechType(creature)) is string name)
            {
                Creatures.See(name, metres, now);
            }
        }
        while (Creatures.Left(now, out string gone, out int closest))
        {
            Write(_book, Deed.Creature, closest, gone, place, Crew(_ship));
        }
    }

    /// <summary>How far a place, in the ship's axes, is from the hull. The ship is taken for a tube with round ends.</summary>
    internal static float FromHull(Vector3 place)
    {
        place.z -= Mathf.Clamp(place.z, -HalfKeel, HalfKeel);
        return Mathf.Max(0f, place.magnitude - HullRadius);
    }

    // ---------- Told by other parts of HundoBuddy ----------

    /// <summary>A fire in a Cyclops went out, and you sprayed it shortly before. What you hold by now doesn't matter.</summary>
    /// <param name="together">A friend sprayed it too. Both your games say so, but only one counts it.</param>
    public static void FireIsOut(SubRoot ship, bool together) => Safely(() =>
    {
        if (_book != null && _aboard && ship == _ship
            && !(together && NitroxBridge.InSession(out ushort me) && SomeoneElseWrites(id => id < me)))
        {
            Fires.Another(Time.unscaledTime, Place(), together ? Crew(_ship) : new[] { NitroxBridge.MyName() });
            _book.AddFires(NitroxBridge.MyName(), 1);
            _totalsGrew = true;
        }
    });

    /// <summary>Everyone was in bed, and the time skipped ahead.</summary>
    public static void YouSlept() => Safely(() =>
    {
        if (_book != null && _aboard && !_book.IsEmpty)
        {
            Write(_book, Deed.Night, (int)Ocean.GetDepthOf(_ship.gameObject), place: Place(), names: Crew(_ship));
        }
    });

    /// <summary>You and a friend knocked your bottles together.</summary>
    public static void YouToasted(string friend) => Safely(() =>
    {
        if (_book != null && _aboard && !_book.IsEmpty)
        {
            Write(_book, Deed.Toast, (int)Ocean.GetDepthOf(_ship.gameObject), place: Place(), names: new[] { NitroxBridge.MyName(), friend });
        }
    });

    /// <summary>You hung a picture that the others can see.</summary>
    public static void YouHungPicture(PictureFrame frame) => Safely(() =>
    {
        if (BookFor(frame) is LogBook book && !book.IsEmpty)
        {
            Write(book, Deed.Picture, 0, names: NitroxBridge.MyName());
        }
    });

    /// <summary>You had no air left, and a friend brought you to some.</summary>
    public static void PulledOut(string me, string friend, int depth) => Safely(() =>
    {
        if (_book != null && !_book.IsEmpty)
        {
            string[] names = { WallBook.PlayerName(me), WallBook.PlayerName(friend) };
            int which = string.CompareOrdinal(names[1], names[0]) < 0 ? 1 : 2; // An entry sorts its names.
            Write(_book, Deed.PulledOut, LogWords.WithDepth(depth, which), place: Place(), names: names);
        }
    });

    /// <summary>A Reaper had you in your vehicle, and somebody made it let go.</summary>
    /// <param name="names">Everyone who was there.</param>
    public static void FreedFromReaper(string[] names, bool isPrawn, int depth) => Safely(() =>
    {
        if (_book != null && !_book.IsEmpty)
        {
            Write(_book, Deed.Reaper, LogWords.WithDepth(depth, isPrawn ? 1 : 0), place: Place(), names: names);
        }
    });

    /// <summary>You two finished a table tennis match.</summary>
    /// <param name="score">See LogWords.IsScore.</param>
    public static void MatchPlayed(string[] names, string score, int longest) => Safely(() =>
    {
        if (_book != null && _aboard && !_book.IsEmpty && LogWords.IsScore(score))
        {
            Write(_book, Deed.Match, longest, score, Place(), names);
        }
    });

    /// <summary>You two kept the ball on the table for longer than ever before.</summary>
    public static void LongRally(string[] names, int strokes) => Safely(() =>
    {
        if (_book != null && _aboard && !_book.IsEmpty)
        {
            Write(_book, Deed.LongRally, strokes, place: Place(), names: names);
        }
    });

    // Whatever goes wrong here must not reach whoever tells us.
    private static void Safely(Action action)
    {
        if (!IsOn || !_joined)
        {
            return;
        }
        try
        {
            action();
        }
        catch (Exception e)
        {
            _failures++;
            Plugin.LogOnce("ships-log",
                $"Something went wrong with the ship's log; it turns itself off if this keeps happening. {PeerMail.Safe(e)}");
        }
    }

    // ---------- Writing and reading ----------

    /// <summary>The log of the ship this frame hangs in, or of the ship you were in last. Null when there is none.</summary>
    public static LogBook BookFor(PictureFrame frame)
    {
        SubRoot place = frame ? frame.GetComponentInParent<SubRoot>() : null;
        return (place && place.isCyclops && NitroxBridge.TryGetId(place.gameObject, out Guid id)
            ? Books.Find(book => book.Ship == id && book.IsHere) : null) ?? _book;
    }

    private static void Write(LogBook book, Deed kind, int value, string what = "", string place = "", params string[] names)
    {
        var entry = new LogBook.Entry(_seconds, Today(), kind, value, what, place, names);
        if (!book.HasRoomFor(entry) || !book.Add(entry))
        {
            return;
        }
        book.News.Add(entry);
        SaveSoon();
        Say(entry);
    }

    // When a session ends, the world is gone before the last fires are written down.
    private static int Today() => DayNightCycle.main ? PhotoWall.Day() : _day;

    // Whoever's game notices something first writes it down, and then the others don't any more. So this is also called for
    // what they hear.
    private static void Say(LogBook.Entry entry)
    {
        if (Said.Next(entry.Kind, Time.unscaledTime))
        {
            GameMessages.Show("Ship's log: " + LogWords.Text(entry), logged: "There is something new in the ship's log.");
        }
    }

    private static string Place() => LogWords.PlaceOf(Player.main.GetBiomeString());

    // The game only knows the region you are in yourself.
    private static string PlaceOfShip() =>
        (_ship.transform.position - Player.main.transform.position).sqrMagnitude < InSight * InSight ? Place() : "";

    /// <summary>The names of everyone aboard, or none when there are too many to name.</summary>
    private static string[] Crew(SubRoot ship)
    {
        var names = new List<string> { NitroxBridge.MyName() };
        NitroxBridge.RemotePlayerIds(Friends);
        foreach (ushort id in Friends)
        {
            object friend = NitroxBridge.FindRemote(id);
            if (NitroxBridge.SubRootOf(friend) == ship)
            {
                names.Add(NitroxBridge.NameOf(friend, id));
            }
        }
        return names.Count > LogBook.MostNames ? new string[0] : names.ToArray();
    }

    // ---------- The others ----------

    // Only noted here: it is raised while a message is being read. Whoever left and is back may have switched his log off.
    private static void SomeoneCame()
    {
        _someoneNew = true;
        Writers.IntersectWith(PeerMail.Readers); // He isn't among them yet, and his first mail for the log comes later.
    }

    // Whether one of these players is here and keeps a log. Having HundoBuddy isn't enough: the log can be switched off.
    private static bool SomeoneElseWrites(Predicate<ushort> which) =>
        PeerMail.Readers.Exists(id => which(id) && Writers.Contains(id));

    private static void TellOthers(float now)
    {
        if (_someoneNew)
        {
            _someoneNew = false;
            foreach (LogBook book in Books)
            {
                book.TellAll |= book.IsHere;
            }
        }
        if (_totalsGrew)
        {
            _totalsGrew = false;
            _tellTotalsAt = Math.Min(_tellTotalsAt, now + TotalsEvery);
        }
        bool isTime = now >= _tellTotalsAt;
        foreach (LogBook book in Books)
        {
            if (!book.IsHere)
            {
                continue;
            }
            if (!PeerMail.CanSend)
            {
                book.News.Clear(); // Whoever comes gets everything.
            }
            else if (book.TellAll)
            {
                if (PeerMail.Send(PeerMail.Log, book.ToMail(null, book.Ask)))
                {
                    book.TellAll = book.Ask = false;
                    book.News.Clear();
                }
            }
            else if ((book.News.Count > 0 || (isTime && book == _book))
                     && PeerMail.Send(PeerMail.Log, book.ToMail(book.News, false)))
            {
                book.News.Clear();
            }
        }
        if (isTime)
        {
            _tellTotalsAt = float.PositiveInfinity;
        }
    }

    private static void Heard(ushort sender, string text)
    {
        Writers.Add(sender); // Also while you are still loading. There may be no other mail for a while.
        if (!IsOn || !ShipHome.InSession || !LogBook.TryReadMail(text, out LogBook heard, out bool ask))
        {
            return;
        }
        Join(); // A mail can be faster than the end of the loading screen.
        LogBook book = Books.Find(one => one.Ship == heard.Ship && one.IsHere);
        if (book == null && !IsShipHere(heard.Ship))
        {
            return; // Not built yet in this game. You ask for its log when you come aboard.
        }
        book ??= BookOf(heard.Ship);
        if (book.Merge(heard))
        {
            SaveSoon();
            foreach (LogBook.Entry entry in book.Shown)
            {
                if (Math.Abs(PhotoWall.WorldSeconds() - entry.Since) < NewsFor)
                {
                    Say(entry);
                }
            }
        }
        // Said to everyone, but only once: an answer never asks for another one.
        book.TellAll |= ask && book.KnowsMoreThan(heard);
    }

    // ---------- The file ----------

    private static long Clock() => DateTimeOffset.UtcNow.ToUnixTimeSeconds();

    private static void MarkAsPlayed()
    {
        _book.PlayedTo = _seconds;
        _book.PlayedAt = Clock();
    }

    private static List<LogBook> Load()
    {
        try
        {
            return File.Exists(FilePath) ? LogBook.FromFile(File.ReadAllText(FilePath)) : new List<LogBook>();
        }
        catch (Exception e)
        {
            Plugin.LogOnce("log-load", $"Couldn't read the ship's log, so it starts afresh: {PeerMail.Safe(e)}");
            return new List<LogBook>();
        }
    }

    private static void SaveSoon()
    {
        if (float.IsPositiveInfinity(_saveAt))
        {
            _saveAt = Time.unscaledTime + SaveAfter;
        }
    }

    private static bool HasToSave => _book != null || !float.IsPositiveInfinity(_saveAt);

    // Also notes that you played until now. Without that, what is new in the log would be from after you left, and the next
    // evening would begin with "While you were away" and something you did yourself.
    private static string ToFile()
    {
        _saveAt = float.PositiveInfinity;
        if (_book != null)
        {
            MarkAsPlayed();
        }
        return LogBook.ToFile(Books.FindAll(book => book.IsWorthKeeping));
    }

    /// <summary>
    /// The game closes, through the menu or with Alt+F4. Nitrox doesn't end the session before that, so there is no Reset.
    /// Written at once, because another thread might not get to the end of it any more. Whoever writes something down only
    /// because the game closes has to call it once more.
    /// </summary>
    public static void SaveNow()
    {
        try
        {
            FinishFires();
            if (HasToSave)
            {
                HomeMemory.Save(FilePath, ToFile());
            }
        }
        catch (Exception e)
        {
            Plugin.LogOnce("log-save", $"Couldn't save the ship's log when the game closed: {e.GetType().Name}");
        }
    }

    // On another thread: writing a file can take longer than a frame may in VR.
    private static void Save()
    {
        string text = ToFile(), path = FilePath;
        ThreadPool.QueueUserWorkItem(_ =>
        {
            try
            {
                HomeMemory.Save(path, text);
            }
            catch (Exception e)
            {
                _saveProblem = e.GetType().Name;
            }
        });
    }
}
