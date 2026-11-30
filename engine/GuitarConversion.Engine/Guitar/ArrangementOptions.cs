namespace GuitarConversion.Engine.Guitar;

public enum Difficulty
{
    Beginner,
    Intermediate,
    Advanced,
}

/// <summary>
/// Physical limits for a player at a given level.
/// <paramref name="MaxSpan"/> is the widest allowed distance between fretted notes; 3 means one finger per fret across four frets.
/// </summary>
public sealed record DifficultyProfile(int MaxFret, int MaxSpan, int MaxNotes, bool ThinAccompaniment)
{
    public static DifficultyProfile For(Difficulty difficulty) => difficulty switch
    {
        Difficulty.Beginner => new DifficultyProfile(MaxFret: 9, MaxSpan: 3, MaxNotes: 2, ThinAccompaniment: true),
        Difficulty.Intermediate => new DifficultyProfile(MaxFret: 12, MaxSpan: 4, MaxNotes: 4, ThinAccompaniment: false),
        Difficulty.Advanced => new DifficultyProfile(MaxFret: 17, MaxSpan: 5, MaxNotes: 6, ThinAccompaniment: false),
        _ => throw new ArgumentOutOfRangeException(nameof(difficulty)),
    };
}

public sealed record ArrangementOptions
{
    public const int MaxCapo = 9;
    public const int MaxTransposition = 12;

    public GuitarTuning Tuning { get; init; } = GuitarTuning.Standard;

    /// <summary>Frets in the tab are counted from the capo, the way guitarists read them.</summary>
    public int Capo { get; init; }

    public Difficulty Difficulty { get; init; } = Difficulty.Intermediate;

    /// <summary>A fixed transposition in semitones, or null to let the arranger choose the octave.</summary>
    public int? TransposeSemitones { get; init; }

    /// <summary>When choosing automatically, also consider other keys rather than only octave shifts.</summary>
    public bool AllowKeyChange { get; init; }

    public DifficultyProfile Profile => DifficultyProfile.For(Difficulty);

    /// <summary>The highest fret a note may use, measured from the capo.</summary>
    public int MaxFret => Math.Min(Profile.MaxFret, 19 - Capo);

    public void Validate()
    {
        if (Capo is < 0 or > MaxCapo)
        {
            throw new ArgumentException($"Capo must be between 0 and {MaxCapo}.");
        }

        if (TransposeSemitones is < -MaxTransposition or > MaxTransposition)
        {
            throw new ArgumentException($"Transposition must be between -{MaxTransposition} and {MaxTransposition} semitones.");
        }

        if (Tuning.Strings.Count is < 4 or > 8)
        {
            throw new ArgumentException("A tuning must have between 4 and 8 strings.");
        }
    }
}
