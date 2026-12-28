using System;
using System.Diagnostics;
using HundoBuddy.Halls;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.XR;

namespace HundoBuddy.Tennis;

/// <summary>
/// The one moment in each frame in which the table tennis happens: just before the picture is drawn, and after SteamVR has
/// said where the controllers will be when it is seen. The bat is read, strikes, and is drawn from the same numbers.
///
/// Unity calls the handlers of onBeforeRender one after the other, by their order and without catching anything: one that
/// throws takes the rest of them with it. SteamVR's has no order, which is 0, so this one comes after it and can't stop
/// it. It still never throws.
/// </summary>
internal static class TennisHub
{
    /// <summary>One step of the match or of the ball machine.</summary>
    /// <param name="input">
    /// Its IsReady is false already when the game has its buttons back, the bat is being tuned, or you choose your place.
    /// </param>
    /// <returns>False when nothing is being played, and then only your own bat and hand are drawn.</returns>
    internal delegate bool PlayFrame(ref FrameInput input, out Picture picture);

    /// <summary>What has happened since the last picture, one after the other, until it says false.</summary>
    internal delegate bool NextNews(out News news);

    internal delegate void PictureShown(in FrameInput input, in Picture picture);

    private const int AfterSteamVr = 100, MostNews = 32;
    private const int LongestSilence = 10;    // Frames.
    private const double LongestFrame = 0.1;  // Seconds. After that nobody knows which way the bat took.

    private static readonly HookGuard Guard = new("table tennis"), Visits = new("a guest of the tennis hall");
    private static readonly Stopwatch Clock = Stopwatch.StartNew();
    private static readonly UnityAction Handler = BeforeRender; // The same one every time, or it couldn't be taken off again.
    private static readonly BuzzLine Buzzes = new();
    private static readonly TableKnock Knock = new();
    private static readonly RollingBall Rolling = new();

    // If a bat ever lags one picture behind the hand, Unity draws without what this handler moves. Then this has to be
    // true: everything happens right behind SteamVR's own handler instead.
    private static bool _followSteamVr = false;

    private static float _fingerOut = 0.30f; // Metres from the panel's middle at which the glove stretches a finger.

    private static bool _isOn, _isFresh, _wasLocked, _wasLeft;
    private static int _frame, _calledAt, _jumps;
    private static double _last, _rate;
    private static double _toldTremble, _toldAt; // How much a held bat trembles, as it was written to the log.

    /// <summary>The conductor puts the match or the ball machine here. Null: nobody plays.</summary>
    internal static PlayFrame Play;

    /// <summary>The news of whatever Play plays. The conductor sees them go by here, too.</summary>
    internal static NextNews TakeNews;

    /// <summary>Called with every picture of my own game, for friends who look on.</summary>
    internal static PictureShown Shown;

    /// <summary>It failed too often and is off until the game starts again. You have left the table by then.</summary>
    internal static Action OnBroken;

    /// <summary>The settings that are needed here: your bat, how strong it vibrates, and steps with the stick.</summary>
    internal static Rubbers Bat;
    internal static float Vibration = 1f;
    internal static bool MayStep = true;

    /// <summary>False once it failed too often. Then nobody may take a bat.</summary>
    internal static bool IsFine => Guard.On;

    /// <summary>The same for a guest. He has a count of his own: a mistake of the pool mustn't cost anybody the table tennis.</summary>
    internal static bool MayVisit => Guard.On && Visits.On;

    /// <summary>The last frame in which the hands and their buttons were read.</summary>
    internal static int DrawnAt { get; private set; } = -1;

    /// <summary>Seconds since the plugin started. Goes on while the game stands still.</summary>
    public static double Now => Clock.Elapsed.TotalSeconds;

    /// <summary>How far ahead of the clock a picture is seen, in seconds: as far as SteamVR carries the controllers ahead.</summary>
    public static double Lead => 2.0 / DisplayRate + TennisNumbers.BatAhead;

    private static double DisplayRate
    {
        get
        {
            float rate = XRDevice.refreshRate;
            return rate > 1f ? rate : 90.0; // Not every driver says it, and there is none on a monitor.
        }
    }

    /// <summary>Called by TennisStand when somebody takes a bat. Again does no harm.</summary>
    public static void Start()
    {
        if (_isOn || !Guard.On)
        {
            return;
        }
        _isOn = _isFresh = true;
        _wasLocked = false;
        _calledAt = Time.frameCount;
        _rate = 0;
        Buzzes.Clear();
        Application.onBeforeRender += Handler;
    }

    /// <summary>Called by TennisStand when he leaves, however that happens. Again does no harm.</summary>
    public static void Stop()
    {
        if (_isOn)
        {
            _isOn = false;
            Application.onBeforeRender -= Handler;
        }
    }

    public static void Register()
    {
        if (Hooks.SubmersedVr)
        {
            Hooks.Add("SteamVR", "Valve.VR.SteamVR_Behaviour", "OnBeforeRender", typeof(TennisHub), postfix: nameof(SteamVr_Postfix));
        }
    }

    [BeforeRenderOrder(AfterSteamVr)]
    private static void BeforeRender()
    {
        _calledAt = Time.frameCount;
        Frame();
    }

    // Postfix on SteamVR_Behaviour.OnBeforeRender, which has just moved the controllers. Usually has nothing to do. It
    // takes over when another plugin's handler between the two throws, because then ours isn't called any more.
    public static void SteamVr_Postfix()
    {
        if (_followSteamVr || IsForgotten)
        {
            Frame();
        }
    }

    /// <summary>Every frame. Without a headset nothing may ask for a last moment before the picture; then this one will do.</summary>
    internal static void Watch()
    {
        if (_isOn && IsForgotten && !XRSettings.enabled)
        {
            Frame();
        }
    }

    private static bool IsForgotten => Time.frameCount - _calledAt > LongestSilence;

    private static void Frame()
    {
        if (!_isOn || _frame == Time.frameCount)
        {
            return;
        }
        _frame = Time.frameCount;
        try
        {
            Draw();
        }
        catch (Exception e)
        {
            Guard.Failed(e);
            _isFresh = true;
            if (!Guard.On)
            {
                Break();
            }
        }
    }

    private static void Break()
    {
        Plugin.Log.LogError("Table tennis failed too often and is off until the game starts again.");
        IHallGuest guest = TennisStand.Guest;
        TennisStand.Give();
        Stop();
        SendAway(guest);
        try
        {
            OnBroken?.Invoke();
        }
        catch (Exception e)
        {
            Plugin.Log.LogError($"The table couldn't be put away. {e}");
        }
    }

    private static void Draw()
    {
        double now = Now, seconds = now - _last, lead = Lead, shown = now + lead;
        _last = now;
        TennisStand.Check();
        if (!TennisStand.IsHeld)
        {
            return;
        }
        if (TennisStand.HasGuest)
        {
            Visit(now, shown, seconds);
            return;
        }
        TennisStand.TakePlace();
        TennisStand.Walk(MayStep ? TennisHands.Stick : Vector2.zero, (float)seconds);
        TennisStand.Nail();

        bool isLocked = TennisStand.IsLocked;
        FrameInput input = default;
        input.Now = now;
        input.Shown = shown;
        input.IsNewPath = _isFresh || seconds > LongestFrame || _jumps != TennisStand.Jumps || (isLocked && !_wasLocked)
            || _wasLeft != TennisHands.IsLeft;
        input.IsReady = isLocked && !TennisHands.IsTuning && !TennisStand.IsTurning;
        input.WorldSeconds = DayNightCycle.main ? DayNightCycle.main.timePassed : 0;
        input.Rate = Rate(seconds);
        input.IsLeft = TennisHands.IsLeft; // For the friend, who sees which hand has the bat, and how.
        input.IsPen = TennisHands.IsPen;
        _jumps = TennisStand.Jumps;
        _wasLocked = isLocked;
        _wasLeft = input.IsLeft; // The other hand has it now, so no way leads there from the last place.
        TennisHands.Read(now, shown, ref input);
        DrawnAt = Time.frameCount;

        if (Play == null || !Play(ref input, out Picture picture))
        {
            picture = default;
            picture.MyBat.Place = input.Bat.Place;
            picture.MyBat.Way = input.Bat.Way;
            picture.MyBatSolid = input.Bat.IsValid ? 1.0 : 0.5;
        }
        _isFresh = false; // Only now: a path that nobody has heard of yet is still new.
        TennisLook.DrawOwn(in picture, in input.Hand, Bat, TennisHands.IsLeft, TennisHands.IsPen, IsAtPanel());
        TennisLook.DrawMatch(in picture, shown);
        Shown?.Invoke(in input, in picture);
        Tell(in input, in picture, lead);
        Touch(in input, in picture, lead);
        Vibrate(now, seconds);
    }

    // ---------- A guest ----------

    /// <summary>One picture for a game that isn't the tennis. The rig stands, and from there on it does everything itself.</summary>
    private static void Visit(double now, double shown, double seconds)
    {
        IHallGuest guest = TennisStand.Guest;
        try
        {
            TennisStand.TakePlace();
            TennisStand.Nail();
            bool isLocked = TennisStand.IsLocked;
            var frame = new HallFrame
            {
                Now = now, Shown = shown, Seconds = (float)seconds, Rate = Rate(seconds), IsLocked = isLocked,
                IsNewPath = _isFresh || seconds > LongestFrame || _jumps != TennisStand.Jumps || (isLocked && !_wasLocked),
            };
            _jumps = TennisStand.Jumps;
            _wasLocked = isLocked;
            TennisHands.ReadMenu(now);
            DrawnAt = Time.frameCount; // Before he does anything: the way back to the game's menu mustn't depend on him.
            guest.Frame(in frame);
            _isFresh = false;
        }
        catch (Exception e)
        {
            Visits.Failed(e);
            _isFresh = true;
            if (!Visits.On)
            {
                Plugin.Log.LogError("The game in the hall failed too often and is off until the game starts again.");
                TennisStand.Give();
                SendAway(guest);
            }
        }
    }

    private static void SendAway(IHallGuest guest)
    {
        try
        {
            guest?.Broken();
        }
        catch (Exception e)
        {
            Plugin.Log.LogError($"The game in the hall couldn't be put away. {e}");
        }
    }

    /// <summary>Pictures a second, evened out over about twenty of them. The first one doesn't know how long it took.</summary>
    private static int Rate(double seconds)
    {
        double rate = 1.0 / Math.Max(0.001, Math.Min(1.0, seconds));
        _rate = _rate <= 0 ? DisplayRate : _rate + (rate - _rate) * 0.05;
        return (int)Math.Round(_rate);
    }

    private static bool IsAtPanel() => !TennisHands.DoesBatPress && (RadioPanel.IsReached
        || (TennisPanel.TryAt(out Vector3 panel) && (TennisHands.PressPoint - panel).sqrMagnitude < _fingerOut * _fingerOut));

    /// <summary>What the bat touches besides the ball in play, whoever plays: the table, and a ball that rolls on it.</summary>
    private static void Touch(in FrameInput input, in Picture picture, double lead)
    {
        bool isSure = input.IsReady && !input.IsNewPath && picture.MyBatSolid >= 1.0;
        if (Knock.See(input.Shown, in picture.MyBat, isSure, out News knock))
        {
            Hear(in knock, input.Shown, lead);
        }
        TennisSound.Roll(Rolling.See(input.Shown, in picture), picture.Ball);
        if (HeldJitter.IsNews(picture.MyTremble, input.Now, ref _toldTremble, ref _toldAt))
        {
            Plugin.Log.LogInfo($"Table tennis: a bat that is only held trembles by {picture.MyTremble * 1000:0.00} mm here, at {input.Rate} pictures a second.");
        }
    }

    private static void Hear(in News news, double shown, double lead)
    {
        TennisSound.Play(in news, shown);
        if (BuzzLine.TryFeel(in news, Bat.Of(!news.IsBlack), lead, out Buzz buzz))
        {
            Buzzes.Add(in buzz);
        }
    }

    private static void Tell(in FrameInput input, in Picture picture, double lead)
    {
        TennisSound.FriendBat = picture.FriendBatKind;
        for (int i = 0; i < MostNews && TakeNews != null && TakeNews(out News news); i++)
        {
            Hear(in news, input.Shown, lead);
            if (news.Kind == NewsKind.NetTouch)
            {
                TennisLook.NetHit((float)news.Strength);
            }
            if (TennisNumbers.ShowNumbers && news.Kind == NewsKind.MyStroke)
            {
                Plugin.Log.LogInfo($"Stroke with {news.Strength:0.0} m/s. The bat was shown at {Text(picture.MyBat.Speed)} and turning at "
                    + $"{Text(picture.MyBat.Turning)}, SteamVR says {Text(input.Bat.ReportedSpeed)} and {Text(input.Bat.ReportedTurning)}. "
                    + $"{input.Rate} pictures a second, seen {lead * 1000:0} ms ahead.");
            }
        }
    }

    private static string Text(V3 v) => $"({v.x:0.00} {v.y:0.00} {v.z:0.00})";

    private static void Vibrate(double now, double frame)
    {
        while (Buzzes.TryNext(now, Math.Min(frame, LongestFrame), out Buzz buzz))
        {
            bool isLeft = BuzzLine.IsLeft(in buzz, TennisHands.IsLeft, TennisHands.HasFreeHand);
            float strength = Math.Min(1f, buzz.Strength * Vibration);
            if (strength > 0f)
            {
                Haptics.Now(isLeft ? Haptics.Hand.Left : Haptics.Hand.Right, buzz.Seconds, buzz.Hertz, strength);
            }
        }
    }
}
