namespace GuitarConversion.Engine.Music;

/// <summary>One bar of the score. Times are in ticks; see <see cref="ParsedScore.TicksPerQuarter"/>.</summary>
public sealed record MeasureInfo(
    int Index,
    string Number,
    long Start,
    long Length,
    int Beats,
    int BeatType,
    int Fifths,
    bool RepeatForward = false,
    int? RepeatBackwardTimes = null,
    string? EndingNumber = null,
    string? EndingStopType = null);

/// <summary>A sounding note at concert pitch, with ties already merged.</summary>
public sealed record SourceNote(int Midi, long Start, long Duration, int Part, int Staff, int Voice);

/// <summary>Something the user should know about the source, usually an OMR recognition problem.</summary>
public sealed record ScoreWarning(string Code, string Message, int? Measure = null);

public sealed record ParsedScore(
    string Title,
    int TicksPerQuarter,
    double Tempo,
    IReadOnlyList<MeasureInfo> Measures,
    IReadOnlyList<SourceNote> Notes,
    IReadOnlyList<ScoreWarning> Warnings);

/// <summary>The input could not be understood as a score. The message is safe to show to users.</summary>
public sealed class ScoreFormatException : Exception
{
    public ScoreFormatException(string message) : base(message) { }

    public ScoreFormatException(string message, Exception inner) : base(message, inner) { }
}
