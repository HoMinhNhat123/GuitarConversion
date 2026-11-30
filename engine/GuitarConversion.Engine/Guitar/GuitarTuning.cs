namespace GuitarConversion.Engine.Guitar;

/// <summary>Open-string pitches as MIDI numbers, ordered from the lowest string to the highest.</summary>
public sealed record GuitarTuning(string Id, string Name, IReadOnlyList<int> Strings)
{
    public static readonly GuitarTuning Standard = new("standard", "Standard (E A D G B E)", [40, 45, 50, 55, 59, 64]);
    public static readonly GuitarTuning HalfStepDown = new("half-step-down", "Half step down (Eb Ab Db Gb Bb Eb)", [39, 44, 49, 54, 58, 63]);
    public static readonly GuitarTuning DropD = new("drop-d", "Drop D (D A D G B E)", [38, 45, 50, 55, 59, 64]);
    public static readonly GuitarTuning Dadgad = new("dadgad", "DADGAD (D A D G A D)", [38, 45, 50, 55, 57, 62]);
    public static readonly GuitarTuning OpenG = new("open-g", "Open G (D G D G B D)", [38, 43, 50, 55, 59, 62]);

    public static IReadOnlyList<GuitarTuning> All { get; } = [Standard, HalfStepDown, DropD, Dadgad, OpenG];

    public static GuitarTuning? Find(string? id) =>
        All.FirstOrDefault(t => string.Equals(t.Id, id, StringComparison.OrdinalIgnoreCase));
}
