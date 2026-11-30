using GuitarConversion.Engine.Guitar;

namespace GuitarConversion.Engine.Arrangement;

/// <summary>One way to play an event. Index i of the arrays describes note i of the event; string -1 means dropped.</summary>
internal sealed class Voicing
{
    public required int[] Strings { get; init; }
    public required int[] Frets { get; init; }
    public required double StaticCost { get; init; }
    public required int Dropped { get; init; }
}

/// <summary>
/// Lists the cheapest hand shapes for an event, ignoring what comes before and after.
/// Results are cached by pitch content, because real music repeats the same chords constantly.
/// </summary>
internal sealed class VoicingGenerator
{
    public const double DropMelodyCost = 60;
    public const double DropBassCost = 8;
    public const double DropInnerCost = 3;

    private const int PerPositionLimit = 6;
    private const int TotalLimit = 36;

    private readonly int[] _openPitches;
    private readonly int _maxFret;
    private readonly int _maxSpan;
    private readonly Dictionary<string, Voicing[]> _cache = new(StringComparer.Ordinal);

    public VoicingGenerator(IReadOnlyList<int> openPitchesLowToHigh, int maxFret, int maxSpan)
    {
        _openPitches = [.. openPitchesLowToHigh];
        _maxFret = maxFret;
        _maxSpan = maxSpan;
    }

    public IReadOnlyList<Voicing> For(ArrangeEvent e)
    {
        var key = string.Join(',', e.Notes.Select(n => $"{n.Midi}:{(int)n.Role}"));
        if (!_cache.TryGetValue(key, out var voicings))
        {
            voicings = Generate(e.Notes);
            _cache[key] = voicings;
        }

        return voicings;
    }

    private Voicing[] Generate(IReadOnlyList<ArrangeNote> notes)
    {
        var count = notes.Count;
        var strings = new int[count];
        var frets = new int[count];
        var used = new bool[_openPitches.Length];
        var results = new List<Voicing>();

        void Search(int index, int minFret, int maxFret, double dropCost, int dropped)
        {
            if (index == count)
            {
                var cost = Evaluate(notes, strings, frets, dropCost);
                if (cost is not null)
                {
                    results.Add(new Voicing { Strings = [.. strings], Frets = [.. frets], StaticCost = cost.Value, Dropped = dropped });
                }

                return;
            }

            var placed = false;
            for (var s = 0; s < _openPitches.Length; s++)
            {
                var fret = notes[index].Midi - _openPitches[s];
                if (used[s] || fret < 0 || fret > _maxFret)
                {
                    continue;
                }

                var newMin = fret > 0 ? Math.Min(minFret, fret) : minFret;
                var newMax = fret > 0 ? Math.Max(maxFret, fret) : maxFret;
                if (newMin != int.MaxValue && newMax - newMin > _maxSpan)
                {
                    continue;
                }

                used[s] = true;
                strings[index] = s;
                frets[index] = fret;
                Search(index + 1, newMin, newMax, dropCost, dropped);
                used[s] = false;
                placed = true;
            }

            // A melody note is only given up when there is genuinely nowhere to put it.
            var role = notes[index].Role;
            if (role != NoteRole.Melody || !placed)
            {
                strings[index] = -1;
                frets[index] = -1;
                Search(index + 1, minFret, maxFret, dropCost + DropCost(role), dropped + 1);
            }
        }

        Search(0, int.MaxValue, int.MinValue, 0, 0);

        // Keep the cheapest few shapes at every hand position, so the search can still choose to stay up the neck.
        return results
            .OrderBy(v => v.StaticCost)
            .GroupBy(LowestFret)
            .SelectMany(g => g.Take(PerPositionLimit))
            .OrderBy(v => v.StaticCost)
            .Take(TotalLimit)
            .ToArray();
    }

    private double? Evaluate(IReadOnlyList<ArrangeNote> notes, int[] strings, int[] frets, double dropCost)
    {
        var positions = new List<FretPosition>(notes.Count);
        for (var i = 0; i < notes.Count; i++)
        {
            if (strings[i] >= 0)
            {
                positions.Add(new FretPosition(strings[i], frets[i]));
            }
        }

        var shape = HandShape.Assess(positions, _maxSpan);
        if (!shape.Playable)
        {
            return null;
        }

        var cost = dropCost;
        var lowest = int.MaxValue;
        var highest = 0;
        foreach (var p in positions)
        {
            if (p.Fret > 0)
            {
                cost += 0.15 + (0.02 * p.Fret);
                lowest = Math.Min(lowest, p.Fret);
                highest = Math.Max(highest, p.Fret);
            }
        }

        if (highest > 0)
        {
            cost += 0.06 * highest;
            if (highest > 12)
            {
                cost += 0.25 * (highest - 12);
            }

            // Stretches are harder near the nut, where the frets are wider apart.
            var nearNut = 1 + (0.5 * Math.Max(0, 7 - lowest) / 7.0);
            cost += shape.Span * shape.Span * 0.3 * nearNut;
        }

        if (shape.FingersNeeded == HandShape.Fingers)
        {
            cost += 0.4;
        }

        if (shape.UsesBarre)
        {
            cost += 1.0;
        }

        // A higher note on a lower string makes the voicing awkward to read and to pick.
        for (var i = 0; i < notes.Count; i++)
        {
            for (var j = 0; j < notes.Count; j++)
            {
                if (strings[i] >= 0 && strings[j] >= 0 && notes[i].Midi > notes[j].Midi && strings[i] < strings[j])
                {
                    cost += 2.5;
                }
            }
        }

        return cost;
    }

    private static int LowestFret(Voicing v)
    {
        var lowest = 0;
        foreach (var fret in v.Frets)
        {
            if (fret > 0 && (lowest == 0 || fret < lowest))
            {
                lowest = fret;
            }
        }

        return lowest;
    }

    private static double DropCost(NoteRole role) => role switch
    {
        NoteRole.Melody => DropMelodyCost,
        NoteRole.Bass => DropBassCost,
        _ => DropInnerCost,
    };
}
