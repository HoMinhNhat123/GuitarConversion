namespace GuitarConversion.Engine.Arrangement;

/// <summary>A note the arranger is trying to place, already transposed and folded into guitar range.</summary>
internal sealed record ArrangeNote(int Id, int Midi, long Start, long Duration, NoteRole Role)
{
    public long End => Start + Duration;
}

/// <summary>Every note that starts at one instant, ordered by importance: melody, bass, then inner notes from the top down.</summary>
internal sealed record ArrangeEvent(long Start, IReadOnlyList<ArrangeNote> Notes);
