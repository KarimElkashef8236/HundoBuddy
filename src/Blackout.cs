using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Running out of air no longer kills you at once when a friend could still reach you: you pass out.
///
/// The game kills you in one place, 8 seconds after the last breath. This steps in right there and nowhere else, so your
/// game never tells anybody that you died until you really do. Until then you are alive for Nitrox and for the game,
/// with everything still in your pockets. You can't move, reach for things or be hurt: a creature that finds you like
/// this would leave you no chance at all. Any air wakes you, wherever it comes from, because the game itself notices it.
///
/// Whether it is worth waiting is asked beforehand. While you suffocate, the friends' games say how fast each of them
/// could be there. When nobody can make it, or nobody answers (alone, no HundoBuddy, or an older one), you die as usual
/// and don't wait for a second. And while you wait, holding a button ends it at any time.
///
/// Whoever takes hold of you pulls you along (see FriendHeld, and BlackoutTow for hatches and rooms), and gives you some of
/// their air. BlackoutHelp is the friend's side. When you wake up, you are still in their hand.
/// </summary>
internal static class Blackout
{
    private const string CoughSound = "event:/player/coughing";
    private const float CallEvery = 1.5f, SayEvery = 1f, LookEvery = 0.5f;
    private const float Fresh = 4.5f;    // Seconds an answer counts.
    private const float AloneFor = 4f;   // Seconds without anybody who could come.
    private const float WakingUp = 5f;   // Seconds in which it gets light again. The game takes 4.
    private const float Beside = 3f;     // Metres. Whoever is this near when you wake up had something to do with it.

    private sealed class Helper
    {
        public ushort Id;
        public object Remote;
        public string Name;
        public bool Able, Gasps;
        public int With;
        public float HeardAt, Speed, Delay, Distance, Needs;
    }

    private static readonly HookGuard Guard = new("passing out instead of dying");
    private static readonly RescueText Text = new(40f, 44f);
    private static readonly List<Helper> Helpers = new();
    private static readonly object Hands = new(); // Your hands belong to nothing else while you are out.

    // Not constants, so they can be tried out while the game runs.
    internal static float Dark = 0.82f, DarkWhenHeld = 0.5f;
    private static float _wakesWith = 10f;

    private static ConfigEntry<bool> _on;
    private static bool _out, _wasHeld, _wasInvincible, _released;
    private static float _since, _endsAt, _aloneSince, _givingUp;
    private static float _heldShare; // From 0 to 1: it gets lighter when somebody has you, so you see the way up and their hand.
    private static int _depth;    // Where it happened. You wake up somewhere else.
    private static float _lastAt = float.NegativeInfinity, _wokeAt = float.NegativeInfinity, _gaspedAt = float.NegativeInfinity;
    private static float _nextCall, _nextSay, _nextLook, _nextText;
    private static string _words = "", _why, _whyLogged;
    private static float _whyAt;
    private const float SeesAgain = 2.5f; // Seconds after waking up elsewhere.
    private static FMODAsset _cough;

    /// <summary>Whether this is on. Then you also help others.</summary>
    internal static bool IsOn => _on.Value && Guard.On;

    /// <summary>Whether you have passed out.</summary>
    internal static bool IsOut => _out;

    public static void Bind(ConfigFile config) => _on = config.Bind("Together", "PullMeOut", true,
        "When you run out of air and a friend could reach you, you pass out instead of dying. They get a minute to bring you air. "
        + "You can give up at any time by holding a button. Works at most once a minute, and both of you need it on.");

    public static void Register()
    {
        PeerEvents.Listen(PeerEvents.Blackout, Received);
        Hooks.Add(Hooks.Game, "Player", "SuffocationDie", typeof(Blackout), prefix: nameof(Die_Prefix));
        Hooks.Add(Hooks.Game, "Player", "SuffocationUpdate", typeof(Blackout), postfix: nameof(Suffocation_Postfix));
        Hooks.Add(Hooks.Game, "Player", "IsFreeToInteract", typeof(Blackout), postfix: nameof(Free_Postfix));
        Hooks.Add(Hooks.Game, "Player", "CanBeAttacked", typeof(Blackout), postfix: nameof(Attacked_Postfix));
        Hooks.Add(Hooks.Game, "Player", "TryEject", typeof(Blackout), prefix: nameof(Eject_Prefix));
        Hooks.Add(Hooks.Game, "PlayerMotor", "Update", typeof(Blackout), postfix: nameof(Input_Postfix));
        BlackoutTow.Register();
    }

    /// <summary>Called every frame.</summary>
    public static void Tick()
    {
        try
        {
            float now = Time.unscaledTime;
            if (_out)
            {
                Lie(now);
            }
            else
            {
                Call(now);
            }
            BlackoutHelp.Tick(now);
            SayWhy(now);
        }
        catch (Exception e)
        {
            Guard.Failed(e);
            if (_out)
            {
                Die(null); // Never leave anybody lying there for good.
            }
        }
    }

    /// <summary>The session ended.</summary>
    public static void Reset()
    {
        if (_out)
        {
            StandUp();
        }
        Helpers.Clear();
        _why = null;
        Text.Remove();
        BlackoutTow.Reset();
        BlackoutHelp.Reset();
    }

    // ---------- Before ----------

    /// <summary>While you suffocate: asks who could come.</summary>
    private static void Call(float now)
    {
        Player player = Player.main;
        if (!player || !player.IsSuffocating())
        {
            // One breath from a friend's tank ends it for a moment. Who could come is still known when it goes on.
            if (Helpers.Count > 0 && now - _gaspedAt > Fresh)
            {
                Helpers.Clear();
            }
            return;
        }
        _gaspedAt = now;
        if (now >= _nextCall && _on.Value && !WaitScreen.IsWaiting && player.IsAlive())
        {
            _nextCall = now + CallEvery;
            PeerEvents.Send(PeerEvents.Blackout, (byte)BlackoutNews.Call, Vector3.zero, Quaternion.identity);
        }
    }

    // Prefix on Player.SuffocationDie(), which the game calls once, when the 8 seconds are over. All it does is to kill you.
    public static bool Die_Prefix(Player __instance)
    {
        if (!IsOn || _out)
        {
            return !_out;
        }
        try
        {
            return !PassOut(__instance, Time.unscaledTime);
        }
        catch (Exception e)
        {
            Guard.Failed(e);
            if (_out)
            {
                StandUp();
            }
            return true;
        }
    }

    private static bool PassOut(Player player, float now)
    {
        if (!player.IsAlive() || !NitroxBridge.InSession(out _))
        {
            return false;
        }
        Look(player, now);
        Helper best = Best(now);
        if (best == null)
        {
            return false;
        }
        if (BlackoutRules.IsTooSoon(now - _lastAt))
        {
            SayLater(BlackoutRules.TooSoon(now - _lastAt));
            return false;
        }
        if (!BlackoutRules.CanMakeIt(best.Needs))
        {
            SayLater(BlackoutRules.TooFar(best.Name, best.Distance, best.Needs, best.With),
                logged: $"A friend was too far away to pull you out: {best.Distance:F0} m, {best.Needs:F0} s.");
            return false;
        }
        _out = true;
        _since = _lastAt = _aloneSince = now;
        _endsAt = now + BlackoutRules.Longest;
        _givingUp = _heldShare = 0f;
        _depth = (int)Ocean.GetDepthOf(player.gameObject);
        _wasHeld = _released = false;
        _nextSay = _nextText = 0f;
        _wasInvincible = player.liveMixin.invincible;
        BlackoutTow.Reset();
        HeartBeat.Reset();
        HandDesk.TakeBoth(Hands);
        KeepStill(player);
        Plugin.Log.LogInfo($"You passed out. A friend needs about {best.Needs:F0} s for {best.Distance:F0} m.");
        return true;
    }

    // ---------- Lying there ----------

    private static void Lie(float now)
    {
        Player player = Player.main;
        if (!player || !player.liveMixin || !player.IsAlive())
        {
            StandUp(); // Something else ended it: the ship you were lying in blew up, for example.
            PeerEvents.Send(PeerEvents.Blackout, (byte)BlackoutNews.Gone, Vector3.zero, Quaternion.identity);
            return;
        }
        if (!player.IsSuffocating())
        {
            WakeUp(player, now);
            return;
        }
        Look(player, now);
        bool held = BlackoutTow.Tick(player, now);
        _heldShare = Mathf.MoveTowards(_heldShare, held ? 1f : 0f, Time.unscaledDeltaTime);
        if (held && !_wasHeld)
        {
            _wasHeld = true; // Only once, or two friends could go on for ever.
            _endsAt = now + BlackoutRules.LeftWhenHeld(_endsAt - now);
        }
        Helper best = Best(now);
        if (best != null || held || DoesAnyoneGasp(now))
        {
            _aloneSince = now;
        }
        bool pressed = HelmControls.HandsFree() && GameInput.GetButtonHeld(GameInput.Button.Exit);
        _released |= !pressed; // You may have been pressing it when it got dark.
        _givingUp = BlackoutRules.GivingUp(_givingUp, pressed && _released, Time.unscaledDeltaTime);
        float left = _endsAt - now;
        if (left <= 0f || _givingUp >= 1f)
        {
            Die(null);
            return;
        }
        if (now - _aloneSince > AloneFor)
        {
            Die("Nobody could come for you any more.");
            return;
        }
        HandDesk.TakeBoth(Hands); // Again and again: something else, such as table tennis, may only just have let go of them.
        KeepStill(player);
        HeartBeat.Tick(now, BlackoutRules.Pulse(left));
        Show(best, held, left, now);
        if (now >= _nextSay)
        {
            _nextSay = now + SayEvery;
            PeerEvents.Send(PeerEvents.Blackout, (byte)BlackoutNews.Out, BlackoutRules.PackOut(left, held, BlackoutTow.By), Quaternion.identity);
        }
    }

    private static void Show(Helper best, bool held, float left, float now)
    {
        if (now >= _nextText)
        {
            _nextText = now + 0.25f;
            Helper who = held ? Helpers.Find(helper => helper.Id == BlackoutTow.By) ?? best : best;
            string button = Hooks.SubmersedVr ? "B" : GameInput.FormatButton(GameInput.Button.Exit);
            _words = BlackoutRules.ForYou(Mathf.CeilToInt(left), who == null ? null : ChatText.Literal(who.Name), who?.Distance ?? 0f,
                who?.Needs ?? 0f, held, button);
        }
        Text.Show(_words, new Color(0.8f, 0.9f, 0.95f, Mathf.Clamp01((now - _since) / 1.5f)), _givingUp > 0f ? _givingUp : -1f);
    }

    /// <summary>Hands empty, PDA shut, and nothing can hurt you.</summary>
    private static void KeepStill(Player player)
    {
        player.liveMixin.invincible = true;
        PDA pda = player.GetPDA();
        if (pda)
        {
            if (pda.state is PDA.State.Opening or PDA.State.Opened) // It takes a moment to close, and must be told only once.
            {
                pda.SetIgnorePDAInput(false); // Or it doesn't close either.
                pda.Close();
            }
            pda.SetIgnorePDAInput(true);
        }
        QuickSlots slots = Inventory.main ? Inventory.main.quickSlots : null;
        if (slots != null)
        {
            if (slots.activeSlot >= 0)
            {
                slots.Deselect();
            }
            slots.SetIgnoreHotkeyInput(true);
        }
    }

    /// <summary>Everything is yours again: your hands, your PDA, and your health with all that threatens it.</summary>
    private static void StandUp()
    {
        _out = false;
        HandDesk.GiveBack(Hands);
        BlackoutTow.Reset();
        Text.Hide();
        Player player = Player.main;
        if (player && player.liveMixin)
        {
            player.liveMixin.invincible = _wasInvincible;
        }
        if (player && !player.IsAlive())
        {
            return; // The game has locked the rest itself, until you are back.
        }
        PDA pda = player ? player.GetPDA() : null;
        if (pda)
        {
            pda.SetIgnorePDAInput(false);
        }
        if (Inventory.main && Inventory.main.quickSlots != null)
        {
            Inventory.main.quickSlots.SetIgnoreHotkeyInput(false);
        }
    }

    // ---------- How it ends ----------

    private static void WakeUp(Player player, float now)
    {
        Helper saviour = Saviour();
        StandUp();
        _wokeAt = now;
        LiveMixin life = player.liveMixin;
        life.health = Mathf.Min(_wakesWith, life.maxHealth);
        life.tempDamage = Mathf.Min(life.tempDamage, 0f); // From gas. The game takes it off your health: the next scratch would kill you.
        PlayCough(player.transform);
        PeerEvents.Send(PeerEvents.Blackout, (byte)BlackoutNews.Awake, Vector3.zero, Quaternion.identity);
        Haptics.Buzz(Haptics.Hand.Both, 0.25f, 60f, 0.6f);
        if (saviour == null)
        {
            GameMessages.Show("You can breathe again.");
            return;
        }
        GameMessages.Show($"You can breathe again, thanks to {saviour.Name}.", logged: "You can breathe again, thanks to a friend.");
        ShipsLog.PulledOut(NitroxBridge.MyName(), saviour.Name, _depth);
    }

    /// <summary>Who had you, or was right next to you with a tank of air. Null when you woke up by yourself.</summary>
    private static Helper Saviour()
    {
        Helper nearest = null;
        foreach (Helper helper in Helpers)
        {
            if (BlackoutTow.Had(helper.Id))
            {
                return helper;
            }
            if (helper.Distance < Beside && (nearest == null || helper.Distance < nearest.Distance))
            {
                nearest = helper;
            }
        }
        return nearest;
    }

    /// <summary>The way the game does it.</summary>
    private static void Die(string why)
    {
        StandUp();
        if (why != null)
        {
            SayLater(why);
        }
        PeerEvents.Send(PeerEvents.Blackout, (byte)BlackoutNews.Gone, Vector3.zero, Quaternion.identity);
        Player player = Player.main;
        if (player && player.liveMixin && player.IsAlive())
        {
            player.liveMixin.Kill();
        }
    }

    /// <summary>
    /// Why nobody pulled you out. Said once you are back: when you die, everything turns black, and the line would be gone
    /// before you can see again.
    /// </summary>
    private static void SayLater(string why, string logged = null)
    {
        _why = why;
        _whyLogged = logged;
        _whyAt = Time.unscaledTime + SeesAgain;
    }

    private static void SayWhy(float now)
    {
        if (_why == null)
        {
            return;
        }
        if (!Player.main || !Player.main.IsAlive())
        {
            _whyAt = now + SeesAgain;
        }
        else if (now >= _whyAt)
        {
            GameMessages.Show(_why, _whyLogged);
            _why = null;
        }
    }

    internal static void PlayCough(Transform at)
    {
        if (!_cough)
        {
            if (!GameSounds.Exists(CoughSound))
            {
                return;
            }
            _cough = GameSounds.Asset(CoughSound);
        }
        Utils.PlayFMODAsset(_cough, at);
    }

    // ---------- Who could come ----------

    private static void Look(Player player, float now)
    {
        if (now < _nextLook)
        {
            return;
        }
        _nextLook = now + LookEvery;
        for (int i = Helpers.Count - 1; i >= 0; i--)
        {
            Helper helper = Helpers[i];
            helper.Remote = NitroxBridge.FindRemote(helper.Id);
            GameObject body = NitroxBridge.BodyOf(helper.Remote);
            if (!body)
            {
                Helpers.RemoveAt(i); // They left.
                continue;
            }
            helper.Distance = Vector3.Distance(body.transform.position, player.transform.position);
            helper.Needs = BlackoutRules.Needs(helper.Distance, helper.Speed, helper.Delay);
        }
    }

    /// <summary>Whoever would be here first, of those who can come at all. Null when there is nobody.</summary>
    private static Helper Best(float now)
    {
        Helper best = null;
        foreach (Helper helper in Helpers)
        {
            if (helper.Able && now - helper.HeardAt < Fresh && (best == null || helper.Needs < best.Needs))
            {
                best = helper;
            }
        }
        return best;
    }

    /// <summary>
    /// Whether a friend can't come only because they have no air either. Whoever dived with you runs out at about the same
    /// time, and first has to go up for some. That is over in seconds, one way or the other.
    /// </summary>
    private static bool DoesAnyoneGasp(float now)
    {
        foreach (Helper helper in Helpers)
        {
            if (helper.Gasps && now - helper.HeardAt < Fresh)
            {
                return true;
            }
        }
        return false;
    }

    private static void Answered(ushort sender, Vector3 position, Quaternion rotation)
    {
        Player player = Player.main;
        if (!player || !player.IsSuffocating() || !NitroxBridge.InSession(out ushort me)
            || !BlackoutRules.UnpackHere(me, position, rotation, out float speed, out float delay, out bool able, out bool gasps,
                out int with))
        {
            return;
        }
        Helper helper = Helpers.Find(one => one.Id == sender);
        if (helper == null)
        {
            helper = new Helper { Id = sender, Name = NitroxBridge.NameOf(NitroxBridge.FindRemote(sender), sender) };
            Helpers.Add(helper);
            _nextLook = 0f; // How far away they are isn't known yet.
        }
        helper.HeardAt = Time.unscaledTime;
        helper.Speed = speed;
        helper.Delay = delay;
        helper.Able = able;
        helper.Gasps = gasps;
        helper.With = with;
    }

    private static void Received(ushort sender, byte data, Vector3 position, Quaternion rotation)
    {
        switch ((BlackoutNews)data)
        {
            case BlackoutNews.Here:
                Answered(sender, position, rotation);
                break;
            case BlackoutNews.Hold when _out && IsForMe(position):
                BlackoutTow.HeldBy(sender, Time.unscaledTime);
                break;
            case BlackoutNews.LetGo when _out && IsForMe(position):
                BlackoutTow.LetGoBy(sender);
                break;
            default:
                BlackoutHelp.Heard(sender, (BlackoutNews)data, position);
                break;
        }
    }

    private static bool IsForMe(Vector3 position) => NitroxBridge.InSession(out ushort me) && Mathf.RoundToInt(position.x) == me;

    // ---------- Hooks ----------

    // Postfix on Player.SuffocationUpdate(), which has just set how dark the screen is: black by now.
    public static void Suffocation_Postfix(Player __instance)
    {
        float now = Time.unscaledTime;
        bool wakes = now - _wokeAt < WakingUp;
        if ((!_out && !wakes) || !Guard.On)
        {
            return;
        }
        try
        {
            UnityEngine.UI.Graphic dark = uGUI.main.overlays.overlays[uGUI_Overlays.OutOfOxygen].graphic;
            if (_out)
            {
                dark.enabled = true;
                dark.canvasRenderer.SetAlpha(BlackoutRules.Darkness(now - _since, _heldShare));
            }
            else if (dark.enabled)
            {
                dark.canvasRenderer.SetAlpha(Mathf.Min(dark.canvasRenderer.GetAlpha(), Dark)); // Or it would flash black first.
            }
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
    }

    // Postfix on Player.IsFreeToInteract(), which hatches, ladders, items and tools all ask.
    public static void Free_Postfix(ref bool __result) => __result &= !_out;

    // Postfix on Player.CanBeAttacked(). What can't be hurt shouldn't be chewed on either.
    public static void Attacked_Postfix(ref bool __result) => __result &= !_out;

    // Prefix on Player.TryEject(). The button that gives up also gets you out of a seat. A ship that breaks up calls this
    // as well, and then it has to work.
    public static bool Eject_Prefix() => !_out || !GameInput.GetButtonHeld(GameInput.Button.Exit);

    // Postfix on PlayerMotor.Update(), which reads where you want to go.
    public static void Input_Postfix(ref Vector3 ___movementInputDirection, ref bool ___jumpPressed, ref bool ___sprintPressed)
    {
        if (_out)
        {
            ___movementInputDirection = Vector3.zero;
            ___jumpPressed = ___sprintPressed = false;
        }
    }
}
