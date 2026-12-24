using System;
using BepInEx.Configuration;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Taking a picture with a headset on.
///
/// The game has a key for it, but no button of a VR controller does it unless you set one up in SteamVR. So whoever plays
/// in VR had no pictures to hang on the wall. A button in the PDA's Photo Manager closes the PDA, counts to three so that
/// you can look at what you want, and then takes the game's own screenshot. It lands in the Photo Manager like any other
/// and is sent to nobody.
///
/// A friend with HundoBuddy who stands near you is told, and feels the same three ticks in their controllers.
/// </summary>
internal static class TakePicture
{
    private const string ButtonName = "HundoBuddyPictureButton";
    private const float NearEnough = 15f, Pause = 3f;

    private static readonly Countdown Count = new();
    private static ConfigEntry<bool> _takePictures;
    private static float _heardAt = float.NegativeInfinity;

    /// <summary>Waits until the PDA is away, then counts to three.</summary>
    internal sealed class Countdown
    {
        internal const int Ticks = 3;
        private const float WaitForPda = 5f;

        internal enum Step { Wait, Begin, Tick, Shoot }

        private float _since;
        private int _done;
        private bool _counting;

        public bool IsRunning { get; private set; }

        public void Start(float now)
        {
            IsRunning = true;
            _counting = false;
            _since = now;
        }

        public void Stop() => IsRunning = false;

        /// <summary>What to do now. The last tick is the moment of the picture.</summary>
        /// <param name="pdaIsUp">Taking the PDA out again calls it off.</param>
        public Step Next(float now, bool pdaIsUp)
        {
            if (!IsRunning)
            {
                return Step.Wait;
            }
            if (!_counting)
            {
                if (!pdaIsUp)
                {
                    _counting = true;
                    _since = now;
                    _done = 0;
                    return Step.Begin;
                }
                IsRunning = now - _since < WaitForPda;
                return Step.Wait;
            }
            if (pdaIsUp)
            {
                IsRunning = false;
                return Step.Wait;
            }
            if (now - _since < _done + 1)
            {
                return Step.Wait;
            }
            if (++_done < Ticks)
            {
                return Step.Tick;
            }
            IsRunning = false;
            return Step.Shoot;
        }
    }

    public static void Bind(ConfigFile config)
    {
        _takePictures = config.Bind("Cyclops", "TakePictures", true,
            "Adds a button to the Photo Manager in your PDA that takes a picture after three seconds, "
            + "and tells you when a friend near you takes one.");
    }

    public static void Register()
    {
        Hooks.Add(Hooks.Game, "uGUI_GalleryTab", "Awake", typeof(TakePicture), postfix: nameof(GalleryAwake_Postfix));
        PeerMail.Listen(PeerMail.Smile, FriendTakesOne);
    }

    // Postfix on uGUI_GalleryTab.Awake, once for each PDA.
    public static void GalleryAwake_Postfix(uGUI_GalleryTab __instance)
    {
        LogPage.AddButton(__instance);
        try
        {
            if (_takePictures.Value)
            {
                // Right of the words "PHOTO MANAGER". The other side of them belongs to the ship's log.
                PdaButton.Add(__instance, ButtonName, "Take a picture", new Vector2(410f, 330f), Pressed);
            }
        }
        catch (Exception e)
        {
            Plugin.LogOnce("picture-button", $"Couldn't add the button for taking a picture to the PDA: {PeerMail.Safe(e)}");
        }
    }

    private static void Pressed()
    {
        try
        {
            PDA pda = Player.main ? Player.main.GetPDA() : null;
            if (pda && !Count.IsRunning)
            {
                pda.Close();
                Count.Start(Time.unscaledTime);
            }
        }
        catch (Exception e)
        {
            Plugin.LogOnce("picture-pressed", $"Couldn't start taking a picture: {PeerMail.Safe(e)}");
        }
    }

    /// <summary>Called every frame.</summary>
    public static void Tick()
    {
        if (!Count.IsRunning)
        {
            return;
        }
        Player player = Player.main;
        PDA pda = player ? player.GetPDA() : null;
        if (!pda || WaitScreen.IsWaiting || !player.liveMixin || !player.liveMixin.IsAlive())
        {
            Count.Stop();
            return;
        }
        switch (Count.Next(Time.unscaledTime, pda.isInUse))
        {
            case Countdown.Step.Begin:
                PeerMail.Send(PeerMail.Smile, "");
                break;
            case Countdown.Step.Tick:
                Buzz(0f);
                break;
            case Countdown.Step.Shoot:
                Buzz(0f);
                if (!ScreenshotManager.TakeSelfie())
                {
                    GameMessages.Show("No picture this time. Try again in a moment.");
                }
                break;
        }
    }

    public static void Reset() => Count.Stop();

    private static void Buzz(float delay) => Haptics.Buzz(Haptics.Hand.Both, 0.04f, 60f, 0.4f, delay);

    private static void FriendTakesOne(ushort sender, string text)
    {
        object friend = NitroxBridge.FindRemote(sender);
        GameObject body = NitroxBridge.BodyOf(friend);
        if (!_takePictures.Value || !body || !Player.main || Time.unscaledTime - _heardAt < Pause
            || (body.transform.position - Player.main.transform.position).sqrMagnitude > NearEnough * NearEnough)
        {
            return;
        }
        _heardAt = Time.unscaledTime;
        string name = ChatText.Literal(WallBook.PlayerName(NitroxBridge.NameOf(friend, sender)));
        GameMessages.Show($"{name} is taking a picture.", logged: "A friend near you is taking a picture.");
        for (int i = 1; i <= Countdown.Ticks; i++)
        {
            Buzz(i);
        }
    }
}
