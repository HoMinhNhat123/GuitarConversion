using GuitarConversion.Engine.Guitar;

namespace GuitarConversion.Engine.Arrangement;

public sealed record PlayabilityIssue(long Tick, int MeasureIndex, string Message);

/// <summary>
/// Independently re-checks a finished arrangement, instant by instant, against the physical rules:
/// one note per string, frets in range, correct pitch for string plus fret, and a shape one hand can hold.
/// The arranger should never produce an issue; this checker is the proof.
/// </summary>
public static class PlayabilityChecker
{
    public static IReadOnlyList<PlayabilityIssue> Check(GuitarArrangement arrangement)
    {
        ArgumentNullException.ThrowIfNull(arrangement);
        var issues = new List<PlayabilityIssue>();
        var options = arrangement.Options;
        var notes = arrangement.Notes;

        foreach (var note in notes)
        {
            if (note.String < 1 || note.String > arrangement.StringCount)
            {
                issues.Add(Issue(arrangement, note.Start, $"String {note.String} does not exist."));
                continue;
            }

            if (note.Fret < 0 || note.Fret > options.MaxFret)
            {
                issues.Add(Issue(arrangement, note.Start, $"Fret {note.Fret} is outside the allowed range 0-{options.MaxFret}."));
            }

            if (arrangement.OpenPitch(note.String) + note.Fret != note.Midi)
            {
                issues.Add(Issue(arrangement, note.Start, $"String {note.String} fret {note.Fret} does not sound MIDI pitch {note.Midi}."));
            }

            if (note.Duration <= 0)
            {
                issues.Add(Issue(arrangement, note.Start, "A note has no duration."));
            }
        }

        foreach (var onset in notes.Select(n => n.Start).Distinct().Order())
        {
            var sounding = notes.Where(n => n.Start <= onset && n.End > onset).ToList();
            var duplicate = sounding.GroupBy(n => n.String).FirstOrDefault(g => g.Count() > 1);
            if (duplicate is not null)
            {
                issues.Add(Issue(arrangement, onset, $"Two notes sound on string {duplicate.Key} at once."));
                continue;
            }

            var positions = sounding.Select(n => new FretPosition(arrangement.StringCount - n.String, n.Fret)).ToList();
            var shape = HandShape.Assess(positions, options.Profile.MaxSpan);
            if (!shape.Playable)
            {
                issues.Add(Issue(arrangement, onset, $"The fretting hand cannot hold this shape (span {shape.Span}, {shape.FingersNeeded} fingers)."));
            }
        }

        return issues;
    }

    private static PlayabilityIssue Issue(GuitarArrangement arrangement, long tick, string message)
    {
        var measure = arrangement.Source.Measures.LastOrDefault(m => m.Start <= tick);
        return new PlayabilityIssue(tick, measure?.Index ?? 0, message);
    }
}
