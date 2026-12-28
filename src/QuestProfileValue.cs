using System;

namespace HundoBuddy;

/// <summary>
/// One number of the picture that the Quest 3 profile keeps low, and what it was before. It never makes anything dearer
/// than the player has it, and gives back exactly what it found.
///
/// Whoever changes the number meanwhile has the last word: then it isn't ours any more, and nothing is put back over it.
/// </summary>
internal sealed class QuestProfileValue
{
    private const float Same = 0.0005f;

    private readonly Func<float> _read;
    private readonly Action<float> _write;

    public QuestProfileValue(string name, Func<float> read, Action<float> write)
    {
        Name = name;
        _read = read;
        _write = write;
    }

    public string Name { get; }

    /// <summary>What the player has. Only right while it is ours.</summary>
    public float Theirs { get; private set; }

    /// <summary>What we have put there.</summary>
    public float Ours { get; private set; }

    public bool IsOurs { get; private set; }

    /// <summary>What is there now.</summary>
    public float Now => _read();

    /// <summary>Somebody else has put another number there since.</summary>
    public bool WasChanged => IsOurs && !IsSame(_read(), Ours);

    public static bool IsSame(float a, float b) => Math.Abs(a - b) < Same;

    /// <summary>From now on it is ours, and as low as this. What the player has himself is never exceeded.</summary>
    public void Take(float most)
    {
        if (!IsOurs)
        {
            Theirs = Ours = _read();
            IsOurs = true;
        }
        Set(most);
    }

    /// <summary>Another number for one that is ours.</summary>
    public void Set(float most)
    {
        float wanted = Math.Min(most, Theirs);
        if (IsOurs && !IsSame(wanted, Ours))
        {
            Ours = wanted;
            _write(wanted);
        }
    }

    /// <summary>The player has it back, unless somebody has changed it since.</summary>
    public void Give()
    {
        if (IsOurs && !WasChanged && !IsSame(Ours, Theirs))
        {
            _write(Theirs);
        }
        IsOurs = false;
    }

    /// <summary>It isn't ours any more, and what is there now stays.</summary>
    public void Drop() => IsOurs = false;
}
