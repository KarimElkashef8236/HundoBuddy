using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// The pictures in the frames aboard, the same for everyone.
///
/// The game keeps only the file name of a screenshot in a frame, and Nitrox knows nothing about frames. So a friend saw
/// an empty one. Now, when you hang one of your pictures, HundoBuddy makes a small copy of it (PhotoPrints), writes down
/// that it hangs there (WallBook), and tells the others (PeerMail). They ask for the picture if they don't have it.
///
/// Your own picture is shown by the game as always. Only a friend's is put into the frame by HundoBuddy. The game leaves
/// it there, because it does nothing with a frame that has no file name.
///
/// The ship's log can hang in a frame too. That is written down and told in the same way, and LogPage shows it.
///
/// Private stays private: nothing is copied or told before you hang a picture in a frame yourself, with this version.
/// Only what hangs in a frame of the world you are in is told and given away, never what the file of another world says.
/// </summary>
internal static class PhotoWall
{
    private const float LookEvery = 1f, SaveAfter = 5f, AskAgainAfter = 60f;
    private const int MostMails = 3, MaxFailures = 5;

    /// <summary>A frame in this world.</summary>
    private sealed class Hung
    {
        public PictureFrame Frame;
        public Guid Id;
        public bool IsNamed;

        /// <summary>What HundoBuddy put into it: a friend's picture, the ship's log, or "".</summary>
        public string Shown = "";

        /// <summary>The others have to be told what hangs here, or asked.</summary>
        public bool Tell;

        /// <summary>A friend hung something new here, and you haven't been told yet.</summary>
        public bool IsNews;

        /// <summary>Who told us, so who to ask first.</summary>
        public ushort From;

        // What is said when you point at it. Made anew only when one of these changes.
        public string Words;
        public WallBook.Record WordsFor;
        public Look WordsLook;
    }

    internal enum Look { Nothing, Friends, Yours, OnlyYours, Coming, Log }

    /// <summary>A picture you hung, before there is a copy of it.</summary>
    private struct Order
    {
        public Guid Frame;
        public string File;
    }

    private static ConfigEntry<bool> _sharePictures;
    private static readonly Feature Taking = new("Taking a picture", TakePicture.Tick, TakePicture.Reset);
    private static readonly List<Hung> Frames = new();
    private static readonly List<Order> Orders = new(); // The first one is being made, if PhotoPrints is making one.
    private static readonly Queue<string> Mails = new();
    private static readonly List<string> ToGive = new();
    private static readonly List<string> Missing = new();
    private static readonly HashSet<string> Wanted = new();
    private static readonly StringBuilder Lines = new();
    private static readonly List<Hung> Told = new();
    private static Action<PictureFrame, Texture2D> _setTexture;
    private static WallBook _book;
    private static bool _tellAll, _untidy, _saidWhoSees, _wasShared;
    private static float _nextLook, _saveAt = float.PositiveInfinity, _askAt;
    private static string _giving;
    private static int _joinedAt = -1, _asked, _failures;
    private static volatile string _saveProblem;

    private static string FilePath => Path.Combine(BepInEx.Paths.ConfigPath, "HundoBuddy-wall.json");

    public static void Bind(ConfigFile config)
    {
        _sharePictures = config.Bind("Cyclops", "SharePictures", true,
            "A picture you hang in a picture frame is copied to your friend's PC and hangs there too, and theirs with you. "
            + "Pictures you don't hang up are never sent.");
        TakePicture.Bind(config);
    }

    public static void Register()
    {
        Hooks.Add(Hooks.Game, "PictureFrame", "OnHandHover", typeof(PhotoWall), postfix: nameof(OnHandHover_Postfix));
        Hooks.Add(Hooks.Game, "ScreenshotManager", "Delete", typeof(PhotoWall), postfix: nameof(Delete_Postfix));
        PeerMail.Listen(PeerMail.Wall, HeardWall);
        PeerMail.Listen(PeerMail.Want, HeardWant);
        PeerMail.Listen(PeerMail.Picture, HeardPicture);
        HandSync.PeerFound += () => _tellAll = true; // Only noted here: it is raised while a message is being read.
        TakePicture.Register();
    }

    public static void Tick()
    {
        Taking.Tick();
        PhotoPrints.Tick();
        if (Time.unscaledTime < _nextLook)
        {
            return;
        }
        _nextLook = Time.unscaledTime + LookEvery;
        if (ShipHome.InSession)
        {
            LookRound();
        }
        if (_saveProblem != null)
        {
            Plugin.LogOnce("wall-save",
                $"Couldn't write down which pictures hang in your frames, so they are forgotten when you quit: {_saveProblem}");
            _saveProblem = null;
        }
    }

    public static void Reset()
    {
        Taking.Reset();
        foreach (Hung hung in Frames)
        {
            if (hung.Frame)
            {
                TakeCopyDown(hung);
            }
        }
        Frames.Clear();
        Orders.Clear();
        Mails.Clear();
        ToGive.Clear();
        PhotoPrints.Reset();
        if (!float.IsPositiveInfinity(_saveAt))
        {
            Save();
        }
        _tellAll = _untidy = _saidWhoSees = false;
        _giving = null;
        _joinedAt = -1;
        _askAt = 0f;
        _asked = 0;
    }

    private static WallBook Book => _book ??= Load();

    // ---------- What happens at a frame. Called by PictureFrames ----------

    /// <summary>A finished frame is in the world, or was switched on again.</summary>
    public static void Appeared(PictureFrame frame)
    {
        if (Find(frame) == null)
        {
            Frames.Add(new Hung { Frame = frame });
        }
    }

    /// <summary>You chose one of your screenshots for a frame. The game shows it already.</summary>
    public static void YouHung(PictureFrame frame, Guid id, string file)
    {
        Hung hung = Find(frame);
        if (hung != null)
        {
            LogPage.Hide(frame);
            hung.Shown = ""; // The game put its own picture there.
            hung.IsNews = false;
        }
        if (!_sharePictures.Value)
        {
            NotThatOne(id);
            return;
        }
        int waiting = Orders.FindIndex(PhotoPrints.IsMaking ? 1 : 0, order => order.Frame == id);
        if (waiting >= 0)
        {
            Orders.RemoveAt(waiting);
        }
        Orders.Add(new Order { Frame = id, File = file });
    }

    private static void CopyMade(Order order, string name)
    {
        Orders.RemoveAt(0);
        // It took a moment. Perhaps another one hangs there by now, or none.
        bool stillHangs = _sharePictures.Value && HomeMemory.Mine.Pictures.Get(order.Frame) == order.File;
        if (stillHangs && name == null)
        {
            NotThatOne(order.Frame);
            GameMessages.Show("Your friend can't see this picture: no small copy of it could be made.");
        }
        else if (stillHangs)
        {
            Change(order.Frame, name, WorldSeconds());
            ShipsLog.YouHungPicture(Frames.Find(hung => hung.IsNamed && hung.Id == order.Frame)?.Frame);
            if (!_saidWhoSees)
            {
                _saidWhoSees = true;
                GameMessages.Show("Friends with HundoBuddy get a copy of this picture. You can turn that off with SharePictures.");
            }
        }
        _untidy = true;
    }

    /// <summary>You chose the ship's log for a frame, or nothing at all. That works without sharing pictures, too.</summary>
    public static void HangLog(PictureFrame frame, bool log)
    {
        if (!PictureFrames.TryGetId(frame, out Guid id))
        {
            return;
        }
        if (HomeMemory.Mine.Pictures.Remove(id)) // Also calls off a copy that is being made of it.
        {
            HomeMemory.Changed();
        }
        Empty(frame);
        Change(id, log ? WallBook.Log : "", WorldSeconds());
    }

    public static bool HasLog(PictureFrame frame) => Find(frame) is Hung hung && hung.Shown == WallBook.Log;

    public static bool HasPicture(PictureFrame frame) =>
        !string.IsNullOrEmpty(frame.fileName) || (Find(frame) is Hung hung && WallBook.IsPicture(hung.Shown));

    // Something hangs there now that isn't shared. The one of yours that hung there before is no longer up for the others.
    private static void NotThatOne(Guid frame)
    {
        if (Book.Get(frame) is WallBook.Record record && record.Own && record.What.Length > 0)
        {
            Change(frame, "", WorldSeconds());
        }
    }

    /// <summary>You changed what hangs in a frame.</summary>
    private static void Change(Guid frame, string picture, int now)
    {
        Book.Change(frame, picture, NitroxBridge.MyName(), Day(), now);
        SaveSoon();
        _untidy = true;
        foreach (Hung hung in Frames)
        {
            hung.Tell |= hung.IsNamed && hung.Id == frame;
        }
    }

    // Postfix on ScreenshotManager.Delete(fileName), which the gallery calls when you delete one of your screenshots. The
    // game then empties the frames it hangs in.
    public static void Delete_Postfix(string __0)
    {
        if (_failures > MaxFailures)
        {
            return;
        }
        try
        {
            if (ShipHome.InSession && !string.IsNullOrEmpty(__0) && !ScreenshotManager.HasScreenshotForFile(__0))
            {
                YouDeleted(__0);
            }
        }
        catch (Exception e)
        {
            Failed(e);
        }
    }

    // It disappears from your friend's wall and PC as well. Frames in other worlds are told about when you are there.
    private static void YouDeleted(string file)
    {
        HomeMemory.Shelf mine = HomeMemory.Mine.Pictures;
        for (int i = mine.Count - 1; i >= 0; i--)
        {
            Guid frame = mine.IdAt(i);
            if (mine.Get(frame) != file)
            {
                continue;
            }
            mine.Remove(frame);
            HomeMemory.Changed();
            if (Book.Get(frame) is WallBook.Record record && record.Own && record.What.Length > 0)
            {
                Change(frame, "", Frames.Exists(hung => hung.IsNamed && hung.Id == frame) ? WorldSeconds() : 0);
            }
        }
    }

    // ---------- Once a second ----------

    private static void LookRound()
    {
        if (_joinedAt < 0)
        {
            _joinedAt = WorldSeconds();
            _untidy = true;
        }
        bool sharing = _sharePictures.Value;
        if (sharing && !_wasShared)
        {
            _tellAll = true; // Switched on just now.
        }
        _wasShared = sharing;

        Missing.Clear();
        Wanted.Clear();
        for (int i = Frames.Count - 1; i >= 0; i--)
        {
            Hung hung = Frames[i];
            if (!hung.Frame)
            {
                Frames.RemoveAt(i);
                continue;
            }
            if (!hung.IsNamed)
            {
                if (!PictureFrames.TryGetId(hung.Frame, out hung.Id))
                {
                    continue; // Nitrox hasn't named it yet, or it belongs to Nitrox's invisible copy of a ship.
                }
                hung.IsNamed = true;
                hung.Tell = true;
                Book.Touch(hung.Id);
            }
            hung.Tell |= _tellAll;
            Arrange(hung, sharing);
        }
        if (_tellAll && _giving != null)
        {
            // Somebody came, perhaps back again, who missed the beginning of this one. It starts over, for everyone.
            PeerMail.Drop(PeerMail.Picture);
            ToGive.Remove(_giving);
            ToGive.Insert(0, _giving);
            _giving = null;
        }
        _tellAll = false;
        PhotoPrints.Keep(Wanted);

        if (sharing)
        {
            Tell();
            Ask();
        }
        else
        {
            Orders.RemoveRange(PhotoPrints.IsMaking ? 1 : 0, Orders.Count - (PhotoPrints.IsMaking ? 1 : 0));
            Mails.Clear();
            ToGive.Clear();
        }
        StopGiving(sharing);
        NextJob();
        if (Time.unscaledTime >= _saveAt)
        {
            Save();
        }
    }

    // Makes the frame look as it should: your own picture, a friend's, or none.
    private static void Arrange(Hung hung, bool sharing)
    {
        WallBook.Record record = Book.Get(hung.Id);
        // While a frame is being taken apart, or isn't finished, the game shows nothing of its own in it either.
        bool shows = hung.Frame.isActiveAndEnabled && record != null && !ShowsYours(hung.Id)
                     && (sharing || (record.Own && record.What == WallBook.Log));
        string wanted = shows ? record.What : "";
        if (wanted == WallBook.Log)
        {
            if (hung.Shown != wanted)
            {
                TakeCopyDown(hung);
                Empty(hung.Frame);
                hung.Shown = wanted;
                Announce(hung);
            }
            LogPage.Show(hung.Frame);
            return;
        }
        if (hung.Shown == WallBook.Log)
        {
            TakeCopyDown(hung);
        }
        if (wanted == hung.Shown)
        {
            Keep(wanted);
            return;
        }
        if (wanted.Length == 0)
        {
            TakeCopyDown(hung);
            return;
        }
        Keep(hung.Shown); // Stays until the new one is here.
        Keep(wanted);
        Texture2D picture = PhotoPrints.Get(wanted);
        if (picture)
        {
            Empty(hung.Frame);
            SetTexture(hung.Frame, picture);
            hung.Shown = wanted;
            Announce(hung);
        }
        else if (PhotoPrints.IsReady && !PhotoPrints.IsStored(wanted) && !Missing.Contains(wanted))
        {
            Missing.Add(wanted);
        }
    }

    private static void Keep(string picture)
    {
        if (picture.Length > 0)
        {
            Wanted.Add(picture);
        }
    }

    private static bool ShowsYours(Guid frame) =>
        HomeMemory.Mine.Pictures.Get(frame) is string file && ScreenshotManager.HasScreenshotForFile(file);

    private static void TakeCopyDown(Hung hung)
    {
        LogPage.Hide(hung.Frame);
        // With a file name in it, the game shows something of its own there.
        if (WallBook.IsPicture(hung.Shown) && string.IsNullOrEmpty(hung.Frame.fileName))
        {
            SetTexture(hung.Frame, null);
        }
        hung.Shown = "";
    }

    // The game must have nothing of its own in the frame, or it would put that back.
    private static void Empty(PictureFrame frame)
    {
        string old = frame.fileName;
        if (!string.IsNullOrEmpty(old))
        {
            frame.SelectImage(null);
            // The game only does this for a picture that is there. One that is still being loaded would be drawn over ours,
            // and cleared away again at the frame's next look.
            ScreenshotManager.RemoveRequest(old, frame);
        }
    }

    // The game's own way to put a picture into a frame, which also makes it fit. It is private.
    private static void SetTexture(PictureFrame frame, Texture2D picture)
    {
        _setTexture ??= AccessTools.MethodDelegate<Action<PictureFrame, Texture2D>>(
            AccessTools.Method(typeof(PictureFrame), "SetTexture"));
        if (frame.imageRenderer) // Gone first when the whole ship is being cleared away.
        {
            _setTexture(frame, picture);
        }
    }

    // The other thread does one thing at a time. What a friend waits for comes first.
    private static void NextJob()
    {
        if (!PhotoPrints.IsFree)
        {
            return;
        }
        if (Mails.Count > 0)
        {
            PhotoPrints.Accept(Mails.Dequeue(), new HashSet<string>(Missing), () => _askAt = 0f);
        }
        else if (Orders.Count > 0 && !PhotoPrints.IsMaking)
        {
            Order order = Orders[0];
            PhotoPrints.Make(order.File, name => CopyMade(order, name));
        }
        else if (ToGive.Count > 0 && !PeerMail.IsBusy && !TableTennis.IsPlaying && !PoolTable.IsPlaying) // A picture would hold up the ball.
        {
            string name = ToGive[0];
            ToGive.RemoveAt(0);
            PhotoPrints.ReadForMail(name, text =>
            {
                if (_sharePictures.Value && IsHanging(name) && PeerMail.Send(PeerMail.Picture, text))
                {
                    _giving = name;
                }
            });
        }
        else if (NextToLoad() is string next)
        {
            PhotoPrints.Load(next);
        }
        else if (_untidy)
        {
            _untidy = false;
            PhotoPrints.Tidy(Book.Pictures());
        }
    }

    private static string NextToLoad()
    {
        if (PhotoPrints.CanLoad)
        {
            foreach (string name in Wanted)
            {
                if (PhotoPrints.IsStored(name) && !PhotoPrints.Get(name))
                {
                    return name;
                }
            }
        }
        return null;
    }

    // ---------- Talking to the others ----------

    // A frame of which nothing is known is told about too, with the time 0. That is a question: whoever knows more answers.
    private static void Tell()
    {
        if (!PeerMail.CanSend)
        {
            return; // Until somebody can read it, it stays noted.
        }
        Lines.Clear();
        Told.Clear();
        foreach (Hung hung in Frames)
        {
            if (hung.Tell && hung.IsNamed && Told.Count < WallBook.Most) // The others follow a second later.
            {
                Told.Add(hung);
                Lines.Append(Lines.Length > 0 ? "\n" : "");
                Lines.Append(WallBook.Line(Book.Get(hung.Id) ?? new WallBook.Record { Frame = hung.Id }));
            }
        }
        if (Told.Count > 0 && PeerMail.Send(PeerMail.Wall, Lines.ToString()))
        {
            foreach (Hung hung in Told)
            {
                hung.Tell = false;
            }
        }
    }

    private static void HeardWall(ushort sender, string text)
    {
        if (!_sharePictures.Value || !ShipHome.InSession)
        {
            return;
        }
        foreach (string line in text.Split(new[] { '\n' }, WallBook.Most + 1))
        {
            // A frame can have been taken apart, or lost with its ship, since the last look round.
            if (WallBook.TryRead(line, out WallBook.Record heard)
                && Frames.Find(frame => frame.IsNamed && frame.Id == heard.Frame) is Hung hung && hung.Frame)
            {
                Hear(sender, hung, heard);
            }
        }
    }

    private static void Hear(ushort sender, Hung hung, WallBook.Record heard)
    {
        if (heard.Since < (Book.Get(hung.Id)?.Since ?? 0))
        {
            hung.Tell = true; // They missed something.
            return;
        }
        if (!Book.Hear(heard))
        {
            return;
        }
        SaveSoon();
        _untidy = true;
        _askAt = 0f;
        hung.From = sender;
        hung.IsNews = heard.What.Length > 0 && heard.Since > _joinedAt;
        if (IsBeingCopied(hung.Id))
        {
            return; // You hung something here a moment ago. That is newer, and they are told as soon as it is copied.
        }
        if (HomeMemory.Mine.Pictures.Remove(hung.Id))
        {
            HomeMemory.Changed();
        }
        if (heard.What.Length == 0)
        {
            Empty(hung.Frame);
        }
    }

    private static void Ask()
    {
        if (Missing.Count == 0 || Time.unscaledTime < _askAt || Mails.Count > 0 || !PeerMail.CanSend)
        {
            return;
        }
        Choose(_asked++, Missing.Count, PeerMail.Readers.Count, out int which, out int whom);
        string name = Missing[which];
        int first = PeerMail.Readers.IndexOf(Frames.Find(hung => hung.IsNamed && Book.What(hung.Id) == name)?.From ?? 0);
        ushort reader = PeerMail.Readers[(Math.Max(first, 0) + whom) % PeerMail.Readers.Count];
        PeerMail.Send(PeerMail.Want, reader + "|" + name);
        _askAt = Time.unscaledTime + AskAgainAfter;
    }

    /// <summary>
    /// Which picture to ask for, and whom, counted from the player who told us about it. Everyone is asked for every
    /// picture in turn, so one that nobody has doesn't stand in the way of the others.
    /// </summary>
    internal static void Choose(int asked, int pictures, int readers, out int which, out int whom)
    {
        which = asked % pictures;
        whom = asked / pictures % readers;
    }

    private static void HeardWant(ushort sender, string text)
    {
        if (_sharePictures.Value && NitroxBridge.InSession(out ushort me) && ReadWant(text, me, out string name) && IsHanging(name)
            && PhotoPrints.IsStored(name) && !ToGive.Contains(name) && !(PeerMail.IsBusy && _giving == name))
        {
            ToGive.Add(name);
        }
    }

    /// <summary>"player|picture". True when this player is meant.</summary>
    internal static bool ReadWant(string text, ushort me, out string name)
    {
        int bar = text.IndexOf('|');
        name = bar < 0 ? null : text.Substring(bar + 1);
        return bar > 0 && text.Substring(0, bar) == me.ToString() && WallBook.IsPicture(name);
    }

    /// <summary>Whether it hangs in a frame of this world right now. No other picture is ever given away.</summary>
    private static bool IsHanging(string name) => Frames.Exists(hung => hung.IsNamed && hung.Frame && Book.What(hung.Id) == name);

    // The one on its way was taken down, or you switched sharing off.
    private static void StopGiving(bool sharing)
    {
        if (_giving != null && (!PeerMail.IsBusy || !sharing || !IsHanging(_giving)))
        {
            PeerMail.Drop(PeerMail.Picture);
            _giving = null;
        }
    }

    private static void HeardPicture(ushort sender, string text)
    {
        if (_sharePictures.Value && ShipHome.InSession && Mails.Count < MostMails)
        {
            Mails.Enqueue(text);
        }
    }

    // ---------- Words ----------

    private static void Announce(Hung hung)
    {
        if (!hung.IsNews)
        {
            return;
        }
        hung.IsNews = false;
        SubRoot place = hung.Frame.GetComponentInParent<SubRoot>();
        string where = place && place.isCyclops ? " in the Cyclops." : ".";
        string what = hung.Shown == WallBook.Log ? "the ship's log on the wall" : "a picture";
        GameMessages.Show($"{Name(Book.Get(hung.Id))} hung {what}{where}", logged: $"A friend hung {what}{where}");
    }

    private static string Name(WallBook.Record record) => record.By.Length > 0 ? ChatText.Literal(record.By) : "Your friend";

    // Postfix on PictureFrame.OnHandHover, which runs every frame while you point at one. The game says "Set picture".
    public static void OnHandHover_Postfix(PictureFrame __instance)
    {
        if (_failures > MaxFailures || !ShipHome.InSession)
        {
            return;
        }
        try
        {
            if (__instance.enabled && Find(__instance) is Hung hung && hung.IsNamed && WordsOf(hung) is string words)
            {
                HandReticle.main.SetText(HandReticle.TextType.HandSubscript, words, false);
            }
        }
        catch (Exception e)
        {
            Failed(e);
        }
    }

    private static string WordsOf(Hung hung)
    {
        WallBook.Record record = Book.Get(hung.Id);
        Look look = LookOf(hung, record);
        if (look != hung.WordsLook || record != hung.WordsFor)
        {
            hung.WordsLook = look;
            hung.WordsFor = record;
            hung.Words = Words(look, record);
        }
        return hung.Words;
    }

    private static Look LookOf(Hung hung, WallBook.Record record)
    {
        if (!string.IsNullOrEmpty(hung.Frame.fileName))
        {
            return !_sharePictures.Value ? Look.Nothing
                : record != null && record.Own && record.What.Length > 0 ? Look.Yours
                : PeerMail.CanSend && !IsBeingCopied(hung.Id) && ShowsYours(hung.Id) ? Look.OnlyYours : Look.Nothing;
        }
        if (hung.Shown == WallBook.Log)
        {
            return record != null && ShipsLog.IsOn ? Look.Log : Look.Nothing;
        }
        bool hangs = record != null && WallBook.IsPicture(record.What);
        return hung.Shown.Length > 0 ? hangs && hung.Shown == record.What ? Look.Friends : Look.Nothing
            : hangs && _sharePictures.Value && PeerMail.CanSend ? Look.Coming : Look.Nothing;
    }

    internal static string Words(Look look, WallBook.Record record) => look switch
    {
        Look.Friends => $"Hung by {(record.Own ? "you" : Name(record))}, day {record.Day}",
        Look.Log => $"The ship's log, hung by {(record.Own ? "you" : Name(record))}",
        Look.Yours => $"Hung by you, day {record.Day}",
        Look.OnlyYours => "Only you see this one. Choose it again to share it.",
        Look.Coming => $"{Name(record)}'s picture is on its way",
        _ => null,
    };

    // ---------- Helpers ----------

    private static bool IsBeingCopied(Guid frame)
    {
        foreach (Order order in Orders)
        {
            if (order.Frame == frame)
            {
                return true;
            }
        }
        return false;
    }

    private static Hung Find(PictureFrame frame)
    {
        foreach (Hung hung in Frames)
        {
            if (ReferenceEquals(hung.Frame, frame))
            {
                return hung;
            }
        }
        return null;
    }

    internal static int WorldSeconds()
    {
        double now = NitroxBridge.SharedTime(out double shared) ? shared : DayNightCycle.main ? DayNightCycle.main.timePassedAsFloat : 0;
        return (int)Math.Max(1, Math.Min(now, int.MaxValue));
    }

    internal static int Day() => DayNightCycle.main ? (int)DayNightCycle.main.GetDay() + 1 : 0;

    private static void Failed(Exception e)
    {
        _failures++;
        Plugin.LogOnce("photo-wall",
            $"Something went wrong with the pictures in the frames; this turns itself off if it keeps happening. {PeerMail.Safe(e)}");
    }

    // ---------- The file ----------

    private static WallBook Load()
    {
        try
        {
            return File.Exists(FilePath) ? WallBook.FromText(File.ReadAllText(FilePath)) : new WallBook();
        }
        catch (Exception e)
        {
            Plugin.LogOnce("wall-load", $"Couldn't read which pictures hang in your frames, so that starts afresh: {PeerMail.Safe(e)}");
            return new WallBook();
        }
    }

    private static void SaveSoon()
    {
        if (float.IsPositiveInfinity(_saveAt))
        {
            _saveAt = Time.unscaledTime + SaveAfter;
        }
    }

    /// <summary>The game is closing. Other threads may not get to finish any more, so this one writes.</summary>
    public static void SaveNow()
    {
        if (!float.IsPositiveInfinity(_saveAt))
        {
            _saveAt = float.PositiveInfinity;
            HomeMemory.Save(FilePath, Book.ToText());
        }
    }

    // On another thread: writing a file can take longer than a frame may in VR.
    private static void Save()
    {
        _saveAt = float.PositiveInfinity;
        string text = Book.ToText(), path = FilePath;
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
