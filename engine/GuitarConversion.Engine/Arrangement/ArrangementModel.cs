using GuitarConversion.Engine.Guitar;
using GuitarConversion.Engine.Music;

namespace GuitarConversion.Engine.Arrangement;

public enum NoteRole
{
    Melody = 0,
    Bass = 1,
    Inner = 2,
}

/// <summary>
/// A note in the finished arrangement. <paramref name="String"/> follows tab convention:
/// 1 is the highest-pitched string. <paramref name="Fret"/> is counted from the capo.
/// </summary>
public sealed record GuitarNote(int Midi, int String, int Fret, long Start, long Duration, NoteRole Role)
{
    public long End => Start + Duration;
}

public sealed record ArrangementStats(
    int SourceNotes,
    int ArrangedNotes,
    int MelodyNotes,
    int MelodyNotesKept,
    int NotesDropped,
    int NotesMerged,
    int NotesOctaveShifted,
    int NotesShortened,
    int HighestFret,
    int WidestSpan)
{
    public double MelodyRetainedPercent => MelodyNotes == 0 ? 100 : Math.Round(100.0 * MelodyNotesKept / MelodyNotes, 1);
}

public sealed record GuitarArrangement(
    ParsedScore Source,
    ArrangementOptions Options,
    int Transposition,
    IReadOnlyList<GuitarNote> Notes,
    ArrangementStats Stats,
    IReadOnlyList<ScoreWarning> Warnings)
{
    public int StringCount => Options.Tuning.Strings.Count;

    /// <summary>Open-string pitch with the capo applied, by tab string number (1 is the highest string).</summary>
    public int OpenPitch(int tabString) => Options.Tuning.Strings[StringCount - tabString] + Options.Capo;
}
