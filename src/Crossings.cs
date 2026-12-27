using System;
using System.Collections.Generic;

namespace HundoBuddy;

/// <summary>
/// Settles where a thing is when two players move it in the same moment.
///
/// Nitrox shows a move at once in your own game, tells the server, and the server tells everyone else. Nobody is asked
/// first. So when both of you take the last battery, each game puts it into its own bag, then hears from the other that it
/// is in theirs, and believes that. After that each of you sees it in the other's bag. Nobody had it, until somebody
/// joined again. The same happens with any two moves that cross on the way.
///
/// Who is right can't be seen from the messages. But it doesn't matter who is, as long as both games agree. So whoever has
/// moved a thing and then hears of another move of it waits until it is quiet, and says once more where the thing is in
/// their own game. Then nothing is on its way any more that could cross with it. Every order of up to three moves each was
/// tried in a model: the two games and the server always agreed, also when only one of them knows this rule. Taking the
/// thing back at once, as one would think of first, still went wrong when it was also put back in the same moment.
///
/// When several games know the rule, the player with the lowest number says it first, and the others hear that and are
/// content.
/// </summary>
internal sealed class Crossings
{
    /// <summary>One thing that this game moved a moment ago.</summary>
    internal sealed class Watched
    {
        public Guid Id;

        /// <summary>Where this game's own player put it last. Whoever calls knows what it is.</summary>
        public object MyPlace;

        /// <summary>Seconds since then.</summary>
        public float SinceMine;

        /// <summary>Seconds since anybody moved it.</summary>
        public float Quiet;

        /// <summary>Two moves of it have crossed, so the games may see it in different places.</summary>
        public bool HasCrossed;

        /// <summary>
        /// They surely have. A friend's move that comes a few seconds after yours can also just be the next one, which does
        /// no harm to say again.
        /// </summary>
        public bool IsSure;

        /// <summary>Somebody else has said where it is.</summary>
        public bool WasSaid;
    }

    // Seconds. How long after a move of yours another one can still have crossed with it. A message takes a tenth of one,
    // but a game that loads something stands still for longer. Against a friend whose game doesn't know the rule it is
    // shorter: saying it again would take a thing out of their hand and put it back into it.
    private const float CrossesWithin = 10f, CrossesWithinAlone = 3f;

    private const float QuietFor = 2f;
    private const float SureWithin = 1f;

    // A little shorter, because the friend's clock started a little earlier.
    private const float WordAfter = 1.4f;

    // When a game stood still, the messages that piled up have to be heard first. So a pause doesn't count as quiet.
    private const float LongestFrame = 0.1f;

    private readonly Dictionary<Guid, Watched> _all = new();
    private readonly List<Watched> _done = new();

    public int Count => _all.Count;

    /// <summary>This game's own player moved a thing.</summary>
    public void Moved(Guid id, object place)
    {
        if (!_all.TryGetValue(id, out Watched one))
        {
            _all[id] = one = new Watched { Id = id };
        }
        if (one.WasSaid)
        {
            one.WasSaid = one.HasCrossed = false;
        }
        one.MyPlace = place;
        one.SinceMine = one.Quiet = 0f;
    }

    /// <summary>A message moved a thing. Nitrox tells only the others, so it is never about a move of your own.</summary>
    /// <param name="wasInMyBag">Nobody else can take anything out of your bag, so this one surely has crossed.</param>
    /// <param name="friendKnowsRule">Whether everyone else's game does.</param>
    /// <param name="isThere">
    /// This game sees it there already, so there is nothing to settle. Otherwise two games that agree would go on telling
    /// each other the same thing for the rest of the evening, because what one says is a move for the other.
    /// </param>
    public void Heard(Guid id, bool wasInMyBag, bool friendKnowsRule, bool isThere = false)
    {
        if (!_all.TryGetValue(id, out Watched one))
        {
            if (!wasInMyBag)
            {
                return;
            }
            _all[id] = one = new Watched { Id = id, SinceMine = CrossesWithin };
        }
        if (one.HasCrossed && one.Quiet >= WordAfter)
        {
            one.WasSaid = true; // After everything of yours had arrived, so this is where it stays.
        }
        else if (!one.WasSaid && (one.HasCrossed || wasInMyBag
            || (!isThere && one.SinceMine < (friendKnowsRule ? CrossesWithin : CrossesWithinAlone))))
        {
            one.IsSure = (one.HasCrossed && one.IsSure) || wasInMyBag || one.SinceMine < SureWithin;
            one.HasCrossed = true;
        }
        one.Quiet = 0f;
    }

    /// <summary>Called every frame.</summary>
    /// <param name="before">How many others would say it before this game does.</param>
    /// <param name="say">Tells everyone where the thing is in this game.</param>
    /// <param name="settled">It is quiet around a thing that had crossed, so where it is now is where it stays.</param>
    public void Tick(float seconds, int before, Action<Guid> say, Action<Watched> settled)
    {
        if (_all.Count == 0)
        {
            return;
        }
        seconds = Math.Min(seconds, LongestFrame);
        _done.Clear();
        foreach (KeyValuePair<Guid, Watched> pair in _all)
        {
            Watched one = pair.Value;
            one.SinceMine += seconds;
            one.Quiet += seconds;
            if (one.HasCrossed ? one.WasSaid || one.Quiet >= QuietFor * (1 + before) : one.SinceMine >= CrossesWithin)
            {
                _done.Add(one);
            }
        }
        foreach (Watched one in _done)
        {
            if (one.HasCrossed && !one.WasSaid)
            {
                one.HasCrossed = false;
                one.SinceMine = one.Quiet = 0f; // It counts as a move, so one that crosses with this is noticed too.
                say(one.Id);
                settled(one);
                continue;
            }
            _all.Remove(one.Id);
            if (one.WasSaid)
            {
                settled(one);
            }
        }
    }

    /// <summary>
    /// Things that crossed for sure and aren't settled yet, for when a friend leaves. In this game such a thing can be in
    /// their bag, and in theirs it was in yours. Their bag goes with them, so it has to be taken out before.
    /// </summary>
    public void Unsettled(List<Watched> into)
    {
        into.Clear();
        foreach (KeyValuePair<Guid, Watched> pair in _all)
        {
            if (pair.Value.HasCrossed && pair.Value.IsSure)
            {
                into.Add(pair.Value);
            }
        }
    }

    public void Clear() => _all.Clear();
}
