using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Beds work again, and the night passes when everyone sleeps.
///
/// The game speeds up the time while you sleep and wakes you when enough of it has passed. With Nitrox the server keeps
/// the time, so none passed, and the end never came: the picture stayed black until the server's next word about the
/// time, up to a minute later. No player could make the night pass.
///
/// Now you wake after a few seconds. And when everyone in the session lies in bed, the time really skips, with Nitrox's
/// own "time" command. The server only takes that from someone with the right to it, which whoever plays on the PC with
/// the server has. Until then you lie with your eyes open, and walking gets you up.
///
/// In VR the bed laid your view on its side with you. There you now just stay where you are.
/// </summary>
internal static class SleepTogether
{
    private enum Stage { None, Waiting, Asleep, Rising }

    internal enum Crew { AllInBed, SomeUp, SomeSilent }

    /// <summary>What another player's HundoBuddy said last.</summary>
    internal readonly struct Word
    {
        public readonly bool Lying, MayChangeTime;
        public readonly float At;

        public Word(byte data, float at)
        {
            Lying = (data & LyingFlag) != 0;
            MayChangeTime = (data & RightFlag) != 0;
            At = at;
        }
    }

    private const byte LyingFlag = 1, RightFlag = 2, AskFlag = 4;
    private const float Hold = 1000f;          // Any number does. Time runs at its usual speed.
    private const float Nap = 5f;              // As long as the game's own sleep.
    private const float FadeTime = 1.5f;
    private const float DarkAfterSkip = 1f;
    private const float SkipWithin = 8f;
    private const float AnswerWithin = 4f;
    private const float FirstNoteAfter = 1f;
    private const float RepeatEvery = 3f, StaleAfter = 12f;
    private const float GiveUpAfter = 180f;
    private const float LookEvery = 0.25f;
    private const float LeastSkip = 60f;
    private const float NoteEvery = 30f;

    private static readonly MethodInfo Exit = AccessTools.Method(typeof(Bed), "ExitInUseMode");
    private static readonly MethodInfo ResetAnimation = AccessTools.Method(typeof(Bed), "ResetAnimParams");
    private static readonly Dictionary<ushort, Word> Heard = new();
    private static readonly List<ushort> Roster = new(), Missing = new();

    private static ConfigEntry<bool> _enabled;
    private static Stage _stage;
    private static Bed _bed;
    private static Player _player;
    private static string _lyingAnimation;
    private static float _since, _stageSince, _nextWord, _nextLook, _silentSince, _nextNote;
    private static float _sleptBefore, _tickedAt = float.NegativeInfinity;
    private static double _lastTime;
    private static bool _together, _skipAsked, _slept, _stickRested, _silent, _saidWhySilent;
    private static string _waitingFor;

    private static bool InBed => _stage == Stage.Waiting || (_stage == Stage.Asleep && _together);

    public static void Bind(ConfigFile config) =>
        _enabled = config.Bind("Cyclops", "SleepTogether", true,
            "When everyone in the session lies in bed, the time skips ahead: at night to noon, during the day to midnight. "
            + "Everyone needs HundoBuddy for it, and one of you must be allowed to change the time, which the host is.");

    public static void Register()
    {
        Hooks.Add(Hooks.Game, "Bed", "EnterInUseMode", typeof(SleepTogether), postfix: nameof(EnterInUseMode_Postfix));
        Hooks.Add(Hooks.Game, "Bed", "Update", typeof(SleepTogether), prefix: nameof(Update_Prefix));
        Hooks.Add(Hooks.Game, "Bed", "LateUpdate", typeof(SleepTogether), prefix: nameof(LateUpdate_Prefix));
        Hooks.Add(Hooks.Game, "Bed", "ExitInUseMode", typeof(SleepTogether),
            prefix: nameof(ExitInUseMode_Prefix), postfix: nameof(ExitInUseMode_Postfix));
        PeerEvents.Listen(PeerEvents.InBed, Received);
    }

    // ---------- The bed ----------

    // Postfix on Bed.EnterInUseMode(player): you lie down, and the picture starts to fade. A Nitrox that can do this
    // itself skips the original, and then this stays out of its way.
    public static void EnterInUseMode_Postfix(Bed __instance, Player __0, bool __runOriginal)
    {
        if (!__runOriginal || _stage != Stage.None || !ShipHome.InSession || !__0)
        {
            return;
        }
        if (Time.unscaledTime - _tickedAt > 1f)
        {
            return; // Turned off after errors. Nothing here would get you up again, so the bed is left to the game.
        }
        try
        {
            LieDown(__instance, __0);
        }
        catch (Exception e)
        {
            Plugin.LogOnce("sleep-lie", $"Couldn't look after someone in bed: {e}");
            LetGo();
        }
    }

    // Prefix on Bed.Update, which gets you up as soon as the time no longer runs fast. The server's word about the time
    // ends that, once a minute, so it is started again for as long as you should stay in bed.
    public static void Update_Prefix(Bed __instance)
    {
        if ((_stage == Stage.Waiting || _stage == Stage.Asleep) && ReferenceEquals(__instance, _bed)
            && !DayNightCycle.main.IsInSkipTimeMode())
        {
            HoldTime();
        }
    }

    // Prefix on Bed.LateUpdate, which puts you where the lying figure's head is, on its side. Not in VR.
    public static bool LateUpdate_Prefix(Bed __instance) =>
        _stage == Stage.None || !ReferenceEquals(__instance, _bed) || !GameOptions.GetVrAnimationMode();

    // Prefix on Bed.ExitInUseMode(player, skipCinematics). In VR you never left your place, so there is no way back either.
    public static void ExitInUseMode_Prefix(Bed __instance, ref bool __1)
    {
        if (_stage != Stage.None && ReferenceEquals(__instance, _bed))
        {
            __1 |= GameOptions.GetVrAnimationMode();
        }
    }

    // Postfix on Bed.ExitInUseMode: you got up, by yourself, by dying, or because the ship is under water.
    public static void ExitInUseMode_Postfix(Bed __instance, Player __0)
    {
        if (_stage == Stage.None || !ReferenceEquals(__instance, _bed))
        {
            return;
        }
        bool wasInBed = InBed;
        _stage = Stage.None;
        _bed = null;
        try
        {
            if (!_slept)
            {
                __0.timeLastSleep = _sleptBefore; // No time passed, so you may lie down again.
            }
            if (GameOptions.GetVrAnimationMode())
            {
                __0.cinematicModeActive = false;
                ResetAnimation?.Invoke(__instance, new object[] { __0.playerAnimator });
            }
            if (wasInBed || _together)
            {
                Say(ask: false);
            }
        }
        catch (Exception e)
        {
            Plugin.LogOnce("sleep-up", $"Couldn't tidy up after someone got out of bed: {e}");
        }
    }

    private static void LieDown(Bed bed, Player player)
    {
        float now = Time.unscaledTime;
        _bed = bed;
        _player = player;
        _lyingAnimation = bed.cinematicController ? bed.cinematicController.playerViewAnimationName : null;
        _since = _silentSince = now;
        _sleptBefore = player.timeLastSleep;
        _lastTime = DayNightCycle.main.timePassed;
        _slept = _stickRested = false;
        _waitingFor = null;
        HoldTime();
        if (GameOptions.GetVrAnimationMode())
        {
            // The game has just handed the way you face from the camera to your body. Aboard, Nitrox turns your body to the
            // ship every frame, so the view would swing round to the bow. The camera takes it back before that happens.
            MainCameraControl.main.cinematicMode = false;
            ResetAnimation?.Invoke(bed, new object[] { player.playerAnimator }); // Your body stays on its feet, like you.
        }

        NitroxBridge.RemotePlayerIds(Roster);
        if (!_enabled.Value || Roster.Count == 0)
        {
            FallAsleep(together: _enabled.Value);
        }
        else if (!HandSync.AnyPeer)
        {
            Missing.Clear();
            Missing.AddRange(Roster);
            NapInstead();
        }
        else
        {
            Wait();
        }
    }

    private static void HoldTime()
    {
        DayNightCycle.main.StopSkipTimeMode();
        DayNightCycle.main.SkipTime(Hold, Hold);
    }

    private static void Wait()
    {
        Enter(Stage.Waiting);
        _together = true;
        uGUI_PlayerSleep.main.StopSleepScreen();
        Say(ask: true);
    }

    private static void FallAsleep(bool together)
    {
        Enter(Stage.Asleep);
        _together = together;
        _skipAsked = _slept = false;
        uGUI_PlayerSleep.main.StartSleepScreen();
    }

    /// <summary>Someone here can't take part, so this is only a short rest.</summary>
    private static void NapInstead()
    {
        if (!_saidWhySilent)
        {
            _saidWhySilent = true;
            GameMessages.Show($"The time stays as it is: no answer from {Names(Missing)}'s HundoBuddy.",
                logged: "The time stays as it is: not everyone's HundoBuddy answers.");
        }
        FallAsleep(together: false);
    }

    private static void GetUp()
    {
        Enter(Stage.Rising);
        DayNightCycle.main.StopSkipTimeMode(); // Bed.Update sees that and does the rest.
    }

    private static void Enter(Stage stage)
    {
        _stage = stage;
        _stageSince = Time.unscaledTime;
        _nextLook = 0f;
    }

    // ---------- Every frame ----------

    public static void Tick()
    {
        _tickedAt = Time.unscaledTime;
        if (_stage == Stage.None)
        {
            return;
        }
        // Someone can take the bed apart, or the ship can be lost, with you in it. The game would leave you lying.
        if (!_bed || !_bed.isActiveAndEnabled || !_player)
        {
            LetGo();
            return;
        }
        float now = Time.unscaledTime;
        double time = DayNightCycle.main.timePassed;
        bool skipped = time - _lastTime > LeastSkip + Time.unscaledDeltaTime;
        _lastTime = time;
        if (InBed && now >= _nextWord)
        {
            Say(ask: _silent);
        }
        switch (_stage)
        {
            case Stage.Waiting:
                TickWaiting(now);
                break;
            case Stage.Asleep:
                TickAsleep(now, time, skipped);
                break;
            case Stage.Rising when now - _stageSince > 1f:
                LetGo();
                break;
        }
    }

    private static void TickWaiting(float now)
    {
        if (WantsUp(now))
        {
            GetUp();
            return;
        }
        if (now < _nextLook)
        {
            return;
        }
        _nextLook = now + LookEvery;
        if (now - _since > GiveUpAfter)
        {
            GameMessages.Show("Nobody else came to bed, so you got up. You can lie down again at any time.");
            GetUp();
            return;
        }
        switch (Look(now))
        {
            case Crew.AllInBed:
                FallAsleep(together: true);
                break;
            case Crew.SomeSilent when now - _silentSince > AnswerWithin:
                NapInstead();
                Say(ask: false); // Those who did answer needn't wait for you.
                break;
            case Crew.SomeUp when now - _stageSince > FirstNoteAfter:
                string names = Names(Missing);
                if (names != _waitingFor)
                {
                    _waitingFor = names;
                    GameMessages.Show($"Waiting for {names} to go to bed too. Walk to get up.",
                        logged: "Waiting for the others to go to bed too.");
                }
                break;
        }
    }

    private static void TickAsleep(float now, double time, bool skipped)
    {
        float asleep = now - _stageSince;
        if (skipped && !_slept)
        {
            _slept = true;
            _stageSince = now;
            if (_together)
            {
                ShipsLog.YouSlept();
                GoodNight.YouSlept();
            }
        }
        else if (_slept)
        {
            if (asleep > DarkAfterSkip)
            {
                GetUp();
            }
        }
        else if (!_together)
        {
            if (asleep > Nap)
            {
                GetUp();
            }
        }
        else if (now >= _nextLook)
        {
            _nextLook = now + LookEvery;
            TickTogether(now, time, asleep);
        }
    }

    private static void TickTogether(float now, double time, float asleep)
    {
        if (!_skipAsked && Look(now) != Crew.AllInBed)
        {
            Wait(); // Someone got up again at the last moment.
            return;
        }
        if (!NitroxBridge.InSession(out ushort me))
        {
            return;
        }
        int who = WhoSkips(me, NitroxBridge.MayChangeTime(), Roster, Heard);
        if (!_skipAsked && who == me && asleep > FadeTime)
        {
            _skipAsked = true;
            NitroxBridge.SendServerCommand(Command(time));
        }
        if (asleep > (who < 0 ? Nap : SkipWithin))
        {
            GameMessages.Show(who < 0
                ? "The time stays as it is: nobody here is allowed to change it on this server."
                : "The time stays as it is: the server didn't change it.");
            GetUp();
        }
    }

    /// <summary>Walking gets you up. Not while you type, and not if you were still walking when you lay down.</summary>
    private static bool WantsUp(float now)
    {
        if (HelmControls.Typing())
        {
            return false;
        }
        bool walking = GameInput.GetVector2(GameInput.Button.Move).sqrMagnitude > 0.25f;
        _stickRested |= !walking;
        return walking && _stickRested && now - _since > 0.5f;
    }

    // ---------- The others ----------

    private static void Say(bool ask)
    {
        _nextWord = Time.unscaledTime + RepeatEvery;
        byte data = (byte)((InBed ? LyingFlag : 0) | (NitroxBridge.MayChangeTime() ? RightFlag : 0) | (ask ? AskFlag : 0));
        PeerEvents.Send(PeerEvents.InBed, data, Vector3.zero, Quaternion.identity);
    }

    private static void Received(ushort sender, byte data, Vector3 position, Quaternion rotation)
    {
        if (!_enabled.Value)
        {
            return; // Without an answer the others know not to wait.
        }
        float now = Time.unscaledTime;
        bool wasLying = Heard.TryGetValue(sender, out Word last) && IsLying(last, now);
        var word = new Word(data, now);
        Heard[sender] = word;
        if ((data & AskFlag) != 0)
        {
            Say(ask: false);
        }
        if (word.Lying && !wasLying && _stage == Stage.None && now >= _nextNote)
        {
            _nextNote = now + NoteEvery;
            string name = NitroxBridge.NameOf(NitroxBridge.FindRemote(sender), sender);
            GameMessages.Show($"{name} is in bed. Once everyone is, the time skips ahead.",
                logged: "Another player is in bed.");
        }
    }

    private static Crew Look(float now)
    {
        NitroxBridge.RemotePlayerIds(Roster);
        Crew crew = Judge(Roster, Heard, now, Missing);
        _silent = crew == Crew.SomeSilent;
        if (!_silent)
        {
            _silentSince = now;
        }
        return crew;
    }

    /// <summary>Whether all the others lie in bed. If not, missing holds those who don't, or who never answered.</summary>
    internal static Crew Judge(List<ushort> roster, Dictionary<ushort, Word> heard, float now, List<ushort> missing)
    {
        missing.Clear();
        foreach (ushort id in roster)
        {
            if (!heard.ContainsKey(id))
            {
                missing.Add(id);
            }
        }
        if (missing.Count > 0)
        {
            return Crew.SomeSilent;
        }
        foreach (ushort id in roster)
        {
            if (!IsLying(heard[id], now))
            {
                missing.Add(id);
            }
        }
        return missing.Count > 0 ? Crew.SomeUp : Crew.AllInBed;
    }

    /// <summary>Whoever lies in bed says so every few seconds. Someone who stopped has a game that no longer takes part.</summary>
    private static bool IsLying(Word word, float now) => word.Lying && now - word.At < StaleAfter;

    /// <summary>
    /// The one player who asks the server, so that it isn't asked twice: the lowest number with the right to.
    /// -1 when nobody has it.
    /// </summary>
    internal static int WhoSkips(ushort me, bool iMay, List<ushort> roster, Dictionary<ushort, Word> heard)
    {
        int who = iMay ? me : -1;
        foreach (ushort id in roster)
        {
            if (heard.TryGetValue(id, out Word word) && word.MayChangeTime && (who < 0 || id < who))
            {
                who = id;
            }
        }
        return who;
    }

    /// <summary>
    /// Nitrox's command for a good sleep. A day has 1200 seconds and starts at midnight. "day" goes to noon of the next
    /// day, "night" to the next midnight, and "skip" to the next noon or midnight. Each of these passes at least 5 minutes.
    /// </summary>
    internal static string Command(double time)
    {
        double ofDay = time % 1200.0;
        return ofDay >= 900.0 ? "time day" : ofDay < 300.0 ? "time skip" : "time night";
    }

    /// <summary>"Ann", "Ann and Ben" or "Ann, Ben and Cem".</summary>
    internal static string Joined(IReadOnlyList<string> names)
    {
        string text = names.Count > 0 ? names[0] : "";
        for (int i = 1; i < names.Count; i++)
        {
            text += (i == names.Count - 1 ? " and " : ", ") + names[i];
        }
        return text;
    }

    private static string Names(List<ushort> ids) => Joined(ids.ConvertAll(id => NitroxBridge.NameOf(NitroxBridge.FindRemote(id), id)));

    // ---------- Never leave anyone in the dark ----------

    public static void Reset()
    {
        LetGo();
        Heard.Clear();
        _saidWhySilent = false;
        _nextNote = 0f;
    }

    /// <summary>Gets you up at once, whatever is left of the bed.</summary>
    private static void LetGo()
    {
        if (_stage == Stage.None)
        {
            return;
        }
        if (_bed && _player && Exit != null)
        {
            try
            {
                Exit.Invoke(_bed, new object[] { _player, true }); // Ends in ExitInUseMode_Postfix.
                _player.cinematicModeActive = false;
            }
            catch (Exception e)
            {
                Plugin.LogOnce("sleep-exit", $"The game couldn't get someone out of bed, so HundoBuddy does it: {e}");
            }
        }
        if (_stage != Stage.None)
        {
            _stage = Stage.None;
            _bed = null;
            if (DayNightCycle.main)
            {
                DayNightCycle.main.StopSkipTimeMode();
            }
            if (uGUI_PlayerSleep.main)
            {
                uGUI_PlayerSleep.main.StopSleepScreen();
            }
            if (_player)
            {
                _player.UnfreezeStats();
                _player.cinematicModeActive = false;
                if (!string.IsNullOrEmpty(_lyingAnimation))
                {
                    SafeAnimator.SetBool(_player.playerAnimator, _lyingAnimation, false);
                }
                Say(ask: false);
            }
        }
        _player = null;
    }
}
