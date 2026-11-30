using GuitarConversion.Engine.Guitar;
using GuitarConversion.Engine.Music;

namespace GuitarConversion.Engine.Arrangement;

/// <summary>
/// Turns a parsed score into a playable guitar arrangement:
/// <list type="number">
/// <item>find the melody (top line of the first part) and the bass (lowest note at each onset);</item>
/// <item>choose a transposition that suits the guitar's range;</item>
/// <item>fold any remaining notes into range by octaves and thin the texture to the player's level;</item>
/// <item>choose strings and frets for the whole piece with <see cref="FingeringSearch"/>.</item>
/// </list>
/// </summary>
public static class GuitarArranger
{
    private static readonly int[] OctaveCandidates = [0, -12, 12, -24, 24];

    public static GuitarArrangement Arrange(ParsedScore score, ArrangementOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(score);
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();
        if (score.Notes.Count == 0)
        {
            throw new ScoreFormatException("The score does not contain any notes to arrange.");
        }

        var context = new Context(score, options);
        var roles = AssignRoles(score);

        Attempt? best = null;
        foreach (var transposition in CandidateTranspositions(score, roles, context, options))
        {
            var attempt = Attempt.Run(score, roles, context, transposition, cancellationToken);
            if (best is null || attempt.TotalCost < best.TotalCost)
            {
                best = attempt;
            }
        }

        return best!.ToArrangement(score, options);
    }

    private sealed class Context
    {
        public Context(ParsedScore score, ArrangementOptions options)
        {
            OpenPitches = options.Tuning.Strings.Select(p => p + options.Capo).ToArray();
            MaxFret = options.MaxFret;
            Profile = options.Profile;
            Lowest = OpenPitches.Min();
            Highest = OpenPitches.Max() + MaxFret;
            SecondsPerTick = 60.0 / (score.Tempo * score.TicksPerQuarter);
        }

        public int[] OpenPitches { get; }
        public int MaxFret { get; }
        public DifficultyProfile Profile { get; }
        public int Lowest { get; }
        public int Highest { get; }
        public double SecondsPerTick { get; }
    }

    /// <summary>
    /// The melody is the highest note at each onset in the top staff of the first part;
    /// the bass is the lowest note at each onset that has anything underneath the melody.
    /// </summary>
    private static NoteRole[] AssignRoles(ParsedScore score)
    {
        var roles = new NoteRole[score.Notes.Count];
        var melodyPart = score.Notes.Min(n => n.Part);
        var melodyStaff = score.Notes.Where(n => n.Part == melodyPart).Min(n => n.Staff);

        var index = 0;
        while (index < score.Notes.Count)
        {
            var end = index;
            while (end < score.Notes.Count && score.Notes[end].Start == score.Notes[index].Start)
            {
                end++;
            }

            int? melody = null;
            int? bass = null;
            for (var i = index; i < end; i++)
            {
                roles[i] = NoteRole.Inner;
                var note = score.Notes[i];
                if (note.Part == melodyPart && note.Staff == melodyStaff && (melody is null || note.Midi > score.Notes[melody.Value].Midi))
                {
                    melody = i;
                }
            }

            for (var i = index; i < end; i++)
            {
                if (i != melody && (bass is null || score.Notes[i].Midi < score.Notes[bass.Value].Midi))
                {
                    bass = i;
                }
            }

            if (melody is { } m)
            {
                roles[m] = NoteRole.Melody;
            }

            if (bass is { } b && (melody is null || score.Notes[b].Midi < score.Notes[melody.Value].Midi))
            {
                roles[b] = NoteRole.Bass;
            }

            index = end;
        }

        return roles;
    }

    private static List<int> CandidateTranspositions(ParsedScore score, NoteRole[] roles, Context context, ArrangementOptions options)
    {
        if (options.TransposeSemitones is { } fixedTransposition)
        {
            return [fixedTransposition];
        }

        IEnumerable<int> candidates = options.AllowKeyChange
            ? Enumerable.Range(-5, 12).SelectMany(k => OctaveCandidates.Select(o => k + o)).Where(t => Math.Abs(t) <= 24)
            : OctaveCandidates;

        // Rank by how much would have to be folded, then fully arrange only the most promising few.
        return candidates
            .Select(t => (t, misfit: Misfit(score, roles, context, t)))
            .OrderBy(c => c.misfit)
            .ThenBy(c => Math.Abs(c.t))
            .Take(options.AllowKeyChange ? 6 : 3)
            .Select(c => c.t)
            .ToList();
    }

    private static double Misfit(ParsedScore score, NoteRole[] roles, Context context, int transposition)
    {
        double misfit = 0;
        for (var i = 0; i < score.Notes.Count; i++)
        {
            var midi = score.Notes[i].Midi + transposition;
            if (midi < context.Lowest || midi > context.Highest)
            {
                misfit += roles[i] == NoteRole.Melody ? 1 : 0.25;
            }
        }

        return misfit;
    }

    private sealed class Attempt
    {
        private const double FoldedMelodyCost = 6;
        private const double FoldedOtherCost = 0.5;
        private const double KeyChangeCost = 2;

        /// <summary>Moving the whole piece by an octave costs this much per melody note, so the original pitch wins unless it does not fit.</summary>
        private const double OctaveShiftCostPerMelodyNote = 1.0;

        private FingeringSearch.Result _search = null!;

        public int Transposition { get; private init; }
        public int MelodyNotes { get; private set; }
        public int Folded { get; private set; }
        public int Merged { get; private set; }
        public int ThinnedOrLimited { get; private set; }
        public int DroppedMelodyBeforeSearch { get; private set; }
        public double TotalCost { get; private set; }

        public static Attempt Run(ParsedScore score, NoteRole[] roles, Context context, int transposition, CancellationToken cancellationToken)
        {
            var attempt = new Attempt { Transposition = transposition };
            var events = attempt.BuildEvents(score, roles, context);
            var generator = new VoicingGenerator(context.OpenPitches, context.MaxFret, context.Profile.MaxSpan);
            var search = new FingeringSearch(generator, context.Profile.MaxSpan, context.SecondsPerTick);
            attempt._search = search.Run(events, cancellationToken);
            attempt.TotalCost = attempt._search.Cost
                + (attempt.FoldedMelody * FoldedMelodyCost)
                + ((attempt.Folded - attempt.FoldedMelody) * FoldedOtherCost)
                + (transposition % 12 == 0 ? 0 : KeyChangeCost)
                + (OctaveShiftCostPerMelodyNote * attempt.MelodyNotes * Math.Abs(transposition) / 12.0);
            return attempt;
        }

        private int FoldedMelody { get; set; }

        private List<ArrangeEvent> BuildEvents(ParsedScore score, NoteRole[] roles, Context context)
        {
            var events = new List<ArrangeEvent>();
            var nextId = 0;
            var index = 0;
            while (index < score.Notes.Count)
            {
                var start = score.Notes[index].Start;
                var byPitch = new Dictionary<int, ArrangeNote>();
                for (; index < score.Notes.Count && score.Notes[index].Start == start; index++)
                {
                    var source = score.Notes[index];
                    var role = roles[index];
                    if (role == NoteRole.Melody)
                    {
                        MelodyNotes++;
                    }

                    var midi = Fold(source.Midi + Transposition, context, out var folded);
                    if (folded)
                    {
                        Folded++;
                        FoldedMelody += role == NoteRole.Melody ? 1 : 0;
                    }

                    var note = new ArrangeNote(nextId++, midi, start, source.Duration, role);
                    if (byPitch.TryGetValue(midi, out var existing))
                    {
                        // Two parts doubling one pitch become a single note that keeps the more important role.
                        Merged++;
                        byPitch[midi] = existing with
                        {
                            Role = (NoteRole)Math.Min((int)existing.Role, (int)role),
                            Duration = Math.Max(existing.Duration, source.Duration),
                        };
                    }
                    else
                    {
                        byPitch[midi] = note;
                    }
                }

                var notes = Simplify(byPitch.Values.ToList(), start, score, context);
                if (notes.Count > 0)
                {
                    events.Add(new ArrangeEvent(start, notes));
                }
            }

            return events;
        }

        private List<ArrangeNote> Simplify(List<ArrangeNote> notes, long start, ParsedScore score, Context context)
        {
            // Folding by octaves can put the "bass" above the melody; it is no longer a bass line then.
            var melody = notes.FirstOrDefault(n => n.Role == NoteRole.Melody);
            notes = notes
                .Select(n => n.Role == NoteRole.Bass && melody is not null && n.Midi > melody.Midi ? n with { Role = NoteRole.Inner } : n)
                .ToList();

            if (context.Profile.ThinAccompaniment && melody is null && !IsOnBeat(start, score))
            {
                ThinnedOrLimited += notes.Count;
                return [];
            }

            var ordered = notes.Where(n => n.Role == NoteRole.Melody)
                .Concat(notes.Where(n => n.Role == NoteRole.Bass))
                .ToList();
            var pitchClasses = ordered.Select(n => n.Midi % 12).ToHashSet();

            // Inner notes that add a new pitch class carry the harmony; octave doublings are the first to go.
            var inner = notes.Where(n => n.Role == NoteRole.Inner)
                .OrderBy(n => pitchClasses.Contains(n.Midi % 12) ? 1 : 0)
                .ThenByDescending(n => n.Midi);
            foreach (var n in inner)
            {
                ordered.Add(n);
                pitchClasses.Add(n.Midi % 12);
            }

            var limit = Math.Min(context.Profile.MaxNotes, context.OpenPitches.Length);
            if (ordered.Count > limit)
            {
                ThinnedOrLimited += ordered.Count - limit;
                DroppedMelodyBeforeSearch += ordered.Skip(limit).Count(n => n.Role == NoteRole.Melody);
                ordered = ordered.Take(limit).ToList();
            }

            return ordered;
        }

        private static bool IsOnBeat(long start, ParsedScore score)
        {
            var measure = score.Measures.LastOrDefault(m => m.Start <= start) ?? score.Measures[0];
            var beat = score.TicksPerQuarter * 4L / measure.BeatType;
            return beat == 0 || (start - measure.Start) % beat == 0;
        }

        private static int Fold(int midi, Context context, out bool folded)
        {
            folded = false;
            while (midi < context.Lowest)
            {
                midi += 12;
                folded = true;
            }

            while (midi > context.Highest)
            {
                midi -= 12;
                folded = true;
            }

            return midi;
        }

        public GuitarArrangement ToArrangement(ParsedScore score, ArrangementOptions options)
        {
            var stringCount = options.Tuning.Strings.Count;
            var notes = _search.Placements
                .Select(p =>
                {
                    var end = _search.ReleasedAt.TryGetValue(p.Note.Id, out var released) ? Math.Min(released, p.Note.End) : p.Note.End;
                    return new GuitarNote(p.Note.Midi, stringCount - p.StringIndex, p.Fret, p.Note.Start, end - p.Note.Start, p.Note.Role);
                })
                .OrderBy(n => n.Start)
                .ThenBy(n => n.String)
                .ToList();

            var shortened = _search.Placements.Count(p => _search.ReleasedAt.TryGetValue(p.Note.Id, out var at) && at < p.Note.End);
            var melodyKept = notes.Count(n => n.Role == NoteRole.Melody);

            var warnings = score.Warnings.ToList();
            if (Folded > 0)
            {
                warnings.Add(new ScoreWarning("octave-shifted", $"{Folded} note(s) were moved by an octave to fit the guitar's range."));
            }

            var dropped = ThinnedOrLimited + _search.Dropped;
            if (dropped > 0)
            {
                warnings.Add(new ScoreWarning("notes-simplified", $"{dropped} accompaniment note(s) were left out to keep the arrangement playable at {options.Difficulty.ToString().ToLowerInvariant()} level."));
            }

            if (melodyKept < MelodyNotes)
            {
                warnings.Add(new ScoreWarning("melody-incomplete", $"{MelodyNotes - melodyKept} melody note(s) could not be fitted. Try a higher difficulty or a different tuning."));
            }

            var stats = new ArrangementStats(
                SourceNotes: score.Notes.Count,
                ArrangedNotes: notes.Count,
                MelodyNotes: MelodyNotes,
                MelodyNotesKept: melodyKept,
                NotesDropped: dropped,
                NotesMerged: Merged,
                NotesOctaveShifted: Folded,
                NotesShortened: shortened,
                HighestFret: notes.Count == 0 ? 0 : notes.Max(n => n.Fret),
                WidestSpan: WidestSpan(notes, options));

            return new GuitarArrangement(score, options, Transposition, notes, stats, warnings);
        }

        private static int WidestSpan(List<GuitarNote> notes, ArrangementOptions options)
        {
            var widest = 0;
            foreach (var onset in notes.Select(n => n.Start).Distinct())
            {
                var frets = notes.Where(n => n.Start <= onset && n.End > onset && n.Fret > 0).Select(n => n.Fret).ToList();
                if (frets.Count > 1)
                {
                    widest = Math.Max(widest, frets.Max() - frets.Min());
                }
            }

            return widest;
        }
    }
}
