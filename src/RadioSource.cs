using System;
using System.Globalization;

namespace HundoBuddy;

/// <summary>What the ship's radio knows about you, for whatever plays the music. Every frame.</summary>
internal struct RadioHeard
{
    /// <summary>Seconds that run on whatever the game does.</summary>
    public float Now;

    /// <summary>The radio stands at this source. If not, it has to be silent and leave nothing behind.</summary>
    public bool IsChosen;

    /// <summary>And you can hear the set: the ship has power, and you are aboard. One that is for all is also heard near the hull.</summary>
    public bool IsHeard;

    /// <summary>You are aboard, and not only near the hull.</summary>
    public bool IsAboard;

    /// <summary>How much of it gets to you, 0 to 1: the way to the set, bulkheads, alarms and voices.</summary>
    public float Loud;

    /// <summary>The left knob, 0 to 1. Only yours.</summary>
    public float Knob;

    /// <summary>
    /// Only when IsForAll: what plays, as it was given to ShipRadio.Share, on this PC or on a friend's. It comes from outside.
    /// Null while nothing of it plays for everybody, and you only have its list in front of you.
    /// </summary>
    public string Tune;

    /// <summary>Only when IsForAll: where in it everybody has to be by now, in seconds. Below 0 it hasn't begun yet.</summary>
    public double Into;

    /// <summary>Only when IsForAll: you say what comes next. You chose it, or whoever did has left or listens to their own music.</summary>
    public bool IsYours;
}

/// <summary>One line of the set's own list while it stands at a source.</summary>
internal sealed class RadioRow
{
    public string Text = "", Hint = ""; // Without a text there is no line.
    public bool IsChosen;
    public Action Pressed;
}

/// <summary>
/// Something other than the game's pieces and your own files that the ship's radio can stand at. It has one place on the
/// dial, before the game's pieces, and what plays there is up to it. The set, the messages to friends and how loud it is
/// all go through this, so another one is a file of its own and a line in RadioSources.
///
/// There are two kinds. Your own music (IsForAll is false): everybody has their own, friends only read that you listen to
/// something. Or the same for everybody aboard: then it calls ShipRadio.Share with a short text that says what plays, and
/// every game gets that text and the second that everybody has to be at, also a game that comes later.
///
/// Everything here is called on the game's thread and must never wait. If one throws again and again, it is taken off
/// the dial, and the radio goes on without it.
/// </summary>
internal abstract class RadioSource
{
    /// <summary>Travels to friends, so it never changes, and 0 isn't one.</summary>
    public abstract byte Number { get; }

    /// <summary>What it is called.</summary>
    public abstract string Name { get; }

    /// <summary>Its line on the dial, for somebody who doesn't know yet what it is. Not longer than a row of the set.</summary>
    public virtual string OnDial => Name;

    public virtual bool IsForAll => false;

    /// <summary>Whether it can be chosen at all now. If not, it has no place on the dial.</summary>
    public virtual bool IsOffered => true;

    /// <summary>It plays, or will in a moment: the key says Stop. Not asked when IsForAll, because then the radio knows.</summary>
    public virtual bool IsOn => false;

    /// <summary>Only when IsForAll: you pressed something that it will share in a moment. Walking away doesn't take it back.</summary>
    public virtual bool IsAboutTo => false;

    /// <summary>You hear it right now, so the game's own music steps back.</summary>
    public abstract bool Sounds { get; }

    /// <summary>The two lines in the window. Asked twice a second while somebody can read them.</summary>
    public abstract string Title { get; }

    public abstract string State { get; }

    /// <summary>
    /// Its own list, four to a page. Everything else on the dial comes after it, and the set adds a line that leads there.
    /// </summary>
    public virtual int Rows => 0;

    public virtual RadioRow RowAt(int row) => null;

    /// <summary>
    /// What it has to ask before it can play, for a page of its own over the list: a heading, and more lines under it.
    /// Null when there is nothing to ask. Asked twice a second while you are at the set.
    /// </summary>
    public virtual string[] Question => null;

    /// <summary>You pressed OK or No on that page.</summary>
    public virtual void Answer(bool isYes)
    {
    }

    /// <summary>
    /// You chose it on the dial. One that is for all can leave it at that and only show its list, so that what plays goes
    /// on until you have chosen something there.
    /// </summary>
    public virtual void Open() => Play();

    /// <summary>
    /// You pressed Play while it was off. If it is for all, it can call ShipRadio.Share now or later, also from a line of
    /// its list. What plays goes on until then.
    /// </summary>
    public abstract void Play();

    /// <summary>You pressed Stop. Not called when IsForAll: there it is no longer chosen from the next frame on.</summary>
    public virtual void Stop()
    {
    }

    public abstract void Next();

    /// <summary>To what played before this.</summary>
    public abstract void Back();

    /// <summary>Once, when the plugin starts, also for single-player.</summary>
    public virtual void Start()
    {
    }

    /// <summary>Every frame of a session with friends, and shortly after it, also while it isn't chosen.</summary>
    public abstract void Tick(in RadioHeard heard);

    /// <summary>The session with friends is over.</summary>
    public virtual void Reset()
    {
    }

    /// <summary>The game ends right after this. The only place that may wait, for a quarter of a second or so.</summary>
    public virtual void Quit()
    {
    }
}

/// <summary>All there are, and what keeps one that fails from taking the radio with it.</summary>
internal static class RadioSources
{
    private const int MostFailures = 5;

    /// <summary>In the order they have on the dial. To add one: its own file, and its line here.</summary>
    internal static RadioSource[] All = { new PcMusic(), new TubeSource() };

    private static int[] _failures = new int[256]; // By number.

    /// <summary>Those that can be chosen now.</summary>
    public static RadioSource[] Dial => Array.TrueForAll(All, Offers) ? All : Array.FindAll(All, Offers);

    public static bool Offers(RadioSource source) => Has(source) && Ask(source, one => one.IsOffered, false);

    /// <summary>Null when there is none. Asked every frame, so it makes no garbage.</summary>
    public static RadioSource Of(long number)
    {
        foreach (RadioSource one in All)
        {
            if (one.Number == number)
            {
                return one;
            }
        }
        return null;
    }

    public static bool Has(RadioSource source) => source != null && Array.IndexOf(All, source) >= 0;

    public static void Start() => ForEach(one => one.Start());

    public static void Reset() => ForEach(one => one.Reset());

    public static void Quit() => ForEach(one => one.Quit());

    /// <summary>The radio has failed too often and won't run again, so nobody could stop them any more.</summary>
    public static void TurnedOff()
    {
        Quit();
        All = Array.Empty<RadioSource>();
    }

    /// <param name="chosen">The one the radio stands at, or null.</param>
    /// <param name="heard">For that one. The others only get the time.</param>
    /// <returns>Whether you hear the one that is chosen.</returns>
    public static bool Tick(RadioSource chosen, in RadioHeard heard)
    {
        bool sounds = false;
        var silent = new RadioHeard { Now = heard.Now };
        foreach (RadioSource one in All)
        {
            try
            {
                bool isChosen = ReferenceEquals(one, chosen);
                one.Tick(isChosen ? heard : silent);
                sounds |= isChosen && one.Sounds;
            }
            catch (Exception e)
            {
                Failed(one, e);
            }
        }
        return sounds;
    }

    /// <summary>One thing with one of them, for whoever presses a key.</summary>
    public static void Do(RadioSource source, Action<RadioSource> what)
    {
        try
        {
            what(source);
        }
        catch (Exception e)
        {
            Failed(source, e);
        }
    }

    /// <summary>Something that it says.</summary>
    /// <param name="otherwise">When it can't.</param>
    public static T Ask<T>(RadioSource source, Func<RadioSource, T> what, T otherwise)
    {
        try
        {
            return what(source);
        }
        catch (Exception e)
        {
            Failed(source, e);
            return otherwise;
        }
    }

    private static void ForEach(Action<RadioSource> what)
    {
        foreach (RadioSource one in All)
        {
            Do(one, what);
        }
    }

    /// <summary>Something in one of them went wrong. After a few times it is taken off the dial.</summary>
    internal static void Failed(RadioSource source, Exception e)
    {
        Plugin.LogOnce("radio-source-" + source.Number, $"\"{source.Name}\" on the ship's radio: something went wrong. The rest of the radio goes on. {e}");
        if (++_failures[source.Number] == MostFailures)
        {
            All = Array.FindAll(All, one => one != source); // A new list: somebody may be going through the old one.
            try
            {
                source.Quit();
            }
            catch (Exception)
            {
                // It has had its chance.
            }
        }
    }
}

/// <summary>What a radio plays for everybody aboard from a source: the text that goes to friends by PeerMail. Pure code.</summary>
internal struct RadioTune
{
    internal const int LongestText = 1000;
    private const string Version = "1";

    public long Ship, Start; // As in RadioNote.
    public byte Source;
    public string Text;

    public string Pack() => string.Join("|", Version, Source.ToString(CultureInfo.InvariantCulture), Ship.ToString("x", CultureInfo.InvariantCulture),
        Start.ToString("x", CultureInfo.InvariantCulture), MailCodec.Pack(Text));

    /// <summary>False for anything that Pack didn't make.</summary>
    public static bool Unpack(string mail, out RadioTune tune)
    {
        tune = default;
        string[] parts = mail.Split('|');
        const NumberStyles Hex = NumberStyles.AllowHexSpecifier;
        if (parts.Length != 5 || parts[0] != Version || !byte.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out tune.Source)
            || !long.TryParse(parts[2], Hex, CultureInfo.InvariantCulture, out tune.Ship) || !RadioNote.IsNumber(tune.Ship) || tune.Ship == 0
            || !long.TryParse(parts[3], Hex, CultureInfo.InvariantCulture, out tune.Start) || !RadioNote.IsNumber(tune.Start))
        {
            return false;
        }
        tune.Text = MailCodec.Unpack(parts[4]);
        return tune.Text != null && tune.Text.Length <= LongestText;
    }
}
