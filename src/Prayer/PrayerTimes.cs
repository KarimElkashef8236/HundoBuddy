using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using BepInEx.Configuration;
using HundoBuddy.Halls;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.XR;

namespace HundoBuddy.Prayers;

/// <summary>
/// Tells a player who prays when it is time to.
///
/// Once, at a quiet moment aboard, it asks whether you are Muslim. After a No it never comes back. After a Yes it finds
/// out in which city you are, shows you today's times there, and asks whether that is right. From then on the times are
/// looked up once a day, and when one of them has come, you read it in front of your eyes and hear a soft tone.
///
/// All of it is about you alone: each PC goes by its own clock and its own city, no other player is told anything, and
/// neither your answer nor your city is ever written to the log, which people send around when something is wrong.
/// </summary>
internal static class PrayerTimes
{
    private const string Section = "Prayer", FileName = "prayer.json";
    private const float LookEvery = 1f, Fade = 0.8f;

    // Seconds. Not constants, so they can be tried out while the game runs.
    private static float _calmFor = 20f, _shownFor = 15f, _settles = 5f;
    private const float SoonCalm = 3f, SoundWait = 10f;

    private static readonly RescueText Notice = new(140f, 46f); // Under the depth, above the middle.
    private static readonly Stack<IEnumerator> Talk = new(); // What you are being asked, step by step.

    private static ConfigEntry<RemindMe> _remind;
    private static ConfigEntry<PrayerWay> _way;
    private static ConfigEntry<AsrTime> _asr;

    private static PrayerBook _book;
    private static PrayerKeeper _keeper;
    private static Func<string, IPrayerAnswer> _web = address => new PrayerWeb(address);
    private static IPrayerAnswer _asked;

    private static string _words;                       // In front of your eyes, until
    private static float _shownAt, _calmSince = -1f, _nextLook;
    private static float _soundBy = -1f;                // Until then a prayer waits for its sound.
    private static bool _wasAsked, _saidNone;           // In this session.
    private static bool _isWanted;                      // You have just changed the setting.
    private static DateTime? _saidWrong;                // The day whose look at the times showed that the PC's clock is wrong.

    public static void Bind(ConfigFile config)
    {
        _remind = config.Bind(Section, "RemindMe", RemindMe.AskMe,
            "Tells you when it is time to pray, by your PC's clock and the times in your city. \"Ask me\" asks once more whether you want that and where you are, as soon as you have a quiet moment in a base, a Cyclops or a lifepod.");
        _way = config.Bind(Section, "WayOfCalculating", PrayerWay.Automatic,
            "Whose times count for Fajr and Isha, and with a few of them for Maghrib. Take the one that your mosque goes by.");
        _asr = config.Bind(Section, "Asr", AsrTime.Standard,
            "When Asr begins. The Hanafi school prays it later.");
        _remind.SettingChanged += (_, _) =>
        {
            _wasAsked = false;
            _calmFor = SoonCalm; // You have just asked for it.
            if (!_isAnswering)
            {
                _isWanted = true;
                Hush(); // Whatever was about to be asked, or looked up, has its answer.
            }
        };
        _way.SettingChanged += (_, _) => _keeper?.Wait(Time.realtimeSinceStartup + _settles); // You may go on to the next one.
        _asr.SettingChanged += (_, _) => _keeper?.Wait(Time.realtimeSinceStartup + _settles);
    }

    public static void Register() => Hooks.Add(Hooks.Game, "FPSInputModule", "DeselectGroup", typeof(PrayerTimes), prefix: nameof(Leave_Prefix));

    private static PrayerBook Book => _book ??= Load();

    private static PrayerKeeper Keeper => _keeper ??= new PrayerKeeper(Book, address => _web(address), Save);

    /// <summary>Called every frame.</summary>
    public static void Tick()
    {
        if (!Player.main || WaitScreen.IsWaiting || !NitroxBridge.InSession(out _))
        {
            Notice.Hide();
            return;
        }
        float now = Time.unscaledTime;
        if (Talk.Count > 0)
        {
            Go();
        }
        if (_remind.Value == RemindMe.Yes && _soundBy < 0f)
        {
            PrayerCall.Prepare();
            _soundBy = now + SoundWait;
        }
        if (_remind.Value == RemindMe.No)
        {
            _words = null;
            Notice.Hide();
            return;
        }
        Show(now);
        if (now < _nextLook)
        {
            return;
        }
        _nextLook = now + LookEvery;
        if (_remind.Value == RemindMe.Yes && Book.Place != null)
        {
            DateTimeOffset clock = PcClock.Now;
            Keeper.Tick(Time.realtimeSinceStartup, clock, _way.Value, _asr.Value);
            SayWhatIsWrong(clock);
            if (PrayerCall.IsReady || now > _soundBy)
            {
                Look(clock, now);
            }
        }
        if (Talk.Count == 0 && !_wasAsked)
        {
            Begin();
        }
    }

    /// <summary>The session is over.</summary>
    public static void Reset()
    {
        Hush();
        _isWanted = false;
        _wasAsked = _saidNone = _isAnswering = false;
        _calmSince = -1f;
        _words = null;
        Notice.Remove();
    }

    // ---------- Time to pray ----------

    private static void Look(DateTimeOffset clock, float now)
    {
        if (!Book.IsDue(clock, out PrayerDay day, out Prayer prayer) || !CanRead())
        {
            return;
        }
        Book.Told(day, prayer);
        Save();
        _words = Words(prayer, day.At(prayer), clock);
        _shownAt = now;
        PrayerCall.Play();
        Haptics.Buzz(Haptics.Hand.Both, 0.25f, 60f, 0.35f);
        Haptics.Buzz(Haptics.Hand.Both, 0.35f, 60f, 0.35f, 1.1f);
    }

    internal static string Words(Prayer prayer, DateTimeOffset began, DateTimeOffset clock) =>
        (clock - began).TotalMinutes < PrayerRules.JustNow
            ? $"It's time for {prayer}\n<size=65%>{PcClock.Text(began)}</size>"
            : $"It's {prayer} time\n<size=65%>It began at {PcClock.Text(began)}</size>";

    /// <summary>Not while you are dead, passed out, or have the headset off. It is said when you are back.</summary>
    private static bool CanRead() => MainCamera.camera && Player.main.IsAlive() && !Blackout.IsOut && !HeadsetOff.IsAway && !IsAsking;

    private static void Show(float now)
    {
        if (_words == null)
        {
            return;
        }
        if (BlackoutHelp.IsShown || ReaperHold.IsShown || Blackout.IsOut)
        {
            _shownAt = now; // That comes first. This comes back after it.
            Notice.Hide();
            return;
        }
        float at = now - _shownAt, left = _shownFor - at;
        if (left <= 0f)
        {
            _words = null;
            Notice.Hide();
            return;
        }
        Notice.Show(_words, new Color(0.9f, 1f, 0.93f, Mathf.Clamp01(Mathf.Min(at, left) / Fade)));
    }

    /// <summary>Once in a session, or once for each look at the times.</summary>
    private static void SayWhatIsWrong(DateTimeOffset clock)
    {
        if (Keeper.Ahead != TimeSpan.Zero && _saidWrong != Book.CheckedOn)
        {
            _saidWrong = Book.CheckedOn;
            Tell(PrayerWords.WrongClock(Keeper.Ahead));
        }
        if (_saidNone || Book.Has(clock.Date) || Keeper.IsAsking)
        {
            return;
        }
        if (Keeper.Fails > 0)
        {
            _saidNone = true;
            Tell("Couldn't get today's prayer times from the internet. HundoBuddy keeps trying.");
        }
        else if (Book.CheckedOn == clock.Date)
        {
            _saidNone = true;
            Tell("There are no prayer times for today: where you are, the sun hardly rises or sets now.");
        }
    }

    // ---------- What you are asked ----------

    private static string _question;                     // The last one.
    private static bool _isOver, _saidYes, _isDismissed; // The answer to it.
    private static bool _hasCancelled;                   // With B, or whatever else cancels in the game's menus.
    private static bool _isAnswering;                    // The setting changes because of it.
    private static string _typed;

    private const int LongestCity = 60;

    /// <summary>The game's window with a question is open.</summary>
    private static bool IsAsking => uGUI.main && uGUI.main.confirmation && uGUI.main.confirmation.focused;

    private static void Begin()
    {
        if (_remind.Value == RemindMe.AskMe)
        {
            Talk.Push(AskWhetherYouPray());
        }
        else if (Book.Place == null)
        {
            if (!_isWanted && Book.LeftOn == PcClock.Today)
            {
                return;
            }
            Talk.Push(AskWhereYouAre());
        }
        else if (Book.Ahead == 0 && Book.CheckedOn == PcClock.Today && ApartNow() is int apart && apart != Book.Apart)
        {
            if (apart == 0)
            {
                Book.Apart = 0; // You are back. The next journey is worth a question again.
                Save();
                return;
            }
            Talk.Push(AskWhetherYouMoved());
        }
        else
        {
            return;
        }
        _wasAsked = true;
        _isWanted = false;
        _calmSince = -1f;
    }

    /// <summary>Drops the conversation, and whatever was asked on the internet for it.</summary>
    private static void Hush()
    {
        Talk.Clear();
        _keeper?.Drop();
        PrayerWindow.Undress();
        if (IsOurs())
        {
            uGUI.main.confirmation.Deselect(); // Nobody listens to its answer any more.
        }
        _question = null;
        _asked?.Drop();
        _asked = null;
    }

    /// <summary>Goes on until something has to be waited for.</summary>
    private static void Go()
    {
        while (Talk.Count > 0)
        {
            IEnumerator step = Talk.Peek();
            bool goesOn;
            try
            {
                goesOn = step.MoveNext();
            }
            catch
            {
                Hush();
                throw; // Feature counts it.
            }
            if (!goesOn)
            {
                Talk.Pop();
            }
            else if (step.Current is IEnumerator inner)
            {
                Talk.Push(inner);
            }
            else
            {
                return;
            }
        }
    }

    private static IEnumerator AskWhetherYouPray()
    {
        yield return Ask(() => PrayerWords.Question);
        if (_isDismissed)
        {
            yield break; // Something else came in between. It wasn't an answer, so you are asked again the next time.
        }
        _isAnswering = true;
        _remind.Value = _saidYes ? RemindMe.Yes : RemindMe.No;
        _isAnswering = false;
        _wasAsked = true;
        if (_saidYes)
        {
            yield return AskWhereYouAre();
        }
        else
        {
            Tell("All right. You won't be asked again. Should you want it one day: Options, HundoBuddy, Prayer times.");
        }
    }

    private static IEnumerator AskWhetherYouMoved()
    {
        int apart = 0;
        yield return Ask(() =>
        {
            apart = ApartNow() ?? 0; // It may be another one than when this began to wait.
            return apart == 0 || apart == Book.Apart ? null : PrayerWords.Moved(Book.Place.Name, PcClock.Now, apart);
        });
        if (_isDismissed)
        {
            yield break;
        }
        if (_saidYes)
        {
            Book.Apart = apart;
            Save();
        }
        else
        {
            yield return AskWhereYouAre();
        }
    }

    private static IEnumerator AskWhereYouAre()
    {
        while (!IsCalm())
        {
            yield return null; // You may be stepping through the options, and not have meant Yes at all.
        }
        yield return Request(PrayerAnswers.Here);
        if (PrayerAnswers.ReadHere(_asked?.Text) is PrayerPlace here)
        {
            yield return AskWhether(here);
            if (_saidYes || _isDismissed)
            {
                yield break;
            }
        }
        while (true)
        {
            yield return AskForCity();
            if (_typed.Length == 0)
            {
                Leave("No city, so no reminders. You will be asked again another day.");
                yield break;
            }
            yield return Request(PrayerAnswers.City(_typed));
            List<PrayerPlace> cities = PrayerAnswers.ReadCities(_asked?.Text);
            if (cities == null)
            {
                Leave("Couldn't look for your city on the internet, so no reminders. You will be asked again another day.");
                yield break;
            }
            if (cities.Count == 0)
            {
                Tell($"There is no city called {ChatText.Literal(_typed)} on the list. Try the next larger one.");
            }
            var seen = new List<PrayerPlace>();
            foreach (PrayerPlace city in cities)
            {
                if (seen.Exists(city.IsNear))
                {
                    continue; // An old town within the city that you have just said no to.
                }
                seen.Add(city);
                yield return AskWhether(city);
                if (_saidYes || _isDismissed)
                {
                    yield break;
                }
            }
        }
    }

    /// <summary>You aren't in the city that was remembered, if there was one.</summary>
    private static void Leave(string why)
    {
        Book.Leave(PcClock.Today);
        Save();
        Tell(why);
    }

    /// <summary>Shows today's times there and asks whether that is where you are. With a Yes, they are kept.</summary>
    private static IEnumerator AskWhether(PrayerPlace place)
    {
        DateTime day = PcClock.Today;
        PrayerWay way = PrayerWays.For(_way.Value, place.Country);
        AsrTime asr = _asr.Value;
        yield return Request(PrayerAnswers.Times(place, day, way, asr));
        List<PrayerDay> days = PrayerAnswers.ReadTimes(_asked?.Text);
        DateTimeOffset? right = _asked?.Clock;
        DateTimeOffset then = PcClock.Now;
        int apart = 0;
        yield return Ask(() =>
        {
            DateTimeOffset now = PcClock.Now;
            apart = days == null ? 0 : (int)(PrayerRules.Apart(days, now, now.Offset)?.TotalMinutes ?? 0);
            return PrayerWords.Place(place.Name, days, now.Date, way, apart != 0);
        });
        if (!_saidYes)
        {
            yield break;
        }
        Book.Move(place);
        Book.Apart = apart;
        if (days != null)
        {
            Keeper.Take(day, way, asr, days, right, then);
        }
        Save();
        Tell("You will be told when it is time to pray." + (days != null && PrayerRules.Next(days, PcClock.Now, out PrayerDay on, out Prayer next)
            ? $" Next is {next} at {PcClock.Text(on.At(next))}." : ""));
    }

    // ---------- How you are asked ----------

    /// <summary>Asks with the game's own window, as soon as nothing else needs you.</summary>
    /// <param name="say">Worked out in that moment. Null: there is nothing to ask any more.</param>
    private static IEnumerator Ask(Func<string> say)
    {
        while (!IsCalm())
        {
            yield return null;
        }
        _isOver = _saidYes = _hasCancelled = false;
        _isDismissed = true;
        _question = say();
        if (_question == null)
        {
            yield break;
        }
        bool pressedNo = false;
        uGUI_SceneConfirmation window = uGUI.main.confirmation;
        uGUI_InputGroup before = Focused();
        UnityAction no = () => pressedNo = true;
        window.no.onClick.AddListener(no);
        PrayerWindow.Dress(window);
        window.Show(_question, yes =>
        {
            _isOver = true;
            _saidYes = yes;
        });
        // Something else of the game may need this window. Then its question stands there, and ours is never answered.
        while (!_isOver && IsOurs())
        {
            yield return null;
        }
        yield return null; // The game hears its button before this does.
        PrayerWindow.Undress();
        if (window)
        {
            window.no.onClick.RemoveListener(no);
        }
        // Esc, a right click and B are a No as well. When another menu took its place, nobody has answered. Nor in VR when you
        // pulled the trigger beside the window, which closes it too. On a monitor its background catches such clicks.
        uGUI_InputGroup after = Focused();
        _isDismissed = !_saidYes && !pressedNo && !_hasCancelled && (XRSettings.enabled || !_isOver || (after && after != before));
        _calmSince = Time.unscaledTime - _calmFor; // The next question may follow at once.
    }

    // Prefix on FPSInputModule.DeselectGroup, where all ways to cancel a window meet. A click beside it doesn't come by here.
    // By the time the window says that it is closed, the game has forgotten the button.
    public static void Leave_Prefix(uGUI_InputGroup __0) =>
        _hasCancelled |= __0 is uGUI_SceneConfirmation && GameInput.GetButtonDown(GameInput.Button.UICancel);

    /// <summary>Whether the game's window is open, and with our question.</summary>
    private static bool IsOurs() => _question != null && uGUI.main && uGUI.main.confirmation && uGUI.main.confirmation.selected
        && uGUI.main.confirmation.description.text == _question;

    private static uGUI_InputGroup Focused() => FPSInputModule.current ? FPSInputModule.current.lastGroup : null;

    private static IEnumerator AskForCity()
    {
        const string Question = "Which city are you in?";
        while (!IsCalm())
        {
            yield return null;
        }
        _typed = null;
        Action<string> answer = text => _typed = text ?? "";
        if (VrChat.Type(Question, answer))
        {
            while (_typed == null && VrChat.IsTypingFor(answer))
            {
                yield return null;
            }
            Clean();
            for (float until = Time.unscaledTime + VrChat.LateDone; _typed.Length > 0 && !VrChat.WasDone && Time.unscaledTime < until;)
            {
                yield return null;
            }
            if (_typed.Length > 0 && !VrChat.WasDone)
            {
                _calmSince = Time.unscaledTime - _calmFor;
                yield return Ask(() => $"Look for the city {ChatText.Literal(_typed)}?");
                if (!_saidYes)
                {
                    _typed = "";
                }
            }
        }
        else
        {
            uGUI_UserInput window = uGUI.main.userInput;
            window.RequestString(Question, "OK", "", LongestCity, text => _typed = text ?? "");
            do
            {
                yield return null;
            }
            while (_typed == null && window && window.selected);
            Clean();
        }
        _calmSince = Time.unscaledTime - _calmFor;
    }

    private static void Clean()
    {
        _typed = (_typed ?? "").Trim();
        if (_typed.Length > LongestCity)
        {
            _typed = _typed.Substring(0, LongestCity);
        }
    }

    private static IEnumerator Request(string address)
    {
        _asked?.Drop();
        _asked = _web(address);
        while (!_asked.IsDone)
        {
            yield return null;
        }
    }

    /// <summary>
    /// You have stood somewhere dry for a while, and nothing is in the way: no menu, PDA, ladder, helm, game at a table or
    /// trouble. The question takes the controls out of your hands, so it must not come up in front of a reaper.
    /// </summary>
    private static bool IsCalm()
    {
        Player player = Player.main;
        PDA pda = player.GetPDA();
        bool calm = player.IsAlive() && !Blackout.IsOut && !HeadsetOff.IsAway && HelmControls.HandsFree() && !HelmControls.Typing()
            && player.GetMode() == Player.Mode.Normal && !player.cinematicModeActive && !(pda && pda.isInUse) && !player.currentMountedVehicle
            && (player.currentSub ? !player.currentSub.isCyclops || WelcomeAboard.IsCalm(player.currentSub) : player.currentEscapePod && !IntroLifepodDirector.IsActive)
            && !player.IsUnderwater() && HallGames.Mine == HallKind.None && HallWatcher.Kind == HallKind.None && uGUI.main && uGUI.main.confirmation;
        if (!calm)
        {
            _calmSince = -1f;
            return false;
        }
        if (_calmSince < 0f)
        {
            _calmSince = Time.unscaledTime;
        }
        return Time.unscaledTime - _calmSince >= _calmFor;
    }

    /// <summary>Minutes between the PC's clock and the one on the wall where you said you are.</summary>
    private static int? ApartNow()
    {
        DateTimeOffset now = PcClock.Now;
        return (int?)PrayerRules.Apart(Book.Days, now, now.Offset)?.TotalMinutes;
    }

    /// <summary>In the game's message corner, and not in the log.</summary>
    private static void Tell(string text) => GameMessages.ShowUrgent(text);

    // ---------- The file ----------

    /// <summary>
    /// Not beside the settings, where the other files of HundoBuddy are: a plugin that many have (File Tree) writes the name
    /// of every file in there into the log, and this one only exists when you said yes.
    /// </summary>
    private static string _folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HundoBuddy");

    private static string FilePath => Path.Combine(_folder, FileName);

    private static PrayerBook Load()
    {
        try
        {
            return File.Exists(FilePath) ? PrayerBook.Read(File.ReadAllText(FilePath)) : new PrayerBook();
        }
        catch (Exception e)
        {
            Plugin.LogOnce("prayer-read", $"Couldn't read one of HundoBuddy's own files. {e.GetType().Name}");
            return new PrayerBook();
        }
    }

    private static void Save()
    {
        try
        {
            PrayerBook.Save(FilePath, Book.Write());
        }
        catch (Exception e)
        {
            Plugin.LogOnce("prayer-write", $"Couldn't write one of HundoBuddy's own files. {e.GetType().Name}");
        }
    }
}
