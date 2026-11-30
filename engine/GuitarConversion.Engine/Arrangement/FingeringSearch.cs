using GuitarConversion.Engine.Guitar;

namespace GuitarConversion.Engine.Arrangement;

/// <summary>
/// Picks one voicing per event so the whole piece is comfortable to play, using beam search.
/// Each hypothesis remembers which notes are still ringing and where the hand sits, so the cost
/// covers position shifts and notes that must be released early, not just individual chord shapes.
/// </summary>
internal sealed class FingeringSearch
{
    private const int BeamWidth = 40;

    /// <summary>A one-finger-per-fret hand covers four frets: its position fret plus three more.</summary>
    private const int HandWindow = 3;

    private readonly VoicingGenerator _voicings;
    private readonly int _maxSpan;
    private readonly double _secondsPerTick;

    public FingeringSearch(VoicingGenerator voicings, int maxSpan, double secondsPerTick)
    {
        _voicings = voicings;
        _maxSpan = maxSpan;
        _secondsPerTick = secondsPerTick;
    }

    private readonly record struct Ringing(int String, int Fret, int NoteId, int Midi, long End, NoteRole Role);

    private sealed class Hypothesis
    {
        public required Hypothesis? Previous { get; init; }
        public required ArrangeEvent? Event { get; init; }
        public required Voicing? Voicing { get; init; }
        public required Ringing[] Ringing { get; init; }
        public required (int NoteId, long At)[] Releases { get; init; }
        public required int Position { get; init; }
        public required double Cost { get; init; }
    }

    public sealed record Placement(ArrangeNote Note, int StringIndex, int Fret);

    public sealed record Result(IReadOnlyList<Placement> Placements, IReadOnlyDictionary<int, long> ReleasedAt, int Dropped, double Cost);

    public Result Run(IReadOnlyList<ArrangeEvent> events, CancellationToken cancellationToken)
    {
        var beam = new List<Hypothesis>
        {
            new() { Previous = null, Event = null, Voicing = null, Ringing = [], Releases = [], Position = 0, Cost = 0 },
        };

        long previousStart = 0;
        foreach (var e in events)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var seconds = Math.Max(0.03, (e.Start - previousStart) * _secondsPerTick);
            var candidates = new List<Hypothesis>(beam.Count * 8);
            foreach (var hypothesis in beam)
            {
                foreach (var voicing in _voicings.For(e))
                {
                    Advance(hypothesis, e, voicing, seconds, candidates);
                }
            }

            beam = Prune(candidates);
            previousStart = e.Start;
        }

        return Reconstruct(beam.MinBy(h => h.Cost)!);
    }

    /// <summary>
    /// Adds every way of playing <paramref name="voicing"/> after <paramref name="from"/>. When the hand must move,
    /// each position that covers the shape becomes its own hypothesis, so look-ahead decides where the hand settles.
    /// </summary>
    private void Advance(Hypothesis from, ArrangeEvent e, Voicing voicing, double seconds, List<Hypothesis> candidates)
    {
        var cost = from.Cost + voicing.StaticCost;
        var placed = new List<Ringing>(e.Notes.Count + from.Ringing.Length);
        for (var i = 0; i < e.Notes.Count; i++)
        {
            if (voicing.Strings[i] >= 0)
            {
                var note = e.Notes[i];
                placed.Add(new Ringing(voicing.Strings[i], voicing.Frets[i], note.Id, note.Midi, note.End, note.Role));
            }
        }

        var newNoteCount = placed.Count;
        var releases = new List<(int, long)>();
        foreach (var held in from.Ringing.Where(r => r.End > e.Start).OrderBy(r => r.Role).ThenByDescending(r => r.End))
        {
            var restruck = false;
            var stringTaken = false;
            for (var i = 0; i < newNoteCount; i++)
            {
                restruck |= placed[i].Midi == held.Midi;
                stringTaken |= placed[i].String == held.String;
            }

            if (restruck || stringTaken)
            {
                // Playing the same pitch again ends the old note naturally; a string reused for another pitch is a real compromise.
                if (!restruck)
                {
                    cost += ReleaseCost(held, e.Start);
                }

                releases.Add((held.NoteId, e.Start));
                continue;
            }

            placed.Add(held);
            if (!HandShape.Assess(ToPositions(placed), _maxSpan).Playable)
            {
                placed.RemoveAt(placed.Count - 1);
                cost += ReleaseCost(held, e.Start);
                releases.Add((held.NoteId, e.Start));
            }
        }

        var ringing = placed.ToArray();
        var released = releases.ToArray();
        var lowest = int.MaxValue;
        var highest = 0;
        foreach (var r in ringing)
        {
            if (r.Fret > 0)
            {
                lowest = Math.Min(lowest, r.Fret);
                highest = Math.Max(highest, r.Fret);
            }
        }

        var current = from.Position;
        if (highest == 0 || (current > 0 && lowest >= current && highest <= current + HandWindow))
        {
            // Open strings, or a shape under the hand already: nothing moves.
            candidates.Add(Next(from, e, voicing, ringing, released, current, cost));
            return;
        }

        var earliest = Math.Max(1, highest - HandWindow);
        if (earliest > lowest)
        {
            // A stretch wider than the window leaves no choice: the index finger takes the lowest fret.
            earliest = lowest;
        }

        for (var target = earliest; target <= lowest; target++)
        {
            var shift = current == 0 ? 0 : ShiftCost(Math.Abs(target - current), seconds);
            candidates.Add(Next(from, e, voicing, ringing, released, target, cost + shift));
        }
    }

    private static Hypothesis Next(Hypothesis from, ArrangeEvent e, Voicing voicing, Ringing[] ringing, (int, long)[] releases, int position, double cost) =>
        new()
        {
            Previous = from,
            Event = e,
            Voicing = voicing,
            Ringing = ringing,
            Releases = releases,
            Position = position,
            Cost = cost,
        };

    private double ReleaseCost(Ringing held, long at)
    {
        var remainingSeconds = Math.Min(2.0, (held.End - at) * _secondsPerTick);
        var weight = held.Role switch
        {
            NoteRole.Melody => 3.0,
            NoteRole.Bass => 1.5,
            _ => 0.7,
        };
        return 0.3 + (remainingSeconds * weight);
    }

    /// <summary>Shifting is cheap with time to spare and expensive mid-run, where a fast jump risks a missed note.</summary>
    private static double ShiftCost(int distance, double seconds) =>
        distance == 0 ? 0 : (0.4 + (0.25 * distance)) * (1 + Math.Min(3.0, 0.15 / seconds));

    private static List<FretPosition> ToPositions(List<Ringing> ringing) =>
        ringing.Select(r => new FretPosition(r.String, r.Fret)).ToList();

    private static List<Hypothesis> Prune(List<Hypothesis> candidates)
    {
        // Hypotheses that leave the hand in the same state are interchangeable from here on, so keep the cheapest.
        var kept = new List<Hypothesis>(BeamWidth);
        var seen = new HashSet<ulong>();
        foreach (var candidate in candidates.OrderBy(c => c.Cost))
        {
            if (seen.Add(StateKey(candidate)))
            {
                kept.Add(candidate);
                if (kept.Count == BeamWidth)
                {
                    break;
                }
            }
        }

        return kept;
    }

    /// <summary>A deterministic FNV-1a hash of hand position plus ringing notes.</summary>
    private static ulong StateKey(Hypothesis h)
    {
        const ulong prime = 1099511628211;
        var hash = 14695981039346656037UL;
        void Mix(long value)
        {
            hash ^= (ulong)value;
            hash *= prime;
        }

        Mix(h.Position);
        foreach (var r in h.Ringing.OrderBy(r => r.String))
        {
            Mix(r.String);
            Mix(r.Fret);
            Mix(r.End);
        }

        return hash;
    }

    private static Result Reconstruct(Hypothesis best)
    {
        var placements = new List<Placement>();
        var released = new Dictionary<int, long>();
        var dropped = 0;
        for (var h = best; h?.Event is not null; h = h.Previous)
        {
            for (var i = 0; i < h.Event.Notes.Count; i++)
            {
                if (h.Voicing!.Strings[i] >= 0)
                {
                    placements.Add(new Placement(h.Event.Notes[i], h.Voicing.Strings[i], h.Voicing.Frets[i]));
                }
            }

            dropped += h.Voicing!.Dropped;
            foreach (var (noteId, at) in h.Releases)
            {
                released[noteId] = released.TryGetValue(noteId, out var existing) ? Math.Min(existing, at) : at;
            }
        }

        placements.Reverse();
        return new Result(placements, released, dropped, best.Cost);
    }
}
