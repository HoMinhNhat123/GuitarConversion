namespace GuitarConversion.Engine.Guitar;

/// <summary>A note being held down: string index counts up from the lowest string, and fret 0 is an open string.</summary>
public readonly record struct FretPosition(int String, int Fret);

/// <summary>
/// Decides whether a set of simultaneous notes can be held by one fretting hand.
/// The arranger and the independent playability checker both rely on this rule.
/// </summary>
public static class HandShape
{
    public const int Fingers = 4;

    public readonly record struct Assessment(bool Playable, int FingersNeeded, int Span, bool UsesBarre);

    public static Assessment Assess(IReadOnlyList<FretPosition> positions, int maxSpan)
    {
        var minFret = int.MaxValue;
        var maxFret = int.MinValue;
        var fretted = 0;
        foreach (var p in positions)
        {
            if (p.Fret <= 0)
            {
                continue;
            }

            fretted++;
            minFret = Math.Min(minFret, p.Fret);
            maxFret = Math.Max(maxFret, p.Fret);
        }

        if (fretted == 0)
        {
            return new Assessment(true, 0, 0, false);
        }

        var span = maxFret - minFret;
        if (span > maxSpan)
        {
            return new Assessment(false, fretted, span, false);
        }

        if (fretted <= Fingers)
        {
            return new Assessment(true, fretted, span, false);
        }

        // Too many notes for one finger each, so try a barre: the index finger lies across the lowest fret.
        // That only works if no open string sounds underneath the barre.
        var barreLow = int.MaxValue;
        var barreHigh = int.MinValue;
        var barreNotes = 0;
        foreach (var p in positions)
        {
            if (p.Fret == minFret)
            {
                barreNotes++;
                barreLow = Math.Min(barreLow, p.String);
                barreHigh = Math.Max(barreHigh, p.String);
            }
        }

        if (barreNotes < 2)
        {
            return new Assessment(false, fretted, span, false);
        }

        foreach (var p in positions)
        {
            if (p.Fret == 0 && p.String > barreLow && p.String < barreHigh)
            {
                return new Assessment(false, fretted, span, false);
            }
        }

        var fingers = 1 + (fretted - barreNotes);
        return new Assessment(fingers <= Fingers, fingers, span, true);
    }
}
