using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using HundoBuddy.Tennis;
using UnityEngine;
using UnityEngine.Scripting;
using UnityEngine.XR;

namespace HundoBuddy;

internal enum QuestProfileChoice { Auto, Off }

/// <summary>
/// Settings of the picture that let a Quest 3 keep its rate.
///
/// The game's best settings are made for one screen. A Quest 3 has two, and each of them is larger. One picture took the
/// graphics card 16 ms, where a headset at 120 Hz gives it 8, so every second one came late. This makes cheaper what is
/// hardly seen in a headset: far shadows, the finest things far away, the last tenth of sharpness.
///
/// All of it is only lent. The game's own file always gets what the player had, he has it back when this is switched off,
/// and whatever he changes himself in the options is his from then on (see QuestProfileValue). The size of the picture
/// goes on changing with what the graphics card needs (see QuestProfileScale), but only while nothing is to be seen.
/// </summary>
internal static class QuestProfile
{
    private const float NameEvery = 5f, ChangedFor = 1f; // Seconds.
    private const float MenuScale = 0.5f; // What SteamVR sets while its own menu is open.

    private static float _shadows = 35f, _shadowsInHall = 12f, _far = 2f, _collect = 1f, _longest = 0.1f;
    private static int _cascades = 2, _smoothing = 2, _loading = 3;

    private static readonly HookGuard Guard = new("the picture's settings for the Quest 3");

    private static readonly QuestProfileValue Scale = new("RenderScale",
        () => XRSettings.eyeTextureResolutionScale, v => XRSettings.eyeTextureResolutionScale = v);
    private static readonly QuestProfileValue Water = new("Water",
        () => (int)WaterSurface.GetQuality(), v => WaterSurface.SetQuality((WaterSurface.Quality)Mathf.RoundToInt(v)));
    private static readonly QuestProfileValue Smoothing = new("AntiAliasing",
        () => UwePostProcessingManager.GetAaQuality(), v => UwePostProcessingManager.SetAaQuality(Mathf.RoundToInt(v)));
    private static readonly QuestProfileValue Cascades = new("ShadowCascades",
        () => QualitySettings.shadowCascades, v => QualitySettings.shadowCascades = Mathf.RoundToInt(v));
    private static readonly QuestProfileValue Shadows = new("ShadowDistance",
        () => QualitySettings.shadowDistance, v => QualitySettings.shadowDistance = v);
    private static readonly QuestProfileValue Far = new("Detail",
        () => QualitySettings.lodBias, v => QualitySettings.lodBias = v);
    private static readonly QuestProfileValue Collect = new("GarbageSlice",
        () => GarbageCollector.incrementalTimeSliceNanoseconds / 1e6f, v => GarbageCollector.incrementalTimeSliceNanoseconds = (ulong)(v * 1e6f));
    private static readonly QuestProfileValue Longest = new("LongestStep",
        () => Time.maximumDeltaTime, v => Time.maximumDeltaTime = v);

    /// <summary>All of them, the scale first.</summary>
    internal static readonly QuestProfileValue[] Values = { Scale, Water, Smoothing, Cascades, Shadows, Far, Collect, Longest };

    private static readonly QuestProfileScale Steps = new();
    private static readonly HashSet<string> Left = new(); // What the player has changed himself.
    private static readonly float[] ChangedSince = new float[Values.Length];

    private static ConfigEntry<QuestProfileChoice> _choice;
    private static ConfigEntry<string> _left;
    private static float _nextName;
    private static bool _isQuest3, _isNameKnown, _wasOff;
    private static string _names;

    /// <summary>Whether the headset is a Quest 3 and its settings are in force.</summary>
    public static bool IsOn { get; private set; }

    public static void Bind(ConfigFile config)
    {
        _choice = config.Bind("Performance", "Quest3Profile", QuestProfileChoice.Auto,
            "Auto: with a Quest 3 the game draws a slightly smaller picture, shorter shadows and simpler water, so that it runs smoothly. "
            + "The picture's size follows your graphics card. What you change yourself in the game's options stays as you want it. "
            + "Off gives everything back.");
        _left = config.Bind("Performance", "Quest3ProfileLeaves", "",
            "Written by HundoBuddy: what you have changed yourself in the game's options, so that Quest3Profile leaves it alone. "
            + "Switch Quest3Profile off and on to start over.");
        Left.UnionWith(ReadLeft(_left.Value));
        FrameRateHint.Bind(config);
    }

    public static void Register()
    {
        QuestProfileFile.Register();
        Hooks.Add(Hooks.Game, "LargeWorldStreamer+Settings", "GetMaxFrameMs", typeof(QuestProfile), postfix: nameof(MaxFrame_Postfix));
        QuietCells.Register();
    }

    // Postfix on LargeWorldStreamer.Settings.GetMaxFrameMs, asked once a frame: how long the world may load in it.
    public static void MaxFrame_Postfix(ref int __result)
    {
        if (IsOn && __result > _loading && !WaitScreen.IsWaiting)
        {
            __result = _loading;
        }
    }

    /// <summary>Called every frame, in the main menu as well.</summary>
    public static void Tick()
    {
        if (Guard.On && GameSettings.IsReady)
        {
            try
            {
                Step();
            }
            catch (Exception e)
            {
                Guard.Failed(e);
                if (!Guard.On)
                {
                    GiveBack();
                }
            }
        }
        FrameRateLog.Tick();
    }

    /// <summary>The session has ended. The settings stay, because the headset does.</summary>
    public static void Reset() => FrameRateLog.Clear();

    private static void Step()
    {
        bool isOff = _choice.Value == QuestProfileChoice.Off;
        _wasOff |= isOff;
        if (isOff && Left.Count > 0)
        {
            Left.Clear();
            SaveLeft();
        }
        bool shouldBeOn = !isOff && XRSettings.enabled && IsQuest3();
        if (IsMenuOpen())
        {
            ChangedSince[0] = Time.unscaledTime; // It closes a moment before it puts the size back.
            return; // What is set now would be lost then.
        }
        if (shouldBeOn)
        {
            Keep();
        }
        else if (IsOn)
        {
            GiveBack();
            Plugin.Log.LogInfo("The Quest 3 profile is off. " + InForce());
        }
        QuestProfileWater.Tick();
    }

    // ---------- Taking and giving back ----------

    private static void Keep()
    {
        bool isNew = !IsOn, isWished = isNew && _wasOff; // Whoever has just switched it on wants to see what it does.
        IsOn = true;
        _wasOff = false;
        LookForChanges();
        for (int i = 1; i < Values.Length; i++)
        {
            if (!Values[i].IsOurs && !Left.Contains(Values[i].Name))
            {
                Values[i].Take(Most(Values[i]));
            }
        }
        if (!Shadows.WasChanged)
        {
            Shadows.Set(Most(Shadows));
        }
        KeepScale(isWished);
        if (isNew)
        {
            Plugin.Log.LogInfo($"The Quest 3 profile is on ({_names}). " + InForce());
        }
    }

    private static float Most(QuestProfileValue value) =>
        value == Water ? (int)WaterSurface.Quality.Medium
        : value == Smoothing ? _smoothing
        : value == Cascades ? _cascades
        // The sun doesn't shine into a closed hall. Never none at all: the game would take that for "shadows are off".
        : value == Shadows ? (TennisHall.HidesShip ? _shadowsInHall : _shadows)
        : value == Far ? _far
        : value == Collect ? _collect
        : _longest;

    private static void KeepScale(bool isWished)
    {
        if (!Scale.IsOurs)
        {
            // Below the smallest step nothing can be won any more, and a size that was chosen with so much care is his.
            if (Left.Contains(Scale.Name) || Scale.Now < QuestProfileScale.Lowest)
            {
                return;
            }
            Scale.Take(Scale.Now);
            Steps.Start(Scale.Theirs);
        }
        if (Steps.IsWaiting && !Scale.WasChanged && (isWished || IsDark()))
        {
            Plugin.Log.LogInfo($"The picture's size goes from {Steps.Now:0.00} to {Steps.Wanted:0.00}.");
            QuestProfileWater.SizeWillChange();
            Scale.Set(Steps.Wanted);
            Steps.Done();
            FrameRateLog.SizeChanged();
        }
    }

    /// <summary>Half a minute in the world is over.</summary>
    /// <param name="gpu">What the graphics card usually needed for a picture. Milliseconds.</param>
    /// <param name="frame">The time from one picture of the headset to the next. Milliseconds.</param>
    internal static void HalfMinute(float gpu, float frame)
    {
        if (IsOn && Scale.IsOurs)
        {
            Steps.See(gpu, frame);
        }
    }

    /// <summary>What share of the graphics card's time would be left if the picture got as small as it may.</summary>
    internal static float Spare()
    {
        float ratio = IsOn && Scale.IsOurs ? Mathf.Min(1f, QuestProfileScale.Lowest / Scale.Now) : 1f;
        return ratio * ratio;
    }

    private static void GiveBack()
    {
        IsOn = false;
        if (Scale.IsOurs && !QuestProfileValue.IsSame(Scale.Ours, Scale.Theirs))
        {
            QuestProfileWater.SizeWillChange();
        }
        foreach (QuestProfileValue value in Values)
        {
            value.Give();
        }
    }

    /// <summary>Making new pictures for the eyes takes a moment, so it is done while there is nothing to see.</summary>
    private static bool IsDark() => ViewFade.IsDark || WaitScreen.IsWaiting || HeadsetOff.IsAway || !Player.main;

    /// <summary>
    /// SteamVR's own menu is open. It draws the game at half its size then, and puts back what it found when it closes. So
    /// that is nobody's wish, and nothing can be changed.
    /// </summary>
    internal static bool IsMenuOpen() => XRSettings.enabled && Scale.Now == MenuScale && !FrameRateSense.HasInput();

    /// <summary>What isn't as we have set it was changed by the player, and stays his.</summary>
    private static void LookForChanges()
    {
        for (int i = 0; i < Values.Length; i++)
        {
            // Half the size could also be SteamVR's. Only in the game's own menu it is surely a wish.
            if (!Values[i].WasChanged || (i == 0 && Scale.Now == MenuScale && !uGUI_MainMenu.main && !(IngameMenu.main && IngameMenu.main.gameObject.activeInHierarchy)))
            {
                ChangedSince[i] = Time.unscaledTime;
            }
            else if (Time.unscaledTime - ChangedSince[i] > ChangedFor)
            {
                Plugin.Log.LogInfo($"{Values[i].Name} was changed to {Values[i].Now:0.##}, so the Quest 3 profile leaves it alone from now on.");
                Values[i].Drop();
                Left.Add(Values[i].Name);
                SaveLeft();
            }
        }
    }

    /// <summary>The game has just read its file, so what it found there is the player's.</summary>
    internal static void FileWasRead()
    {
        foreach (QuestProfileValue value in Values)
        {
            if (value.WasChanged || value == Scale || value == Water || value == Smoothing)
            {
                value.Drop();
            }
        }
    }

    /// <summary>What belongs into the game's file under this name: what the player has, not what we have put there.</summary>
    internal static float ForFile(string name, float now)
    {
        QuestProfileValue value = name switch
        {
            "VR/RenderScale" => Scale,
            "Graphics/WaterSurfaceQuality" => Water,
            "Graphics/AntiAliasingQuality" => Smoothing,
            _ => null,
        };
        // While SteamVR's menu is open the size is nobody's wish either.
        return value == null || !value.IsOurs || (value.WasChanged && !(value == Scale && IsMenuOpen())) ? now : value.Theirs;
    }

    internal static IEnumerable<string> ReadLeft(string text) => (text ?? "").Split(',').Select(name => name.Trim()).Where(name => name.Length > 0);

    private static void SaveLeft() => _left.Value = string.Join(", ", Left.OrderBy(name => name, StringComparer.Ordinal));

    /// <summary>All values as they are now, for the log.</summary>
    internal static string InForce() => string.Join(", ", Values.Select(v => $"{v.Name} {v.Now:0.##}"));

    // ---------- Which headset ----------

    private static bool IsQuest3()
    {
        if (!_isNameKnown && Time.unscaledTime >= _nextName)
        {
            _nextName = Time.unscaledTime + NameEvery;
            FrameRateSense.Names(out string headset, out string controllers);
            _isQuest3 = IsQuest3(headset, controllers);
            // The controllers may still be asleep, and they are the better sign.
            _isNameKnown = _isQuest3 || (headset.Length > 0 && controllers.Contains(" "));
            if (_isNameKnown)
            {
                _names = $"{headset}, controllers {controllers}";
                Plugin.Log.LogInfo($"The headset calls itself {_names}. That is {(_isQuest3 ? "" : "not ")}a Quest 3.");
            }
        }
        return _isQuest3;
    }

    /// <summary>
    /// Each program that brings the picture to the headset has its own way to write the name. Some give the name of an
    /// older headset, but then the controllers still say it: only the Quest 3 has these.
    /// </summary>
    internal static bool IsQuest3(string headset, string controllers)
    {
        string name = Letters(headset);
        return name.Contains("quest3") || name.Contains("eureka") || Letters(controllers).Contains("questpluscontroller");
    }

    private static string Letters(string name) => new((name ?? "").Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());
}
