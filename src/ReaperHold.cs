using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// A Reaper Leviathan has somebody's Seamoth or Prawn Suit in its jaws.
///
/// Nitrox shares where the Reaper is and whom it is after, but not that it has grabbed something. So every game decides
/// that for itself, and also when it lets go, which is a matter of luck. In one game you were free and in the other you
/// were still being shaken. And what a friend did to help, such as throwing a gas pod, only happened in their own game.
///
/// Now the game of whoever sits in the vehicle decides, because there it takes the damage. It tells the others while it
/// lasts, and when it is over they let go as well. And a hit that makes the Reaper let go in one game does so in all.
/// Everyone sees a countdown and what helps, and the friend's marker turns red.
/// </summary>
internal static class ReaperHold
{
    private enum News : byte
    {
        Held = 1,  // It has me. Sent every second.
        Over = 2,  // It has let go of me.
        Hit = 3,   // I made it let go.
        Seen = 4,  // In my game it has somebody. Is that so?
    }

    private const string LetGoSound = "event:/creature/reaper/idle";
    private const float SayEvery = 1f, Silence = 3f, DecideAfter = 2.5f;
    private const float StillOnItsWay = 1.5f; // Seconds in which old news of a hold can still come in after its end.
    private const float Helps = 60f;     // Metres. Whoever is this near gets into the ship's log too.
    private const float Feels = 150f;    // Metres.
    private const float Blast = 3f;      // Metres around a torpedo.

    private sealed class Hold
    {
        public Guid Id;             // Of the Reaper.
        public ReaperLeviathan Reaper;
        public bool Mine, IsPrawn;
        public Vehicle Vehicle;     // Only when it is yours.
        public ushort Driver;
        public string Name;         // Of the driver.
        public float Since, HeardAt, BreaksIn, PerHit;
        public string Hint, Label;  // What to do yourself, and what a friend's marker says.
    }

    private static readonly HookGuard Guard = new("helping against a Reaper");
    private static readonly RescueText Text = new(240f, 34f);
    private static readonly List<Hold> Now = new();
    private static readonly List<ushort> Ids = new();

    private static ConfigEntry<bool> _on;
    private static float _nextSay, _nextText, _decideAt = float.PositiveInfinity;
    private static Guid _asked, _ended;
    private static float _endedAt = float.NegativeInfinity;
    private static bool _obeys;   // It lets go here because another game says so.
    private static string _words = "";
    private static FMODAsset _sound;

    /// <summary>It tells you how to get out of a reaper.</summary>
    internal static bool IsShown => Text.IsShown;

    public static void Bind(ConfigFile config) => _on = config.Bind("Vehicles", "ReaperRescue", true,
        "When a Reaper Leviathan grabs a Seamoth or Prawn Suit, both of you see a countdown and what helps, and the driver's marker turns red. "
        + "Electricity, gas or any torpedo makes it let go in both games.");

    public static void Register()
    {
        PeerEvents.Listen(PeerEvents.ReaperHold, Received);
        Hooks.Add(Hooks.Game, "ReaperLeviathan", "GrabVehicle", typeof(ReaperHold), postfix: nameof(Grab_Postfix));
        Hooks.Add(Hooks.Game, "ReaperLeviathan", "ReleaseVehicle", typeof(ReaperHold), prefix: nameof(Release_Prefix));
        Hooks.Add(Hooks.Game, "ReaperLeviathan", "OnTakeDamage", typeof(ReaperHold), prefix: nameof(Damage_Prefix));
        Hooks.Add(Hooks.Game, "SeamothTorpedo", "Explode", typeof(ReaperHold), prefix: nameof(Explode_Prefix));
    }

    /// <summary>Called every frame.</summary>
    public static void Tick()
    {
        float now = Time.unscaledTime;
        if (now >= _decideAt)
        {
            _decideAt = float.PositiveInfinity;
            if (Find(_asked) == null)
            {
                Say(News.Over, _asked, 0f); // In the game of whoever sits in it, nothing holds it.
            }
        }
        if (Now.Count == 0)
        {
            return;
        }
        for (int i = Now.Count - 1; i >= 0; i--)
        {
            Hold hold = Now[i];
            if (hold.Mine ? !hold.Vehicle || !IsHeldHere(hold) : now - hold.HeardAt > Silence && !IsHeldHere(hold))
            {
                if (hold.Mine)
                {
                    Say(News.Over, hold.Id, 0f);
                }
                End(hold, freed: false);
            }
        }
        if (Now.Count == 0 || !Player.main || !_on.Value)
        {
            Text.Hide();
            return;
        }
        if (now >= _nextSay)
        {
            _nextSay = now + SayEvery;
            foreach (Hold hold in Now)
            {
                if (hold.Mine)
                {
                    Measure(hold, now);
                    Say(News.Held, hold.Id, ReaperRules.Pack(hold.BreaksIn, now - hold.Since, hold.IsPrawn));
                }
            }
        }
        if (Blackout.IsOut || BlackoutHelp.IsShown)
        {
            Text.Hide(); // Those lines are in the same place, and more urgent.
            return;
        }
        Show(now);
    }

    public static void Reset()
    {
        Now.Clear();
        Text.Remove();
        _decideAt = float.PositiveInfinity;
    }

    // ---------- What it looks like ----------

    private static void Show(float now)
    {
        if (now < _nextText)
        {
            return;
        }
        _nextText = now + 0.25f;
        Hold first = null;
        foreach (Hold hold in Now)
        {
            float left = hold.BreaksIn >= ReaperRules.Holds ? hold.BreaksIn : Mathf.Max(0f, hold.BreaksIn - (now - hold.HeardAt));
            float held = now - hold.Since;
            if (hold.Mine)
            {
                first = hold; // Your own trouble comes first.
                _words = ReaperRules.ForDriver(hold.IsPrawn, left, held, hold.Hint);
                continue;
            }
            string label = ReaperRules.Label(left, held);
            if (label != hold.Label)
            {
                FriendWatch.Alarm(hold.Driver, hold.Label = label);
            }
            if (first == null)
            {
                first = hold;
                float distance = Vector3.Distance(PlaceOf(hold), Player.main.transform.position);
                _words = ReaperRules.ForFriend(ChatText.Literal(hold.Name), hold.IsPrawn, distance, left, held);
            }
        }
        Text.Show(_words, new Color(1f, 0.55f, 0.45f, 0.95f));
    }

    private static Vector3 PlaceOf(Hold hold)
    {
        if (hold.Mine)
        {
            return hold.Vehicle.transform.position;
        }
        GameObject body = NitroxBridge.BodyOf(NitroxBridge.FindRemote(hold.Driver));
        return body ? body.transform.position : hold.Reaper ? hold.Reaper.transform.position : Player.main.transform.position;
    }

    private static void Measure(Hold hold, float now)
    {
        hold.HeardAt = now;
        hold.BreaksIn = ReaperRules.BreaksIn(hold.Vehicle.liveMixin.health, hold.PerHit, now - hold.Since);
        Equipment modules = hold.Vehicle.modules;
        hold.Hint = ReaperRules.Hint(hold.IsPrawn, modules != null && modules.GetCount(TechType.SeamothElectricalDefense) > 0,
            modules != null && modules.GetCount(TechType.SeamothTorpedoModule) > 0, ReaperRules.Judge(hold.BreaksIn, now - hold.Since));
        if (Player.main.currentMountedVehicle != hold.Vehicle)
        {
            hold.Hint = "Get away from it!"; // You got out.
        }
    }

    // ---------- How it begins and ends ----------

    // Postfix on ReaperLeviathan.GrabVehicle(vehicle, type), in every game on its own.
    public static void Grab_Postfix(ReaperLeviathan __instance, Vehicle __0)
    {
        if (!Guard.On || !_on.Value || !Player.main || !__0 || !NitroxBridge.InSession(out _))
        {
            return;
        }
        try
        {
            bool mine = Player.main.currentMountedVehicle == __0;
            ushort driver = 0;
            object remote = null;
            if (!mine && !FindDriver(__0, out driver, out remote))
            {
                return; // An empty one.
            }
            if (!NitroxBridge.Systems.TryGetGuid(__instance.gameObject, out Guid id))
            {
                id = Guid.NewGuid(); // Nitrox doesn't share this one. It still counts down here.
            }
            Hold hold = Find(id) ?? Add(id);
            float now = Time.unscaledTime;
            hold.Reaper = __instance;
            hold.Mine = mine;
            hold.IsPrawn = __0 is Exosuit;
            hold.Driver = driver;
            hold.Name = mine ? "" : NitroxBridge.NameOf(remote, driver);
            hold.Vehicle = __0;
            hold.Since = hold.HeardAt = now;
            hold.PerHit = DamageSystem.CalculateDamage(__instance.seamothDamagePerSecond, DamageType.Normal, __0.gameObject);
            Measure(hold, now);
            _nextText = _nextSay = 0f;
            if (mine)
            {
                Haptics.Buzz(Haptics.Hand.Both, 0.4f, 35f, 1f);
            }
            else
            {
                Say(News.Seen, id, driver);
                Warn();
            }
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
    }

    // Prefix on ReaperLeviathan.ReleaseVehicle(). The game calls this when the time is up, when it was hit, and when the
    // Reaper or the vehicle is gone.
    public static void Release_Prefix(ReaperLeviathan __instance)
    {
        if (Now.Count == 0 || _obeys || !Guard.On)
        {
            return;
        }
        try
        {
            foreach (Hold hold in Now)
            {
                if (hold.Mine && ReferenceEquals(hold.Reaper, __instance))
                {
                    Say(News.Over, hold.Id, 0f);
                    End(hold, freed: false);
                    return;
                }
            }
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
    }

    // Prefix on ReaperLeviathan.OnTakeDamage(info). These two are what the game itself lets it go for. The hit counts here
    // even when it has already let go in this game, because in the one that decides it may not have.
    public static void Damage_Prefix(ReaperLeviathan __instance, DamageInfo __0)
    {
        if (Now.Count > 0 && __0 != null && __0.type is DamageType.Electrical or DamageType.Poison)
        {
            Hit(__instance);
        }
    }

    // Prefix on SeamothTorpedo.Explode(). The game only counts the gas in one. Everyone expects the others to help too.
    public static void Explode_Prefix(SeamothTorpedo __instance)
    {
        if (Now.Count == 0 || !Guard.On)
        {
            return;
        }
        try
        {
            foreach (Collider near in Physics.OverlapSphere(__instance.transform.position, Blast))
            {
                ReaperLeviathan reaper = near.GetComponentInParent<ReaperLeviathan>();
                if (reaper)
                {
                    Hit(reaper);
                    return;
                }
            }
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
    }

    private static void Hit(ReaperLeviathan reaper)
    {
        if (!Guard.On || !_on.Value)
        {
            return;
        }
        try
        {
            Hold hold = null;
            foreach (Hold one in Now)
            {
                if (ReferenceEquals(one.Reaper, reaper) || (NitroxBridge.Systems.TryGetGuid(reaper.gameObject, out Guid id) && one.Id == id))
                {
                    hold = one;
                    break;
                }
            }
            if (hold != null)
            {
                Say(News.Hit, hold.Id, 0f);
                LetGo(reaper);
                End(hold, freed: true);
            }
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
    }

    private static void LetGo(ReaperLeviathan reaper)
    {
        if (!reaper || !reaper.IsHoldingVehicle())
        {
            return;
        }
        _obeys = true;
        try
        {
            reaper.ReleaseVehicle();
        }
        finally
        {
            _obeys = false;
        }
    }

    /// <param name="freed">Somebody made it let go.</param>
    private static void End(Hold hold, bool freed)
    {
        Now.Remove(hold);
        _ended = hold.Id;
        _endedAt = Time.unscaledTime;
        if (!hold.Mine)
        {
            FriendWatch.Alarm(hold.Driver, null);
        }
        if (Now.Count == 0)
        {
            Text.Hide();
        }
        Player me = Player.main;
        if (!freed || !me)
        {
            return;
        }
        float distance = Vector3.Distance(PlaceOf(hold), me.transform.position);
        if (distance < Feels)
        {
            Haptics.Buzz(Haptics.Hand.Both, 0.25f, 40f, 1f);
            PlaySound(PlaceOf(hold));
        }
        if (hold.Mine)
        {
            GameMessages.ShowUrgent("The Reaper let go of you. Get away from it!");
            ShipsLog.FreedFromReaper(Helpers(me), hold.IsPrawn, (int)Ocean.GetDepthOf(me.gameObject));
        }
        else
        {
            GameMessages.ShowUrgent($"The Reaper let go of {hold.Name}.");
        }
    }

    private static void PlaySound(Vector3 at)
    {
        if (!_sound)
        {
            if (!GameSounds.Exists(LetGoSound))
            {
                return;
            }
            _sound = GameSounds.Asset(LetGoSound);
        }
        FMODUWE.PlayOneShot(_sound, at);
    }

    private static void Warn()
    {
        for (int beat = 0; beat < 3; beat++)
        {
            Haptics.Buzz(Haptics.Hand.Both, 0.2f, 45f, 0.8f, 0.35f * beat);
        }
    }

    // ---------- Who ----------

    private static Hold Find(Guid id)
    {
        foreach (Hold hold in Now)
        {
            if (hold.Id == id)
            {
                return hold;
            }
        }
        return null;
    }

    private static Hold Add(Guid id)
    {
        var hold = new Hold { Id = id };
        Now.Add(hold);
        return hold;
    }

    private static bool IsHeldHere(Hold hold) => hold.Reaper && hold.Reaper.IsHoldingVehicle();

    private static bool FindDriver(Vehicle vehicle, out ushort driver, out object remote)
    {
        NitroxBridge.RemotePlayerIds(Ids);
        foreach (ushort id in Ids)
        {
            remote = NitroxBridge.FindRemote(id);
            if (NitroxBridge.Vehicles.Of(remote) == vehicle)
            {
                driver = id;
                return true;
            }
        }
        driver = 0;
        remote = null;
        return false;
    }

    private static string[] Helpers(Player me)
    {
        var names = new List<string> { NitroxBridge.MyName() };
        NitroxBridge.RemotePlayerIds(Ids);
        foreach (ushort id in Ids)
        {
            object remote = NitroxBridge.FindRemote(id);
            GameObject body = NitroxBridge.BodyOf(remote);
            if (body && (body.transform.position - me.transform.position).sqrMagnitude < Helps * Helps)
            {
                names.Add(NitroxBridge.NameOf(remote, id));
            }
        }
        return names.ToArray();
    }

    // ---------- Between the games ----------

    private static void Say(News what, Guid reaper, float value)
    {
        ItemId.Pack(reaper, value, out Vector3 position, out Quaternion rotation);
        PeerEvents.Send(PeerEvents.ReaperHold, (byte)what, position, rotation);
    }

    private static void Received(ushort sender, byte data, Vector3 position, Quaternion rotation)
    {
        if (!_on.Value || !Guard.On || !Player.main || WaitScreen.IsWaiting || !ItemId.Unpack(position, rotation, out Guid id, out float value))
        {
            return;
        }
        float now = Time.unscaledTime;
        Hold hold = Find(id);
        switch ((News)data)
        {
            case News.Held when hold == null && id == _ended && now - _endedAt < StillOnItsWay:
                break;
            case News.Held when hold is not { Mine: true }:
                ReaperRules.Unpack(value, out float breaksIn, out float held, out bool isPrawn);
                if (hold == null)
                {
                    hold = Add(id);
                    hold.Reaper = ReaperOf(id);
                    _nextText = 0f;
                    Warn();
                }
                hold.Driver = sender;
                hold.Name = NitroxBridge.NameOf(NitroxBridge.FindRemote(sender), sender);
                hold.IsPrawn = isPrawn;
                hold.BreaksIn = breaksIn;
                hold.Since = now - held;
                hold.HeardAt = now;
                break;
            case News.Over when hold is { Mine: false }:
                LetGo(hold.Reaper);
                End(hold, freed: false);
                break;
            case News.Hit when hold != null:
                LetGo(hold.Reaper);
                End(hold, freed: true);
                break;
            case News.Seen when hold == null && NitroxBridge.InSession(out ushort me) && Mathf.RoundToInt(value) == me:
                _asked = id;
                _decideAt = now + DecideAfter; // This game may be about to see the same thing.
                break;
        }
    }

    private static ReaperLeviathan ReaperOf(Guid id)
    {
        GameObject found = NitroxBridge.Systems.Find(id);
        return found ? found.GetComponent<ReaperLeviathan>() : null;
    }
}
