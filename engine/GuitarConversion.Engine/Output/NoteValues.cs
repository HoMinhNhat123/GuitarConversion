namespace GuitarConversion.Engine.Output;

/// <summary>A written note value. A tuplet value has <see cref="ActualNotes"/> in the time of <see cref="NormalNotes"/>.</summary>
public sealed record NoteValue(long Ticks, string Type, int Dots, int ActualNotes = 1, int NormalNotes = 1)
{
    public bool IsTuplet => ActualNotes != NormalNotes;
}

/// <summary>Splits a duration into note values that can be written and tied, always summing to exactly the input.</summary>
public static class NoteValues
{
    private static readonly string[] Types = ["breve", "whole", "half", "quarter", "eighth", "16th", "32nd", "64th", "128th"];
    private static readonly (int Actual, int Normal)[] Tuplets = [(3, 2), (5, 4), (6, 4), (7, 4), (9, 8), (7, 8)];

    public static IReadOnlyList<NoteValue> Decompose(long ticks, int ticksPerQuarter)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(ticksPerQuarter);
        var result = new List<NoteValue>();
        var remaining = ticks;
        while (remaining > 0)
        {
            var exact = Exact(remaining, ticksPerQuarter) ?? Tuplet(remaining, ticksPerQuarter);
            if (exact is not null)
            {
                result.Add(exact);
                break;
            }

            var largest = Plain(ticksPerQuarter).Where(v => v.Ticks <= remaining).MaxBy(v => v.Ticks);
            if (largest is null)
            {
                // Smaller than any writable value. Keep the exact duration so the measure still adds up.
                result.Add(new NoteValue(remaining, Types[^1], 0));
                break;
            }

            result.Add(largest);
            remaining -= largest.Ticks;
        }

        return result;
    }

    private static NoteValue? Exact(long ticks, int ticksPerQuarter) =>
        Plain(ticksPerQuarter).FirstOrDefault(v => v.Ticks == ticks);

    private static NoteValue? Tuplet(long ticks, int ticksPerQuarter)
    {
        foreach (var (actual, normal) in Tuplets)
        {
            if (ticks * actual % normal != 0)
            {
                continue;
            }

            var written = Exact(ticks * actual / normal, ticksPerQuarter);
            if (written is not null && written.Dots == 0)
            {
                return written with { Ticks = ticks, ActualNotes = actual, NormalNotes = normal };
            }
        }

        return null;
    }

    /// <summary>All plain and single-dotted values that are a whole number of ticks.</summary>
    private static IEnumerable<NoteValue> Plain(int ticksPerQuarter)
    {
        var breve = ticksPerQuarter * 8L;
        for (var i = 0; i < Types.Length; i++)
        {
            var divisor = 1L << i;
            if (breve % divisor != 0)
            {
                yield break;
            }

            var value = breve / divisor;
            yield return new NoteValue(value, Types[i], 0);
            if (value % 2 == 0 && i > 0)
            {
                yield return new NoteValue(value * 3 / 2, Types[i], 1);
            }
        }
    }
}
